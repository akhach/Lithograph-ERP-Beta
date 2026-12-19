using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Modules.Access;
using Lithograph.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using static Lithograph.Infrastructure.Installation.OfficePlan;
using static Lithograph.Infrastructure.Installation.InstallationStep;
using static Lithograph.Application.Modules.Access.InstallationPrerequisites;

namespace Lithograph.Infrastructure.Installation;

// Not a host. No service registration, logging providers, configuration overlays,
// startup validators, data preparation or exception output.
[SupportedOSPlatform("windows")]
public static class OfficeMaintenance
{
    public static async Task<int> ExecuteAsync(string[] args, Action requireDisabledService)
    {
        var stage = "authority";
        try
        {
            // LocalFinance uses Verify's completed-installation gate, never a new setup receipt.
            var localFinance = args.Length == 4 && args[1] == "LocalFinance";
            Require(args.Length == 4 && args[0] == "--office-maintenance"
                && (localFinance || Enum.GetNames<InstallationStep>().Contains(args[1])) && ValidRoot(args[2]) && Digest(args[3])
                && Environment.UserInteractive && !Console.IsInputRedirected && !Console.IsOutputRedirected
                && !Console.IsErrorRedirected && Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") == "Office"
                && Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == "Office"
                && Environment.GetEnvironmentVariables().Keys.Cast<string>().All(k => !k.StartsWith("PG", StringComparison.OrdinalIgnoreCase)));
            var step = localFinance ? Verify : Enum.Parse<InstallationStep>(args[1]);
            var files = new OfficeFiles(args[2], args[3]);
            OfficeServiceRun.RequireApplicationBase(AppContext.BaseDirectory, files.Release);
            var plan = files.Plan;
            using var identity = WindowsIdentity.GetCurrent();
            Require((!localFinance || plan.Local)
                && identity.User?.Value == (step == Director || localFinance ? plan.DirectorSid : plan.OperatorSid)
                && System.Diagnostics.Process.GetCurrentProcess().SessionId == WTSGetActiveConsoleSessionId());

            void Preflight()
            {
                requireDisabledService();
                files.Validate(runtime: false);
                files.VerifyRelease();
                var drive = new DriveInfo(plan.Root);
                Require(plan.Capacity.WarningBytes <= drive.TotalSize && drive.AvailableFreeSpace > plan.Capacity.CriticalBytes);
            }

            stage = "preflight";
            Preflight();
            var history = files.History(step == Update);
            var (last, count, pending) = history;
            Require(InstallationReceipt.Allows(last?.Step, step, pending)
                && (step is Provision or Update || last!.Release == files.DigestValue));
            stage = "resource verification";
            var runtime = files.RuntimeConnection();
            if (step == Provision)
            {
                files.RequireEmptyArtwork();
            }
            else
            {
                await CheckRuntimeAsync(files, runtime, last!, step, CancellationToken.None);
            }

            if (step == Verify && !localFinance)
            {
                return 0;
            }

            stage = "local confirmation";
            Console.WriteLine($"Confirm independently reviewed {args[1]} by typing its exact name:");
            Require(Console.ReadLine() == args[1]);
            var owner = Secret("Office database owner");
            using var budget = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            var token = budget.Token;
            stage = "database authority";
            await using var db = await OfficeDatabase.OpenAsync(plan.Connection(owner, owner: true, create: step == Provision), token);
            if (step == Provision)
            {
                await OfficeDatabase.RequireVacantAsync(db, plan, token);
                Preflight();
                files.RequireEmptyArtwork();
                Require(files.History() == history);
                var first = new InstallationReceipt(Guid.NewGuid().ToString("D"), files.PlanHash, files.DigestValue,
                    Migration.InitialDatabase, Provision);
                stage = "fresh provisioning";
                files.Begin(1, first);
                files.Pair(first.Installation);
                await OfficeDatabase.ProvisionAsync(db, plan, first.Installation, token);
                await CheckRuntimeAsync(files, runtime, first, Migrate, token);
                files.Complete(1, first);
                return 0;
            }

            var previous = last!;
            var gate = new CommandGate();
            await using var context = OfficeDatabase.Context(db, gate);
            var host = Host.CreateEmptyApplicationBuilder(new() { EnvironmentName = OfficeEnvironment.Name });
            var locks = new LockHelper(context, host.Environment, NullLogger<LockHelper>.Instance);
            var auth = Options.Create(new AuthenticationOptions());
            var runner = new CommandRunner(context, gate, locks, TimeProvider.System, auth, NullLogger<CommandRunner>.Instance);
            var next = step == Reconcile ? previous : previous with
            {
                Release = files.DigestValue, Step = step, Migration = context.Database.GetMigrations().Last(), SourcePoint = null,
            };

            async Task ValidateAsync(CancellationToken ct)
            {
                Preflight();
                Require(files.History() == history);
                await RequirePairAsync(files, db, previous, true, ct);
                if (step == Migrate)
                {
                    await OfficeDatabase.RequireFreshAsync(db, ct);
                    return;
                }

                Require(await OfficeDatabase.CompatibleAsync(context, previous, step == Update, ct));
                var facts = await OfficeDatabase.InitializationAsync(db, previous, false, ct);
                Require(step == Director ? OfficeInitialization.EligibleForLocalSetup(VerifiedThroughSchema, facts)
                    : OfficeInitialization.SatisfiesServicePrerequisite(VerifiedThroughSchema, facts));
            }

            stage = "paired prerequisites";
            await ValidateAsync(token);
            stage = args[1];
            if (localFinance)
            {
                Console.WriteLine("Independently verified initial Director user ID, then active employee ID (one UUID per line):");
                var userId = Guid.ParseExact(Console.ReadLine()!, "D");
                var employeeId = Guid.ParseExact(Console.ReadLine()!, "D");
                await runner.RunAsync(async (command, ct) =>
                {
                    await command.AcquireAsync(AccessAdvisoryLocks.Director, ct);
                    await ValidateAsync(ct);
                    await LocalFinanceAccess.ProvisionAsync(context, command, userId, employeeId, ct);
                }, token);
                stage = "committed-state verification";
                await CheckRuntimeAsync(files, runtime, previous, Verify, token);
                await using var reader = await OfficeDatabase.OpenAsync(runtime, token);
                await RequirePairAsync(files, reader, previous, false, token);
                await using var readContext = OfficeDatabase.Context(reader, new());
                var grants = await LocalFinanceAccess.CurrentAsync(readContext, plan.Profile, userId, token);
                Require(LocalFinancePermissions.Codes.All(grants.Contains));
                return 0;
            }
            if (step == Director)
            {
                var password = Secret("Initial Director");
                Require(PasswordRules.IsAcceptable(password) && password == Secret("Confirm Director"));
                var catalog = new AccessCatalog(context, runner, NullLogger<AccessCatalog>.Instance);
                var access = new AccessService(context, runner, catalog, new PasswordHashing(), new SessionActivity(context),
                    new NoAccessSetupFault(), TimeProvider.System, auth, NullLogger<AccessService>.Instance, host.Environment);
                await access.SetupDirectorAsync(password, async ct =>
                {
                    await ValidateAsync(ct);
                    files.Begin(count + 1, next);
                }, plan.Local, token);
            }
            else
            {
                await runner.RunAsync(async (command, ct) =>
                {
                    if (step == Reconcile)
                    {
                        await command.AcquireAsync(AccessAdvisoryLocks.Director, ct);
                        await ValidateAsync(ct);
                        return; // Never submit setup during reconciliation.
                    }

                    Require(step is Migrate or Update);
                    await ValidateAsync(ct);
                    files.Begin(count + 1, next);
                    await OfficeDatabase.ApplyForwardAsync(context, previous.Migration, ct);
                    Require(await OfficeDatabase.CompatibleAsync(context, next, false, ct));
                }, token);
            }

            stage = "committed-state verification";
            await CheckRuntimeAsync(files, runtime, next, step == Migrate ? Director : Verify, token);
            files.Complete(step == Reconcile ? count : count + 1, next);
            return 0;
        }
        catch (Exception)
        {
            Console.Error.WriteLine($"Office maintenance stopped at {stage}. Outcome may be uncertain. Do not retry; reconcile separately.");
            return 1;
        }
    }

    internal static async Task CheckRuntimeAsync(OfficeFiles files, string connection, InstallationReceipt receipt,
        InstallationStep step, CancellationToken token)
    {
        await using var db = await OfficeDatabase.OpenAsync(connection, token);
        await RequirePairAsync(files, db, receipt, false, token);
        if (step == Migrate)
        {
            await OfficeDatabase.RequireFreshAsync(db, token);
            return;
        }

        await using var context = OfficeDatabase.Context(db, new());
        Require(await OfficeDatabase.CompatibleAsync(context, receipt, step == Update, token));
        var facts = await OfficeDatabase.InitializationAsync(db, receipt, false, token);
        Require(step == Director ? OfficeInitialization.EligibleForLocalSetup(VerifiedThroughSchema, facts)
            : OfficeInitialization.SatisfiesServicePrerequisite(VerifiedThroughSchema, facts));
    }

    private static async Task RequirePairAsync(OfficeFiles files, NpgsqlConnection db, InstallationReceipt receipt,
        bool owner, CancellationToken token)
    {
        if (receipt.Step is Provision or Migrate)
        {
            files.RequireMarkerOnly();
        }

        var expected = IdentityRead.FromValues(receipt.Installation);
        var actual = await OfficeDatabase.IdentityAsync(db, owner, token);
        Require(InstallationPairing.CheckResource(expected, actual, PairingStage.DatabaseIdentity) is null
            && InstallationPairing.Compare(expected, actual, files.ReadArtwork()).Matches);
    }

    internal static string Secret(string purpose)
    {
        Console.WriteLine($"{purpose} password (private console only):");
        var buffer = new char[PasswordRules.MaximumLength];
        try
        {
            var length = 0;
            while (true)
            {
                var key = Console.ReadKey(intercept: true);
                if (key.Key == ConsoleKey.Enter)
                {
                    return new string(buffer, 0, length);
                }

                if (key.Key == ConsoleKey.Backspace)
                {
                    length = Math.Max(0, length - 1);
                    continue;
                }

                Require(!char.IsControl(key.KeyChar) && length < buffer.Length);
                buffer[length++] = key.KeyChar;
            }
        }
        finally
        {
            Array.Clear(buffer);
        }
    }

    [DllImport("kernel32.dll")]
    internal static extern uint WTSGetActiveConsoleSessionId();
}
