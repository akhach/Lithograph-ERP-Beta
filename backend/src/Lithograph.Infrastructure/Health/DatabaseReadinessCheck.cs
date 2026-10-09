using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Lithograph.Infrastructure.Health;

/// <summary>
/// Read-only connectivity probe. The result description is fixed text so that host names,
/// user names and driver messages never reach the HTTP response.
/// </summary>
public sealed partial class DatabaseReadinessCheck(NpgsqlDataSource dataSource, ILogger<DatabaseReadinessCheck> logger) : IHealthCheck
{
    public const string Name = "database";

    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(5);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ProbeTimeout);

        try
        {
            await using var command = dataSource.CreateCommand("SELECT 1");
            await command.ExecuteScalarAsync(timeout.Token);
            return HealthCheckResult.Healthy("Database reachable.");
        }
        catch (Exception exception) when (exception is NpgsqlException or OperationCanceledException or TimeoutException or System.Net.Sockets.SocketException)
        {
            LogProbeFailed(logger, exception.GetType().Name);
            return HealthCheckResult.Unhealthy("Database unreachable.");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Database readiness probe failed ({ExceptionType}).")]
    private static partial void LogProbeFailed(ILogger logger, string exceptionType);
}
