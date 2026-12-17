using System.Runtime.Versioning;
using System.ServiceProcess;
using Lithograph.Infrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Win32;

namespace Lithograph.Api.Hosting;

// Office remains checks-only. LocalOperation shares the controlled lifetime,
// shutdown and monitoring but has its own web host and protected selection.
internal static class OfficeServiceHost
{
    // Deliberately unreachable from startup. The same host deadlines, admission,
    // incident gate and deferred resource ownership apply to physical checks.
    [SupportedOSPlatform("windows")]
    internal static IHost InstalledChecks(string root, string manifest, IAsyncDisposable resources)
    {
        var run = OfficeServiceRun.ForInstalledChecks(root, manifest);
        var selections = new[] { Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? "",
            Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "" };
        return Compose(WindowsServiceHelpers.IsWindowsService(), OfficeEnvironment.Name, selections,
            Path.Combine(root, "Releases", manifest), AppContext.BaseDirectory, run, resources, monitor: true);
    }

    [SupportedOSPlatform("windows")]
    internal static void RequireDisabled()
    {
        using var service = new ServiceController("LithographOffice");
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\LithographOffice");
        if (service.Status != ServiceControllerStatus.Stopped || service.StartType != ServiceStartMode.Disabled
            || key?.GetValue("ObjectName") is not @"NT SERVICE\LithographOffice")
        {
            throw new InvalidOperationException("Office service is not isolated for maintenance.");
        }
    }

    internal static IHost Build(bool serviceContext, string? environment, IReadOnlyCollection<string> selections,
        string verifiedRelease, OfficeServiceRun run, IAsyncDisposable resources) =>
        Compose(serviceContext, environment, selections, verifiedRelease, AppContext.BaseDirectory, run, resources);

    // The application base and dispatcher are supplied by the embedding host, never configuration.
    internal static IHost Compose(bool serviceContext, string? environment, IReadOnlyCollection<string> selections,
        string verifiedRelease, string applicationBase, OfficeServiceRun run, IAsyncDisposable resources,
        ServiceDispatcher? dispatcher = null, bool monitor = false)
    {
        if (!OperatingSystem.IsWindows() || !serviceContext || !OfficeEnvironment.IsSelected(environment, selections))
        {
            throw new InvalidOperationException("Invalid Office service selection.");
        }

        var app = OfficeServiceRun.RequireApplicationBase(applicationBase, verifiedRelease);
        var release = Path.GetDirectoryName(app)!;
        // No default CWD, environment/argument expansion, JSON reload or Windows Event Log provider.
        var builder = Host.CreateEmptyApplicationBuilder(new()
        {
            ApplicationName = typeof(OfficeServiceHost).Assembly.GetName().Name,
            EnvironmentName = OfficeEnvironment.Name,
            ContentRootPath = app,
        });
        ConfigureLifetime(builder, run, resources, release, app, OfficeEnvironment.Name, dispatcher, monitor);
        return builder.Build();
    }

    [SupportedOSPlatform("windows")]
    internal static void ConfigureLifetime(IHostApplicationBuilder builder, OfficeServiceRun run,
        IAsyncDisposable resources, string release, string app, string environment,
        ServiceDispatcher? dispatcher, bool monitor, Func<CancellationToken, Task>? open = null)
    {
        var services = builder.Services;
        services.RemoveAll<IHostLifetime>();
        services.AddSingleton<DispatcherNotifications>();
        services.Configure<HostOptions>(options => options.ShutdownTimeout = OfficeServiceRun.ShutdownLimit);
        if (dispatcher is null)
        {
            services.AddSingleton<ServiceDispatcher>(Official);
        }
        else
        {
            services.AddSingleton(dispatcher);
        }

        services.AddSingleton<IHostLifetime>(sp => new OfficeServiceLifetime(
            sp.GetRequiredService<ServiceDispatcher>(), sp.GetRequiredService<DispatcherNotifications>(),
            run, resources, release, () => builder.Environment.EnvironmentName == environment
                && builder.Environment.ContentRootPath == app
                && builder.Configuration[HostDefaults.EnvironmentKey] == environment
                && builder.Configuration[HostDefaults.ContentRootKey] == app));
        services.AddHostedService<ServiceDrain>();
        if (monitor)
        {
            services.AddHostedService(_ => new Monitor(run, open));
        }
    }

    private sealed class Monitor(OfficeServiceRun run, Func<CancellationToken, Task>? open) : BackgroundService
    {
        public override async Task StartAsync(CancellationToken cancellationToken)
        {
            if (open is not null)
            {
                await open(cancellationToken);
            }
            await base.StartAsync(cancellationToken);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var ticks = new PeriodicTimer(TimeSpan.FromSeconds(5), run.Clock);
            do
            {
                await run.PollAsync().WaitAsync(stoppingToken);
            } while (await ticks.WaitForNextTickAsync(stoppingToken));
        }
    }

    [SupportedOSPlatform("windows")]
    private static ServiceDispatcher Official(IServiceProvider services)
    {
        // AddWindowsService also performs process discovery and adds Event Log. Construct the
        // supported implementation directly; only its own content-root logger is silenced.
        var options = new HostOptions { ShutdownTimeout = OfficeServiceRun.ShutdownLimit };
        var native = new WindowsServiceLifetime(services.GetRequiredService<IHostEnvironment>(),
            services.GetRequiredService<DispatcherNotifications>(), NullLoggerFactory.Instance, Options.Create(options))
        {
            ServiceName = "LithographOffice",
            AutoLog = false,
        };
        const int errorExceptionInService = 1064; // Service status only; not a process exit or recovery policy.
        return new(native, () => native.ExitCode = errorExceptionInService, remaining => options.ShutdownTimeout = remaining);
    }

    // Generic Host notifies ApplicationStopped BEFORE calling IHostLifetime.StopAsync.
    // Join the same stop here so the official OnStop wait overlaps (not follows) coordination.
    private sealed class ServiceDrain(IHostLifetime lifetime) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken) => ((OfficeServiceLifetime)lifetime).BeginStop();
    }
}

// Only the dispatcher sees this token. RunAsync can dispose a cancelled startup without
// notifying ApplicationStopped. Release the same native wait on that path, not the host's
// other subscribers. The adapter owns this signal until the dispatcher has finished.
internal sealed class DispatcherNotifications(IHostApplicationLifetime host) : IHostApplicationLifetime
{
    private readonly CancellationTokenSource stopped = CancellationTokenSource.CreateLinkedTokenSource(host.ApplicationStopped);

    public CancellationToken ApplicationStarted => host.ApplicationStarted;
    public CancellationToken ApplicationStopping => host.ApplicationStopping;
    public CancellationToken ApplicationStopped => stopped.Token;
    public void StopApplication() => host.StopApplication();
    internal void ReleaseWait() => stopped.Cancel();
    internal void ReleaseRegistration() => stopped.Dispose();
}

// Keep the underlying lifetime out of automatic container disposal while its dispatcher is outstanding.
internal sealed class ServiceDispatcher(IHostLifetime lifetime, Action signalFailure, Action<TimeSpan> limitWait)
{
    private bool launched;
    internal IHostLifetime Lifetime => lifetime;
    internal void SignalFailure() => signalFailure();
    internal void LimitWait(TimeSpan remaining) => limitWait(remaining);

    internal Task StartAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // WindowsServiceLifetime starts its thread before returning the handshake task.
        // A cancelled queued invocation or synchronous throw has not launched it.
        var handshake = lifetime.WaitForStartAsync(token);
        launched = true;
        return handshake;
    }

    // Called only after the handshake worker settled, including cancellation after launch.
    internal Task JoinAsync() => launched ? lifetime.StopAsync(CancellationToken.None) : Task.CompletedTask;
}
