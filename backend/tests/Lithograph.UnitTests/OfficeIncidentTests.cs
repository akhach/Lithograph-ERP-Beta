using System.Text.Json;
using Lithograph.Infrastructure;
using static Lithograph.UnitTests.OfficeLifecycleScenario;

namespace Lithograph.UnitTests;

public sealed class OfficeIncidentTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static Task Guard(Task task) => task.WaitAsync(TimeSpan.FromSeconds(5), Token);
    private readonly Sink sink = new();
    private readonly OfficeLifecycleScenario s;
    private OfficeLifecycle Run => s.Lifecycle;
    private OfficeStatus Status => Run.IncidentSnapshot();
    private OfficeIncident Active(string category) => Assert.Single(Status.Active, item => item.Category == category);

    public OfficeIncidentTests() => s = new(new(200, 100), sink);

    private async Task StartAsync()
    {
        Assert.Equal(LifecycleState.PrerequisitesSatisfied, (await Run.StartAsync(Token)).State);
        await Guard(Run.PollAsync());
        Assert.True(Run.AuthorizeOrdinaryWork());
    }

    private async Task TickAsync(int seconds = 30)
    {
        s.Clock.Advance(seconds);
        await Guard(Run.PollAsync());
    }

    private async Task MinuteAsync()
    {
        await TickAsync();
        await TickAsync();
    }

    [Fact]
    public async Task IndependentConditionsSurviveDominantBlockAndMissingEvidence()
    {
        s.Clock.UtcOffset = TimeSpan.FromDays(24);
        s.FreeBytes = 150;
        s.Renewal = RenewalStatus.Problem;
        await StartAsync();
        var first = Active("Capacity");
        Assert.Equal(3, Status.Active.Length);
        Assert.Equal(first.FirstDetectedUtc, first.LastObservedUtc);
        Assert.True(Run.Acknowledge(first.OccurrenceId, first.Revision));
        await MinuteAsync();
        var repeated = Active("Capacity");
        Assert.Equal(first.OccurrenceId, repeated.OccurrenceId);
        Assert.Equal(first.FirstDetectedUtc, repeated.FirstDetectedUtc);
        Assert.Equal(first.LastObservedUtc.AddMinutes(1), repeated.LastObservedUtc);
        Assert.NotNull(repeated.AcknowledgedUtc);
        s.DatabaseStatus = DependencyAvailability.DatabaseStarting;
        await TickAsync();
        Assert.Equal(4, Status.Active.Length);
        Assert.Equal(IncidentSeverity.Unavailable, Active("DatabaseAvailability").Severity);
        s.StorageStatus = ArtworkStatus.TemporaryOutage;
        s.Renewal = RenewalStatus.Unknown;
        await TickAsync();
        Assert.Equal(5, Status.Active.Length);
        Assert.Equal(IncidentSeverity.Unavailable, Active("ArtworkAvailability").Severity);
        Assert.Equal(IncidentEvidence.Unverified, Active("Renewal").Evidence);
        Assert.Equal(IncidentEvidence.Unverified, Active("Capacity").Evidence);
        Assert.Equal(repeated.LastObservedUtc, Active("Capacity").LastObservedUtc);
        s.StorageStatus = ArtworkStatus.Accessible;
        s.FreeBytes = null;
        await TickAsync();
        Assert.Equal(BusinessAvailability.Blocked, Run.Readiness.Availability);
        Assert.Equal(IncidentSeverity.Blocking, Active("CapacityEvidence").Severity);
        Assert.Equal(repeated.LastObservedUtc, Active("Capacity").LastObservedUtc);
        Assert.Equal(6, Status.Active.Length);
        Assert.Empty(Status.Recent);
        await Guard(Run.Notifications.Idle);
        Assert.Equal(6, sink.Events.Count);
        Assert.All(sink.Events, item => Assert.Equal(IncidentTransition.Opened, item.Transition));
        await Run.StopAsync();
    }

    [Fact]
    public async Task CertificateEscalationInvalidatesSharedAcknowledgementAndNeverSplitsOccurrence()
    {
        s.Clock.UtcOffset = TimeSpan.FromDays(24);
        s.Renewal = RenewalStatus.Problem;
        await StartAsync();
        var first = Active("CertificateExpiry");
        Assert.Equal(IncidentSeverity.Warning, first.Severity);
        Assert.True(Run.Acknowledge(first.OccurrenceId, 1));
        var acknowledged = Active("CertificateExpiry");
        Assert.NotNull(acknowledged.AcknowledgedUtc);
        Assert.Null(Active("Renewal").AcknowledgedUtc);
        s.Renewal = RenewalStatus.Unknown;
        await HourEndingAtAsync(7);
        var urgent = Active("CertificateExpiry");
        Assert.Equal(IncidentSeverity.Urgent, urgent.Severity);
        Assert.Equal(2, urgent.Revision);
        Assert.Null(urgent.AcknowledgedUtc);
        Assert.False(Run.Acknowledge(first.OccurrenceId, 1));
        Assert.True(Run.Acknowledge(first.OccurrenceId, 2));
        Assert.Equal(IncidentEvidence.Unverified, Active("Renewal").Evidence);
        s.Renewal = RenewalStatus.Confirmed;
        await HourEndingAtAsync(3);
        var critical = Active("CertificateExpiry");
        Assert.Equal(IncidentSeverity.Critical, critical.Severity);
        Assert.Equal(3, critical.Revision);
        Assert.Null(critical.AcknowledgedUtc);
        Assert.Equal("Renewal", Assert.Single(Status.Recent).Category);
        Assert.Equal(BusinessAvailability.Warning, Run.Readiness.Availability);
        using (var lease = Run.TryAdmit())
        {
            Assert.NotNull(lease);
        }

        s.Clock.UtcOffset += TimeSpan.FromDays(3);
        Assert.Null(Run.TryAdmit());
        var expired = Active("CertificateExpiry");
        Assert.Equal(first.OccurrenceId, expired.OccurrenceId);
        Assert.Equal(first.FirstDetectedUtc, expired.FirstDetectedUtc);
        Assert.Equal(4, expired.Revision);
        Assert.Equal(IncidentSeverity.Blocking, expired.Severity);
        s.Clock.Advance(2);
        Assert.Equal(expired, Active("CertificateExpiry"));
        Assert.Null(Run.Acknowledge(first.OccurrenceId, 4));
        await Guard(Run.Notifications.Idle);
        Assert.DoesNotContain(sink.Events, item => item.Occurrence.Revision == 4);
        await TickAsync(0);
        await Guard(Run.Notifications.Idle);
        var events = sink.Events.Where(e => e.Occurrence.OccurrenceId == first.OccurrenceId).ToArray();
        Assert.Equal([1, 2, 3, 4], events.Select(item => item.Occurrence.Revision));
        Assert.Equal(IncidentTransition.Opened, events[0].Transition);
        Assert.All(events[1..], item => Assert.Equal(IncidentTransition.Escalated, item.Transition));
        await Run.StopAsync();
    }

    private async Task HourEndingAtAsync(int remainingDays)
    {
        for (var tick = 1; tick < 120; tick++)
        {
            await TickAsync();
        }

        s.Clock.UtcOffset = TimeSpan.FromDays(45 - remainingDays) - s.Clock.GetElapsedTime(0) - TimeSpan.FromSeconds(30);
        await TickAsync();
    }

    [Fact]
    public async Task CapacityEscalatesInPlaceAndHealthySampleCannotResolveLatch()
    {
        s.FreeBytes = 200;
        await StartAsync();
        var warning = Active("Capacity");
        Assert.True(Run.Acknowledge(warning.OccurrenceId, warning.Revision));
        s.FreeBytes = 100;
        await MinuteAsync();
        var blocked = Active("Capacity");
        Assert.Equal(warning.OccurrenceId, blocked.OccurrenceId);
        Assert.Equal(2, blocked.Revision);
        Assert.Equal(IncidentSeverity.Blocking, blocked.Severity);
        Assert.Null(blocked.AcknowledgedUtc);
        s.FreeBytes = 500;
        await MinuteAsync();
        Assert.Equal(IncidentEvidence.InterventionRequired, Active("Capacity").Evidence);
        Assert.Equal(blocked.LastObservedUtc, Active("Capacity").LastObservedUtc);
        Assert.Null(Run.Acknowledge(blocked.OccurrenceId, blocked.Revision));
        Assert.Null(Run.TryAdmit());
        Assert.Empty(Status.Recent);
        await Guard(Run.Notifications.Idle);
        Assert.Equal([IncidentTransition.Opened, IncidentTransition.Escalated], sink.Events.Select(e => e.Transition));
        await Run.StopAsync();
    }

    [Fact]
    public async Task WarningResolutionIsNotOutageRecoveryAndNewFailureResetsProgress()
    {
        s.FreeBytes = 200;
        await StartAsync();
        var original = Active("Capacity");
        s.DatabaseStatus = DependencyAvailability.TemporaryConnectivityLoss;
        await TickAsync();
        s.FreeBytes = 500;
        await TickAsync();
        Assert.Equal(original.OccurrenceId, Assert.Single(Status.Recent).OccurrenceId);
        Assert.Equal(BusinessAvailability.TemporarilyUnavailable, Run.Readiness.Availability);
        var outage = Active("DatabaseAvailability");
        s.DatabaseStatus = DependencyAvailability.Available;
        await TickAsync();
        Assert.Equal(IncidentEvidence.AwaitingRecovery, Active("DatabaseAvailability").Evidence);
        s.StorageStatus = ArtworkStatus.TemporaryOutage;
        await TickAsync();
        Assert.Equal(2, Status.Active.Length);
        s.StorageStatus = ArtworkStatus.Accessible;
        await TickAsync();
        Assert.Single(Status.Recent);
        Assert.Null(Run.TryAdmit());
        await Guard(Run.Notifications.Idle);
        Assert.Single(sink.Events, e => e.Transition == IncidentTransition.Recovered);
        await TickAsync();
        Assert.Empty(Status.Active);
        Assert.Equal(BusinessAvailability.Available, Run.Readiness.Availability);
        Assert.Equal(3, Status.Recent.Length);
        await Guard(Run.Notifications.Idle);
        Assert.Equal(3, sink.Events.Count(e => e.Transition == IncidentTransition.Recovered));
        Assert.Single(sink.Events, e => e.Transition == IncidentTransition.Recovered && e.Occurrence.OccurrenceId == outage.OccurrenceId);
        await Run.StopAsync();
    }

    [Fact]
    public async Task MaintenanceOnlyRefreshDoesNotProduceRecoveryEvent()
    {
        await StartAsync();
        s.DatabaseStatus = DependencyAvailability.DatabaseStarting;
        s.Observe = async (request, token) =>
        {
            s.Clock.Advance(2); // database-only round: t=30..32
            return await s.ObserveCurrentAsync(request, token);
        };
        await TickAsync();
        s.Observe = null;
        s.DatabaseStatus = DependencyAvailability.Available;
        await TickAsync(28);
        Assert.Equal(1, s.Observations[HealthDomain.Integrity]);
        await TickAsync(2);
        Assert.Equal(2, s.Observations[HealthDomain.Integrity]);
        Assert.Empty(Status.Recent);
        await Guard(Run.Notifications.Idle);
        Assert.Single(sink.Events);
        await TickAsync();
        Assert.Equal(3, s.Observations[HealthDomain.Integrity]);
        Assert.Equal("DatabaseAvailability", Assert.Single(Status.Recent).Category);
        await Guard(Run.Notifications.Idle);
        Assert.Equal([IncidentTransition.Opened, IncidentTransition.Recovered], sink.Events.Select(e => e.Transition));
        await Run.StopAsync();
    }

    [Fact]
    public async Task SimultaneousIntegrityFindingsAndProviderFailuresRemainIndependent()
    {
        await StartAsync();
        s.DatabaseStatus = DependencyAvailability.DatabaseStarting;
        await TickAsync();
        s.StoragePermission = false;
        s.Database = IdentityRead.Failed;
        s.SchemaCompatible = false;
        s.ReleaseValid = false;
        s.Gates = _ => new(false);
        s.Initialization = _ => default;
        s.Https = _ => new(ValidHttps with { Matches = [] });
        await TickAsync();
        foreach (var code in new[] { "ArtworkPermissions", "Pairing", "Schema", "Release", "Deployment", "Initialization", "HttpsEligibility" })
        {
            Assert.Equal(IncidentSeverity.Blocking, Active(code).Severity);
        }

        s.Observe = (_, _) => throw new IOException(Connection);
        await TickAsync();
        Assert.Equal("Database", Active("ProviderFailure").Domain);
        Assert.Equal(IncidentEvidence.Unverified, Active("DatabaseAvailability").Evidence);
        Assert.Empty(Status.Recent);
        Assert.Null(Run.ReadDiagnostics());
        Run.RevokeOrdinaryWork();
        Assert.Equal(IncidentSeverity.Blocking, Active("Authorization").Severity);
        Assert.False(Run.AuthorizeOrdinaryWork());
        await Guard(Run.Notifications.Idle);
        foreach (var text in new[] { JsonSerializer.Serialize(Status), JsonSerializer.Serialize(sink.Events), Status.ToString() }
            .Concat(sink.Events.Select(e => e.ToString())))
        {
            foreach (var secret in new[] { Connection, Sentinel, Address, CertificateId, ChainPolicyId, Digest,
                         s.Target.ArtworkPath, s.Boundaries.Release, InstallationPairingTests.A, "synthetic.invalid", "IOException" })
            {
                Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
            }
        }

        await Run.StopAsync();
    }

    [Fact]
    public async Task StaleAndLateChecksDoNotRefreshOrRecoverLastKnownWarning()
    {
        s.FreeBytes = 200;
        await StartAsync();
        var warning = Active("Capacity");
        await TickAsync();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Observe = async (request, token) =>
        {
            if (request.Domain == HealthDomain.Artwork)
            {
                entered.SetResult();
                await release.Task;
            }

            return await s.ObserveCurrentAsync(request, token);
        };
        s.FreeBytes = 500;
        s.Clock.Advance(30);
        var poll = Run.PollAsync();
        try
        {
            await Guard(entered.Task);
            s.Clock.Advance(10);
            _ = Run.Readiness;
            await Guard(poll);
            Assert.Contains(Status.Active, item => item.Domain == "Artwork" && item.Category == "CheckTimeout");
            Assert.Equal(IncidentEvidence.Unverified, Active("Capacity").Evidence);
            s.Clock.Advance(110);
            var stale = Assert.Single(Status.Active, i => i.Domain == "Artwork" && i.Category == "StaleEvidence");
            s.Clock.Advance(1);
            Assert.Contains(stale, Status.Active);
            Assert.Equal(warning.LastObservedUtc, Active("Capacity").LastObservedUtc);
            Assert.Empty(Status.Recent);
        }
        finally
        {
            release.SetResult();
            await Guard(Run.StopAsync());
            await Guard(Run.Drained);
        }

        Assert.Empty(Status.Recent);
        Assert.DoesNotContain(sink.Events, item => item.Transition == IncidentTransition.Recovered);
    }

    [Fact]
    public async Task FirstStaleReadClosesAdmissionButOnlyMonitoringPublishes()
    {
        await StartAsync();
        s.Clock.Advance(60);
        Assert.Null(Run.TryAdmit());
        Assert.Null(Run.ReadDiagnostics());
        var stale = Active("StaleEvidence");
        Assert.Equal("Database", stale.Domain);
        Assert.Equal(Epoch.AddSeconds(60), stale.FirstDetectedUtc);
        Assert.Equal((0L, 0L, 0L, 0), Run.Notifications.Counts);
        Assert.Equal(5, s.Observations.Values.Sum());
        await TickAsync(1);
        await TickAsync(0);
        await Guard(Run.Notifications.Idle);
        Assert.Equal(stale, Assert.Single(sink.Events).Occurrence);
        Assert.Equal(IncidentEvidence.InterventionRequired, Active("StaleEvidence").Evidence);
        Assert.Null(Run.TryAdmit());
        Assert.Empty(Status.Recent);
        await Run.StopAsync();
    }

    [Fact]
    public async Task SupersededTicketNeverConfirmsOldCapacity()
    {
        s.FreeBytes = 200;
        HealthObservation? old = null;
        s.Observe = async (request, token) =>
        {
            var result = await s.ObserveCurrentAsync(request, token);
            if (request.Domain != HealthDomain.Artwork)
            {
                return result;
            }

            old ??= result;
            return old! with { ObservedAt = request.Started };
        };
        await StartAsync();
        var first = Active("Capacity");
        await MinuteAsync();
        Assert.Equal(first.LastObservedUtc, Active("Capacity").LastObservedUtc);
        Assert.Equal(IncidentEvidence.Unverified, Active("Capacity").Evidence);
        Assert.Equal("Artwork", Active("MissingEvidence").Domain);
        Assert.Empty(Status.Recent);
        await Run.StopAsync();
    }

    [Fact]
    public async Task ConcurrentAcknowledgementAndRecoveryDoNotReplayOrRevive()
    {
        s.FreeBytes = 200;
        await StartAsync();
        var item = Active("Capacity");
        var acks = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ =>
            Task.Run(() => Run.Acknowledge(item.OccurrenceId, item.Revision), Token)));
        Assert.All(acks, result => Assert.True(result));
        var acknowledged = Active("Capacity");
        Assert.Equal(Epoch, acknowledged.AcknowledgedUtc);
        await TickAsync();
        Assert.True(Run.Acknowledge(item.OccurrenceId, item.Revision));
        Assert.Equal(acknowledged, Active("Capacity"));
        var race = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = Task.Run(async () => { await race.Task; return Run.Acknowledge(item.OccurrenceId, item.Revision); }, Token);
        s.FreeBytes = 500;
        race.SetResult();
        await TickAsync();
        await Guard(late);
        Assert.Empty(Status.Active);
        var resolved = Assert.Single(Status.Recent);
        Assert.Equal(acknowledged.AcknowledgedUtc, resolved.AcknowledgedUtc);
        Assert.Equal(Epoch.AddMinutes(1), resolved.RecoveredUtc);
        Assert.False(Run.Acknowledge(item.OccurrenceId, item.Revision));
        s.FreeBytes = 200;
        await MinuteAsync();
        var recurrence = Active("Capacity");
        Assert.NotEqual(item.OccurrenceId, recurrence.OccurrenceId);
        Assert.Null(recurrence.AcknowledgedUtc);
        Assert.False(Run.Acknowledge(item.OccurrenceId, item.Revision));
        await Guard(Run.Notifications.Idle);
        Assert.Equal([IncidentTransition.Opened, IncidentTransition.Recovered, IncidentTransition.Recurred],
            sink.Events.Select(e => e.Transition));
        await Run.StopAsync();
    }

    [Fact]
    public async Task CompletedDeliveriesReleaseCancellationRegistrationsBeforeStop()
    {
        var cancellations = 0;
        sink.Send = token =>
        {
            token.Register(() => Interlocked.Increment(ref cancellations));
            return new(true);
        };
        s.FreeBytes = 200;
        await StartAsync();
        s.FreeBytes = 500;
        await MinuteAsync();
        await Guard(Run.Notifications.Idle);
        Assert.Equal(2, Run.Notifications.Counts.Delivered);
        await Guard(Run.StopAsync());
        await Guard(Run.Drained);
        Assert.Equal(0, cancellations);
    }

    [Fact]
    public async Task HistoryEvictsOldestWithoutLosingActiveConditionsOrRecurrence()
    {
        var ledger = new OfficeIncidents(sink);
        ledger.Observe(HealthDomain.Expiration, new(Renewal: RenewalStatus.Problem), CertificateWarning.None, Epoch);
        var ids = new List<Guid>();
        for (var i = 0; i < 102; i++)
        {
            ledger.Observe(HealthDomain.Artwork, new(LowSpace: true), CertificateWarning.None, Epoch);
            ids.Add(Assert.Single(ledger.Snapshot(BusinessAvailability.Warning).Active, a => a.Category == "Capacity").OccurrenceId);
            ledger.Observe(HealthDomain.Artwork, new(), CertificateWarning.None, Epoch);
            await Guard(ledger.Notifications.Idle);
        }

        var snapshot = ledger.Snapshot(BusinessAvailability.Warning);
        Assert.Equal("Renewal", Assert.Single(snapshot.Active).Category);
        Assert.Equal(100, snapshot.Recent.Length);
        Assert.Equal(ids.Skip(2).Reverse(), snapshot.Recent.Select(i => i.OccurrenceId));
        Assert.Equal(102, ids.Distinct().Count());
        Assert.Equal(101, sink.Events.Count(e => e.Transition == IncidentTransition.Recurred));
        Assert.Equal(102, sink.Events.Count(e => e.Transition == IncidentTransition.Recovered));
        await Guard(ledger.Notifications.Stop());
    }

    [Fact]
    public async Task RestartIsNotRecoveryAndDoesNotReuseAuthorityOrOccurrence()
    {
        s.FreeBytes = 150;
        await StartAsync();
        var first = Active("Capacity");
        Assert.True(Run.Acknowledge(first.OccurrenceId, first.Revision));
        await Guard(Run.Notifications.Idle);
        await Run.StopAsync();
        await Guard(Run.Drained);
        Assert.Equal(IncidentTransition.Opened, Assert.Single(sink.Events).Transition);
        Assert.Empty(Status.Recent);
        var other = new OfficeLifecycleScenario(new(200, 100), sink) { FreeBytes = 150 };
        await other.Lifecycle.StartAsync(Token);
        Assert.Null(other.Lifecycle.ReadDiagnostics());
        await other.Lifecycle.PollAsync();
        Assert.Null(other.Lifecycle.TryAdmit());
        Assert.True(other.Lifecycle.AuthorizeOrdinaryWork());
        Assert.False(other.Lifecycle.Acknowledge(first.OccurrenceId, first.Revision));
        var next = Assert.Single(other.Lifecycle.IncidentSnapshot().Active);
        Assert.Null(next.AcknowledgedUtc);
        Assert.NotEqual(first.OccurrenceId, next.OccurrenceId);
        Assert.Empty(other.Lifecycle.IncidentSnapshot().Recent);
        await Guard(other.Lifecycle.Notifications.Idle);
        Assert.Equal(2, sink.Events.Count);
        Assert.All(sink.Events, item => Assert.Equal(IncidentTransition.Opened, item.Transition));
        await other.Lifecycle.StopAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProviderFailureDoesNotRetryOrAffectReadiness(bool throws)
    {
        sink.Send = _ => throws ? throw new IOException(Connection) : new(false);
        s.FreeBytes = 200;
        await StartAsync();
        await Guard(Run.Notifications.Idle);
        Assert.Equal((0L, 1L, 0L, 0), Run.Notifications.Counts);
        await MinuteAsync();
        Assert.Equal(BusinessAvailability.Warning, Run.Readiness.Availability);
        Assert.Single(sink.Events);
        using var lease = Run.TryAdmit();
        Assert.NotNull(lease);
        lease.Dispose();
        await Run.StopAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SlowDeliveryIsBoundedAndDoesNotHoldStopOrLoseOwnership(bool synchronous)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var unblock = new ManualResetEventSlim();
        var cancellation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        sink.Send = async token =>
        {
            token.Register(() => cancellation.TrySetResult());
            entered.SetResult();
            if (synchronous)
            {
                unblock.Wait(TimeSpan.FromSeconds(15), Token);
                return true;
            }

            await release.Task;
            throw new IOException(Connection);
        };
        s.FreeBytes = 200;
        try
        {
            await StartAsync();
            await Guard(entered.Task);
            var first = Active("Capacity");
            for (var i = 0; i < 20; i++)
            {
                s.FreeBytes = 500;
                await MinuteAsync();
                s.FreeBytes = 200;
                await MinuteAsync();
            }

            Assert.Equal(20, Status.Recent.Length);
            Assert.NotEqual(first.OccurrenceId, Active("Capacity").OccurrenceId);
            Assert.Equal((0L, 0L, 8L, OfficeNotifications.Capacity), Run.Notifications.Counts);
            Assert.Single(sink.Events);
            Assert.Equal(BusinessAvailability.Warning, Run.Readiness.Availability);
            using (var lease = Run.TryAdmit())
            {
                Assert.NotNull(lease);
            }

            var stop = Run.StopAsync();
            await Guard(stop);
            Assert.Equal(LifecycleState.Stopped, (await stop).State);
            await Guard(cancellation.Task);
            Assert.False(Run.Drained.IsCompleted);
            Assert.Equal(40, Run.Notifications.Counts.Dropped);
        }
        finally
        {
            unblock.Set();
            release.SetResult();
            await Guard(Run.StopAsync());
            await Guard(Run.Drained);
        }

        Assert.Single(sink.Events);
        Assert.Equal(synchronous ? 1 : 0, Run.Notifications.Counts.Delivered);
        Assert.Equal(synchronous ? 0 : 1, Run.Notifications.Counts.Failed);
        Assert.Equal(LifecycleState.Stopped, Run.Current.State);
        Assert.Equal(20, Status.Recent.Length);
        Assert.Single(Status.Active);
    }
}
