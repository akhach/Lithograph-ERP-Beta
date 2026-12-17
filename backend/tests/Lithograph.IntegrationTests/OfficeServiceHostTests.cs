using Lithograph.Api.Hosting;
using Lithograph.Infrastructure;
using Lithograph.UnitTests;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using static Lithograph.UnitTests.OfficeLifecycleScenario;

namespace Lithograph.IntegrationTests;

// Only the registration test constructs WindowsServiceLifetime. No test invokes its
// dispatcher, native callbacks or EventLog property.
public sealed class OfficeServiceHostTests : IDisposable
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static Task Guard(Task task) => task.WaitAsync(TimeSpan.FromSeconds(5), Token);
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory(Sentinel);
    private OfficeLifecycleScenario scenario = new();
    private readonly Resource resource = new();
    private readonly Dispatcher native = new();
    private int failures;
    private TimeSpan wait;

    public void Dispose() => root.Delete(recursive: true);

    private IHost Build(bool official = false, bool monitor = false)
    {
        var app = root.CreateSubdirectory("app");
        File.WriteAllText(Path.Combine(app.FullName, "appsettings.json"), "invalid json; must not be loaded");
        scenario.Boundaries = scenario.Boundaries with { Release = root.FullName };
        resource.Use();
        return OfficeServiceHost.Compose(true, "Office", ["Office"], root.FullName, app.FullName,
            new(scenario.Lifecycle), resource,
            official ? null : new(native, () => Interlocked.Increment(ref failures), time => wait = time), monitor);
    }

    private static OfficeServiceLifetime Adapter(IHost host) =>
        Assert.IsType<OfficeServiceLifetime>(host.Services.GetRequiredService<IHostLifetime>());

    [Fact]
    public async Task InstallationMonitorUsesExistingChecksWithoutGrantingAdmission()
    {
        var observed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        scenario.Observe = (request, token) =>
        {
            if (scenario.Observations.Count == 5)
            {
                observed.TrySetResult();
            }
            return scenario.ObserveCurrentAsync(request, token);
        };
        using var host = Build(monitor: true);
        await Guard(host.StartAsync(Token));
        await Guard(observed.Task);
        await Guard(scenario.Lifecycle.PollAsync());
        Assert.All(scenario.Observations.Values, count => Assert.Equal(1, count));
        Assert.Null(scenario.Lifecycle.TryAdmit());
        await Guard(host.StopAsync(Token));
        await Guard(scenario.Lifecycle.Drained);
    }

    [Fact]
    public async Task OfficialLifetimeIsConfiguredWithoutDispatchProvidersOrDefaultConfiguration()
    {
        Assert.True(OperatingSystem.IsWindows());
        if (OperatingSystem.IsWindows())
        {
            using var host = Build(official: true);
            var adapter = Adapter(host);
            var registration = host.Services.GetRequiredService<ServiceDispatcher>();
            var lifetime = Assert.IsType<WindowsServiceLifetime>(registration.Lifetime);
            Assert.Equal(new Version(10, 0, 0, 16), lifetime.GetType().Assembly.GetName().Version);
            Assert.False(lifetime.AutoLog);
            Assert.Equal(0, lifetime.ExitCode);
            Assert.Empty(host.Services.GetServices<ILoggerProvider>());
            Assert.Equal(TimeSpan.FromSeconds(30), host.Services.GetRequiredService<IOptions<HostOptions>>().Value.ShutdownTimeout);
            var environment = host.Services.GetRequiredService<IHostEnvironment>();
            Assert.Equal("Office", environment.EnvironmentName);
            Assert.Equal(Path.Combine(root.FullName, "app"), environment.ContentRootPath);
            Assert.NotEqual(Environment.CurrentDirectory, environment.ContentRootPath);
            var configuration = Assert.IsAssignableFrom<IConfigurationRoot>(host.Services.GetRequiredService<IConfiguration>());
            Assert.All(configuration.Providers, p => Assert.IsType<Microsoft.Extensions.Configuration.Memory.MemoryConfigurationProvider>(p));
            Assert.Empty(scenario.Trace);
            Assert.Null(scenario.Lifecycle.TryAdmit());
            registration.SignalFailure();
            Assert.NotEqual(0, lifetime.ExitCode);
            host.Dispose();
            await Guard(adapter.Released);
            await Guard(adapter.DispatcherReleased);
            Assert.Equal(1, resource.Disposals);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("office")]
    [InlineData("Office ")]
    [InlineData("Production")]
    [InlineData("Development")]
    [InlineData("Testing")]
    [InlineData("Rehearsal")]
    public void ContextAndConflictingSelectionsCannotChooseOffice(string? environment)
    {
        void Reject(bool service, string? effective, string[] selections, string path)
        {
            var error = Assert.Throws<InvalidOperationException>(() => OfficeServiceHost.Compose(
                service, effective, selections, root.FullName, path, new(scenario.Lifecycle), resource));
            Assert.DoesNotContain(Sentinel, error.ToString(), StringComparison.Ordinal);
        }

        var app = Path.Combine(root.FullName, "app");
        Reject(true, environment, [environment ?? ""], app);
        Reject(true, "Office", ["Office", environment ?? ""], app);
        Reject(true, "Office", [], app);
        Reject(false, "Office", ["Office"], app);
        Reject(true, "Office", ["Office"], root.FullName);
        Reject(true, "Office", ["Office"], "app");
        Assert.Empty(scenario.Trace);
    }

    [Theory]
    [InlineData("environment")]
    [InlineData("contentRoot")]
    public async Task LateConflictingSelectionFailsBeforeHandshake(string key)
    {
        using var host = Build();
        var adapter = Adapter(host);
        host.Services.GetRequiredService<IConfiguration>()[key] = Sentinel;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => host.StartAsync(Token));
        Assert.DoesNotContain(Sentinel, error.ToString(), StringComparison.Ordinal);
        Assert.True(adapter.Failed);
        Assert.Equal(0, native.Starts);
        Assert.Empty(scenario.Trace);
        Assert.False(scenario.Lifecycle.AuthorizeOrdinaryWork());
        await Guard(adapter.Released);
    }

    [Fact]
    public async Task GenericHostStopClosesAdmissionAfterStartupAndJoinsOneGracefulRun()
    {
        using var host = Build();
        var adapter = Adapter(host);
        var signals = host.Services.GetRequiredService<IHostApplicationLifetime>();
        using var control = new CancellationTokenSource();
        await Guard(host.StartAsync(control.Token));
        Assert.True(signals.ApplicationStarted.IsCancellationRequested);
        Assert.Equal(LifecycleState.PrerequisitesSatisfied, scenario.Lifecycle.Current.State);
        Assert.Null(scenario.Lifecycle.TryAdmit());
        await control.CancelAsync();
        await Guard(scenario.Lifecycle.PollAsync());
        Assert.True(scenario.Lifecycle.AuthorizeOrdinaryWork());
        using var lease = scenario.Lifecycle.TryAdmit();
        Assert.NotNull(lease);
        var builder = WebApplication.CreateEmptyBuilder(new() { EnvironmentName = "Office" });
        builder.Configuration["environment"] = "Office";
        var before = builder.Services.ToArray();
        Assert.Equal(OfficeEnvironment.Unavailable, Assert.Throws<InvalidOperationException>(() => Program.BuildApplication(builder)).Message);
        Assert.Equal(before, builder.Services.ToArray());
        Assert.False(builder.Services.IsReadOnly);

        signals.StopApplication();
        Assert.True(lease.Stopping.IsCancellationRequested);
        Assert.Equal(TimeSpan.FromSeconds(30), wait);
        Assert.Null(scenario.Lifecycle.TryAdmit());
        var first = adapter.BeginStop();
        var stop = host.StopAsync(Token);
        signals.StopApplication();
        Assert.Same(first, adapter.BeginStop());
        Assert.False(stop.IsCompleted);
        Assert.False(signals.ApplicationStopped.IsCancellationRequested);
        Assert.False(scenario.Lifecycle.AuthorizeOrdinaryWork());
        scenario.Clock.Advance(23);
        resource.Use();
        lease.Dispose();
        lease.Dispose();
        await Guard(stop);
        await Guard(adapter.StopAsync(Token));
        await Guard(adapter.Released);
        Assert.Equal("StopRequested", (await first).Category);
        Assert.Equal(TimeSpan.Zero, wait);
        Assert.Equal((1, 1, 1, 0), (native.Starts, native.Stops, resource.Disposals, failures));
        Assert.False(adapter.Failed);
        Assert.True(signals.ApplicationStopped.IsCancellationRequested);
        Assert.Null(scenario.Lifecycle.TryAdmit());
    }

    [Theory]
    [InlineData("configuration")]
    [InlineData("https")]
    [InlineData("storage")]
    [InlineData("release")]
    [InlineData("database")]
    [InlineData("schema")]
    [InlineData("initialization")]
    [InlineData("gates")]
    public async Task UnsafeEvidenceStopsGenericHostBeforeStartedOrAdmission(string stage)
    {
        using var host = Build();
        var adapter = Adapter(host);
        switch (stage)
        {
            case "configuration": scenario.MissingConfiguration = true; break;
            case "https": scenario.Https = _ => new(ValidHttps with { Matches = [] }); break;
            case "storage": scenario.Boundaries = scenario.Boundaries with { Release = @"E:\OtherValidRelease" }; break;
            case "release": scenario.ReleaseValid = false; break;
            case "database": scenario.Database = IdentityRead.Failed; break;
            case "schema": scenario.SchemaCompatible = false; break;
            case "initialization": scenario.Initialization = _ => default; break;
            case "gates": scenario.Gates = _ => throw new IOException(Connection); break;
        }

        var started = 0;
        using var registration = host.Services.GetRequiredService<IHostApplicationLifetime>()
            .ApplicationStarted.Register(() => started++);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Guard(host.StartAsync(Token)));
        Assert.DoesNotContain(Sentinel, error.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, started);
        Assert.Equal(stage, scenario.Trace[^1]);
        Assert.False(scenario.Lifecycle.AuthorizeOrdinaryWork());
        Assert.Null(scenario.Lifecycle.TryAdmit());
        var result = await adapter.BeginStop();
        Assert.True(result.Failed);
        Assert.DoesNotContain(Sentinel, result.ToString(), StringComparison.Ordinal);
        Assert.Equal(1, failures);
        host.Dispose();
        await Guard(adapter.Released);
        await Guard(adapter.DispatcherReleased);
        Assert.Equal(1, resource.Disposals);
        Assert.Equal(result, await adapter.BeginStop());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeStopDuringPrerequisitesReleasesCapturedWaitOnRunAsyncDisposal(bool readFault)
    {
        using var host = Build();
        var adapter = Adapter(host);
        var application = host.Services.GetRequiredService<IHostApplicationLifetime>();
        var notifications = host.Services.GetRequiredService<DispatcherNotifications>();
        var read = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var delayStop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var joining = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var dispatcherExited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        scenario.Gates = _ => new(read.Task);
        native.Start = _ =>
        {
            notifications.ApplicationStopped.Register(() => delayStop.TrySetResult());
            return Task.CompletedTask;
        };
        native.Stop = async () =>
        {
            // With _serviceStopRequested set, Microsoft only joins the dispatcher.
            joining.TrySetResult();
            await delayStop.Task;
            await dispatcherExited.Task;
        };

        var running = host.RunAsync(Token);
        try
        {
            await scenario.PendingAsync();
            notifications.StopApplication(); // OnStop and OnShutdown both signal, then capture the wait.
            var captured = wait;
            Assert.Equal(TimeSpan.FromSeconds(30), captured);
            Assert.False(delayStop.Task.IsCompleted);
            Assert.False(application.ApplicationStopped.IsCancellationRequested);
            Assert.Null(scenario.Lifecycle.TryAdmit());
            scenario.Clock.Advance(4);
            if (readFault)
            {
                read.SetException(new IOException(Sentinel));
                var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Guard(running));
                Assert.DoesNotContain(Sentinel, error.ToString(), StringComparison.Ordinal);
            }
            else
            {
                read.SetResult(true);
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Guard(running));
            }

            Assert.False(application.ApplicationStarted.IsCancellationRequested);
            Assert.False(application.ApplicationStopped.IsCancellationRequested);
            await Guard(joining.Task);
            Assert.Equal(TimeSpan.Zero, wait); // cannot change the previously captured timeout
            Assert.Equal(0, native.Disposals);
            Assert.True(delayStop.Task.IsCompleted);
            Assert.Equal(readFault, adapter.Failed);
            dispatcherExited.SetResult();
            if (readFault)
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() => Guard(adapter.StopAsync(Token)));
                Assert.Equal("Unclassified", (await adapter.BeginStop()).Category);
            }
            else
            {
                await Guard(adapter.StopAsync(Token));
                Assert.False((await adapter.BeginStop()).Failed);
            }

            Assert.Equal((1, 1, 1, readFault ? 1 : 0), (native.Starts, native.Stops, native.Disposals, failures));
            Assert.False(scenario.Lifecycle.AuthorizeOrdinaryWork());
        }
        finally
        {
            read.TrySetResult(true);
            delayStop.TrySetResult();
            dispatcherExited.TrySetResult();
            host.Dispose();
            await Guard(adapter.Released);
            await Guard(adapter.DispatcherReleased);
        }
    }

    [Fact]
    public async Task CancellationAfterQueueingBeforeDispatcherEntrySkipsNativeJoin()
    {
        using var host = Build();
        var dispatcher = host.Services.GetRequiredService<ServiceDispatcher>();
        var adapter = Adapter(host);
        using var control = new CancellationTokenSource();
        var enter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = Task.Run(async () =>
        {
            await enter.Task;
            await dispatcher.StartAsync(control.Token);
        }, Token);
        await control.CancelAsync();
        enter.SetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Guard(worker));
        await Guard(dispatcher.JoinAsync());
        host.Dispose();
        await Guard(adapter.DispatcherReleased);
        Assert.Equal((0, 0, 1, 0), (native.Starts, native.Stops, native.Disposals, failures));
    }

    [Fact]
    public async Task SynchronousLaunchFailureDoesNotJoinAnUnstartedDispatcher()
    {
        using var host = Build();
        var adapter = Adapter(host);
        native.Start = _ => throw new IOException(Sentinel);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Guard(host.RunAsync(Token)));
        Assert.DoesNotContain(Sentinel, error.ToString(), StringComparison.Ordinal);
        await Guard(adapter.DispatcherReleased);
        await Guard(adapter.Released);
        Assert.Equal((1, 0, 1, 1), (native.Starts, native.Stops, native.Disposals, failures));
        Assert.Equal("Unclassified", (await adapter.BeginStop()).Category);
        Assert.Empty(scenario.Trace);
    }

    [Fact]
    public async Task CancelledHandshakeAfterNativeEntryStillJoinsOnce()
    {
        using var host = Build();
        var adapter = Adapter(host);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        native.Start = token =>
        {
            entered.SetResult();
            return Task.Delay(Timeout.InfiniteTimeSpan, token);
        };
        var running = host.RunAsync(Token);
        await Guard(entered.Task);
        host.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Guard(running));
        await Guard(adapter.DispatcherReleased);
        await Guard(adapter.StopAsync(Token));
        Assert.Equal((1, 1, 1, 0), (native.Starts, native.Stops, native.Disposals, failures));
        Assert.Empty(scenario.Trace);
    }

    [Fact]
    public async Task CancellationWhileStartingJoinsWithoutReportingFailure()
    {
        using var host = Build();
        var adapter = Adapter(host);
        using var control = new CancellationTokenSource();
        scenario.Availability = async token =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return DependencyAvailability.Available;
        };
        var start = host.StartAsync(control.Token);
        await scenario.PendingAsync();
        await control.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Guard(start));
        var stopped = await adapter.BeginStop();
        Assert.Equal("Cancelled", stopped.Category);
        Assert.False(stopped.Failed);
        host.Dispose();
        await Guard(adapter.DispatcherReleased);
        await Guard(adapter.Released);
        Assert.Equal((1, 1, 0), (native.Stops, resource.Disposals, failures));
    }

    [Fact]
    public async Task NativeStopFaultIsSanitizedAndReportedOnce()
    {
        using var host = Build();
        var adapter = Adapter(host);
        native.Stop = () => throw new IOException(Connection);
        await Guard(host.StartAsync(Token));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Guard(host.StopAsync(Token)));
        Assert.DoesNotContain(Sentinel, error.ToString(), StringComparison.Ordinal);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Guard(adapter.StopAsync(Token)));
        Assert.True(adapter.Failed);
        Assert.Equal((1, 1, 1), (native.Stops, native.Disposals, failures));
    }

    [Fact]
    public async Task DelayedCleanupFaultIsObservedWithoutHoldingGenericHostOrReopeningAdmission()
    {
        using var host = Build();
        var adapter = Adapter(host);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        resource.Cleanup = new(release.Task);
        try
        {
            await Guard(host.StartAsync(Token));
            await Guard(host.StopAsync(Token));
            host.Dispose();
            Assert.False(adapter.Released.IsCompleted);
            Assert.Equal("StopRequested", (await adapter.BeginStop()).Category);
        }
        finally
        {
            release.SetException(new IOException(Sentinel));
            await Guard(adapter.Released);
        }

        Assert.False(await adapter.Released);
        Assert.Equal(1, resource.Disposals);
        Assert.False(scenario.Lifecycle.AuthorizeOrdinaryWork());
        Assert.Equal("StopRequested", (await adapter.BeginStop()).Category);
    }

    [Fact]
    public async Task HandshakeConsumesStartupBudgetAndIsNotRepeatedOnRetry()
    {
        using var host = Build();
        var adapter = Adapter(host);
        native.Start = _ =>
        {
            scenario.Clock.Advance(175);
            return Task.CompletedTask;
        };
        scenario.Availability = _ => ValueTask.FromResult(DependencyAvailability.DatabaseStarting);
        var start = host.StartAsync(Token);
        var retry = await scenario.Clock.NextAsync();
        Assert.Equal(TimeSpan.FromSeconds(5), scenario.Clock.Watchdog.Due);
        retry.Fire();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Guard(start));
        var result = await adapter.BeginStop();
        Assert.Equal("StartupTimeout", result.Category);
        Assert.Equal(1, result.Attempts);
        Assert.Equal(1, native.Starts);
        Assert.Equal(1, failures);
        Assert.Single(scenario.Trace, name => name == "environment");
        host.Dispose();
        await Guard(adapter.DispatcherReleased);
    }

    [Fact]
    public async Task BlockedHandshakeCannotHoldDeadlineOrBeDisposedPrematurely()
    {
        using var host = Build();
        var adapter = Adapter(host);
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        native.Start = _ =>
        {
            entered.SetResult();
            release.Wait(TimeSpan.FromSeconds(10), Token);
            throw new IOException(Connection);
        };
        var start = host.StartAsync(Token);
        try
        {
            await Guard(entered.Task);
            scenario.Clock.Advance(180);
            scenario.Clock.Watchdog.Tick();
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Guard(start));
            Assert.DoesNotContain(Sentinel, error.ToString(), StringComparison.Ordinal);
            host.Dispose();
            Assert.Equal(0, native.Disposals);
            Assert.Equal(0, resource.Disposals);
            Assert.True(adapter.Failed);
        }
        finally
        {
            release.Set();
            await Guard(adapter.Released);
            await Guard(adapter.DispatcherReleased);
        }

        Assert.Empty(scenario.Trace);
        Assert.Equal(1, native.Disposals);
        Assert.Equal(1, failures);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TimedOutReadRetainsDedicatedResourcesAcrossHostDisposal(bool lateFault)
    {
        using var host = Build();
        var adapter = Adapter(host);
        var read = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        scenario.Gates = async _ =>
        {
            await read.Task;
            resource.Use();
            return lateFault ? throw new IOException(Sentinel) : true;
        };
        var start = host.StartAsync(Token);
        try
        {
            await scenario.PendingAsync();
            scenario.Clock.Advance(10);
            scenario.Clock.Watchdog.Tick();
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Guard(start));
            Assert.Contains("CheckTimeout", error.Message, StringComparison.Ordinal);
            host.Dispose();
            adapter.Dispose();
            Assert.False(adapter.Released.IsCompleted);
            Assert.False(scenario.Lifecycle.Drained.IsCompleted);
            Assert.Equal(0, resource.Disposals);
        }
        finally
        {
            read.SetResult(true);
            await Guard(adapter.Released);
            await Guard(adapter.DispatcherReleased);
        }

        Assert.Equal((2, 1), (resource.Uses, resource.Disposals));
        Assert.Equal(1, failures);
        Assert.Equal("CheckTimeout", (await adapter.BeginStop()).Category);
        Assert.False(scenario.Lifecycle.AuthorizeOrdinaryWork());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeJoinGetsOnlyRemainingBudgetAndLateCompletionCannotEraseFailure(bool lateFault)
    {
        using var host = Build();
        var adapter = Adapter(host);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        native.Stop = () => release.Task;
        await Guard(host.StartAsync(Token));
        host.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();
        await Guard(adapter.BeginStop());
        scenario.Clock.Advance(28);
        var stop = host.StopAsync(Token);
        try
        {
            var alarm = await scenario.Clock.NextAsync();
            Assert.Equal([TimeSpan.FromSeconds(2)], scenario.Clock.Delays);
            alarm.Fire();
            await Assert.ThrowsAsync<InvalidOperationException>(() => Guard(stop));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Guard(adapter.StopAsync(Token)));
            host.Dispose();
            Assert.Equal(0, native.Disposals);
            Assert.Equal(1, failures);
        }
        finally
        {
            if (lateFault)
            {
                release.SetException(new IOException(Sentinel));
            }
            else
            {
                release.SetResult();
            }

            await Guard(adapter.DispatcherReleased);
        }

        Assert.True(adapter.Failed);
        Assert.Equal((1, 1, 1), (native.Stops, native.Disposals, failures));
    }

    [Fact]
    public async Task DeliveryAndThrowingCancellationCallbackRetainOwnershipButNotHostStop()
    {
        var sink = new Sink();
        scenario = new(new(200, 100), sink) { FreeBytes = 150 };
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var callback = new ManualResetEventSlim();
        sink.Send = async token =>
        {
            token.Register(() =>
            {
                cancelled.SetResult();
                callback.Wait(TimeSpan.FromSeconds(15), Token);
                resource.Use();
                throw new IOException(Sentinel);
            });
            entered.SetResult();
            await release.Task;
            resource.Use();
            throw new IOException(Sentinel);
        };
        using var host = Build();
        var adapter = Adapter(host);
        await Guard(host.StartAsync(Token));
        await Guard(scenario.Lifecycle.PollAsync());
        try
        {
            await Guard(entered.Task);
            Assert.True(scenario.Lifecycle.AuthorizeOrdinaryWork());
            await Guard(host.StopAsync(Token));
            await Guard(cancelled.Task);
            host.Dispose();
            Assert.False(adapter.Released.IsCompleted);
            Assert.Equal(0, resource.Disposals);
            release.SetResult();
            await Guard(scenario.Lifecycle.Notifications.Idle);
            Assert.False(scenario.Lifecycle.Drained.IsCompleted);
            Assert.Equal(0, resource.Disposals);
        }
        finally
        {
            release.TrySetResult();
            callback.Set();
            host.Dispose();
            await Guard(adapter.Released);
            await Guard(adapter.DispatcherReleased);
        }

        Assert.Equal((3, 1, 0), (resource.Uses, resource.Disposals, failures));
        Assert.Equal(LifecycleState.Stopped, scenario.Lifecycle.Current.State);
        Assert.Equal(1, scenario.Lifecycle.Notifications.Counts.Failed);
    }

    [Fact]
    public async Task HostTimeoutDoesNotReleaseResourcesStillOwnedByMonitor()
    {
        using var host = Build();
        var adapter = Adapter(host);
        await Guard(host.StartAsync(Token));
        await Guard(scenario.Lifecycle.PollAsync());
        Assert.True(scenario.Lifecycle.AuthorizeOrdinaryWork());
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        scenario.Observe = async (request, token) =>
        {
            entered.SetResult();
            await release.Task;
            resource.Use();
            return await scenario.ObserveCurrentAsync(request, token);
        };
        scenario.Clock.Advance(30);
        var poll = scenario.Lifecycle.PollAsync();
        try
        {
            await Guard(entered.Task);
            var stop = host.StopAsync(Token);
            await Guard(poll);
            Assert.Null(scenario.Lifecycle.TryAdmit());
            scenario.Clock.Advance(29);
            var joined = adapter.BeginStop();
            Assert.False(joined.IsCompleted);
            scenario.Clock.Advance(1);
            scenario.Clock.Watchdog.Tick();
            await Assert.ThrowsAsync<InvalidOperationException>(() => Guard(stop));
            Assert.Equal("ShutdownIncomplete", (await joined).Category);
            host.Dispose();
            Assert.False(adapter.Released.IsCompleted);
            Assert.Equal(0, resource.Disposals);
        }
        finally
        {
            release.SetResult();
            host.Dispose();
            await Guard(adapter.Released);
            await Guard(adapter.DispatcherReleased);
        }

        Assert.Equal((2, 1, 1), (resource.Uses, resource.Disposals, failures));
        Assert.False(scenario.Lifecycle.AuthorizeOrdinaryWork());
        Assert.Equal(LifecycleIssue.ShutdownIncomplete, scenario.Lifecycle.Current.Issue);
    }

    [Fact]
    public async Task ShutdownExpiryDoesNotReplayOrReleaseAnUncertainSubmission()
    {
        using var host = Build();
        var adapter = Adapter(host);
        await Guard(host.StartAsync(Token));
        await Guard(scenario.Lifecycle.PollAsync());
        Assert.True(scenario.Lifecycle.AuthorizeOrdinaryWork());
        var submissions = 0;
        var response = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task SubmitAsync()
        {
            using var lease = scenario.Lifecycle.TryAdmit();
            Assert.NotNull(lease);
            submissions++;
            await response.Task;
            resource.Use();
            throw new IOException(Sentinel);
        }

        var submitted = SubmitAsync();
        try
        {
            var stop = host.StopAsync(Token);
            Assert.Null(scenario.Lifecycle.TryAdmit());
            scenario.Clock.Advance(30);
            scenario.Clock.Watchdog.Tick();
            await Assert.ThrowsAsync<InvalidOperationException>(() => Guard(stop));
            host.Dispose();
            Assert.Equal(0, resource.Disposals);
            Assert.Equal("ShutdownIncomplete", (await adapter.BeginStop()).Category);
        }
        finally
        {
            response.SetResult();
            await Assert.ThrowsAsync<IOException>(() => Guard(submitted));
            await Guard(adapter.Released);
            await Guard(adapter.DispatcherReleased);
        }

        Assert.Equal((1, 1, 2, 1), (failures, submissions, resource.Uses, resource.Disposals));
        Assert.False(scenario.Lifecycle.AuthorizeOrdinaryWork());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StoppingDuringStartupDoesNotWaitSynchronouslyForCancellationCallbacks(bool blocks)
    {
        using var host = Build();
        var adapter = Adapter(host);
        var read = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        scenario.Gates = token =>
        {
            token.Register(() =>
            {
                read.SetResult(true);
                if (blocks)
                {
                    release.Wait(TimeSpan.FromSeconds(10), Token);
                }

                throw new IOException(Sentinel);
            });
            return new(read.Task);
        };
        var start = host.StartAsync(Token);
        try
        {
            await scenario.PendingAsync();
            host.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();
            await Guard(read.Task);
            if (blocks)
            {
                Assert.False(adapter.BeginStop().IsCompleted);
                scenario.Clock.Advance(30);
                scenario.Clock.Watchdog.Tick();
            }

            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Guard(start));
            Assert.DoesNotContain(Sentinel, error.ToString(), StringComparison.Ordinal);
            Assert.Equal(blocks ? "ShutdownIncomplete" : "Unclassified", (await adapter.BeginStop()).Category);
            Assert.Equal(1, failures);
        }
        finally
        {
            release.Set();
            host.Dispose();
            await Guard(adapter.Released);
            await Guard(adapter.DispatcherReleased);
        }
    }

    private sealed class Resource : IAsyncDisposable
    {
        internal int Disposals;
        internal int Uses;
        internal ValueTask Cleanup;

        internal void Use()
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref Disposals) != 0, this);
            Interlocked.Increment(ref Uses);
        }

        public ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref Disposals);
            return Cleanup;
        }
    }

    private sealed class Dispatcher : IHostLifetime, IDisposable
    {
        internal int Starts;
        internal int Stops;
        internal int Disposals;
        internal Func<CancellationToken, Task> Start = _ => Task.CompletedTask;
        internal Func<Task> Stop = () => Task.CompletedTask;

        public Task WaitForStartAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Starts);
            return Start(cancellationToken);
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Stops);
            return Stop();
        }

        public void Dispose() => Interlocked.Increment(ref Disposals);
    }
}
