using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.Cryptography.X509Certificates;
using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure.Modules.Files;
using Npgsql;
using static Lithograph.Infrastructure.Installation.OfficePlan;

namespace Lithograph.Infrastructure.Installation;

// One per run. First disk access and all subsequent observations are inside
// lifecycle-supervised checks. Only the local listener retains a validated leaf.
[SupportedOSPlatform("windows")]
internal sealed class OfficeResources(string root, string digest, Action<X509Certificate2>? localListener = null)
    : IOfficeStartupChecks, IOfficeHealthReader,
    IOfficeInitializationReader
{
    private OfficeFiles? selected;
    private InstallationReceipt? pinned;
    private OfficeFiles Files => selected ?? throw new InvalidOperationException();
    private InstallationReceipt Receipt => pinned ?? throw new InvalidOperationException();
    private IdentityRead Expected => IdentityRead.FromValues(Receipt.Installation);
    private bool Local => localListener is not null;
    internal OfficeStartupTarget? PinnedTarget { get; private set; }

    public (string?, IReadOnlyCollection<string>?) ReadEnvironment(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return (Local ? OfficeEnvironment.Local : OfficeEnvironment.Name, [Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? "",
            Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? ""]);
    }

    public OfficeStartupTarget ReadConfiguration(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        selected ??= new OfficeFiles(root, digest);
        Require(Files.Plan.Local == Local);
        Files.Validate(runtime: true);
        var (last, _, pending) = Files.History();
        Require(last is not null && last.Release == digest && InstallationReceipt.Allows(last.Step, InstallationStep.Verify, pending));
        pinned ??= last;
        Require(Receipt == last);
        var target = new OfficeStartupTarget(Files.RuntimeConnection(), Files.Plan.Artwork, Expected, digest)
            { Capacity = Files.Plan.Capacity, Local = Local };
        PinnedTarget ??= target;
        Require(PinnedTarget == target);
        return target;
    }

    public ValueTask<OfficeHttpsFacts?> ReadHttpsAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return ValueTask.FromResult<OfficeHttpsFacts?>(OfficeTransport.Read(Files.Plan, localListener));
    }

    public OfficeStorageBoundaries ReadBoundaries(CancellationToken token) => Files.Plan.Boundaries(Files.Release);
    public DirectoryFacts? Inspect(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return OfficeFiles.Inspect(path);
    }

    public ValueTask<bool> VerifyReleaseAsync(string releasePath, string expectedManifestSha256, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Require(releasePath == Files.Release && expectedManifestSha256 == digest);
        Files.VerifyRelease();
        return ValueTask.FromResult(true);
    }

    public async ValueTask<DependencyAvailability> CheckAvailabilityAsync(string connectionString, CancellationToken token)
    {
        try
        {
            await using var db = await OfficeDatabase.OpenAsync(connectionString, token);
            return DependencyAvailability.Available;
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.InvalidPassword)
        {
            return DependencyAvailability.InvalidCredentials;
        }
        catch (NpgsqlException error) when (TemporaryLoss(error))
        {
            return DependencyAvailability.TemporaryConnectivityLoss;
        }
    }

    private static bool TemporaryLoss(NpgsqlException error) => error.InnerException is SocketException
        { SocketErrorCode: SocketError.ConnectionRefused or SocketError.ConnectionReset };

    public async ValueTask<IdentityRead> ReadDatabaseIdentityAsync(string connectionString, CancellationToken token)
    {
        await using var db = await OfficeDatabase.OpenAsync(connectionString, token);
        return await OfficeDatabase.IdentityAsync(db, false, token);
    }

    public ValueTask<IdentityRead> ReadArtworkIdentityAsync(string artworkPath, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Require(artworkPath == Files.Plan.Artwork);
        return ValueTask.FromResult(Files.ReadArtwork());
    }

    public async ValueTask<bool> IsSchemaCompatibleAsync(string connectionString, CancellationToken token)
    {
        await using var db = await OfficeDatabase.OpenAsync(connectionString, token);
        await using var context = OfficeDatabase.Context(db, new());
        return await OfficeDatabase.CompatibleAsync(context, Receipt, false, token);
    }

    public async ValueTask<OfficeInitializationFacts?> ReadInitializationAsync(string connectionString, CancellationToken token)
    {
        await using var db = await OfficeDatabase.OpenAsync(connectionString, token);
        Require(InstallationPairing.Compare(Expected, await OfficeDatabase.IdentityAsync(db, false, token), Files.ReadArtwork()).Matches);
        return await OfficeDatabase.InitializationAsync(db, Receipt, false, token);
    }

    public ValueTask<bool> DeploymentGatesSatisfiedAsync(CancellationToken token)
    {
        var (effective, selections) = ReadEnvironment(token);
        var (last, _, pending) = Files.History();
        Files.Validate(runtime: true);
        return ValueTask.FromResult(!pending && last == Receipt && (!Local || Files.HasLocalApproval(Receipt))
            && OfficeEnvironment.MatchesProfile(effective, selections, Local));
    }

    public async ValueTask<(InstallationPrerequisites, OfficeInitializationFacts?)> ReadAsync(CancellationToken token)
    {
        var target = ReadConfiguration(token);
        Require(await IsSchemaCompatibleAsync(target.ConnectionString, token));
        var initialization = await ReadInitializationAsync(target.ConnectionString, token);
        return (InstallationPrerequisites.VerifiedThroughSchema, initialization);
    }

    internal static async ValueTask<HealthFacts> ObserveIntegrityAsync(IOfficeStartupChecks source,
        OfficeStartupTarget target, string release, CancellationToken token)
    {
        // Establish independent evidence even when PostgreSQL is unreachable.
        var (effective, selections) = source.ReadEnvironment(token);
        var artwork = await source.ReadArtworkIdentityAsync(target.ArtworkPath, token);
        var verified = await source.VerifyReleaseAsync(release, target.ManifestSha256, token);
        var gates = await source.DeploymentGatesSatisfiedAsync(token);
        var expected = target.ExpectedInstallation;
        var connection = target.ConnectionString;
        IdentityRead? database = null;
        bool? schema = null;
        try
        {
            database = await source.ReadDatabaseIdentityAsync(connection, token);
            schema = await source.IsSchemaCompatibleAsync(connection, token);
            var initialization = await source.ReadInitializationAsync(connection, token);
            return new HealthFacts.Integrity(effective, selections, database.Value, artwork, verified, schema, initialization, gates);
        }
        catch (NpgsqlException error) when (TemporaryLoss(error) && !token.IsCancellationRequested)
        {
            // An interrupted read is not a successful integrity sample. A known
            // failure from an earlier read must still block, even during an outage.
            Require(gates && verified && OfficeEnvironment.MatchesProfile(effective, selections, target.Local)
                && InstallationPairing.CheckExpected(expected) is null
                && InstallationPairing.CheckResource(expected, artwork, PairingStage.ArtworkIdentity) is null
                && (database is null || InstallationPairing.CheckResource(expected, database.Value, PairingStage.DatabaseIdentity) is null)
                && schema != false);
            return new HealthFacts.IntegrityDatabaseOutage();
        }
    }

    public async ValueTask<HealthObservation?> ObserveAsync(HealthRequest request, CancellationToken token)
    {
        var target = ReadConfiguration(token);
        var connection = target.ConnectionString;
        HealthFacts facts;
        switch (request.Domain)
        {
            case HealthDomain.Database:
                facts = new HealthFacts.Database(await CheckAvailabilityAsync(connection, token));
                break;
            case HealthDomain.Artwork:
                var drive = new DriveInfo(target.ArtworkPath);
                facts = new HealthFacts.Artwork(ArtworkStatus.Accessible, true, ReadBoundaries(token), OfficeFiles.Inspect,
                    drive.AvailableFreeSpace, drive.TotalSize);
                break;
            case HealthDomain.Integrity:
                facts = await ObserveIntegrityAsync(this, target, Files.Release, token);
                break;
            case HealthDomain.Https:
                facts = new HealthFacts.Https(await ReadHttpsAsync(token));
                break;
            case HealthDomain.Expiration:
                facts = new HealthFacts.Expiration(Files.Plan.Endpoint.CertificateSha256, RenewalStatus.Unknown);
                break;
            default:
                return null;
        }

        return new(request, TimeProvider.System.GetTimestamp(), target, Files.Release, facts);
    }
}
