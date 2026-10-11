using Lithograph.Application.Modules.Access;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Lithograph.Infrastructure.Modules.Access;

public sealed partial class AccessCatalogHostedService(
    IServiceScopeFactory scopes,
    IOptions<AccessStartupOptions> options,
    ILogger<AccessCatalogHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.SynchronizeOnStartup)
        {
            return;
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IAccessCatalog>().SynchronizeAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            LogSyncFailed(logger, exception.GetType().Name);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Access catalog sync did not run ({ExceptionType}).")]
    private static partial void LogSyncFailed(ILogger logger, string exceptionType);
}
