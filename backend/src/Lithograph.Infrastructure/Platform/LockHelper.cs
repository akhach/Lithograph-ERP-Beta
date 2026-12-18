using Lithograph.Application.Platform;
using Lithograph.Application.Errors;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Lithograph.Infrastructure.Platform;

public sealed partial class LockHelper(LithographDbContext db, IHostEnvironment environment, ILogger<LockHelper> logger)
{
    // Ordinary writers share this installation latch. Only the first draft needs exclusive
    // admission; it takes no document locks and checks for prior activity after waiting.
    public async Task AdmitFinanceAsync(bool starting, CancellationToken ct)
    {
        if (starting)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(1010, 1)", ct);
            return;
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock_shared(1010, 1)", ct);
        // Older synthetic M1–M5 confirmations never reviewed employee and loan sections.
        // Check only their presence, not the protected content, on ordinary writes.
        var complete = await db.Database.SqlQueryRaw<bool?>("""
            SELECT (action <> 'draft'
                AND jsonb_typeof(draft->'Draft'->'Employees') IS NOT DISTINCT FROM 'array'
                AND jsonb_typeof(draft->'Draft'->'Loans') IS NOT DISTINCT FROM 'array') AS "Value"
            FROM finance.opening_revisions ORDER BY revision DESC LIMIT 1
            """).SingleOrDefaultAsync(ct);
        if (complete.HasValue && (!complete.Value || environment.EnvironmentName != DatabaseOptionsValidator.TestingEnvironment))
            throw new RequestException(ErrorCodes.ConcurrencyConflict, "Financial initialization is incomplete.", 409);
    }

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
