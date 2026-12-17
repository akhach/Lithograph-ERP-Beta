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
    internal CapacityLimits? Capacity { get; init; }
    internal bool Local { get; init; }
    public override string ToString() => nameof(OfficeStartupTarget);
}

// Read-only evidence. No host, command, provisioning or initialization operations.
internal interface IOfficeStartupChecks
{
    (string? Effective, IReadOnlyCollection<string>? Selections) ReadEnvironment(CancellationToken token);
    OfficeStartupTarget? ReadConfiguration(CancellationToken token);
    ValueTask<OfficeHttpsFacts?> ReadHttpsAsync(CancellationToken token);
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
internal sealed class OfficePrerequisites(IOfficeStartupChecks source, Action beginCheck, Action checkBudget, string? release,
    TimeProvider clock)
{
    private OfficeStartupTarget? original;
    private string? originalReleasePath = release;
    internal OfficeHttps? Https { get; private set; }

    internal OfficeHealthPolicy ContinuingPolicy(CapacityLimits? limits) =>
        new(original!, originalReleasePath!, Https!, original!.Capacity ?? limits);

    private async ValueTask<LifecycleIssue> CheckHttpsAsync(bool local, CancellationToken token)
    {
        beginCheck();
        var facts = await source.ReadHttpsAsync(token);
        checkBudget();
        var issue = OfficeHttps.Evaluate(facts, clock.GetUtcNow(), out var selection, local);
        if (issue != LifecycleIssue.None)
        {
            return issue;
        }

        Https ??= selection;
        return Https == selection ? LifecycleIssue.None : LifecycleIssue.SelectionChanged;
    }

    internal async Task<LifecycleIssue> EvaluateAsync(CancellationToken token)
    {
        beginCheck();
        var (effective, selections) = source.ReadEnvironment(token);
        var local = effective == OfficeEnvironment.Local;
        if (!OfficeEnvironment.MatchesProfile(effective, selections, local))
        {
            return LifecycleIssue.Environment;
        }

        beginCheck();
        var target = source.ReadConfiguration(token);
        if (target is null || target.Local != local
            || DatabaseOptionsValidator.GetFailures(OfficeEnvironment.Name, target.ConnectionString).Count != 0)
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

        var https = await CheckHttpsAsync(local, token);
        if (https != LifecycleIssue.None)
        {
            return https;
        }

        beginCheck();
        var boundaries = source.ReadBoundaries(token);
        if (boundaries is null || (originalReleasePath is not null && originalReleasePath != boundaries.Release)
            || !StoragePathGuard.AcceptsOffice(target.ArtworkPath, boundaries, Inspect))
        {
            return LifecycleIssue.UnsafeStorage;
        }

        beginCheck();
        if (target.ManifestSha256 is not { Length: 64 } || !target.ManifestSha256.All(char.IsAsciiHexDigitLower)
            || !await source.VerifyReleaseAsync(boundaries.Release, target.ManifestSha256, token))
        {
            return LifecycleIssue.InvalidRelease;
        }

        original ??= target;
        originalReleasePath ??= boundaries.Release;
        beginCheck();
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

        beginCheck();
        var database = await source.ReadDatabaseIdentityAsync(target.ConnectionString, token);
        if (InstallationPairing.CheckResource(target.ExpectedInstallation, database, PairingStage.DatabaseIdentity) is not null)
        {
            return LifecycleIssue.InstallationIdentity;
        }

        beginCheck();
        var artwork = await source.ReadArtworkIdentityAsync(target.ArtworkPath, token);
        if (!InstallationPairing.Compare(target.ExpectedInstallation, database, artwork).Matches)
        {
            return LifecycleIssue.InstallationIdentity;
        }

        beginCheck();
        if (!await source.IsSchemaCompatibleAsync(target.ConnectionString, token))
        {
            return LifecycleIssue.IncompatibleSchema;
        }

        beginCheck();
        var initialization = await source.ReadInitializationAsync(target.ConnectionString, token);
        if (!OfficeInitialization.SatisfiesServicePrerequisite(InstallationPrerequisites.VerifiedThroughSchema, initialization))
        {
            return LifecycleIssue.Initialization;
        }

        beginCheck();
        if (!await source.DeploymentGatesSatisfiedAsync(token))
        {
            return LifecycleIssue.DeploymentGates;
        }

        // Other checks can take time. Never publish stale evidence from the first read.
        return await CheckHttpsAsync(local, token);

        DirectoryFacts? Inspect(string path)
        {
            // The entire storage walk shares one budget, not ten seconds per directory.
            checkBudget();
            return source.Inspect(path, token);
        }
    }
}
