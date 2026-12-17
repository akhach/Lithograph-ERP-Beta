namespace Lithograph.Infrastructure;

internal enum IncidentTransition { Opened, Escalated, Recovered, Recurred }
internal sealed record IncidentNotice(IncidentTransition Transition, OfficeIncident Occurrence);

internal interface IOfficeNotificationSink
{
    ValueTask<bool> DeliverAsync(IncidentNotice notice, CancellationToken cancellationToken);
}

// Best effort only. The delivery worker never takes the lifecycle lock, calls back into
// the ledger or owns a readiness decision. No provider is registered in the application.
internal sealed class OfficeNotifications(IOfficeNotificationSink? sink)
{
    internal const int Capacity = 32;
    private readonly Lock gate = new();
    private readonly Queue<IncidentNotice> pending = new(Capacity);
    private CancellationTokenSource? active;
    private Task worker = Task.CompletedTask;
    private Task? cleanup;
    private long delivered;
    private long failed;
    private long dropped;

    internal (long Delivered, long Failed, long Dropped, int Pending) Counts
    {
        get
        {
            lock (gate)
            {
                return (delivered, failed, dropped, pending.Count);
            }
        }
    }

    internal Task Idle
    {
        get
        {
            lock (gate)
            {
                return worker;
            }
        }
    }

    internal void Post(IncidentNotice notice)
    {
        lock (gate)
        {
            if (sink is null || cleanup is not null || pending.Count == Capacity)
            {
                dropped++;
                return;
            }

            pending.Enqueue(notice);
            if (worker.IsCompleted)
            {
                // Don't propagate request context, identity or ambient logging scopes.
                using var flow = ExecutionContext.SuppressFlow();
                worker = Task.Run(DeliverAsync);
            }
        }
    }

    private async Task DeliverAsync()
    {
        while (true)
        {
            IncidentNotice notice;
            CancellationTokenSource delivery;
            lock (gate)
            {
                if (pending.Count == 0)
                {
                    worker = Task.CompletedTask;
                    return;
                }

                notice = pending.Dequeue();
                // Registrations belong to this invocation, not to the lifetime of
                // the run. A completed provider cannot accumulate stop callbacks.
                delivery = active = new();
            }

            var accepted = false;
            try
            {
                accepted = await sink!.DeliverAsync(notice, delivery.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Includes cancellation and late faults. Never forward a provider's text.
            }

            lock (gate)
            {
                if (cleanup is null)
                {
                    delivery.Dispose();
                }

                active = null;
                if (accepted)
                {
                    delivered++;
                }
                else
                {
                    failed++;
                }
            }
        }
    }

    // Ownership only, never a second graceful shutdown wait.
    internal Task Stop()
    {
        lock (gate)
        {
            if (cleanup is null)
            {
                dropped += pending.Count;
                pending.Clear();
                cleanup = active is null ? worker : ReleaseAsync(worker, active);
            }

            return cleanup;
        }
    }

    private static async Task ReleaseAsync(Task completion, CancellationTokenSource stopping)
    {
        await Task.WhenAll(completion, stopping.CancelAsync()).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        stopping.Dispose();
    }
}
