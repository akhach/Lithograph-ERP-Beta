namespace Lithograph.Infrastructure;

// One instance after successful startup. All state transitions use the lifecycle's
// admission lock. Only the embedding coordinator calls PollAsync, never an HTTP request.
internal sealed class OfficeReadiness(Lock gate, TimeProvider clock, IOfficeHealthReader reader,
    OfficeHealthPolicy policy, OfficeHttps https, Action released, OfficeIncidents incidents)
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan RecoverySpacing = TimeSpan.FromSeconds(30);
    private readonly Slot[] slots =
    [
        new(HealthDomain.Database, 30),
        new(HealthDomain.Artwork, 60),
        new(HealthDomain.Integrity, 300),
        new(HealthDomain.Https, 300),
        new(HealthDomain.Expiration, 3600),
    ];
    private readonly long startup = clock.GetTimestamp();
    private long lastTick = clock.GetTimestamp();
    private DateTimeOffset lastUtc = clock.GetUtcNow();
    private ReadinessIssue block;
    private bool unsafeTransport;
    private bool stopped;
    private bool paused;
    private int successes;
    private long recoveryAnchor;
    private Round? round;
    private bool lowSpace;
    private CertificateWarning expiration;
    private RenewalStatus renewal;

    private sealed class Slot(HealthDomain domain, int seconds)
    {
        internal HealthDomain Domain => domain;
        internal TimeSpan Period { get; } = TimeSpan.FromSeconds(seconds);
        internal TimeSpan MaxAge { get; } = TimeSpan.FromSeconds(2 * seconds);
        internal long? Last;
        internal bool Stale;
        internal Flight? Active;
    }

    private sealed class Round(int count, bool recovery)
    {
        internal readonly TaskCompletionSource Decision = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Pending = count;
        internal bool Recovery => recovery;
        internal bool Interrupted;
    }

    private sealed class Flight(HealthRequest request, Round batch)
    {
        internal HealthRequest Request => request;
        internal Round Batch => batch;
        internal readonly CancellationTokenSource Cancellation = new();
        internal ITimer? Timer;
        internal bool Decided;
        internal bool Reading = true;
        internal bool Cancelling;
    }

    internal bool Busy => slots.Any(slot => slot.Active is not null);
    internal bool CallbackFailed { get; private set; }

    internal OfficeReadinessSnapshot Snapshot(bool authorized)
    {
        ObserveTime(publish: false);
        if (stopped || block != ReadinessIssue.None || !authorized || slots.Any(slot => slot.Last is null))
        {
            return new(BusinessAvailability.Blocked, stopped ? ReadinessIssue.Lifecycle
                : block != ReadinessIssue.None ? block
                : slots.Any(slot => slot.Last is null) ? ReadinessIssue.InitialEvidence : ReadinessIssue.Unauthorized);
        }

        var warning = lowSpace || expiration != CertificateWarning.None || renewal == RenewalStatus.Problem;
        return new(paused ? BusinessAvailability.TemporarilyUnavailable
            : warning ? BusinessAvailability.Warning : BusinessAvailability.Available,
            ReadinessIssue.None, lowSpace, expiration, renewal);
    }

    internal bool TransportSafe => !stopped && !unsafeTransport;

    internal void Revoke()
    {
        Block(ReadinessIssue.Revoked);
        incidents.Revoked(clock.GetUtcNow());
    }

    // Synthetic tick. Coalesce concurrent callers. No missed-interval backlog.
    internal Task PollAsync()
    {
        ObserveTime();
        if (stopped || round is not null)
        {
            return round?.Decision.Task ?? Task.CompletedTask;
        }

        // Spacing gates full revalidation only. Ordinary maintenance stays due from
        // each domain's dispatch time, even while waiting for recovery to qualify.
        var recovery = paused && block == ReadinessIssue.None && Age(recoveryAnchor) >= RecoverySpacing;
        var due = slots.Where(slot => slot.Active is null
            && (recovery || slot.Last is not long last || Age(last) >= slot.Period)).ToArray();
        if (due.Length == 0)
        {
            return Task.CompletedTask;
        }

        var batch = round = new(due.Length, recovery);
        foreach (var slot in due)
        {
            var flight = slot.Active = new(new(slot.Domain, lastTick), batch);
            flight.Timer = clock.CreateTimer(_ => Tick(slot, flight), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            flight.Timer.Change(Deadline, Timeout.InfiniteTimeSpan);
            _ = Task.Run(() => ReadAsync(slot, flight));
        }

        return batch.Decision.Task;
    }

    private void Tick(Slot slot, Flight flight)
    {
        lock (gate)
        {
            if (slot.Active != flight || flight.Decided)
            {
                return;
            }

            ObserveTime();
            if (!flight.Decided)
            {
                var remaining = Deadline - Age(flight.Request.Started);
                flight.Timer!.Change(TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds)), Timeout.InfiniteTimeSpan);
            }
        }
    }

    private async Task ReadAsync(Slot slot, Flight flight)
    {
        HealthVerdict result;
        try
        {
            var token = flight.Cancellation.Token;
            lock (gate)
            {
                ObserveTime();
                token.ThrowIfCancellationRequested();
            }

            var observation = await reader.ObserveAsync(flight.Request, token);
            token.ThrowIfCancellationRequested();
            result = policy.Evaluate(flight.Request, observation, clock);
        }
        catch (Exception)
        {
            // Includes unexpected cancellation. Stop/timeout already invalidated its ticket.
            result = new(ReadinessIssue.Provider);
        }

        lock (gate)
        {
            ObserveTime();
            if (!flight.Decided)
            {
                Decide(slot, flight, result);
            }

            flight.Reading = false;
            Release(slot, flight);
        }
    }

    private void Decide(Slot slot, Flight flight, HealthVerdict result)
    {
        flight.Decided = true;
        flight.Timer?.Dispose();
        var batch = flight.Batch;
        if (!stopped)
        {
            // Charge scheduling and provider execution against age; a late publication
            // cannot mint a new observation time.
            slot.Last = flight.Request.Started;
            slot.Stale = false;
            if (result.Block != ReadinessIssue.None)
            {
                Block(result.Block, slot.Domain is HealthDomain.Https or HealthDomain.Expiration
                    || result.Block == ReadinessIssue.Selection);
            }
            else if (result.Temporary)
            {
                batch.Interrupted = paused = true;
                successes = 0;
            }
            else if (slot.Domain == HealthDomain.Artwork)
            {
                lowSpace = result.LowSpace;
            }
            else if (slot.Domain == HealthDomain.Expiration)
            {
                expiration = OfficeHealthPolicy.Warning(https.Certificate.NotAfter!.Value - lastUtc);
                renewal = result.Renewal;
            }

            if (result.Block == ReadinessIssue.Timeout)
            {
                incidents.TimeFailure(slot.Domain, IncidentCode.CheckTimeout, lastUtc);
            }
            else
            {
                incidents.Observe(slot.Domain, result, expiration, lastUtc);
            }
        }

        if (--batch.Pending == 0)
        {
            if (!stopped && block == ReadinessIssue.None && batch.Recovery && !batch.Interrupted && ++successes == 2)
            {
                paused = false;
                successes = 0;
                incidents.QualifiedRecovery(lastUtc);
            }

            // Only a new temporary fault or a full recovery round resets spacing.
            // Healthy maintenance neither earns a success nor postpones the next one.
            if (batch.Interrupted || batch.Recovery)
            {
                recoveryAnchor = lastTick;
            }

            round = null;
            batch.Decision.SetResult();
        }
    }

    private TimeSpan Age(long stamp) => clock.GetElapsedTime(stamp, lastTick);

    private void ObserveTime(bool publish = true)
    {
        if (stopped)
        {
            return;
        }

        var now = clock.GetTimestamp();
        var utc = clock.GetUtcNow();
        var backwards = now < lastTick || utc < lastUtc;
        lastTick = now;
        lastUtc = utc;
        if (backwards)
        {
            Block(ReadinessIssue.Clock, true);
            incidents.TimeFailure(null, IncidentCode.Clock, utc);
        }

        if (!https.ValidAt(utc))
        {
            Block(ReadinessIssue.Https, true);
            if (utc >= https.Certificate.NotAfter)
            {
                incidents.TimeFailure(HealthDomain.Expiration, IncidentCode.CertificateExpiry, utc);
            }
            else
            {
                incidents.TimeFailure(HealthDomain.Https, IncidentCode.HttpsEligibility, utc);
            }
        }

        foreach (var slot in slots)
        {
            if (Age(slot.Last ?? startup) >= slot.MaxAge)
            {
                Block(ReadinessIssue.Stale, slot.Domain == HealthDomain.Https);
                if (!slot.Stale)
                {
                    slot.Stale = true;
                    incidents.TimeFailure(slot.Domain, IncidentCode.StaleEvidence, utc);
                }
            }

            if (slot.Active is { Decided: false } flight && (backwards || Age(flight.Request.Started) >= Deadline))
            {
                Cancel(slot, flight);
            }
        }

        if (publish)
        {
            incidents.PublishTimeFailures();
        }
    }

    private void Block(ReadinessIssue reason, bool transport = false)
    {
        unsafeTransport |= transport;
        // Stable tie-break among simultaneous terminal issues, independent of completion order.
        if (block == ReadinessIssue.None || reason > block)
        {
            block = reason;
        }
    }

    internal void Stop()
    {
        stopped = true;
        foreach (var slot in slots)
        {
            if (slot.Active is { Decided: false } flight)
            {
                Cancel(slot, flight);
            }
        }
    }

    private void Cancel(Slot slot, Flight flight)
    {
        Decide(slot, flight, new(ReadinessIssue.Timeout));
        flight.Cancelling = true;
        _ = ObserveCallbacksAsync(slot, flight, flight.Cancellation.CancelAsync());
    }

    private async Task ObserveCallbacksAsync(Slot slot, Flight flight, Task callbacks)
    {
        try
        {
            await callbacks.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        }
        catch (Exception)
        {
            lock (gate)
            {
                CallbackFailed = true;
            }
        }

        lock (gate)
        {
            flight.Cancelling = false;
            Release(slot, flight);
        }
    }

    private void Release(Slot slot, Flight flight)
    {
        if (!flight.Reading && !flight.Cancelling)
        {
            flight.Cancellation.Dispose();
            slot.Active = null;
            if (stopped && !Busy)
            {
                released();
            }
        }
    }
}
