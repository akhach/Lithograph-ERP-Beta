using System.Net.Sockets;
using System.Runtime.Versioning;
using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure.Modules.Files;
using Npgsql;
using static Lithograph.Infrastructure.Installation.OfficePlan;

namespace Lithograph.Infrastructure.Installation;

// One per run. First disk access and all subsequent observations are inside
// lifecycle-supervised checks. No connection, certificate or file handle is cached.
[SupportedOSPlatform("windows")]
internal sealed class OfficeResources(string root, string digest) : IOfficeStartupChecks, IOfficeHealthReader,
    IOfficeInitializationReader
{
    private OfficeFiles? selected;
    private InstallationReceipt? pinned;
    private OfficeFiles Files => selected ?? throw new InvalidOperationException();
    private InstallationReceipt Receipt => pinned ?? throw new InvalidOperationException();
    private IdentityRead Expected => IdentityRead.FromValues(Receipt.Installation);

    public (string?, IReadOnlyCollection<string>?) ReadEnvironment(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return (OfficeEnvironment.Name, [Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? "",
            Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? ""]);
    }

    public OfficeStartupTarget ReadConfiguration(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        selected ??= new OfficeFiles(root, digest);
        Files.Validate(runtime: true);
        var (last, _, pending) = Files.History();
        Require(last is not null && last.Release == digest && InstallationReceipt.Allows(last.Step, InstallationStep.Verify, pending));
        pinned ??= last;
        Require(Receipt == last);
        return new(Files.RuntimeConnection(), Files.Plan.Artwork, Expected, digest) { Capacity = Files.Plan.Capacity };
    }

    public ValueTask<OfficeHttpsFacts?> ReadHttpsAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return ValueTask.FromResult<OfficeHttpsFacts?>(OfficeTransport.Read(Files.Plan));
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
        catch (NpgsqlException error) when (error.InnerException is SocketException
            { SocketErrorCode: SocketError.ConnectionRefused or SocketError.ConnectionReset })
        {
            return DependencyAvailability.TemporaryConnectivityLoss;
        }
    }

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
        return ValueTask.FromResult(!pending && last == Receipt && selections is not null
            && OfficeEnvironment.IsSelected(effective, selections));
    }

    public async ValueTask<(InstallationPrerequisites, OfficeInitializationFacts?)> ReadAsync(CancellationToken token)
    {
        var target = ReadConfiguration(token);
        Require(await IsSchemaCompatibleAsync(target.ConnectionString, token));
        var initialization = await ReadInitializationAsync(target.ConnectionString, token);
        return (InstallationPrerequisites.VerifiedThroughSchema, initialization);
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
                var (effective, selections) = ReadEnvironment(token);
                facts = new HealthFacts.Integrity(effective, selections,
                    await ReadDatabaseIdentityAsync(connection, token), Files.ReadArtwork(),
                    await VerifyReleaseAsync(Files.Release, digest, token), await IsSchemaCompatibleAsync(connection, token),
                    await ReadInitializationAsync(connection, token), await DeploymentGatesSatisfiedAsync(token));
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
