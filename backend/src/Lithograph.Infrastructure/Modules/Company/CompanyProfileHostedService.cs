using Lithograph.Application.Modules.Company;
using Lithograph.Infrastructure.Modules.Access;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Lithograph.Infrastructure.Modules.Company;

/// <summary>
/// Creates the default company row once. An existing row is left as it was saved.
/// This uses the same startup flag as catalog sync so a host that does not touch the database on startup stays that way.
/// </summary>
public sealed partial class CompanyProfileHostedService(
    IServiceScopeFactory scopes,
    IOptions<AccessStartupOptions> options,
    ILogger<CompanyProfileHostedService> logger) : IHostedService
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
            await scope.ServiceProvider.GetRequiredService<ICompanyProfile>().EnsureAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            LogEnsureFailed(logger, exception.GetType().Name);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Company profile setup did not run ({ExceptionType}).")]
    private static partial void LogEnsureFailed(ILogger logger, string exceptionType);
}
