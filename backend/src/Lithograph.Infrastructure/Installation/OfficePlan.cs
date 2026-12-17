using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Persistence;
using Npgsql;

namespace Lithograph.Infrastructure.Installation;

internal enum InstallationStep { Provision, Migrate, Director, Update, Reconcile, Verify, Recovery }

// An immutable, administrator-protected input, never bound to host configuration.
internal sealed record OfficePlan(string Root, string OperatorSid, string DirectorSid, int DatabasePort,
    string ClusterId, string RuntimeDpapi, string Backup, string[] Exclusions, CapacityLimits Capacity,
    OfficeEndpoint Endpoint, ApprovedBinding Binding, Guid InterfaceId, string TrustAnchorSha256,
    string Profile = OfficeEnvironment.Name)
{
    internal bool Local => Profile == OfficeEnvironment.Local;
    public override string ToString() => nameof(OfficePlan);
    internal string Artwork => Path.Combine(Root, "Artwork");
    internal string Control => Path.Combine(Root, "Control");
    internal string Releases => Path.Combine(Root, "Releases");
    internal string Release(string digest) => Path.Combine(Releases, digest);

    private bool Separate(string path) => StoragePathGuard.TryDirectory(path, out var full)
        && !StoragePathGuard.Overlaps(Artwork, full) && !StoragePathGuard.Overlaps(Control, full)
        && !StoragePathGuard.Overlaps(Releases, full);

    internal OfficeStorageBoundaries Boundaries(string release)
    {
        var temporary = Path.GetTempPath().TrimEnd('\\');
        var shared = Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments))!;
        Require(Separate(temporary) && Separate(shared));
        return new(temporary, release, shared, new(@"D:\Lithograph ERP Beta"),
            new(Backup), [Control, Releases, .. Exclusions]);
    }

    internal static readonly JsonSerializerOptions Json = new()
    {
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    internal static bool ValidRoot(string root) =>
        root.Length > 3 && char.IsAsciiLetterUpper(root[0]) && root[1..] == @":\" + StoragePathGuard.OfficeFolder;

    internal static bool Digest(string? text) => text is { Length: 64 } && text.All(char.IsAsciiHexDigitLower);
    internal static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    internal static void Require(bool accepted)
    {
        if (!accepted)
        {
            throw new InvalidOperationException("Office prerequisite rejected.");
        }
    }

    internal void Validate(string root)
    {
        Require(ValidRoot(root) && Root == root && DatabasePort is > 0 and <= 65535
            && ulong.TryParse(ClusterId, out var id) && id != 0 && id.ToString() == ClusterId
            && !string.IsNullOrWhiteSpace(RuntimeDpapi) && !string.IsNullOrWhiteSpace(OperatorSid)
            && !string.IsNullOrWhiteSpace(DirectorSid) && Exclusions.All(Separate)
            && Separate(Backup) && Capacity.CriticalBytes > 0
            && Capacity.WarningBytes > Capacity.CriticalBytes && Profile is OfficeEnvironment.Name or OfficeEnvironment.Local
            && OfficeHttps.ValidEndpoint(Endpoint, Binding, Local) && (InterfaceId == Guid.Empty) == Local
            && (!Local || DatabasePort != OfficeEnvironment.LocalPort)
            && Digest(Endpoint.CertificateSha256) && Digest(TrustAnchorSha256));
    }

    internal string Connection(string password, bool owner = false, bool create = false)
    {
        Require(!string.IsNullOrWhiteSpace(password) && (!create || owner));
        var connection = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1", Port = DatabasePort, Pooling = false, Enlist = false,
            Database = create ? "postgres" : DatabaseOptionsValidator.OfficeDatabase,
            Username = owner ? OfficeDatabase.Owner : DatabaseOptionsValidator.OfficeLogin,
            Password = password, SslMode = SslMode.VerifyFull, RequireAuth = "ScramSHA256",
            Timeout = 5, CommandTimeout = owner ? 120 : 5, ApplicationName = "LithographOffice",
        }.ConnectionString;
        Require(owner || DatabaseOptionsValidator.GetFailures(OfficeEnvironment.Name, connection).Count == 0);
        return connection;
    }
}

// Each step reserves a new slot before submitting work. No truncate, resume,
// rollback, or fallback to an older ready slot on malformed/incomplete evidence.
internal sealed record InstallationReceipt(string Installation, string PlanHash, string Release, string Migration,
    InstallationStep Step, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SourcePoint = null)
{
    public override string ToString() => nameof(InstallationReceipt);

    internal static bool Allows(InstallationStep? previous, InstallationStep next, bool pending) =>
        pending ? previous == InstallationStep.Director && next == InstallationStep.Reconcile :
        (previous, next) switch
        {
            (null, InstallationStep.Provision) => true,
            (InstallationStep.Provision, InstallationStep.Migrate) => true,
            (InstallationStep.Migrate, InstallationStep.Director) => true,
            (InstallationStep.Director or InstallationStep.Update or InstallationStep.Recovery,
                InstallationStep.Update or InstallationStep.Verify) => true,
            _ => false,
        };

    internal static (InstallationReceipt? Last, int Count, bool Pending) ReadHistory(
        string planHash, HashSet<string> names, Func<string, byte[]> read, string? newRelease)
    {
        InstallationReceipt? last = null;
        var count = 0;
        var releases = new HashSet<string>();
        while (names.Count != 0)
        {
            var slot = Slot(++count);
            OfficePlan.Require(names.Remove(slot));
            var bytes = read(slot);
            var receipt = JsonSerializer.Deserialize<InstallationReceipt>(bytes, OfficePlan.Json)!;
            OfficePlan.Require(receipt.Step is not (InstallationStep.Reconcile or InstallationStep.Verify)
                // A recovery genesis is never an ordinary maintenance transition.
                && (receipt.Step == InstallationStep.Recovery
                    ? last is null && OfficePlan.Digest(receipt.SourcePoint)
                    : receipt.SourcePoint is null && Allows(last?.Step, receipt.Step, false))
                && receipt.PlanHash == planHash
                && InstallationIdentity.Parse(receipt.Installation) is not null && OfficePlan.Digest(receipt.Release)
                && (last is null || receipt.Installation == last.Installation)
                && (receipt.Step is InstallationStep.Provision or InstallationStep.Update or InstallationStep.Recovery
                    ? releases.Add(receipt.Release) : receipt.Release == last!.Release)
                && (receipt.Step == InstallationStep.Provision ? receipt.Migration == "0" :
                    !string.IsNullOrWhiteSpace(receipt.Migration) && receipt.Migration != "0")
                && (receipt.Step != InstallationStep.Director || receipt.Migration == last!.Migration));
            if (!names.Remove(slot + ".ready"))
            {
                OfficePlan.Require(names.Count == 0);
                return (receipt, count, true);
            }

            OfficePlan.Require(System.Text.Encoding.ASCII.GetString(read(slot + ".ready")) == OfficePlan.Hash(bytes));
            last = receipt;
        }

        OfficePlan.Require(newRelease is null || !releases.Contains(newRelease));
        return (last, count, false);
    }

    internal static string Slot(int number) => $"{number:D6}.json";

    internal bool ApprovesLocal(byte[] approval) =>
        Allows(Step, InstallationStep.Verify, false)
        && approval.AsSpan().SequenceEqual(System.Text.Encoding.ASCII.GetBytes(
            $"{OfficeEnvironment.Local} {Installation} {PlanHash} {Release}"));

    internal bool MatchesHistory(string[] known, string[] applied, bool updating) =>
        known.Length > 0 && applied.Length <= known.Length && (updating || applied.Length == known.Length)
        && applied.Length > 0 && applied[^1] == Migration && applied.SequenceEqual(known.Take(applied.Length));

    internal OfficeInitializationFacts Classify(AccessInitialization state, int users, int directors, bool pending)
    {
        var completed = Allows(Step, InstallationStep.Verify, pending);
        var evidence = completed ? ProvisioningEvidence.Existing :
            Step == InstallationStep.Migrate && !pending ? ProvisioningEvidence.ConfirmedNew : ProvisioningEvidence.Unknown;
        return new(evidence,
            state, users, directors, pending ? SetupCompletion.Uncertain :
                completed ? SetupCompletion.Committed : SetupCompletion.NoOutstandingAttempt);
    }
}
