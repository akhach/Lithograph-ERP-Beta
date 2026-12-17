using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure.Modules.Files;

namespace Lithograph.Infrastructure;

internal enum HealthDomain { Database, Artwork, Integrity, Https, Expiration }
internal enum BusinessAvailability { Blocked, TemporarilyUnavailable, Warning, Available }
internal enum ReadinessIssue
{
    None, Lifecycle, InitialEvidence, Unauthorized, Revoked, Clock, Stale, Timeout, Provider,
    Evidence, Selection, Database, Artwork, Capacity, Integrity, Https,
}
internal enum CertificateWarning { None, Advance, Urgent, Critical }
internal enum RenewalStatus { Unknown, Confirmed, Problem }
internal enum ArtworkStatus { Unknown, Accessible, TemporaryOutage, AccessDenied }

internal readonly record struct OfficeReadinessSnapshot(
    BusinessAvailability Availability, ReadinessIssue Issue, bool LowSpace = false,
    CertificateWarning Expiration = CertificateWarning.None, RenewalStatus Renewal = RenewalStatus.Unknown)
{
    internal bool Ready => Availability is BusinessAvailability.Available or BusinessAvailability.Warning;
}

internal sealed record CapacityLimits(long WarningBytes, long CriticalBytes)
{
    public override string ToString() => nameof(CapacityLimits);
}

// Reference identity is the single-use run/domain/generation ticket. An authoritative
// reader must return this exact ticket and measure the observation during this invocation.
internal sealed class HealthRequest(HealthDomain domain, long started)
{
    internal HealthDomain Domain => domain;
    internal long Started => started;
}

internal interface IOfficeHealthReader
{
    ValueTask<HealthObservation?> ObserveAsync(HealthRequest request, CancellationToken token);
}

internal sealed record HealthObservation(HealthRequest Request, long ObservedAt, OfficeStartupTarget? Target,
    string? Release, HealthFacts? Facts)
{
    public override string ToString() => nameof(HealthObservation);
}

internal abstract record HealthFacts
{
    public sealed override string ToString() => nameof(HealthFacts);

    internal sealed record Database(DependencyAvailability Status) : HealthFacts;
    internal sealed record IntegrityDatabaseOutage : HealthFacts;
    internal sealed record Artwork(ArtworkStatus Status, bool? Permissions, OfficeStorageBoundaries? Boundaries,
        Func<string, DirectoryFacts?>? Inspect, long? FreeBytes, long? TotalBytes) : HealthFacts;
    internal sealed record Integrity(string? Environment, IReadOnlyCollection<string>? Selections,
        IdentityRead DatabaseIdentity, IdentityRead ArtworkIdentity, bool? ReleaseVerified, bool? CompatibleSchema,
        OfficeInitializationFacts? Initialization, bool? DeploymentGates) : HealthFacts;
    internal sealed record Https(OfficeHttpsFacts? Evidence) : HealthFacts;
    internal sealed record Expiration(string? CertificateId, RenewalStatus Renewal) : HealthFacts;
}

internal readonly record struct HealthVerdict(ReadinessIssue Block = ReadinessIssue.None,
    bool Temporary = false, bool LowSpace = false, RenewalStatus Renewal = RenewalStatus.Unknown,
    IncidentCode[]? Conditions = null);

// Evaluated on the supervised worker, including all supplied path-inspection callbacks.
internal sealed class OfficeHealthPolicy(OfficeStartupTarget target, string release, OfficeHttps https, CapacityLimits? limits)
{
    internal HealthVerdict Evaluate(HealthRequest request, HealthObservation? observation, TimeProvider clock)
    {
        if (observation is null || observation.Request != request || observation.ObservedAt < request.Started
            || observation.ObservedAt > clock.GetTimestamp())
        {
            return new(ReadinessIssue.Evidence);
        }

        if (observation.Target != target || observation.Release != release)
        {
            return new(ReadinessIssue.Selection);
        }

        return (request.Domain, observation.Facts) switch
        {
            (HealthDomain.Database, HealthFacts.Database database) => database.Status switch
            {
                DependencyAvailability.Available => new(),
                DependencyAvailability.DatabaseStarting or DependencyAvailability.TemporaryConnectivityLoss => new(Temporary: true),
                DependencyAvailability.InvalidCredentials or DependencyAvailability.PermissionDenied => new(ReadinessIssue.Database),
                _ => new(ReadinessIssue.Database, Conditions: [IncidentCode.MissingEvidence]),
            },
            (HealthDomain.Artwork, HealthFacts.Artwork artwork) => CheckStorage(artwork),
            (HealthDomain.Integrity, HealthFacts.IntegrityDatabaseOutage) => new(Temporary: true),
            (HealthDomain.Integrity, HealthFacts.Integrity integrity) => CheckIntegrity(integrity),
            (HealthDomain.Https, HealthFacts.Https transport) =>
                OfficeHttps.Evaluate(transport.Evidence, clock.GetUtcNow(), out var selected) == LifecycleIssue.None
                && selected == https ? new() : new(ReadinessIssue.Https),
            (HealthDomain.Expiration, HealthFacts.Expiration expiration) =>
                expiration.CertificateId == https.Certificate.Sha256 && Enum.IsDefined(expiration.Renewal)
                    ? new(Renewal: expiration.Renewal) : new(ReadinessIssue.Https),
            _ => new(ReadinessIssue.Evidence),
        };
    }

    private HealthVerdict CheckIntegrity(HealthFacts.Integrity integrity)
    {
        // One decision, with independent sanitized findings from the same observation.
        var issues = new List<IncidentCode>();
        if (integrity.Selections is null || !OfficeEnvironment.IsSelected(integrity.Environment, integrity.Selections)
            || integrity.DeploymentGates != true)
        {
            issues.Add(IncidentCode.Deployment);
        }

        if (integrity.ReleaseVerified != true)
        {
            issues.Add(IncidentCode.Release);
        }

        if (!InstallationPairing.Compare(target.ExpectedInstallation, integrity.DatabaseIdentity, integrity.ArtworkIdentity).Matches)
        {
            issues.Add(IncidentCode.Pairing);
        }

        if (integrity.CompatibleSchema != true)
        {
            issues.Add(IncidentCode.Schema);
        }

        if (!OfficeInitialization.SatisfiesServicePrerequisite(
            InstallationPrerequisites.VerifiedThroughSchema, integrity.Initialization))
        {
            issues.Add(IncidentCode.Initialization);
        }

        return issues.Count == 0 ? new() : new(ReadinessIssue.Integrity, Conditions: [.. issues]);
    }

    private HealthVerdict CheckStorage(HealthFacts.Artwork storage)
    {
        if (storage.Permissions != true)
        {
            return new(ReadinessIssue.Artwork, Conditions: [storage.Permissions == false
                ? IncidentCode.ArtworkPermissions : IncidentCode.MissingEvidence]);
        }

        if (storage.Boundaries?.Release != release
            || storage.Inspect is not { HasSingleTarget: true } inspect
            || !StoragePathGuard.AcceptsOffice(target.ArtworkPath, storage.Boundaries, inspect))
        {
            return new(ReadinessIssue.Artwork);
        }

        if (limits is null || limits.CriticalBytes <= 0 || limits.WarningBytes <= limits.CriticalBytes)
        {
            return new(ReadinessIssue.Capacity);
        }

        if (storage is { Status: ArtworkStatus.TemporaryOutage, FreeBytes: null, TotalBytes: null })
        {
            return new(Temporary: true);
        }

        if (storage.Status != ArtworkStatus.Accessible)
        {
            return new(ReadinessIssue.Artwork, Conditions: [storage.Status == ArtworkStatus.AccessDenied
                ? IncidentCode.ArtworkPermissions : IncidentCode.MissingEvidence]);
        }

        // Absolute byte counts; no multiplication, percentage rounding or unsigned conversion.
        if (storage.FreeBytes is not long free || storage.TotalBytes is not long total
            || total < limits.WarningBytes || free > total || free < 0)
        {
            return new(ReadinessIssue.Capacity);
        }

        return free <= limits.CriticalBytes
            ? new(ReadinessIssue.Capacity, Conditions: [IncidentCode.Capacity])
            : new(LowSpace: free <= limits.WarningBytes);
    }

    internal static CertificateWarning Warning(TimeSpan remaining) =>
        remaining <= TimeSpan.FromDays(3) ? CertificateWarning.Critical :
        remaining <= TimeSpan.FromDays(7) ? CertificateWarning.Urgent :
        remaining <= TimeSpan.FromDays(21) ? CertificateWarning.Advance : CertificateWarning.None;
}
