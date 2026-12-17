using System.Text.Json.Serialization;

namespace Lithograph.Infrastructure;

[JsonConverter(typeof(JsonStringEnumConverter<IncidentSeverity>))]
public enum IncidentSeverity { Warning, Urgent, Critical, Unavailable, Blocking }

[JsonConverter(typeof(JsonStringEnumConverter<IncidentEvidence>))]
public enum IncidentEvidence { Confirmed, Unverified, AwaitingRecovery, InterventionRequired, Recovered }

public sealed record OfficeIncident(Guid OccurrenceId, int Revision, string Domain, string Category,
    IncidentSeverity Severity, IncidentEvidence Evidence, DateTimeOffset FirstDetectedUtc,
    DateTimeOffset LastObservedUtc, DateTimeOffset? AcknowledgedUtc, DateTimeOffset? RecoveredUtc, string Guidance);

public sealed record OfficeStatus(string Availability, OfficeIncident[] Active, OfficeIncident[] Recent);

internal enum IncidentCode
{
    DatabaseAvailability, ArtworkAvailability, ArtworkPermissions, ArtworkSafety, Capacity, CapacityEvidence,
    Pairing, Schema, Initialization, Release, Deployment, HttpsEligibility, CertificateExpiry, Renewal,
    MissingEvidence, StaleEvidence, CheckTimeout, ProviderFailure, Selection, Clock, Authorization, LifecycleFailure,
}

// One per run. Only called under the lifecycle gate. The inputs are bounded decisions,
// never observations, provider objects, exceptions, paths or raw installation facts.
internal sealed class OfficeIncidents(IOfficeNotificationSink? sink)
{
    private readonly record struct Key(HealthDomain? Domain, IncidentCode Code);
    private readonly Dictionary<Key, OfficeIncident> active = [];
    private readonly HashSet<Key> seen = [];
    private readonly HashSet<Key> pendingTimeFailures = [];
    private readonly Queue<OfficeIncident> recent = new(100);
    internal OfficeNotifications Notifications { get; } = new(sink);

    internal OfficeStatus Snapshot(BusinessAvailability availability) =>
        new(availability.ToString(), [.. active.Values.OrderBy(i => i.Domain, StringComparer.Ordinal)
            .ThenBy(i => i.Category, StringComparer.Ordinal)], [.. recent.Reverse()]);

    internal bool Acknowledge(Guid occurrence, int revision, DateTimeOffset now)
    {
        foreach (var (key, item) in active)
        {
            if (item.OccurrenceId == occurrence && item.Revision == revision)
            {
                if (item.AcknowledgedUtc is null)
                {
                    active[key] = item with { AcknowledgedUtc = now };
                }

                return true;
            }
        }

        return false;
    }

    internal void LifecycleFailure(DateTimeOffset now) =>
        Detect(new(null, IncidentCode.LifecycleFailure), IncidentSeverity.Blocking, now);

    internal void Revoked(DateTimeOffset now) =>
        Detect(new(null, IncidentCode.Authorization), IncidentSeverity.Blocking, now);

    // Time may be observed from admission or a cached status check. Record only a
    // new threshold crossing, never refresh observation times from polling.
    internal void TimeFailure(HealthDomain? domain, IncidentCode code, DateTimeOffset now)
    {
        var key = new Key(domain, code);
        if (code is not (IncidentCode.StaleEvidence or IncidentCode.CheckTimeout) && active.TryGetValue(key, out var item)
            && item.Severity == IncidentSeverity.Blocking)
        {
            return;
        }

        if (domain is not null && code is IncidentCode.StaleEvidence or IncidentCode.CheckTimeout)
        {
            Unverified(domain.Value);
        }

        Detect(key, IncidentSeverity.Blocking, now, defer: true);
    }

    // Snapshot/admission may be first to enforce a deadline. Only monitoring
    // publishes these terminal transitions, before accepting further evidence.
    internal void PublishTimeFailures()
    {
        foreach (var key in pendingTimeFailures)
        {
            Publish(key);
        }

        pendingTimeFailures.Clear();
    }

    internal void Observe(HealthDomain domain, HealthVerdict verdict, CertificateWarning warning, DateTimeOffset now)
    {
        // An interrupted integrity check reports the same database occurrence,
        // resolved only by the existing full, spaced recovery transition.
        if (domain == HealthDomain.Integrity && verdict.Temporary)
        {
            domain = HealthDomain.Database;
        }

        if (verdict.Block != ReadinessIssue.None)
        {
            Unverified(domain);
            if (verdict.Conditions is { Length: > 0 } conditions)
            {
                foreach (var condition in conditions)
                {
                    Detect(new(domain, condition), IncidentSeverity.Blocking, now);
                }
            }
            else
            {
                var code = verdict.Block switch
                {
                    ReadinessIssue.Provider => IncidentCode.ProviderFailure,
                    ReadinessIssue.Selection => IncidentCode.Selection,
                    ReadinessIssue.Database => IncidentCode.DatabaseAvailability,
                    ReadinessIssue.Artwork => IncidentCode.ArtworkSafety,
                    ReadinessIssue.Capacity => IncidentCode.CapacityEvidence,
                    ReadinessIssue.Https => IncidentCode.HttpsEligibility,
                    _ => IncidentCode.MissingEvidence,
                };
                Detect(new(domain, code), IncidentSeverity.Blocking, now);
            }

            return;
        }

        // Healthy samples never clear D5a's terminal latch. Temporary conditions
        // close only at D5a's actual recovery transition, not on this sample.
        foreach (var (key, item) in active)
        {
            if (key.Domain == domain && item.Severity == IncidentSeverity.Blocking
                && key.Code != IncidentCode.CertificateExpiry)
            {
                active[key] = item with { Evidence = IncidentEvidence.InterventionRequired };
            }
        }

        if (domain is HealthDomain.Database or HealthDomain.Artwork)
        {
            var availability = new Key(domain, domain == HealthDomain.Database
                ? IncidentCode.DatabaseAvailability : IncidentCode.ArtworkAvailability);
            if (verdict.Temporary)
            {
                MarkUnverified(new(domain, IncidentCode.Capacity));
                Detect(availability, IncidentSeverity.Unavailable, now);
                return;
            }

            if (active.TryGetValue(availability, out var outage) && outage.Severity == IncidentSeverity.Unavailable)
            {
                active[availability] = outage with { Evidence = IncidentEvidence.AwaitingRecovery };
            }
        }

        if (domain == HealthDomain.Artwork)
        {
            var space = new Key(domain, IncidentCode.Capacity);
            if (verdict.LowSpace)
            {
                Detect(space, IncidentSeverity.Warning, now);
            }
            else
            {
                Recover(space, now);
            }
        }
        else if (domain == HealthDomain.Expiration)
        {
            var expiry = new Key(domain, IncidentCode.CertificateExpiry);
            if (warning != CertificateWarning.None)
            {
                Detect(expiry, warning switch
                {
                    CertificateWarning.Critical => IncidentSeverity.Critical,
                    CertificateWarning.Urgent => IncidentSeverity.Urgent,
                    _ => IncidentSeverity.Warning,
                }, now);
            }
            else
            {
                Recover(expiry, now);
            }

            var renewal = new Key(domain, IncidentCode.Renewal);
            switch (verdict.Renewal)
            {
                case RenewalStatus.Problem: Detect(renewal, IncidentSeverity.Warning, now); break;
                case RenewalStatus.Confirmed: Recover(renewal, now); break;
                default: MarkUnverified(renewal); break;
            }
        }
    }

    internal void QualifiedRecovery(DateTimeOffset now)
    {
        Recover(new(HealthDomain.Database, IncidentCode.DatabaseAvailability), now);
        Recover(new(HealthDomain.Artwork, IncidentCode.ArtworkAvailability), now);
    }

    private void Unverified(HealthDomain domain)
    {
        foreach (var key in active.Keys)
        {
            if (key.Domain == domain)
            {
                MarkUnverified(key);
            }
        }
    }

    private void MarkUnverified(Key key)
    {
        if (active.TryGetValue(key, out var item) && item.Evidence != IncidentEvidence.Unverified
            && !(key.Code == IncidentCode.CertificateExpiry && item.Severity == IncidentSeverity.Blocking))
        {
            active[key] = item with { Evidence = IncidentEvidence.Unverified };
        }
    }

    private void Detect(Key key, IncidentSeverity severity, DateTimeOffset now, bool defer = false)
    {
        if (!active.TryGetValue(key, out var item))
        {
            var domain = key.Domain?.ToString() ?? "Lifecycle";
            item = new(Guid.NewGuid(), 1, domain, key.Code.ToString(), severity, IncidentEvidence.Confirmed,
                now, now, null, null, "Review" + domain);
        }
        else
        {
            // Keep the highest confirmed severity until verified resolution.
            if (severity < item.Severity)
            {
                return;
            }

            item = item with { LastObservedUtc = now, Evidence = IncidentEvidence.Confirmed };
            if (severity == item.Severity)
            {
                active[key] = item;
                return;
            }

            item = item with { Revision = item.Revision + 1, Severity = severity, AcknowledgedUtc = null };
        }

        active[key] = item;
        if (defer)
        {
            pendingTimeFailures.Add(key);
        }
        else
        {
            Publish(key);
        }
    }

    private void Publish(Key key)
    {
        var item = active[key];
        var transition = item.Revision > 1 ? IncidentTransition.Escalated
            : seen.Add(key) ? IncidentTransition.Opened : IncidentTransition.Recurred;
        Notifications.Post(new(transition, item));
    }

    private void Recover(Key key, DateTimeOffset now)
    {
        if (!active.TryGetValue(key, out var item) || item.Severity == IncidentSeverity.Blocking)
        {
            return;
        }

        active.Remove(key);
        item = item with { Revision = item.Revision + 1, Evidence = IncidentEvidence.Recovered, RecoveredUtc = now };
        if (recent.Count == 100)
        {
            recent.Dequeue();
        }

        recent.Enqueue(item);
        Notifications.Post(new(IncidentTransition.Recovered, item));
    }
}
