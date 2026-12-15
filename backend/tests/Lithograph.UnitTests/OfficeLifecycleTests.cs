using Lithograph.Infrastructure;
using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using static Lithograph.UnitTests.InstallationPairingTests;
using static Lithograph.UnitTests.OfficeLifecycleScenario;

namespace Lithograph.UnitTests;

public sealed class OfficeLifecycleTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly string[] Order =
    [
        "environment", "configuration", "https", "storage", "release", "availability",
        "database", "artwork", "schema", "initialization", "gates", "https-final",
    ];

    [Fact]
    public async Task OnlyReadOnlyPrerequisitesCompleteAndOfficeConstructionStillRefuses()
    {
        var scenario = new OfficeLifecycleScenario();
        var lifecycle = scenario.Lifecycle;
        Assert.Equal(LifecycleState.NotStarted, lifecycle.Current.State);
        var result = await lifecycle.StartAsync(Token);
        Assert.Equal(new LifecycleOutcome(LifecycleState.PrerequisitesSatisfied, LifecycleIssue.None, 1), result);
        Assert.Equal(result, await lifecycle.StartAsync(Token));
        Assert.Equal(Order, scenario.Trace);
        Assert.Empty(scenario.Clock.Delays);

        var builder = WebApplication.CreateEmptyBuilder(new() { EnvironmentName = "Office" });
        builder.Configuration["environment"] = "Office";
        builder.Configuration[DatabaseOptions.ConnectionStringKey] = Connection;
        builder.Configuration["Files:StoragePath"] = scenario.Target.ArtworkPath;
        builder.Configuration["Access:SynchronizeOnStartup"] = "true";
        var before = builder.Services.ToArray();
        var refusal = Assert.Throws<InvalidOperationException>(() => Program.BuildApplication(builder));
        Assert.Equal(OfficeEnvironment.Unavailable, refusal.Message);
        Assert.Equal(before, builder.Services.ToArray());
        Assert.False(builder.Services.IsReadOnly);

        var stopped = await lifecycle.StopAsync();
        Assert.Equal(new LifecycleOutcome(LifecycleState.Stopped, LifecycleIssue.StopRequested, 1), stopped);
        Assert.Equal(stopped, await lifecycle.StopAsync());
        Assert.Equal(stopped, await lifecycle.StartAsync(Token));
        Assert.Equal(Order, scenario.Trace);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task OnlyExplicitTemporaryResultsShareOneFiniteBudget(int temporaryFailures)
    {
        var calls = 0;
        var scenario = new OfficeLifecycleScenario
        {
            Availability = _ => ValueTask.FromResult(++calls > temporaryFailures
                ? DependencyAvailability.Available
                : calls % 2 == 1 ? DependencyAvailability.DatabaseStarting : DependencyAvailability.TemporaryConnectivityLoss),
        };
        var run = scenario.Lifecycle.StartAsync(Token);
        int[] delays = [5, 10, 20, 30];
        var retries = Math.Min(temporaryFailures, delays.Length);
        for (var i = 0; i < retries; i++)
        {
            var alarm = await scenario.Clock.NextAsync();
            Assert.Equal(new LifecycleOutcome(LifecycleState.WaitingForDependency, LifecycleIssue.TemporarilyUnavailable, i + 1),
                scenario.Lifecycle.Current);
            Assert.Equal(i + 1, calls);
            Assert.Equal(TimeSpan.FromSeconds(delays[i]), scenario.Clock.Delays[i]);
            alarm.Fire();
        }

        var outcome = await run.WaitAsync(TimeSpan.FromSeconds(5), Token);
        var exhausted = temporaryFailures == 5;
        Assert.Equal(exhausted ? LifecycleState.Failed : LifecycleState.PrerequisitesSatisfied, outcome.State);
        Assert.Equal(exhausted ? LifecycleIssue.RetryExhausted : LifecycleIssue.None, outcome.Issue);
        Assert.Equal(retries + 1, outcome.Attempts);
        Assert.Equal(outcome.Attempts, calls);
        Assert.Equal(retries, scenario.Clock.Delays.Count);
        var trace = Enumerable.Repeat(Order[..6], temporaryFailures).SelectMany(attempt => attempt);
        Assert.Equal(exhausted ? trace : trace.Concat(Order), scenario.Trace);
        if (exhausted)
        {
            Assert.Equal(outcome, await scenario.Lifecycle.StopAsync());
            Assert.Equal(outcome, await scenario.Lifecycle.StartAsync(Token));
            Assert.Equal(5, calls);
        }
    }

    [Fact]
    public async Task UnsafeConfigurationAndInvalidReleaseBlockBeforeAvailability()
    {
        await Reject(s => s.Selections = ["Testing", "Office"], LifecycleIssue.Environment, 1);
        await Reject(s => s.Selections = ["office"], LifecycleIssue.Environment, 1);
        await Reject(s => s.MissingConfiguration = true, LifecycleIssue.Configuration, 2);
        foreach (var text in new[] { "", "Unknown=" + Sentinel, Connection + ";Database=lithograph_beta_test",
                     Connection + ";Username=postgres", Connection + ";Host=other.invalid" })
        {
            await Reject(s => s.Target = s.Target with { ConnectionString = text }, LifecycleIssue.Configuration, 2);
        }

        await Reject(s => s.Target = s.Target with { ExpectedInstallation = default }, LifecycleIssue.InstallationIdentity, 2);
        await Reject(s => s.Storage = p => p == OfficeStorageTests.Artwork ? new DirectoryFacts.ConfirmedAbsent() : OfficeStorageTests.Direct(p),
            LifecycleIssue.UnsafeStorage, 4);
        await Reject(s => s.Storage = p => OfficeStorageTests.Direct(p) with { IsRedirected = p == @"E:\Persistent" },
            LifecycleIssue.UnsafeStorage, 4);
        await Reject(s => s.Target = s.Target with { ManifestSha256 = "" }, LifecycleIssue.InvalidRelease, 4);
        await Reject(s => s.ReleaseValid = false, LifecycleIssue.InvalidRelease, 5);
    }

    [Fact]
    public async Task AccessIdentityAndInitializationFailuresAreNotAvailabilityFailures()
    {
        await Reject(s => s.Availability = _ => ValueTask.FromResult(DependencyAvailability.InvalidCredentials),
            LifecycleIssue.InvalidCredentials, 6);
        await Reject(s => s.Availability = _ => ValueTask.FromResult(DependencyAvailability.PermissionDenied),
            LifecycleIssue.PermissionDenied, 6);
        foreach (var bad in new[] { default, IdentityRead.Unavailable, IdentityRead.Failed, IdentityRead.FromValues(A, B),
                     IdentityRead.FromValues(B), IdentityRead.FromValues(Sentinel) })
        {
            await Reject(s => s.Database = bad, LifecycleIssue.InstallationIdentity, 7);
            await Reject(s => s.Artwork = bad, LifecycleIssue.InstallationIdentity, 8);
        }

        await Reject(s => s.SchemaCompatible = false, LifecycleIssue.IncompatibleSchema, 9);
        await Reject(s => s.Initialization = _ => default, LifecycleIssue.Initialization, 10);
        await Reject(s => s.Gates = _ => ValueTask.FromResult(false), LifecycleIssue.DeploymentGates, 11);
    }

    [Fact]
    public async Task UnknownOutcomesExceptionsAndUnrelatedCancellationAreSanitizedTerminalFailures()
    {
        await Reject(s => s.Availability = _ => ValueTask.FromResult((DependencyAvailability)999), LifecycleIssue.Unclassified, 6);
        await Reject(s => s.Availability = _ => throw new TimeoutException(Connection), LifecycleIssue.Unclassified, 6);
        await Reject(s => s.Availability = token => throw new OperationCanceledException(Sentinel, token), LifecycleIssue.Unclassified, 6);
        await Reject(s => s.Gates = _ => ValueTask.FromException<bool>(new InvalidOperationException($"{Connection};{A}")),
            LifecycleIssue.Unclassified, 11);
    }

    private static async Task Reject(Action<OfficeLifecycleScenario> change, LifecycleIssue issue, int readCount)
    {
        var scenario = new OfficeLifecycleScenario();
        change(scenario);
        var outcome = await scenario.Lifecycle.StartAsync(Token).WaitAsync(TimeSpan.FromSeconds(5), Token);
        var state = issue == LifecycleIssue.Unclassified ? LifecycleState.Failed : LifecycleState.Blocked;
        Assert.Equal(new LifecycleOutcome(state, issue, 1), outcome);
        Assert.Equal(outcome, await scenario.Lifecycle.StopAsync());
        Assert.Equal(outcome, await scenario.Lifecycle.StartAsync(Token));
        Assert.Empty(scenario.Clock.Delays);
        Assert.Equal(Order[..readCount], scenario.Trace);
        foreach (var sensitive in new[] { Sentinel, Connection, A, B, Digest, OfficeStorageTests.Artwork })
        {
            Assert.DoesNotContain(sensitive, outcome.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(sensitive, scenario.Target.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task RetryRechecksEarlierGatesAndNeverSwitchesEvenToAnotherValidSelection()
    {
        await Changed(s => s.Selections = [], LifecycleIssue.Environment, 1);
        await Changed(s => s.Target = s.Target with { ConnectionString = Connection + ";Username=postgres" }, LifecycleIssue.Configuration, 2);
        await Changed(s => s.Target = s.Target with { ConnectionString = Connection + ";Port=2" }, LifecycleIssue.SelectionChanged, 2);
        await Changed(s => s.Target = s.Target with { ArtworkPath = @"E:\Persistent\Other" }, LifecycleIssue.SelectionChanged, 2);
        await Changed(s => s.Target = s.Target with { ManifestSha256 = new string('b', 64) }, LifecycleIssue.SelectionChanged, 2);
        await Changed(s => s.Target = s.Target with { ExpectedInstallation = IdentityRead.FromValues(B) }, LifecycleIssue.SelectionChanged, 2);
        await Changed(s => s.Boundaries = s.Boundaries with { Release = @"E:\NewRelease" }, LifecycleIssue.UnsafeStorage, 4);
        await Changed(s => s.Storage = _ => null, LifecycleIssue.UnsafeStorage, 4);
        await Changed(s => s.ReleaseValid = false, LifecycleIssue.InvalidRelease, 5);
        await Changed(s => s.Availability = _ => ValueTask.FromResult(DependencyAvailability.PermissionDenied), LifecycleIssue.PermissionDenied, 6);
        await Changed(s => s.Database = IdentityRead.Failed, LifecycleIssue.InstallationIdentity, 7);
    }

    private static async Task Changed(Action<OfficeLifecycleScenario> change, LifecycleIssue issue, int readCount)
    {
        var scenario = WaitingScenario();
        var run = scenario.Lifecycle.StartAsync(Token);
        var alarm = await scenario.Clock.NextAsync();
        scenario.Availability = _ => ValueTask.FromResult(DependencyAvailability.Available);
        change(scenario);
        alarm.Fire();
        Assert.Equal(new LifecycleOutcome(LifecycleState.Blocked, issue, 2), await run.WaitAsync(TimeSpan.FromSeconds(5), Token));
        Assert.Equal(Order[..6].Concat(Order[..readCount]), scenario.Trace);
        Assert.Equal([TimeSpan.FromSeconds(5)], scenario.Clock.Delays);
    }

    private static OfficeLifecycleScenario WaitingScenario() => new()
    {
        Availability = _ => ValueTask.FromResult(DependencyAvailability.DatabaseStarting),
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelOrStopBeforeStartNeverReadsAnything(bool explicitStop)
    {
        var scenario = new OfficeLifecycleScenario();
        if (explicitStop)
        {
            await scenario.Lifecycle.StopAsync();
        }

        var result = await scenario.Lifecycle.StartAsync(new CancellationToken(canceled: true));
        Assert.Equal(new LifecycleOutcome(LifecycleState.Stopped,
            explicitStop ? LifecycleIssue.StopRequested : LifecycleIssue.Cancelled, 0), result);
        Assert.Equal(result, await scenario.Lifecycle.StartAsync(Token));
        Assert.Empty(scenario.Trace);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelOrStopInterruptsRetryAndALateTickCannotRestart(bool explicitStop)
    {
        using var control = new CancellationTokenSource();
        var scenario = WaitingScenario();
        var run = scenario.Lifecycle.StartAsync(control.Token);
        var alarm = await scenario.Clock.NextAsync();
        var joined = scenario.Lifecycle.StartAsync(Token);
        if (explicitStop)
        {
            await scenario.Lifecycle.StopAsync().WaitAsync(TimeSpan.FromSeconds(5), Token);
        }
        else
        {
            await control.CancelAsync();
        }

        var result = await run.WaitAsync(TimeSpan.FromSeconds(5), Token);
        Assert.Equal(new LifecycleOutcome(LifecycleState.Stopped,
            explicitStop ? LifecycleIssue.StopRequested : LifecycleIssue.Cancelled, 1), result);
        Assert.Equal(result, await joined);
        alarm.Fire();
        Assert.Equal(result, await scenario.Lifecycle.StartAsync(Token));
        Assert.Equal(Order[..6], scenario.Trace);
        Assert.Single(scenario.Clock.Delays);
    }

    [Fact]
    public async Task CancellationAtTheRetryBoundaryWinsEvenBeforeOurCallbackRuns()
    {
        using var control = new CancellationTokenSource();
        var scenario = WaitingScenario();
        var run = scenario.Lifecycle.StartAsync(control.Token);
        var alarm = await scenario.Clock.NextAsync();
        // Cancellation callbacks run last-in-first-out. Fire while cancellation is already signalled.
        using var race = control.Token.Register(alarm.Fire);
        control.Cancel();
        Assert.Equal(new LifecycleOutcome(LifecycleState.Stopped, LifecycleIssue.Cancelled, 1), await run);
        Assert.Equal(Order[..6], scenario.Trace);
    }

    [Fact]
    public async Task StopDuringAvailabilityCannotScheduleAnotherCheckEvenIfTheReadReturnsTemporary()
    {
        var release = new TaskCompletionSource<DependencyAvailability>(TaskCreationOptions.RunContinuationsAsynchronously);
        var scenario = new OfficeLifecycleScenario { Availability = _ => new(release.Task) };
        var run = scenario.Lifecycle.StartAsync(Token);
        await scenario.PendingAsync();
        Assert.Equal(Order[..6], scenario.Trace);
        var stop = scenario.Lifecycle.StopAsync();
        Assert.Equal(LifecycleState.Stopping, scenario.Lifecycle.Current.State);
        release.SetResult(DependencyAvailability.DatabaseStarting);
        var result = await stop.WaitAsync(TimeSpan.FromSeconds(5), Token);
        Assert.Equal(new LifecycleOutcome(LifecycleState.Stopped, LifecycleIssue.StopRequested, 1), result);
        Assert.Equal(result, await run);
        Assert.Empty(scenario.Clock.Delays);
        Assert.Equal(Order[..6], scenario.Trace);
    }

    [Fact]
    public async Task AThrowingStopCallbackCannotLeakOrTurnFailureIntoSuccess()
    {
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var scenario = new OfficeLifecycleScenario
        {
            Gates = async token =>
            {
                using var registration = token.Register(() =>
                {
                    release.TrySetResult(true);
                    throw new InvalidOperationException(Sentinel);
                });
                return await release.Task;
            },
        };
        var run = scenario.Lifecycle.StartAsync(Token);
        await scenario.PendingAsync();
        var stop = await scenario.Lifecycle.StopAsync().WaitAsync(TimeSpan.FromSeconds(5), Token);
        Assert.Equal(new LifecycleOutcome(LifecycleState.Failed, LifecycleIssue.Unclassified, 1), stop);
        Assert.Equal(stop, await run);
        Assert.Equal(stop, await scenario.Lifecycle.StopAsync());
        Assert.DoesNotContain(Sentinel, stop.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ActiveReadReceivesCancellationAndNoFurtherReadsRun()
    {
        using var control = new CancellationTokenSource();
        var entered = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var scenario = new OfficeLifecycleScenario
        {
            Availability = async token =>
            {
                entered.SetResult(token);
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return DependencyAvailability.Available;
            },
        };
        var run = scenario.Lifecycle.StartAsync(control.Token);
        var active = await entered.Task.WaitAsync(Token);
        Assert.Equal(LifecycleState.Starting, scenario.Lifecycle.Current.State);
        await control.CancelAsync();
        Assert.Equal(new LifecycleOutcome(LifecycleState.Stopped, LifecycleIssue.Cancelled, 1), await run.WaitAsync(TimeSpan.FromSeconds(5), Token));
        Assert.True(active.IsCancellationRequested);
        Assert.Equal(Order[..6], scenario.Trace);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OverlappingStartsAndStopsJoinOneRunAndCannotPublishLateSuccess(bool unrelatedFailure)
    {
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var signals = 0;
        var scenario = new OfficeLifecycleScenario
        {
            Gates = async token =>
            {
                using var registration = token.Register(() =>
                {
                    Interlocked.Increment(ref signals);
                    cancelled.TrySetResult();
                });
                return await release.Task;
            },
        };
        var lifecycle = scenario.Lifecycle;
        var start = lifecycle.StartAsync(Token);
        var joined = lifecycle.StartAsync(Token);
        await scenario.PendingAsync();
        var stop = lifecycle.StopAsync();
        var repeated = lifecycle.StopAsync();
        await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5), Token);
        Assert.Equal(LifecycleState.Stopping, lifecycle.Current.State);
        Assert.False(stop.IsCompleted);
        Assert.False(repeated.IsCompleted);
        var lateStart = lifecycle.StartAsync(Token);
        if (unrelatedFailure)
        {
            release.SetException(new OperationCanceledException(Sentinel, new CancellationToken(canceled: true)));
        }
        else
        {
            release.SetResult(true);
        }

        var results = await Task.WhenAll(start, joined, stop, repeated, lateStart).WaitAsync(TimeSpan.FromSeconds(5), Token);
        var terminal = unrelatedFailure
            ? new LifecycleOutcome(LifecycleState.Failed, LifecycleIssue.Unclassified, 1)
            : new LifecycleOutcome(LifecycleState.Stopped, LifecycleIssue.StopRequested, 1);
        Assert.All(results, result => Assert.Equal(terminal, result));
        Assert.Equal(terminal, lifecycle.Current);
        Assert.Equal(terminal, await lifecycle.StartAsync(Token));
        Assert.Equal(1, signals);
        Assert.Equal(Order[..^1], scenario.Trace);
    }
}
