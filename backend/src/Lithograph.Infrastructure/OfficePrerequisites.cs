using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Persistence;

namespace Lithograph.Infrastructure;

internal enum DependencyAvailability
{
    Unknown,
    Available,
    DatabaseStarting,
    TemporaryConnectivityLoss,
    InvalidCredentials,
    PermissionDenied,
}

// Protected inputs, never diagnostics. Equality pins the entire selection, not just the database name.
internal sealed record OfficeStartupTarget(
    string ConnectionString, string ArtworkPath, IdentityRead ExpectedInstallation, string ManifestSha256)
{
    public override string ToString() => nameof(OfficeStartupTarget);
}

// Synthetic facts only in D3a. No host, command, provisioning or initialization operations.
internal interface IOfficeStartupChecks
{
    (string? Effective, IReadOnlyCollection<string>? Selections) ReadEnvironment(CancellationToken token);
    OfficeStartupTarget? ReadConfiguration(CancellationToken token);
    OfficeStorageBoundaries? ReadBoundaries(CancellationToken token);
    DirectoryFacts? Inspect(string path, CancellationToken token);
    ValueTask<bool> VerifyReleaseAsync(string releasePath, string expectedManifestSha256, CancellationToken token);
    ValueTask<DependencyAvailability> CheckAvailabilityAsync(string connectionString, CancellationToken token);
    ValueTask<IdentityRead> ReadDatabaseIdentityAsync(string connectionString, CancellationToken token);
    ValueTask<IdentityRead> ReadArtworkIdentityAsync(string artworkPath, CancellationToken token);
    ValueTask<bool> IsSchemaCompatibleAsync(string connectionString, CancellationToken token);
    ValueTask<OfficeInitializationFacts?> ReadInitializationAsync(string connectionString, CancellationToken token);
    ValueTask<bool> DeploymentGatesSatisfiedAsync(CancellationToken token);
}

// One instance per lifecycle. Only the original selection survives a retry, never a successful check.
internal sealed class OfficePrerequisites(IOfficeStartupChecks source)
{
    private OfficeStartupTarget? original;
    private string? originalReleasePath;

    internal async Task<LifecycleIssue> EvaluateAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var (effective, selections) = source.ReadEnvironment(token);
        if (selections is null || !OfficeEnvironment.IsSelected(effective, selections))
        {
            return LifecycleIssue.Environment;
        }

        token.ThrowIfCancellationRequested();
        var target = source.ReadConfiguration(token);
        if (target is null || DatabaseOptionsValidator.GetFailures(OfficeEnvironment.Name, target.ConnectionString).Count != 0)
        {
            return LifecycleIssue.Configuration;
        }

        // Reject an independently known configuration failure even if the database is still starting.
        if (InstallationPairing.CheckExpected(target.ExpectedInstallation) is not null)
        {
            return LifecycleIssue.InstallationIdentity;
        }

        if (original is not null && original != target)
        {
            return LifecycleIssue.SelectionChanged;
        }

        token.ThrowIfCancellationRequested();
        var boundaries = source.ReadBoundaries(token);
        if (boundaries is null || (originalReleasePath is not null && originalReleasePath != boundaries.Release)
            || !StoragePathGuard.AcceptsOffice(target.ArtworkPath, boundaries, Inspect))
        {
            return LifecycleIssue.UnsafeStorage;
        }

        token.ThrowIfCancellationRequested();
        if (target.ManifestSha256 is not { Length: 64 } || !target.ManifestSha256.All(char.IsAsciiHexDigitLower)
            || !await source.VerifyReleaseAsync(boundaries.Release, target.ManifestSha256, token))
        {
            return LifecycleIssue.InvalidRelease;
        }

        original ??= target;
        originalReleasePath ??= boundaries.Release;
        token.ThrowIfCancellationRequested();
        var availability = await source.CheckAvailabilityAsync(target.ConnectionString, token);
        if (availability != DependencyAvailability.Available)
        {
            return availability switch
            {
                DependencyAvailability.DatabaseStarting or DependencyAvailability.TemporaryConnectivityLoss =>
                    LifecycleIssue.TemporarilyUnavailable,
                DependencyAvailability.InvalidCredentials => LifecycleIssue.InvalidCredentials,
                DependencyAvailability.PermissionDenied => LifecycleIssue.PermissionDenied,
                _ => LifecycleIssue.Unclassified,
            };
        }

        token.ThrowIfCancellationRequested();
        var database = await source.ReadDatabaseIdentityAsync(target.ConnectionString, token);
        if (InstallationPairing.CheckResource(target.ExpectedInstallation, database, PairingStage.DatabaseIdentity) is not null)
        {
            return LifecycleIssue.InstallationIdentity;
        }

        token.ThrowIfCancellationRequested();
        var artwork = await source.ReadArtworkIdentityAsync(target.ArtworkPath, token);
        if (!InstallationPairing.Compare(target.ExpectedInstallation, database, artwork).Matches)
        {
            return LifecycleIssue.InstallationIdentity;
        }

        token.ThrowIfCancellationRequested();
        if (!await source.IsSchemaCompatibleAsync(target.ConnectionString, token))
        {
            return LifecycleIssue.IncompatibleSchema;
        }

        token.ThrowIfCancellationRequested();
        var initialization = await source.ReadInitializationAsync(target.ConnectionString, token);
        token.ThrowIfCancellationRequested();
        if (!OfficeInitialization.SatisfiesServicePrerequisite(InstallationPrerequisites.VerifiedThroughSchema, initialization))
        {
            return LifecycleIssue.Initialization;
        }

        token.ThrowIfCancellationRequested();
        return await source.DeploymentGatesSatisfiedAsync(token) ? LifecycleIssue.None : LifecycleIssue.DeploymentGates;

        DirectoryFacts? Inspect(string path)
        {
            token.ThrowIfCancellationRequested();
            return source.Inspect(path, token);
        }
    }
}
