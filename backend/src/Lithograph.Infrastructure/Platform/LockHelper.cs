using Lithograph.Application.Platform;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Lithograph.Infrastructure.Platform;

public sealed partial class LockHelper(LithographDbContext db, IHostEnvironment environment, ILogger<LockHelper> logger)
{
    public async Task AcquireAsync(LockPlan plan, AdvisoryLock request, CancellationToken cancellationToken)
    {
        var position = new LockPosition(request.ModuleRank, request.EntityOrder);
        if (!plan.TryRecord(position, out var disorder))
        {
            if (environment.IsDevelopment()
                || string.Equals(environment.EnvironmentName, DatabaseOptionsValidator.TestingEnvironment, StringComparison.Ordinal))
            {
                throw new LockOrderException(disorder!);
            }

            LogDisorder(logger, disorder!);
        }

        // Allow-listed reviewed SQL: transaction-scoped advisory lock only. It does not modify a module table.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock({request.Key1}, {request.Key2})",
            cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Lock order violated ({Detail}).")]
    private static partial void LogDisorder(ILogger logger, string detail);
}
