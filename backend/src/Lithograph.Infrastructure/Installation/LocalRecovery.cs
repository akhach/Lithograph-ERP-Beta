using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text.Json;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static Lithograph.Infrastructure.Installation.OfficePlan;

namespace Lithograph.Infrastructure.Installation;

internal sealed record RecoveryPlan(string Installation, string PlanHash, RecoveryVolume Internal,
    RecoveryVolume? External, string? BackupDpapi, string? ApprovedPoint)
{
    public override string ToString() => nameof(RecoveryPlan);
}

[SupportedOSPlatform("windows")]
public static class LocalRecovery
{
    public static async Task<int> ExecuteAsync(string[] args, Action requireDisabled)
    {
        var stage = "authority";
        try
        {
            Require(args.Length == 5 && args[0] == "--local-recovery" && ValidRoot(args[2])
                && Digest(args[3]) && Digest(args[4])
                && Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") == OfficeEnvironment.Local
                && Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == OfficeEnvironment.Local
                && Environment.GetEnvironmentVariables().Keys.Cast<string>().All(k => !k.StartsWith("PG", StringComparison.OrdinalIgnoreCase)));
            var step = args[1];
            var restore = step is "RestoreInternal" or "RestoreExternal";
            Require(restore || step is "Backup" or "External" or "Status" or "Retain" or "RetainExternal" or "Compare");
            var files = new OfficeFiles(args[2], args[3]);
            OfficeServiceRun.RequireApplicationBase(AppContext.BaseDirectory, files.Release);
            var plan = files.Plan;
            using var identity = WindowsIdentity.GetCurrent();
            Require(plan.Local && identity.User?.Value == plan.OperatorSid);
            files.Validate(runtime: false);
            files.VerifyRelease();
            var path = Path.Combine(plan.Root, "recovery.json");
            RecoveryVolume.Private(path);
            var bytes = PackagedFrontendFiles.ReadFile(path);
            Require(Hash(bytes) == args[4]);
            var policy = JsonSerializer.Deserialize<RecoveryPlan>(bytes, Json)!;
            Require(policy.PlanHash == files.PlanHash && InstallationIdentity.Parse(policy.Installation) is not null
                && (policy.External is null || policy.Internal.Serial != policy.External.Serial
                    && policy.Internal.Marker != policy.External.Marker));
            var id = policy.Installation;
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(25));
            var token = timeout.Token;
            if (step == "Compare")
            {
                stage = "independent comparison";
                var history = files.History();
                Require(!history.Pending && history.Last is { Step: InstallationStep.Recovery } recovered
                    && recovered.Installation == id && recovered.SourcePoint == policy.ApprovedPoint
                    && recovered.Release == files.DigestValue);
                AmdEvidence Read(string name)
                {
                    var input = Path.Combine(plan.Root, name);
                    RecoveryVolume.Private(input);
                    return JsonSerializer.Deserialize<AmdEvidence>(PackagedFrontendFiles.ReadFile(input), Json)!;
                }
                var download = Path.Combine(plan.Root, "after.artwork");
                RecoveryVolume.Private(download);
                Read("before.json").Compare(Read("after.json"), policy.ApprovedPoint!, PackagedFrontendFiles.ReadFile(download));
                Console.WriteLine("Supplied AMD observations match. This is not cutover approval.");
                return 0;
            }
            if (restore)
            {
                stage = "isolated recovery";
                var external = step == "RestoreExternal";
                var input = (external ? policy.External! : policy.Internal).Open(files, id, external);
                using var read = input.Acquire();
                await Restore(files, policy, input, requireDisabled, token);
                Console.WriteLine("Isolated pair loaded and compared. Keep disabled pending independent verification.");
                return 0;
            }

            Require(policy.ApprovedPoint is null);
            var store = policy.Internal.Open(files, id, false);
            using var lease = store.Acquire();
            if (step == "Status")
            {
                foreach (var action in new[] { "Backup", "External", "Retain", "RetainExternal" })
                {
                    var status = store.Last(action);
                    var outcome = status is null ? "unknown" : status.Completed ? "completed" : "failed or interrupted";
                    Console.WriteLine($"{action} ({outcome}): {JsonSerializer.Serialize(status, Json)}");
                    if (action == "Backup" && status?.LastSnapshot is { } time
                        && DateTimeOffset.Now - time > TimeSpan.FromMinutes(30))
                    {
                        Console.WriteLine("Last internal point older than 30 minutes. Check working hours and scheduler.");
                    }
                }
                return 0;
            }

            stage = "paired installation";
            var (last, _, pending) = files.History();
            Require(last is not null && !pending && last.Installation == id && last.Release == files.DigestValue
                && files.HasLocalApproval(last));
            void Revalidate()
            {
                files.Validate(runtime: false);
                var current = files.History();
                Require(!current.Pending && current.Last == last && files.HasLocalApproval(last!)
                    && files.ReadArtwork().Identity == InstallationIdentity.Parse(id)
                    && Hash(PackagedFrontendFiles.ReadFile(path)) == args[4]);
                token.ThrowIfCancellationRequested();
            }

            await OfficeMaintenance.CheckRuntimeAsync(files, files.RuntimeConnection(), last!, InstallationStep.Verify, token);
            Revalidate();
            await store.Track(step, async () =>
            {
                if (step == "Backup")
                {
                    stage = "snapshot";
                    var selection = new NpgsqlConnectionStringBuilder(plan.Connection(OfficeFiles.Unprotect(policy.BackupDpapi!)))
                    {
                        Username = DatabaseOptionsValidator.OfficeBackup, CommandTimeout = 120,
                    };
                    var point = await RecoveryDatabase.Snapshot(plan, last!, selection.ConnectionString,
                        files.Read(Path.Combine(files.Release, "release-manifest.json")), store, token);
                    stage = "publication";
                    return (store.Publish(point, RecoveryDatabase.CheckArchive, Revalidate), point.Snapshot);
                }

                stage = "media verification";
                var target = step == "Retain" ? store : policy.External!.Open(files, id, true);
                using var externalLease = target == store ? null : target.Acquire();
                if (step == "External")
                {
                    var status = store.Last("Backup");
                    Require(status is { Completed: true, LastPoint: not null, LastSnapshot: not null });
                    var key = status!.LastPoint!;
                    var copied = store.CopyTo(key, target, RecoveryDatabase.CheckArchive, source =>
                    {
                        Require(source.Snapshot == status.LastSnapshot && source.Receipt == last
                            && DateTimeOffset.Now - source.Snapshot <= TimeSpan.FromMinutes(30));
                        Revalidate();
                    });
                    Require(copied == key);
                    return (key, status.LastSnapshot!.Value);
                }

                stage = "retention";
                var latest = target.Inventory().MaxBy(pair => pair.Value.Snapshot);
                Revalidate();
                target.Retain();
                return (latest.Key, latest.Value.Snapshot);
            });
            Console.WriteLine($"{step}: {JsonSerializer.Serialize(store.Last(step), Json)}");
            return 0;
        }
        catch (Exception)
        {
            Console.Error.WriteLine($"Recovery maintenance stopped at {stage}. Check task result and last success; preserve partial work. Do not retry a restore.");
            return 1;
        }
    }

    private static async Task Restore(OfficeFiles files, RecoveryPlan policy, RecoveryStore input,
        Action requireDisabled, CancellationToken token)
    {
        var plan = files.Plan;
        var key = policy.ApprovedPoint!;
        Require(Digest(key) && policy.BackupDpapi is null && Environment.UserInteractive
            && !Console.IsInputRedirected && !Console.IsOutputRedirected && !Console.IsErrorRedirected
            && Process.GetCurrentProcess().SessionId == OfficeMaintenance.WTSGetActiveConsoleSessionId());
        void Isolated()
        {
            requireDisabled();
            files.Validate(runtime: false);
            Require(!Directory.EnumerateFileSystemEntries(plan.Root, "local-approval.txt").Any());
        }
        Isolated();
        Require(files.History() == (null, 0, false));
        files.RequireEmptyArtwork();
        var point = input.Verified(key);
        var receipt = point.ForReplacement(key, files.PlanHash, plan.ClusterId, files.DigestValue);
        var runtime = files.RuntimeConnection();
        Console.WriteLine("Type the independently approved recovery point SHA-256 to create a new isolated pair:");
        Require(Console.ReadLine() == key);
        var password = OfficeMaintenance.Secret("Replacement database owner");
        await using (var creation = await OfficeDatabase.OpenAsync(plan.Connection(password, owner: true, create: true), token))
        {
            await OfficeDatabase.RequireVacantAsync(creation, plan, token);
            Isolated();
            files.RequireEmptyArtwork();
            files.Begin(1, receipt);
            files.Pair(receipt.Installation);
            await OfficeDatabase.ProvisionAsync(creation, plan, receipt.Installation, token);
        }
        Console.WriteLine("DBA: revoke CREATEDB on the replacement cluster. Type Continue after independent verification:");
        Require(Console.ReadLine() == "Continue");
        Isolated();
        files.RequireMarkerOnly();
        var owner = plan.Connection(password, owner: true);
        await using var db = await OfficeDatabase.OpenAsync(owner, token);
        async Task CheckOwner()
        {
            await RecoveryDatabase.CheckCluster(db, plan, false, token);
            Require(InstallationPairing.Compare(IdentityRead.FromValues(receipt.Installation),
                await OfficeDatabase.IdentityAsync(db, true, token), files.ReadArtwork()).Matches);
        }

        await CheckOwner();
        await OfficeDatabase.RequireFreshAsync(db, token);
        input.Materialize(point, plan.Artwork, archive =>
        {
            Isolated();
            Require(files.History() == (receipt, 1, true));
            token.ThrowIfCancellationRequested();
            RecoveryDatabase.Restore(owner, archive);
        });
        await CheckOwner();
        await using var context = OfficeDatabase.Context(db, new());
        var restoredImages = await RecoveryDatabase.Images(context, token);
        Require(!await context.Sessions.AnyAsync(token)
            && point.Images.SequenceEqual(restoredImages)
            && point.Records == await RecoveryDatabase.Records(db, token));
        await OfficeMaintenance.CheckRuntimeAsync(files, runtime, receipt, InstallationStep.Verify, token);
        Isolated();
        files.Complete(1, receipt);
    }
}
