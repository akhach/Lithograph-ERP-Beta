using System.Runtime.Versioning;
using Lithograph.Infrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Lithograph.Api.Hosting;

// Deliberately not called by Program. This composition owns no HTTP server, startup
// validators, installation readers or modifying hosted services.
internal static class OfficeServiceHost
{
    internal static IHost Build(bool serviceContext, string? environment, IReadOnlyCollection<string> selections,
        string verifiedRelease, OfficeServiceRun run, IAsyncDisposable resources) =>
        Compose(serviceContext, environment, selections, verifiedRelease, AppContext.BaseDirectory, run, resources);

    // The application base and dispatcher are supplied by the embedding host, never configuration.
    internal static IHost Compose(bool serviceContext, string? environment, IReadOnlyCollection<string> selections,
        string verifiedRelease, string applicationBase, OfficeServiceRun run, IAsyncDisposable resources,
        ServiceDispatcher? dispatcher = null)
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
            run, resources, release, () => builder.Environment.EnvironmentName == OfficeEnvironment.Name
                && builder.Environment.ContentRootPath == app
                && builder.Configuration[HostDefaults.EnvironmentKey] == OfficeEnvironment.Name
                && builder.Configuration[HostDefaults.ContentRootKey] == app));
        services.AddHostedService<ServiceDrain>();
        return builder.Build();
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
