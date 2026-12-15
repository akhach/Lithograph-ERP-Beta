using Lithograph.Infrastructure;
using Microsoft.AspNetCore.Builder;
using static Lithograph.UnitTests.OfficeLifecycleScenario;

namespace Lithograph.UnitTests;

public sealed class OfficeCoordinationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static Task Guard(Task task) => task.WaitAsync(TimeSpan.FromSeconds(5), Token);
    private static Task<T> Guard<T>(Task<T> task) => task.WaitAsync(TimeSpan.FromSeconds(5), Token);

    [Fact]
    public async Task EveryStageGetsAFreshLimitButLateSuccessCannotBeatADelayedTick()
    {
        var valid = new OfficeLifecycleScenario();
        valid.OnRead = _ => valid.Clock.Advance(9);
        Assert.Equal(LifecycleState.PrerequisitesSatisfied, (await Guard(valid.Lifecycle.StartAsync(Token))).State);
        Assert.Equal(12, valid.Trace.Count);
        Assert.True(valid.Clock.Watchdog.Disposed);

        foreach (var stage in valid.Trace)
        {
            var s = new OfficeLifecycleScenario();
            s.OnRead = name => s.Clock.Advance(name == stage ? 10 : 9);
            var outcome = await Guard(s.Lifecycle.StartAsync(Token));
            Assert.Equal(new LifecycleOutcome(LifecycleState.Failed, LifecycleIssue.CheckTimeout, 1), outcome);
            await Guard(s.Lifecycle.Drained);
            Assert.Equal(stage, s.Trace[^1]);
            Assert.Empty(s.Clock.Delays);
            Assert.False(s.Lifecycle.AuthorizeOrdinaryWork());
            Assert.Null(s.Lifecycle.TryAdmit());
        }
    }

    [Fact]
    public async Task StorageInspectionsShareOneBudget()
    {
        var s = new OfficeLifecycleScenario();
        var reads = 0;
        s.Storage = path =>
        {
            reads++;
            s.Clock.Advance(5);
            return OfficeStorageTests.Direct(path);
        };
        Assert.Equal(LifecycleIssue.CheckTimeout, (await Guard(s.Lifecycle.StartAsync(Token))).Issue);
        await Guard(s.Lifecycle.Drained);
        Assert.Equal(2, reads);
        Assert.Equal("storage", s.Trace[^1]);
    }

    [Theory]
    [InlineData("active")]
    [InlineData("waiting")]
    [InlineData("boundary")]
    public async Task OneOverallBudgetAcrossChecksWaitsAndJoinedStarts(string expiry)
    {
        var release = new TaskCompletionSource<DependencyAvailability>(TaskCreationOptions.RunContinuationsAsynchronously);
        var s = new OfficeLifecycleScenario();
        // Three attempts of 5 x 8 + 5 seconds plus 5 + 10 + 20 seconds waiting = 170 seconds.
        s.OnRead = stage => s.Clock.Advance(stage == "https" ? 5 : 8);
        s.Availability = _ => ValueTask.FromResult(DependencyAvailability.DatabaseStarting);
        var start = s.Lifecycle.StartAsync(Token);
        try
        {
            (await s.Clock.NextAsync()).Fire();
            (await s.Clock.NextAsync()).Fire();
            var third = await s.Clock.NextAsync();
            Assert.Equal(TimeSpan.FromSeconds(30), s.Clock.Watchdog.Due);
            Assert.Same(start, s.Lifecycle.StartAsync(Token));
            if (expiry == "boundary")
            {
                // A delayed retry tick arrives exactly at 180, ahead of the watchdog.
                s.Clock.Advance(10);
                third.Fire();
            }
            else if (expiry == "waiting")
            {
                s.Clock.Advance(30);
                s.Clock.Watchdog.Tick();
            }
            else
            {
                s.OnRead = stage => s.Clock.Advance(stage == "environment" ? 9 : 0);
                s.Availability = _ => new(release.Task);
                third.Fire();
                await s.PendingAsync();
                Assert.Equal(TimeSpan.FromSeconds(1), s.Clock.Watchdog.Due);
                s.Clock.Advance(1);
                s.Clock.Watchdog.Tick();
            }

            var result = await Guard(start);
            Assert.Equal(new LifecycleOutcome(LifecycleState.Failed, LifecycleIssue.StartupTimeout, expiry == "active" ? 4 : 3), result);
            Assert.Equal(result, await s.Lifecycle.StopAsync());
            Assert.Equal(result, await s.Lifecycle.StartAsync(Token));
            Assert.False(s.Lifecycle.AuthorizeOrdinaryWork());
        }
        finally
        {
            release.TrySetResult(DependencyAvailability.TemporaryConnectivityLoss);
            await Guard(s.Lifecycle.Drained);
        }

        Assert.Equal(expiry == "active" ? 24 : 18, s.Trace.Count);
        Assert.Equal(3, s.Clock.Delays.Count);
        Assert.True(s.Clock.Watchdog.Disposed);
    }

    [Theory]
    [InlineData("success")]
    [InlineData("temporary")]
    [InlineData("fault")]
    public async Task TimeoutOwnsIgnoredReadUntilLateResultWithoutReplacement(string late)
    {
        var release = new TaskCompletionSource<DependencyAvailability>(TaskCreationOptions.RunContinuationsAsynchronously);
        var s = new OfficeLifecycleScenario();
        CancellationToken read = default;
        s.Availability = token =>
        {
            read = token;
            return new(release.Task);
        };
        var start = s.Lifecycle.StartAsync(Token);
        await s.PendingAsync();
        try
        {
            Assert.Equal(TimeSpan.FromSeconds(10), s.Clock.Watchdog.Due);
            s.Clock.Advance(9);
            s.Clock.Watchdog.Tick();
            Assert.False(start.IsCompleted);
            Assert.Equal(TimeSpan.FromSeconds(1), s.Clock.Watchdog.Due);
            s.Clock.Advance(1);
            if (late == "success")
            {
                // The already expired deadline wins even when Stop gets the lock before the tick.
                Assert.Equal(LifecycleIssue.CheckTimeout, (await Guard(s.Lifecycle.StopAsync())).Issue);
            }

            s.Clock.Watchdog.Tick();
            var result = await Guard(start);
            Assert.Equal(new LifecycleOutcome(LifecycleState.Failed, LifecycleIssue.CheckTimeout, 1), result);
            Assert.True(read.IsCancellationRequested);
            Assert.False(s.Lifecycle.Drained.IsCompleted);
            Assert.Equal(result, await s.Lifecycle.StartAsync(Token));
            Assert.Equal(result, await s.Lifecycle.StopAsync());
        }
        finally
        {
            if (late == "fault")
            {
                release.SetException(new InvalidOperationException(Connection));
            }
            else
            {
                release.SetResult(late == "success" ? DependencyAvailability.Available : DependencyAvailability.DatabaseStarting);
            }

            await Guard(s.Lifecycle.Drained);
        }

        s.Clock.Watchdog.Tick();
        Assert.Equal(await start, s.Lifecycle.Current);
        Assert.DoesNotContain(Sentinel, s.Lifecycle.Current.ToString(), StringComparison.Ordinal);
        Assert.Single(s.Trace, name => name == "availability");
        Assert.Equal("availability", s.Trace[^1]);
        Assert.Empty(s.Clock.Delays);
        Assert.False(s.Lifecycle.AuthorizeOrdinaryWork());
    }

    [Fact]
    public async Task BlockBeforeReturningFromSynchronousReadCannotHoldSupervisor()
    {
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var s = new OfficeLifecycleScenario
        {
            OnRead = _ =>
            {
                entered.TrySetResult();
                if (!release.Wait(TimeSpan.FromSeconds(10), Token))
                {
                    throw new TimeoutException();
                }
            },
        };
        var start = s.Lifecycle.StartAsync(Token);
        try
        {
            await Guard(entered.Task);
            s.Clock.Advance(10);
            s.Clock.Watchdog.Tick();
            Assert.Equal(LifecycleIssue.CheckTimeout, (await Guard(start)).Issue);
            Assert.False(s.Lifecycle.Drained.IsCompleted);
        }
        finally
        {
            release.Set();
            await Guard(s.Lifecycle.Drained);
        }

        Assert.Equal(["environment"], s.Trace);
    }

    [Fact]
    public async Task BlockingCallbackAndReadShareOneShutdownBudgetWithAllCallers()
    {
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var read = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var s = new OfficeLifecycleScenario
        {
            Gates = token =>
            {
                token.Register(() =>
                {
                    entered.SetResult();
                    release.Wait(TimeSpan.FromSeconds(10), Token);
                    throw new InvalidOperationException(Sentinel);
                });
                return new(read.Task);
            },
        };
        var start = s.Lifecycle.StartAsync(Token);
        await s.PendingAsync();
        try
        {
            var stop = s.Lifecycle.StopAsync();
            await Guard(entered.Task);
            Assert.Equal(TimeSpan.FromSeconds(30), s.Clock.Watchdog.Due);
            s.Clock.Advance(29);
            read.SetResult(true);
            var again = s.Lifecycle.StopAsync();
            var joined = s.Lifecycle.StartAsync(Token);
            s.Clock.Watchdog.Tick();
            Assert.Equal(TimeSpan.FromSeconds(1), s.Clock.Watchdog.Due);
            Assert.False(again.IsCompleted);
            s.Clock.Advance(1);
            s.Clock.Watchdog.Tick();
            var results = await Guard(Task.WhenAll(start, stop, again, joined));
            Assert.All(results, r => Assert.Equal(new LifecycleOutcome(LifecycleState.Failed, LifecycleIssue.ShutdownIncomplete, 1), r));
            Assert.False(s.Lifecycle.Drained.IsCompleted);
        }
        finally
        {
            release.Set();
            read.TrySetResult(true);
            await Guard(s.Lifecycle.Drained);
        }

        Assert.Equal(await start, await s.Lifecycle.StopAsync());
        Assert.True(s.Clock.Watchdog.Disposed);
    }

    [Fact]
    public async Task DelayedCancellationTickCannotTurnAnUnfinishedStopIntoSuccess()
    {
        using var control = new CancellationTokenSource();
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var s = new OfficeLifecycleScenario { Gates = _ => new(release.Task) };
        var start = s.Lifecycle.StartAsync(control.Token);
        try
        {
            await s.PendingAsync();
            await control.CancelAsync();
            Assert.Equal(LifecycleIssue.Cancelled, s.Lifecycle.Current.Issue);
            s.Clock.Advance(29);
            var joined = s.Lifecycle.StopAsync();
            Assert.False(joined.IsCompleted);
            s.Clock.Advance(1);
            var late = s.Lifecycle.StartAsync(Token);
            var results = await Guard(Task.WhenAll(start, joined, late));
            Assert.All(results, r => Assert.Equal(new LifecycleOutcome(LifecycleState.Failed, LifecycleIssue.ShutdownIncomplete, 1), r));
            Assert.False(s.Lifecycle.Drained.IsCompleted);
        }
        finally
        {
            release.SetResult(true);
            await Guard(s.Lifecycle.Drained);
        }

        s.Clock.Watchdog.Tick();
        Assert.Equal(await start, s.Lifecycle.Current);
        Assert.False(s.Lifecycle.AuthorizeOrdinaryWork());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StopPreservesGateFailureAndCallbackFaultTakesPrecedence(bool throwOnCancel)
    {
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var s = new OfficeLifecycleScenario
        {
            Gates = token =>
            {
                token.Register(() =>
                {
                    release.SetResult(false);
                    if (throwOnCancel)
                    {
                        throw new InvalidOperationException(Sentinel);
                    }
                });
                return new(release.Task);
            },
        };
        var start = s.Lifecycle.StartAsync(Token);
        await s.PendingAsync();
        var result = await Guard(s.Lifecycle.StopAsync());
        Assert.Equal(throwOnCancel
            ? new LifecycleOutcome(LifecycleState.Failed, LifecycleIssue.Unclassified, 1)
            : new LifecycleOutcome(LifecycleState.Blocked, LifecycleIssue.DeploymentGates, 1), result);
        Assert.Equal(result, await start);
        Assert.Equal(result, await s.Lifecycle.StopAsync());
        Assert.DoesNotContain(Sentinel, result.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AuthorizationIsSeparateAndCannotEnableRealOfficeConstruction()
    {
        var s = new OfficeLifecycleScenario();
        Assert.False(s.Lifecycle.AuthorizeOrdinaryWork());
        Assert.Null(s.Lifecycle.TryAdmit());
        Assert.Equal(LifecycleState.PrerequisitesSatisfied, (await Guard(s.Lifecycle.StartAsync(Token))).State);
        Assert.Null(s.Lifecycle.TryAdmit());
        await Guard(s.Lifecycle.PollAsync());
        Assert.Null(s.Lifecycle.TryAdmit());
        Assert.True(s.Lifecycle.AuthorizeOrdinaryWork());
        using (var lease = s.Lifecycle.TryAdmit())
        {
            Assert.NotNull(lease);
            var builder = WebApplication.CreateEmptyBuilder(new() { EnvironmentName = "Office" });
            builder.Configuration["environment"] = "Office";
            var before = builder.Services.ToArray();
            var error = Assert.Throws<InvalidOperationException>(() => Program.BuildApplication(builder));
            Assert.Equal(OfficeEnvironment.Unavailable, error.Message);
            Assert.Equal(before, builder.Services.ToArray());
            Assert.False(builder.Services.IsReadOnly);
        }

        Assert.Equal(LifecycleState.Stopped, (await Guard(s.Lifecycle.StopAsync())).State);
        Assert.Null(s.Lifecycle.TryAdmit());
        Assert.False(s.Lifecycle.AuthorizeOrdinaryWork());
    }

    [Fact]
    public async Task UnsafePrerequisitesCannotReachLaterGatesOrAdmitWork()
    {
        await Reject(s => s.Storage = _ => null, "storage");
        await Reject(s => s.ReleaseValid = false, "release");
        await Reject(s => s.Artwork = IdentityRead.Failed, "artwork");
        await Reject(s => s.Initialization = _ => default, "initialization");
        await Reject(s => s.Gates = _ => ValueTask.FromResult(false), "gates");

        static async Task Reject(Action<OfficeLifecycleScenario> invalidate, string last)
        {
            var s = new OfficeLifecycleScenario();
            invalidate(s);
            Assert.Equal(LifecycleState.Blocked, (await Guard(s.Lifecycle.StartAsync(Token))).State);
            Assert.Equal(last, s.Trace[^1]);
            Assert.False(s.Lifecycle.AuthorizeOrdinaryWork());
            Assert.Null(s.Lifecycle.TryAdmit());
        }
    }

    [Fact]
    public async Task AdmissionAndStopLinearizeAndRepeatedReleaseCannotHideExistingWork()
    {
        var s = new OfficeLifecycleScenario();
        await Guard(s.Lifecycle.StartAsync(Token));
        await Guard(s.Lifecycle.PollAsync());
        Assert.True(s.Lifecycle.AuthorizeOrdinaryWork());
        using var first = s.Lifecycle.TryAdmit();
        using var second = s.Lifecycle.TryAdmit();
        Assert.NotNull(first);
        Assert.NotNull(second);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var signal = first.Stopping.Register(() => closed.SetResult());
        var race = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var admission = Task.Run(async () => { await race.Task; return s.Lifecycle.TryAdmit(); }, Token);
        var stopping = Task.Run(async () => { await race.Task; return await s.Lifecycle.StopAsync(); }, Token);
        race.SetResult();
        using var contender = await Guard(admission);
        await Guard(closed.Task);
        Assert.Null(s.Lifecycle.TryAdmit());
        Assert.False(s.Lifecycle.AuthorizeOrdinaryWork());
        first.Dispose();
        first.Dispose();
        s.Clock.Advance(29);
        Assert.False(stopping.IsCompleted);
        second.Dispose();
        if (contender is not null)
        {
            Assert.True(contender.Stopping.IsCancellationRequested);
            Assert.False(stopping.IsCompleted);
            contender.Dispose();
        }

        Assert.Equal(new LifecycleOutcome(LifecycleState.Stopped, LifecycleIssue.StopRequested, 1), await Guard(stopping));
        Assert.Null(s.Lifecycle.TryAdmit());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UncertainSubmissionIsNotReplayedEvenIfReleaseBeatsTheShutdownTick(bool delayedTick)
    {
        var s = new OfficeLifecycleScenario();
        await Guard(s.Lifecycle.StartAsync(Token));
        await Guard(s.Lifecycle.PollAsync());
        Assert.True(s.Lifecycle.AuthorizeOrdinaryWork());
        var response = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var submissions = 0;
        async Task SubmitAsync()
        {
            using var lease = s.Lifecycle.TryAdmit();
            Assert.NotNull(lease);
            submissions++;
            await response.Task;
        }

        var operation = SubmitAsync();
        var stop = s.Lifecycle.StopAsync();
        try
        {
            s.Clock.Advance(30);
            if (!delayedTick)
            {
                s.Clock.Watchdog.Tick();
                Assert.Equal(LifecycleIssue.ShutdownIncomplete, (await Guard(stop)).Issue);
                Assert.False(s.Lifecycle.Drained.IsCompleted);
            }
        }
        finally
        {
            response.SetException(new IOException(Sentinel));
            await Assert.ThrowsAsync<IOException>(() => Guard(operation));
        }

        var outcome = await Guard(stop);
        Assert.Equal(new LifecycleOutcome(LifecycleState.Failed, LifecycleIssue.ShutdownIncomplete, 1), outcome);
        Assert.Equal(outcome, await s.Lifecycle.StartAsync(Token));
        Assert.Equal(outcome, await s.Lifecycle.StopAsync());
        Assert.DoesNotContain(Sentinel, outcome.ToString(), StringComparison.Ordinal);
        Assert.False(s.Lifecycle.AuthorizeOrdinaryWork());
        Assert.Null(s.Lifecycle.TryAdmit());
        Assert.Equal(1, submissions);
        await Guard(s.Lifecycle.Drained);
    }
}
