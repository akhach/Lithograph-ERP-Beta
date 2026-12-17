using System.Runtime.Versioning;
using System.Security.Cryptography.X509Certificates;
using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static Lithograph.Infrastructure.Installation.OfficePlan;

namespace Lithograph.Infrastructure.Installation;

// Built only by the controlled Windows service. No connection string, storage
// path, certificate selector or admission flag is bound from web configuration.
[SupportedOSPlatform("windows")]
public sealed class LocalInstallation : IAsyncDisposable
{
    private readonly OfficeResources resources;
    private readonly OfficeLifecycle lifecycle;
    private X509Certificate2? certificate;

    public OfficeServiceRun Run { get; }
    public string Release { get; }

    public LocalInstallation(string root, string manifest)
    {
        Require(ValidRoot(root) && Digest(manifest));
        Release = Path.Combine(root, "Releases", manifest);
        resources = new(root, manifest, leaf => certificate ??= new X509Certificate2(leaf));
        lifecycle = new(resources, TimeProvider.System, resources, null);
        Run = new(lifecycle);
    }

    public X509Certificate2? SelectCertificate(string? name) =>
        string.Equals(name, OfficeEnvironment.LocalHost, StringComparison.OrdinalIgnoreCase) ? certificate : null;

    public void Register(IServiceCollection services)
    {
        // The lifetime completes the protected checks before hosted services
        // start. Never use the development storage validator (creates/probes).
        OfficeStartupTarget Target() => resources.PinnedTarget is { Local: true } target
            ? target : throw new InvalidOperationException("Installation not selected.");
        services.AddOptions<DatabaseOptions>().Configure(o => o.ConnectionString = Target().ConnectionString).ValidateOnStart();
        services.AddOptions<FileStorageOptions>().Configure(o => o.StoragePath = Target().ArtworkPath).ValidateOnStart();
        services.AddSingleton<IOfficeInitializationReader>(resources);
        services.AddBusinessServices(new ConfigurationBuilder().Build());
    }

    public async Task OpenAsync(CancellationToken token)
    {
        await Run.PollAsync().WaitAsync(token);
        token.ThrowIfCancellationRequested();
        Require(certificate is not null && lifecycle.AuthorizeOrdinaryWork());
    }

    public ValueTask DisposeAsync()
    {
        certificate?.Dispose();
        return ValueTask.CompletedTask;
    }
}
