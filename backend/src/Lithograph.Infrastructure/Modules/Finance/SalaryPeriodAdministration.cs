using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed partial class SalaryPeriodAdministration(LithographDbContext db, ICommandRunner runner, IHostEnvironment environment) : ISalaryPeriods, ISalaryPayments
{
    private const string CreateCommand = "finance.create_salary_draft";
    private const string ApproveCommand = "finance.approve_salary_draft";
    private const string Resource = "salary_period";

    public async Task<SalaryDetail> CreateAsync(Caller actor, CreateSalary input, CancellationToken token)
    {
        await RequireAccess(actor, SalaryAccess.Prepare, token);
        if (!DateOnly.TryParseExact(input.Month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month))
            throw RequestException.Validation("month", "Select a calendar month (YYYY-MM).");

        var fields = new Dictionary<string, string?>
        {
            ["employeeId"] = input.EmployeeId.ToString("D"), ["month"] = input.Month,
            ["basePay"] = input.Components.BasePay, ["overtimeHours"] = input.Components.OvertimeHours,
            ["overtimeRate"] = input.Components.OvertimeRate, ["jobPay"] = input.Components.JobPay,
            ["bonus"] = input.Components.Bonus, ["deductions"] = input.Components.Deductions,
        };
        return await runner.RunIdempotentAsync(Scope(actor, CreateCommand, input.IdempotencyKey, fields), async (ctx, ct) =>
        {
            await ctx.AcquireAsync(PeopleAdvisoryLocks.Employee(input.EmployeeId), ct);
            await RequireAccess(actor, SalaryAccess.Prepare, ct);
            await RequireActive(input.EmployeeId, ct);
            var zone = await db.CompanyProfiles.AsNoTracking().Select(p => p.TimeZone).SingleOrDefaultAsync(ct);
            if (month > AccountValidation.Today(ctx.UtcNow, zone))
                throw RequestException.Validation("month", "Future salary months are not supported.");
            if (await db.SalaryPeriods.AnyAsync(p => p.EmployeeId == input.EmployeeId && p.Month == month, ct))
                throw Conflict();
            var period = new SalaryPeriod { Id = Guid.CreateVersion7(), EmployeeId = input.EmployeeId, Month = month, Version = 1 };
            await Calculate(period, input.Components, ct);
            db.SalaryPeriods.Add(period);
            try
            {
                await ctx.FlushAsync(ModuleNames.Finance, ct);
            }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_salary_periods_employee_id_month" })
            {
                throw Conflict();
            }
            return new IdempotencyOutcome(Resource, period.Id);
        }, (id, ct) => ReadFor(actor, id, SalaryAccess.Prepare, ct), token);
    }

    public Task<SalaryDetail> ReadAsync(Caller actor, Guid id, CancellationToken token) => ReadFor(actor, id, SalaryAccess.View, token);

    public async Task<SalaryDetail> EditAsync(Caller actor, Guid id, EditSalary input, CancellationToken token)
    {
        await runner.RunAsync(async (ctx, ct) =>
        {
            var (period, _) = await LockDraft(actor, id, input.ExpectedVersion, SalaryAccess.Prepare, ctx, ct);
            await Calculate(period, input.Components, ct);
            period.Version++;
            await ctx.FlushAsync(ModuleNames.Finance, ct);
        }, token);
        return await ReadFor(actor, id, SalaryAccess.Prepare, token);
    }

    public async Task<SalaryDetail> ApproveAsync(Caller actor, Guid id, ApproveSalary input, CancellationToken token)
    {
        await RequireAccess(actor, SalaryAccess.Approve, token);
        var scope = Scope(actor, ApproveCommand, input.IdempotencyKey, new Dictionary<string, string?>
        {
            ["periodId"] = id.ToString("D"), ["expectedVersion"] = input.ExpectedVersion.ToString(CultureInfo.InvariantCulture),
        });
        return await runner.RunIdempotentAsync(scope, async (ctx, ct) =>
        {
            var (period, approver) = await LockDraft(actor, id, input.ExpectedVersion, SalaryAccess.Approve, ctx, ct);
            var obligation = new SalaryObligation
            {
                PeriodId = period.Id, ReviewedVersion = period.Version, Amount = period.Net,
                ActorUserId = actor.UserId, ApproverEmployeeId = approver ?? throw Denied(), ApprovedAt = ctx.UtcNow,
                IdempotencyKey = input.IdempotencyKey,
            };
            // Both edit and approval write the serialization row. A stale snapshot cannot
            // post a separate obligation without conflicting with the intervening writer.
            period.Version++;
            await ctx.FlushAsync(ModuleNames.Finance, ct);
            db.SalaryObligations.Add(obligation);
            await ctx.FlushAsync(ModuleNames.Finance, ct);
            return new IdempotencyOutcome(Resource, id);
        }, (saved, ct) => ReadFor(actor, saved, SalaryAccess.Approve, ct), token);
    }

    private async Task<(SalaryPeriod Period, Guid? Approver)> LockDraft(Caller actor, Guid id, int version, string action, ICommandContext ctx, CancellationToken ct)
    {
        var approver = await RequireAccess(actor, action, ct);
        var employee = await db.SalaryPeriods.Where(p => p.Id == id).Select(p => (Guid?)p.EmployeeId).SingleOrDefaultAsync(ct) ?? throw Missing();
        var locks = new List<AdvisoryLock> { PeopleAdvisoryLocks.Employee(employee) };
        if (approver == employee) throw Denied();
        if (approver.HasValue)
            locks.Add(PeopleAdvisoryLocks.Employee(approver.Value));
        foreach (var item in locks.Distinct().OrderBy(l => l.Key2))
            await ctx.AcquireAsync(item, ct);

        if (await RequireAccess(actor, action, ct) != approver) throw Denied();
        await RequireActive(employee, ct);
        var period = await db.SalaryPeriods.SingleAsync(p => p.Id == id, ct);
        if (period.Version != version || await db.SalaryObligations.AnyAsync(o => o.PeriodId == id, ct))
            throw Conflict();
        return (period, approver);
    }

    public async Task<SalaryDetail> RecoverAsync(Caller actor, Guid key, bool approval, CancellationToken token)
    {
        var action = approval ? SalaryAccess.Approve : SalaryAccess.Prepare;
        await RequireAccess(actor, action, token);
        if (key == Guid.Empty) throw Missing();
        var resource = await runner.ReadCommittedResourceAsync(actor.UserId, approval ? ApproveCommand : CreateCommand, key, token);
        if (resource is not { ResourceType: Resource } saved) throw Missing();
        return await ReadFor(actor, saved.ResourceId, action, token);
    }

    private Task<SalaryDetail> ReadFor(Caller actor, Guid id, string action, CancellationToken token) =>
        runner.ReadSnapshotAsync(async ct =>
        {
            var approver = await RequireAccess(actor, action, ct);
            var row = await (from p in db.SalaryPeriods.AsNoTracking()
                             join e in db.Employees on p.EmployeeId equals e.Id
                             join o in db.SalaryObligations on p.Id equals o.PeriodId into approvals
                             from o in approvals.DefaultIfEmpty()
                             where p.Id == id && e.IsActive
                             select new { Period = p, e.FullName, Obligation = o }).SingleOrDefaultAsync(ct) ?? throw Missing();
            var period = row.Period;
            if (approver == period.EmployeeId) throw Denied();
            var net = period.OpeningArrears
                ? (await Dues(period.EmployeeId).SingleAsync(d => d.Id == id, ct)).Approved
                : period.Net;
            var approval = row.Obligation is { } posted ? new SalaryApproval(posted.ReviewedVersion, AccountValidation.FormatWhole(posted.Amount),
                posted.ActorUserId, posted.ApproverEmployeeId, posted.ApprovedAt) : null;
            return new SalaryDetail(id, period.EmployeeId, row.FullName, period.Month.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                period.Version, approval is null ? "draft" : "approved", period.OpeningArrears ? null : SalaryComponents.From(period),
                AccountValidation.FormatWhole(net), AccountRules.Amd, approval, period.OpeningArrears);
        }, token);

    // Return the verified identity for approval and payment. Check the database, not request-cached
    // permissions, after lock waits and again in the snapshot that rebuilds a receipt.
    private async Task<Guid?> RequireAccess(Caller actor, string action, CancellationToken ct)
    {
        if (environment.EnvironmentName != DatabaseOptionsValidator.TestingEnvironment) throw Denied();
        var allowed = await db.Users.AsNoTracking().AnyAsync(u => u.Id == actor.UserId && u.IsActive &&
            u.RoleAssignments.Any(r => r.Role.PermissionAssignments.Any(g => g.Permission.Code == SalaryAccess.View)) &&
            u.RoleAssignments.Any(r => r.Role.PermissionAssignments.Any(g => g.Permission.Code == action)) &&
            ((action != SalaryAccess.RecordPayment && action != SalaryAccess.RecordAdvance) || u.RoleAssignments.Any(r =>
                r.Role.PermissionAssignments.Any(g => g.Permission.Code == PermissionCatalog.ViewAccountsCode))), ct);
        if (!allowed) throw Denied();
        if (action is not (SalaryAccess.Approve or SalaryAccess.RecordPayment or SalaryAccess.RecordAdvance or SalaryAccess.ApplyAdvance)) return null;
        return await db.Employees.AsNoTracking().Where(e => e.IsActive && e.UserId == actor.UserId)
            .Select(e => (Guid?)e.Id).SingleOrDefaultAsync(ct) ?? throw Denied();
    }

    private async Task RequireActive(Guid id, CancellationToken ct)
    {
        if (!await db.Employees.AnyAsync(e => e.Id == id && e.IsActive, ct))
            throw RequestException.Validation("employeeId", "Select an active employee.");
    }

    private async Task Calculate(SalaryPeriod period, SalaryComponents components, CancellationToken ct)
    {
        components.SetInputs(period);
        // PostgreSQL numeric keeps the exact product, even when decimal multiplication would
        // round. Convert to the API's decimal representation only after testing the exact sum.
        period.Net = await db.Database.SqlQuery<decimal?>($"""
            SELECT CASE WHEN net = trunc(net) AND net BETWEEN 1 AND {decimal.MaxValue}
                        THEN trunc(net) END AS "Value"
            FROM (SELECT {period.BasePay}::numeric + {period.OvertimeHours}::numeric * {period.OvertimeRate}::numeric
                         + {period.JobPay}::numeric + {period.Bonus}::numeric - {period.Deductions}::numeric AS net) salary
            """).SingleAsync(ct) ?? throw RequestException.Validation("net", "Net must be a representable positive whole AMD amount. Fractions are not rounded.");
    }

    private static IdempotencyScope Scope(Caller actor, string command, Guid key, Dictionary<string, string?> fields) =>
        key == Guid.Empty ? throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.")
            : new(actor.UserId, command, key, RequestFingerprint.Of(fields), IdempotencyRecord.Financial);
    private static RequestException Conflict() => new(ErrorCodes.ConcurrencyConflict, "The salary period already exists or has changed. Read its current version.", 409);
    private static RequestException Denied() => new(ErrorCodes.Forbidden, "Access denied.", 403);
    private static RequestException Missing() => new(ErrorCodes.NotFound, "Record not found.", 404);
}
