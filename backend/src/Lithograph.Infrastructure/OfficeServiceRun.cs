using System.Net;
using System.Runtime.Versioning;
using Lithograph.Infrastructure.Installation;
using Lithograph.Infrastructure.Modules.Files;

namespace Lithograph.Infrastructure;

// No protected inputs, prerequisite readers or permission to open admission are exposed.
public sealed class OfficeServiceRun
{
    private readonly OfficeLifecycle lifecycle;

    internal OfficeServiceRun(OfficeLifecycle lifecycle) => this.lifecycle = lifecycle;

    [SupportedOSPlatform("windows")]
    public static OfficeServiceRun ForInstalledChecks(string root, string manifest)
    {
        var resources = new OfficeResources(root, manifest);
        return new(new OfficeLifecycle(resources, TimeProvider.System, resources, null));
    }

    public Task PollAsync() => lifecycle.PollAsync();

    public static TimeSpan ShutdownLimit => OfficeLifecycle.ShutdownLimit;
    public TimeSpan RemainingShutdown => lifecycle.RemainingShutdown;
    public TimeProvider Clock => lifecycle.Clock;
    public Task Drained => lifecycle.Drained;

    public static string RequireApplicationBase(string applicationBase, string verifiedRelease)
    {
        if (!StoragePathGuard.TryDirectory(applicationBase, out var app)
            || !StoragePathGuard.TryDirectory(verifiedRelease, out var root)
            || !string.Equals(app, Path.Combine(root, "app"), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Invalid service application base.");
        }

        return app;
    }

    public async Task<Result> StartAsync(Func<CancellationToken, Task> waitForHost, string release, CancellationToken token) =>
        Describe(await lifecycle.StartAsync(token, waitForHost, release));

    public async Task<Result> StopAsync() => Describe(await lifecycle.StopAsync());

    // Null denies the transport itself. False permits a minimal not-ready response only.
    public bool? MonitoringStatus(string? authority, string? origin, IPAddress? localAddress, int localPort) =>
        lifecycle.MonitoringStatus(authority, origin, localAddress, localPort);

    // The API verifies current Director membership before either operation. Recheck
    // admission at the point of access in case it closed during authorization.
    public OfficeStatus? ReadDiagnostics() => lifecycle.ReadDiagnostics();

    public bool? AcknowledgeIncident(Guid occurrenceId, int revision) => lifecycle.Acknowledge(occurrenceId, revision);

    // The request cannot supply or replace the approved selection. Use the snapshot
    // attached to a lease from the same independently authorized lifecycle.
    public IDisposable? TryAdmitHttps(string? authority, string? origin, IPAddress? localAddress, int localPort,
        out CancellationToken stopping)
    {
        stopping = default;
        var lease = lifecycle.TryAdmit();
        if (lease is null)
        {
            return null;
        }

        if (!lease.Endpoint.Matches(authority, origin, localAddress, localPort))
        {
            lease.Dispose();
            return null;
        }

        stopping = lease.Stopping;
        return lease;
    }

    private static Result Describe(LifecycleOutcome outcome) => new(
        outcome.State == LifecycleState.PrerequisitesSatisfied, outcome.State is LifecycleState.Blocked or LifecycleState.Failed,
        outcome.Issue.ToString(), outcome.Attempts);

    public readonly record struct Result(bool Satisfied, bool Failed, string Category, int Attempts);
}
