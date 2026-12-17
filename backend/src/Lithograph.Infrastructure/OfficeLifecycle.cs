namespace Lithograph.Infrastructure;

internal enum LifecycleState
{
    NotStarted,
    Starting,
    WaitingForDependency,
    PrerequisitesSatisfied,
    Stopping,
    Stopped,
    Blocked,
    Failed,
}

internal enum LifecycleIssue
{
    None,
    Environment,
    Configuration,
    HttpsEndpoint,
    HttpsCertificate,
    UnsafeStorage,
    InvalidRelease,
    SelectionChanged,
    TemporarilyUnavailable,
    InvalidCredentials,
    PermissionDenied,
    InstallationIdentity,
    IncompatibleSchema,
    Initialization,
    DeploymentGates,
    RetryExhausted,
    CheckTimeout,
    StartupTimeout,
    ShutdownIncomplete,
    Cancelled,
    StopRequested,
    Unclassified,
}

internal readonly record struct LifecycleOutcome(LifecycleState State, LifecycleIssue Issue, int Attempts);

// Single use, deliberately not an IHostedService. Success describes checks only, never business readiness.
internal sealed class OfficeLifecycle(IOfficeStartupChecks source, TimeProvider clock,
    IOfficeHealthReader reader, CapacityLimits? limits, IOfficeNotificationSink? sink = null)
{
    private static readonly int[] RetrySeconds = [5, 10, 20, 30];
    private static readonly TimeSpan CheckLimit = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StartupLimit = TimeSpan.FromSeconds(180);
    internal static readonly TimeSpan ShutdownLimit = TimeSpan.FromSeconds(30);
    private readonly Lock gate = new();
    private readonly OfficeIncidents incidents = new(sink);
    private readonly TaskCompletionSource<LifecycleOutcome> startup = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<LifecycleOutcome> shutdown = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private LifecycleOutcome current;
    private ITimer? watchdog;
    private long phaseStart;
    private long? shutdownStart;
    private long? checkStart;
    private CancellationToken control;
    private CancellationTokenRegistration registration;
    private CancellationTokenSource? lifetime;
    private bool evaluating;
    private bool cancelling;
    private LifecycleIssue stopFailure;
    private bool authorized;
    private int admitted;
    private OfficeHttps? https;
    private OfficeReadiness? readiness;
    private bool revoked;

    // Ownership barrier, NOT the coordination result. May never complete for a wedged dependency.
    internal Task Drained => drained.Task;
    internal OfficeNotifications Notifications => incidents.Notifications;

    internal OfficeStatus IncidentSnapshot()
    {
        lock (gate)
        {
            return incidents.Snapshot(Snapshot().Availability);
        }
    }

    internal OfficeStatus? ReadDiagnostics()
    {
        lock (gate)
        {
            var status = Snapshot();
            return status.Ready ? incidents.Snapshot(status.Availability) : null;
        }
    }

    internal bool? Acknowledge(Guid occurrence, int revision)
    {
        lock (gate)
        {
            return Snapshot().Ready ? incidents.Acknowledge(occurrence, revision, clock.GetUtcNow()) : null;
        }
    }

    internal LifecycleOutcome Current
    {
        get
        {
            lock (gate)
            {
                return current;
            }
        }
    }

    // Only the first start owns the startup token. Overlapping callers join that same run.
    internal Task<LifecycleOutcome> StartAsync(CancellationToken cancellationToken,
        Func<CancellationToken, Task>? waitForHost = null, string? release = null)
    {
        lock (gate)
        {
            if (current.State != LifecycleState.NotStarted)
            {
                ObserveTime();
                return Result();
            }

            phaseStart = clock.GetTimestamp();
            control = cancellationToken;
            lifetime = new();
            evaluating = true;
            current = new(LifecycleState.Starting, LifecycleIssue.None, 0);
            Arm(StartupLimit);
            registration = control.UnsafeRegister(_ => RequestStop(LifecycleIssue.Cancelled), null);
            // Even the synchronous prefix of a reader must not occupy the caller or the watchdog.
            var token = lifetime.Token;
            _ = Task.Run(() => EvaluateAsync(token, waitForHost, release));
            return startup.Task;
        }
    }

    internal Task<LifecycleOutcome> StopAsync() => RequestStop(LifecycleIssue.StopRequested);

    internal Task PollAsync()
    {
        lock (gate)
        {
            return current.State == LifecycleState.PrerequisitesSatisfied
                ? readiness!.PollAsync() : Task.CompletedTask;
        }
    }

    internal OfficeReadinessSnapshot Readiness
    {
        get
        {
            lock (gate)
            {
                return Snapshot();
            }
        }
    }

    private OfficeReadinessSnapshot Snapshot() => current.State == LifecycleState.PrerequisitesSatisfied
        ? readiness!.Snapshot(authorized) : new(BusinessAvailability.Blocked, ReadinessIssue.Lifecycle);

    internal void RevokeOrdinaryWork()
    {
        lock (gate)
        {
            if (revoked || current.State is LifecycleState.Stopping or LifecycleState.Stopped
                or LifecycleState.Blocked or LifecycleState.Failed)
            {
                return;
            }

            revoked = true;
            authorized = false;
            readiness?.Revoke();
        }
    }

    // Status only. No work lease, polling, session validation or authorization.
    internal bool? MonitoringStatus(string? authority, string? origin, System.Net.IPAddress? address, int port)
    {
        lock (gate)
        {
            var status = Snapshot();
            return current.State == LifecycleState.PrerequisitesSatisfied && readiness!.TransportSafe
                && https!.Matches(authority, origin, address, port) ? status.Ready : null;
        }
    }

    internal TimeProvider Clock => clock;

    // The host may still have a dispatcher to join after our own work has stopped.
    internal TimeSpan RemainingShutdown
    {
        get
        {
            lock (gate)
            {
                return shutdownStart is long start ? ShutdownLimit - clock.GetElapsedTime(start) : TimeSpan.Zero;
            }
        }
    }

    // Separate admission decision after initial continuing evidence, never a configuration switch.
    internal bool AuthorizeOrdinaryWork()
    {
        lock (gate)
        {
            if (revoked || current.State != LifecycleState.PrerequisitesSatisfied || !readiness!.Snapshot(true).Ready)
            {
                return false;
            }

            lifetime ??= new();
            authorized = true;
            return true;
        }
    }

    internal WorkLease? TryAdmit()
    {
        lock (gate)
        {
            if (!Snapshot().Ready)
            {
                return null;
            }

            admitted++;
            return new(this, lifetime!.Token, https!);
        }
    }

    internal sealed class WorkLease(OfficeLifecycle owner, CancellationToken stopping, OfficeHttps endpoint) : IDisposable
    {
        private OfficeLifecycle? active = owner;
        internal CancellationToken Stopping { get; } = stopping;
        internal OfficeHttps Endpoint => endpoint;
        public void Dispose() => Interlocked.Exchange(ref active, null)?.Release();
    }

    private void Release()
    {
        lock (gate)
        {
            admitted--;
            TryDrain();
        }
    }

    private Task<LifecycleOutcome> Result() => current.State switch
    {
        LifecycleState.Starting or LifecycleState.WaitingForDependency => startup.Task,
        LifecycleState.Stopping => shutdown.Task,
        _ => Task.FromResult(current),
    };

    private Task<LifecycleOutcome> RequestStop(LifecycleIssue reason)
    {
        lock (gate)
        {
            ObserveTime();
            if (reason == LifecycleIssue.StopRequested)
            {
                shutdownStart ??= clock.GetTimestamp();
            }

            if (current.State is LifecycleState.Starting or LifecycleState.WaitingForDependency
                || (reason == LifecycleIssue.StopRequested && current.State is LifecycleState.NotStarted or LifecycleState.PrerequisitesSatisfied))
            {
                BeginStop(reason);
            }

            return Result();
        }
    }

    private void BeginStop(LifecycleIssue reason)
    {
        authorized = false;
        phaseStart = shutdownStart ??= clock.GetTimestamp();
        current = new(LifecycleState.Stopping, reason, current.Attempts);
        Arm(ShutdownLimit);
        readiness?.Stop();
        _ = Notifications.Stop();
        CancelOutstanding();
        TryDrain();
    }

    private void CancelOutstanding()
    {
        if (lifetime is not null)
        {
            cancelling = true;
            // Signals synchronously, but executes any foreign callbacks off the controlling path.
            _ = ObserveCallbacksAsync(lifetime.CancelAsync());
        }
    }

    private async Task ObserveCallbacksAsync(Task callbacks)
    {
        var failed = false;
        try
        {
            await callbacks;
        }
        catch (Exception)
        {
            failed = true;
        }

        lock (gate)
        {
            if (failed)
            {
                stopFailure = LifecycleIssue.Unclassified;
            }

            cancelling = false;
            TryDrain();
        }
    }

    private async Task EvaluateAsync(CancellationToken token, Func<CancellationToken, Task>? waitForHost, string? release)
    {
        var checks = new OfficePrerequisites(source, () => CheckBudget(true), () => CheckBudget(false), release, clock);
        LifecycleIssue issue;
        try
        {
            // The dispatcher handshake is part of the one overall startup budget, never a retry.
            if (waitForHost is not null)
            {
                CheckBudget(false);
                await waitForHost(token);
            }

            for (var attempt = 1; ; attempt++)
            {
                lock (gate)
                {
                    ObserveTime();
                    token.ThrowIfCancellationRequested();
                    current = new(LifecycleState.Starting, LifecycleIssue.None, attempt);
                }

                issue = await checks.EvaluateAsync(token);
                if (issue == LifecycleIssue.TemporarilyUnavailable && checks.Https?.ValidAt(clock.GetUtcNow()) != true)
                {
                    issue = LifecycleIssue.HttpsCertificate;
                }

                if (issue != LifecycleIssue.TemporarilyUnavailable)
                {
                    break;
                }

                lock (gate)
                {
                    ObserveTime();
                    token.ThrowIfCancellationRequested();
                    if (attempt > RetrySeconds.Length)
                    {
                        issue = LifecycleIssue.RetryExhausted;
                        break;
                    }

                    current = new(LifecycleState.WaitingForDependency, issue, attempt);
                    checkStart = null;
                    ObserveTime(rearm: true);
                    token.ThrowIfCancellationRequested();
                }

                await Task.Delay(TimeSpan.FromSeconds(RetrySeconds[attempt - 1]), clock, token);
            }
        }
        catch (OperationCanceledException error) when (token.IsCancellationRequested && error.CancellationToken == token)
        {
            issue = LifecycleIssue.Cancelled;
        }
        catch (Exception)
        {
            issue = LifecycleIssue.Unclassified;
        }

        lock (gate)
        {
            ObserveTime();
            evaluating = false;
            if (current.State is LifecycleState.Starting or LifecycleState.WaitingForDependency)
            {
                if (issue == LifecycleIssue.None)
                {
                    https = checks.Https;
                    if (https?.ValidAt(clock.GetUtcNow()) != true)
                    {
                        issue = LifecycleIssue.HttpsCertificate;
                    }
                    else
                    {
                        readiness = new(gate, clock, reader, checks.ContinuingPolicy(limits), https, TryDrain, incidents);
                        if (revoked)
                        {
                            readiness.Revoke();
                        }
                    }
                }

                Finish(issue);
            }
            // A throwing callback is an unexpected failure even if a late read also rejected a gate.
            else if (stopFailure == LifecycleIssue.None && issue is not (LifecycleIssue.None or LifecycleIssue.Cancelled))
            {
                stopFailure = issue;
            }

            TryDrain();
        }

        void CheckBudget(bool next)
        {
            lock (gate)
            {
                ObserveTime(beginCheck: next);
                token.ThrowIfCancellationRequested();
            }
        }
    }

    // Only one alarm per phase. A queued tick is just a wakeup: re-evaluate the CURRENT
    // budget using monotonic time, including at publication even if no tick has arrived.
    private void Arm(TimeSpan remaining)
    {
        watchdog ??= clock.CreateTimer(_ =>
        {
            lock (gate)
            {
                ObserveTime(rearm: true);
            }
        }, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        watchdog.Change(TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds)), Timeout.InfiniteTimeSpan);
    }

    private void ObserveTime(bool beginCheck = false, bool rearm = false)
    {
        var now = clock.GetTimestamp();
        if (current.State == LifecycleState.Stopping)
        {
            var left = ShutdownLimit - clock.GetElapsedTime(phaseStart, now);
            if (left <= TimeSpan.Zero)
            {
                Finish(LifecycleIssue.ShutdownIncomplete);
            }
            else if (rearm)
            {
                Arm(left);
            }
        }
        else if (current.State is LifecycleState.Starting or LifecycleState.WaitingForDependency)
        {
            var total = StartupLimit - clock.GetElapsedTime(phaseStart, now);
            var check = checkStart is long start ? CheckLimit - clock.GetElapsedTime(start, now) : total;
            if (total <= TimeSpan.Zero || check <= TimeSpan.Zero)
            {
                Finish(total <= TimeSpan.Zero ? LifecycleIssue.StartupTimeout : LifecycleIssue.CheckTimeout);
                CancelOutstanding();
            }
            else if (control.IsCancellationRequested)
            {
                BeginStop(LifecycleIssue.Cancelled);
            }
            else if (beginCheck)
            {
                checkStart = now;
                Arm(total < CheckLimit ? total : CheckLimit);
            }
            else if (rearm)
            {
                Arm(total < check ? total : check);
            }
        }
    }

    private void TryDrain()
    {
        if (evaluating || cancelling || admitted != 0 || authorized || readiness?.Busy == true)
        {
            return;
        }

        if (current.State == LifecycleState.Stopping)
        {
            ObserveTime();
            if (current.State == LifecycleState.Stopping)
            {
                Finish(readiness?.CallbackFailed == true ? LifecycleIssue.Unclassified
                    : stopFailure == LifecycleIssue.None ? current.Issue : stopFailure);
            }
        }

        lifetime?.Dispose();
        lifetime = null;
        if (current.State != LifecycleState.PrerequisitesSatisfied)
        {
            _ = CompleteOwnershipAsync();
        }
    }

    private async Task CompleteOwnershipAsync()
    {
        // Stop coordination never joins delivery. The existing ownership barrier
        // still retains the independent run resources through callbacks and late faults.
        await Notifications.Stop().ConfigureAwait(false);
        drained.TrySetResult();
    }

    private void Finish(LifecycleIssue issue)
    {
        registration.Unregister();
        registration = default;
        control = default;
        watchdog?.Dispose();
        watchdog = null;
        var state = issue switch
        {
            LifecycleIssue.None => LifecycleState.PrerequisitesSatisfied,
            LifecycleIssue.Cancelled or LifecycleIssue.StopRequested => LifecycleState.Stopped,
            LifecycleIssue.RetryExhausted or LifecycleIssue.Unclassified or LifecycleIssue.CheckTimeout
                or LifecycleIssue.StartupTimeout or LifecycleIssue.ShutdownIncomplete => LifecycleState.Failed,
            _ => LifecycleState.Blocked,
        };
        current = new(state, issue, current.Attempts);
        if (state is LifecycleState.Failed or LifecycleState.Blocked)
        {
            incidents.LifecycleFailure(clock.GetUtcNow());
        }

        startup.TrySetResult(current);
        if (state != LifecycleState.PrerequisitesSatisfied)
        {
            shutdown.TrySetResult(current);
        }
    }
}
