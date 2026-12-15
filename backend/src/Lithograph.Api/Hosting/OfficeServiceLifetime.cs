using Lithograph.Infrastructure;

namespace Lithograph.Api.Hosting;

// Decorates, never implements, the native dispatcher. The only owner of ERP lifecycle
// transitions and deadlines is the D3c.1 run. Resources must be independent of host DI.
internal sealed class OfficeServiceLifetime : IHostLifetime, IDisposable
{
    private readonly Lock gate = new();
    private readonly ServiceDispatcher dispatcher;
    private readonly DispatcherNotifications notifications;
    private readonly OfficeServiceRun run;
    private readonly string release;
    private readonly Func<bool> selectionIntact;
    private readonly CancellationTokenRegistration stopping;
    private readonly TaskCompletionSource dispatcherReleased = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? start;
    private Task? handshake;
    private Task<OfficeServiceRun.Result>? stop;
    private Task<bool>? finish;
    private int failed;

    internal OfficeServiceLifetime(ServiceDispatcher dispatcher, DispatcherNotifications application,
        OfficeServiceRun run, IAsyncDisposable resources, string release, Func<bool> selectionIntact)
    {
        this.dispatcher = dispatcher;
        notifications = application;
        this.run = run;
        this.release = release;
        this.selectionIntact = selectionIntact;
        Released = ReleaseAfterDrainAsync(resources);
        stopping = application.ApplicationStopping.UnsafeRegister(_ => BeginStop(), null);
    }

    internal Task<bool> Released { get; }
    internal Task DispatcherReleased => dispatcherReleased.Task;
    internal bool Failed => Volatile.Read(ref failed) != 0;

    public Task WaitForStartAsync(CancellationToken cancellationToken)
    {
        lock (gate)
        {
            if (stop is not null)
            {
                return Task.FromCanceled(new CancellationToken(true));
            }

            return start ??= StartAsync(cancellationToken);
        }
    }

    private async Task StartAsync(CancellationToken token)
    {
        if (!selectionIntact())
        {
            Fail();
            _ = BeginStop();
            throw new InvalidOperationException("Service selection changed.");
        }

        // Generic Host awaits this boundary before resolving hosted services or running ValidateOnStart.
        var result = await run.StartAsync(HandshakeAsync, release, token);
        if (result.Failed || (result.Satisfied && (handshake is null || !selectionIntact())))
        {
            Fail();
            _ = BeginStop();
            throw new InvalidOperationException($"Service startup refused: {result.Category}.");
        }

        if (!result.Satisfied)
        {
            throw new OperationCanceledException("Service startup stopped.", token);
        }
    }

    private Task HandshakeAsync(CancellationToken token)
    {
        lock (gate)
        {
            token.ThrowIfCancellationRequested();
            return handshake ??= Task.Run(async () =>
            {
                try
                {
                    await dispatcher.StartAsync(token);
                }
                catch (OperationCanceledException error) when (token.IsCancellationRequested && !error.CancellationToken.CanBeCanceled)
                {
                    // WindowsServiceLifetime cancels its start completion without preserving the token.
                    throw new OperationCanceledException(token);
                }
            });
        }
    }

    internal Task<OfficeServiceRun.Result> BeginStop()
    {
        lock (gate)
        {
            return stop ??= CoordinateAsync();
        }
    }

    private async Task<OfficeServiceRun.Result> CoordinateAsync()
    {
        var coordination = run.StopAsync(); // closes admission synchronously, including after startup
        dispatcher.LimitWait(PositiveRemaining());
        var result = await coordination;
        if (result.Failed)
        {
            Fail();
        }

        return result;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (!await Finish())
        {
            throw new InvalidOperationException("Service coordination failed.");
        }
    }

    private Task<bool> Finish()
    {
        lock (gate)
        {
            return finish ??= FinishAsync(BeginStop(), handshake);
        }
    }

    private async Task<bool> FinishAsync(Task<OfficeServiceRun.Result> coordination, Task? started)
    {
        await coordination;
        _ = Task.Run(() => JoinDispatcherAsync(started));
        if (started is not null)
        {
            var left = PositiveRemaining();
            try
            {
                // Microsoft checks cancellation on entry but the final dispatcher join is
                // uncancellable. Bound only our wait, and continue observing the real task.
                await DispatcherReleased.WaitAsync(left, run.Clock);
            }
            catch (TimeoutException)
            {
                Fail();
            }

            if (PositiveRemaining() == TimeSpan.Zero)
            {
                Fail();
            }
        }

        return !Failed;
    }

    private async Task JoinDispatcherAsync(Task? started)
    {
        try
        {
            if (started is not null)
            {
                // The evaluator observes handshake faults. Do not race native startup or
                // dispose the lifetime out from under a non-returning call.
                await started.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                // Changing ShutdownTimeout cannot interrupt an already captured OnStop wait.
                // Coordination (including failure signaling) is complete before we release it.
                notifications.ReleaseWait();
                dispatcher.LimitWait(TimeSpan.Zero);
                await dispatcher.JoinAsync();
            }
        }
        catch (Exception)
        {
            Fail();
        }
        finally
        {
            try
            {
                (dispatcher.Lifetime as IDisposable)?.Dispose();
            }
            catch (Exception)
            {
                Fail();
            }
            finally
            {
                notifications.ReleaseRegistration();
                dispatcherReleased.TrySetResult();
            }
        }
    }

    private TimeSpan PositiveRemaining()
    {
        var left = run.RemainingShutdown;
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    private void Fail()
    {
        if (Interlocked.Exchange(ref failed, 1) == 0)
        {
            dispatcher.SignalFailure();
        }
    }

    private async Task<bool> ReleaseAfterDrainAsync(IAsyncDisposable resources)
    {
        await run.Drained.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try
        {
            await resources.DisposeAsync();
            return true;
        }
        catch (Exception)
        {
            // Late cleanup cannot retroactively change a published result or expose an exception.
            return false;
        }
    }

    public void Dispose()
    {
        stopping.Unregister();
        _ = Finish(); // RunAsync can dispose without StopAsync on startup failure.
    }
}
