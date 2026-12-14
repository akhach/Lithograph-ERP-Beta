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
    Cancelled,
    StopRequested,
    Unclassified,
}

internal readonly record struct LifecycleOutcome(LifecycleState State, LifecycleIssue Issue, int Attempts);

// Single use, deliberately not an IHostedService. Success describes checks only, never business readiness.
internal sealed class OfficeLifecycle(IOfficeStartupChecks source, TimeProvider clock)
{
    private static readonly int[] RetrySeconds = [5, 10, 20, 30];
    private readonly Lock gate = new();
    private readonly TaskCompletionSource<LifecycleOutcome> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private LifecycleOutcome current;
    private CancellationTokenSource? stopping;
    private Task callbacks = Task.CompletedTask;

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
    internal Task<LifecycleOutcome> StartAsync(CancellationToken cancellationToken)
    {
        lock (gate)
        {
            if (current.State != LifecycleState.NotStarted)
            {
                return ResultUnderLock();
            }

            stopping = new CancellationTokenSource();
            current = new(LifecycleState.Starting, LifecycleIssue.None, 0);
        }

        return RunAsync(stopping, cancellationToken);
    }

    internal Task<LifecycleOutcome> StopAsync()
    {
        lock (gate)
        {
            if (current.State is LifecycleState.NotStarted or LifecycleState.PrerequisitesSatisfied)
            {
                current = new(LifecycleState.Stopped, LifecycleIssue.StopRequested, current.Attempts);
            }
            else
            {
                SignalUnderLock(LifecycleIssue.StopRequested);
            }

            return ResultUnderLock();
        }
    }

    private void SignalUnderLock(LifecycleIssue reason)
    {
        if (current.State is LifecycleState.Starting or LifecycleState.WaitingForDependency)
        {
            current = new(LifecycleState.Stopping, reason, current.Attempts);
            // Signal immediately but never run dependency callbacks under the state lock.
            callbacks = stopping!.CancelAsync();
        }
    }

    private Task<LifecycleOutcome> ResultUnderLock() =>
        current.State is LifecycleState.Starting or LifecycleState.WaitingForDependency or LifecycleState.Stopping
            ? completion.Task : Task.FromResult(current);

    private async Task<LifecycleOutcome> RunAsync(CancellationTokenSource stop, CancellationToken control)
    {
        using var lifetime = stop;
        using var registration = control.Register(() =>
        {
            lock (gate)
            {
                SignalUnderLock(LifecycleIssue.Cancelled);
            }
        });
        var token = stop.Token;
        var checks = new OfficePrerequisites(source);
        LifecycleIssue issue;
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                lock (gate)
                {
                    ObserveCancellation();
                    token.ThrowIfCancellationRequested();
                    current = new(LifecycleState.Starting, LifecycleIssue.None, attempt);
                }

                issue = await checks.EvaluateAsync(token);
                if (issue != LifecycleIssue.TemporarilyUnavailable)
                {
                    break;
                }

                lock (gate)
                {
                    ObserveCancellation();
                    token.ThrowIfCancellationRequested();
                    if (attempt > RetrySeconds.Length)
                    {
                        issue = LifecycleIssue.RetryExhausted;
                        break;
                    }

                    current = new(LifecycleState.WaitingForDependency, issue, attempt);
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
            ObserveCancellation();
            if (current.State != LifecycleState.Stopping)
            {
                return Finish(issue);
            }
        }

        // A stop joins the active read and its cancellation callbacks, even when the read
        // ignored cancellation and eventually returned success. Preserve genuine failures.
        try
        {
            await callbacks;
        }
        catch (Exception)
        {
            issue = LifecycleIssue.Unclassified;
        }

        lock (gate)
        {
            return Finish(issue is LifecycleIssue.None or LifecycleIssue.Cancelled ? current.Issue : issue);
        }

        // At each transition the controlling token may still be signalling other callbacks before ours.
        void ObserveCancellation()
        {
            if (control.IsCancellationRequested)
            {
                SignalUnderLock(LifecycleIssue.Cancelled);
            }
        }
    }

    private LifecycleOutcome Finish(LifecycleIssue issue)
    {
        var state = issue switch
        {
            LifecycleIssue.None => LifecycleState.PrerequisitesSatisfied,
            LifecycleIssue.Cancelled or LifecycleIssue.StopRequested => LifecycleState.Stopped,
            LifecycleIssue.RetryExhausted or LifecycleIssue.Unclassified => LifecycleState.Failed,
            _ => LifecycleState.Blocked,
        };
        current = new(state, issue, current.Attempts);
        completion.SetResult(current);
        return current;
    }
}
