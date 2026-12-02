using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Finance;
using Microsoft.EntityFrameworkCore;
using static Lithograph.Application.Modules.Finance.AccountValidation;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed partial class SalaryPeriodAdministration : ISalaryAdvances
{
    private sealed record AdvanceRow(Guid Id, Guid EmployeeId, DateOnly BusinessOn, decimal Amount, decimal Unapplied)
    {
        public AdvanceBalance Detail() => new(Id, EmployeeId, BusinessOn, FormatWhole(Amount), FormatWhole(Unapplied));
    }

    private IQueryable<AdvanceRow> Balances() => db.Database.SqlQueryRaw<AdvanceRow>("""
        SELECT a.id AS "Id", a.employee_id AS "EmployeeId", a.business_on AS "BusinessOn",
               a.amount AS "Amount", a.unapplied AS "Unapplied"
        FROM finance.salary_advance_balances a JOIN people.employees e ON e.id=a.employee_id AND e.is_active
        """);

    public Task<SalaryLookupPage<AdvanceBalance>> AdvancesAsync(Caller actor, Guid? employeeId, int page, int pageSize, CancellationToken ct) =>
        runner.ReadSnapshotAsync(async token =>
        {
            await RequireAccess(actor, SalaryAccess.View, token);
            var advances = Balances();
            if (employeeId.HasValue) advances = advances.Where(a => a.EmployeeId == employeeId.Value);
            return await Page(advances.OrderByDescending(a => a.BusinessOn).ThenBy(a => a.Id), a => a.Detail(), page, pageSize, token);
        }, ct);

    public Task<SalaryLookupPage<EligibleSalaryPeriod>> EligiblePeriodsAsync(Caller actor, Guid employeeId, int page, int pageSize, CancellationToken ct) =>
        runner.ReadSnapshotAsync(async token =>
        {
            await RequireAccess(actor, SalaryAccess.View, token);
            await RequireActive(employeeId, token);
            return await Page(Dues(employeeId).Where(d => d.Remaining > 0), d => new EligibleSalaryPeriod(d.Id,
                d.Month.ToString("yyyy-MM", CultureInfo.InvariantCulture), FormatWhole(d.Approved), FormatWhole(d.Remaining)), page, pageSize, token);
        }, ct);

    public Task<SalaryLookupPage<AdvanceApplicationLine>> ApplicationsAsync(Caller actor, Guid advanceId, int page, int pageSize, CancellationToken ct) =>
        runner.ReadSnapshotAsync(async token =>
        {
            await RequireAccess(actor, SalaryAccess.View, token);
            if (!await Balances().AnyAsync(a => a.Id == advanceId, token)) throw Missing();
            return await Page(db.SalaryAdvanceApplications.AsNoTracking().Where(a => a.AdvanceId == advanceId)
                .OrderBy(a => a.AppliedAt).ThenBy(a => a.Id), Line, page, pageSize, token);
        }, ct);

    private static AdvanceApplicationLine Line(SalaryAdvanceApplication a) => new(a.Id, a.AdvanceId, a.PeriodId, FormatWhole(a.Amount));

    private static async Task<SalaryLookupPage<T>> Page<TRow, T>(IQueryable<TRow> rows, Func<TRow, T> project,
        int page, int pageSize, CancellationToken ct)
    {
        PurchasingValidation.CleanPage(null, page, pageSize);
        var total = await rows.CountAsync(ct);
        var slice = await rows.Skip(Offset(page, pageSize, total)).Take(pageSize).ToListAsync(ct);
        return new SalaryLookupPage<T>(slice.Select(project).ToArray(), page, pageSize, total);
    }

    public async Task<AdvanceReceipt> RecordAdvanceAsync(Caller actor, RecordSalaryAdvance input, CancellationToken ct)
    {
        const string action = SalaryAccess.RecordAdvance;
        var recorder = await RequireSalaryActor(actor, action, input.EmployeeId, ct);
        var scope = Scope(actor, action, input.IdempotencyKey, new()
        {
            ["employeeId"] = input.EmployeeId.ToString("D"), ["accountId"] = input.AccountId.ToString("D"),
            ["amount"] = input.Amount.Trim(), ["businessOn"] = input.BusinessOn.Trim(),
        });
        return await runner.RunIdempotentAsync(scope, async (ctx, token) =>
        {
            await LockSalaryActors(ctx, actor, action, recorder, input.EmployeeId, input.AccountId, token);
            var (move, account) = await SalaryOutflow(ctx, actor, SalaryAdvance.Purpose, input.AccountId, input.Amount, input.BusinessOn, token);
            var advance = new SalaryAdvance
            {
                Id = Guid.CreateVersion7(), MovementId = move.Id, EmployeeId = input.EmployeeId, RecorderEmployeeId = recorder,
            };
            db.SalaryAdvances.Add(advance);
            await ctx.FlushAsync(ModuleNames.Finance, token);
            await CheckSalaryFunding(account, token);
            return new IdempotencyOutcome(SalaryAdvance.Purpose, advance.Id);
        }, (id, token) => ReadAdvanceReceipt(actor, id, token), ct);
    }

    public async Task<ApplicationReceipt> ApplyAdvanceAsync(Caller actor, Guid advanceId, ApplySalaryAdvance input, CancellationToken ct)
    {
        const string action = SalaryAccess.ApplyAdvance;
        var applicator = await RequireAccess(actor, action, ct) ?? throw Denied();
        var subject = await db.SalaryAdvances.Where(a => a.Id == advanceId).Select(a => (Guid?)a.EmployeeId).SingleOrDefaultAsync(ct) ?? throw Missing();
        if (subject == applicator) throw Denied();
        var amount = SupplierPaymentValidation.ParseAmount(input.Amount);
        var fields = new Dictionary<string, string?>
        {
            ["advanceId"] = advanceId.ToString("D"), ["periodId"] = input.PeriodId.ToString("D"), ["amount"] = FormatWhole(amount),
        };
        // With neither field, keep the original fingerprint so the runner can replay a
        // pre-change receipt. Its fresh-command delegate must never post that shape.
        (decimal Unapplied, decimal RemainingDue)? review = null;
        if (input.ExpectedUnapplied is not null || input.ExpectedRemainingDue is not null)
        {
            review = (ReviewedBalance(input.ExpectedUnapplied, "expectedUnapplied"), ReviewedBalance(input.ExpectedRemainingDue, "expectedRemainingDue"));
            fields["expectedUnapplied"] = FormatWhole(review.Value.Unapplied);
            fields["expectedRemainingDue"] = FormatWhole(review.Value.RemainingDue);
        }
        var scope = Scope(actor, action, input.IdempotencyKey, fields);
        return await runner.RunIdempotentAsync(scope, async (ctx, token) =>
        {
            // The subject lock also serializes salary payments, regardless of which account funded them.
            await LockSalaryActors(ctx, actor, action, applicator, subject, null, token);
            if (review is not { } expected)
                throw RequestException.Validation("expectedUnapplied", "Provide both reviewed balances: expectedUnapplied and expectedRemainingDue.");
            var advance = await Balances().SingleAsync(a => a.Id == advanceId, token);
            var period = await Dues(subject).SingleOrDefaultAsync(d => d.Id == input.PeriodId, token);
            if (period is null)
                throw RequestException.Validation("periodId", "Select an approved period for this employee.");
            if (advance.Unapplied != expected.Unapplied || period.Remaining != expected.RemainingDue)
                throw new RequestException(ErrorCodes.ConcurrencyConflict, "Balances changed. Review the advance and period again before applying.", 409);
            if (period.Remaining < amount || advance.Unapplied < amount)
                throw RequestException.Validation("amount", "Select an approved period for this employee and an amount within both remaining balances.");
            var application = new SalaryAdvanceApplication
            {
                Id = Guid.CreateVersion7(), AdvanceId = advanceId, PeriodId = input.PeriodId, Amount = amount,
                ActorUserId = actor.UserId, ApplicatorEmployeeId = applicator, AppliedAt = ctx.UtcNow,
            };
            db.SalaryAdvanceApplications.Add(application);
            await ctx.FlushAsync(ModuleNames.Finance, token);
            return new IdempotencyOutcome(ApplicationResource, application.Id);
        }, (id, token) => ReadApplicationReceipt(actor, id, token), ct);
    }

    private const string ApplicationResource = "salary_advance_application";

    private static decimal ReviewedBalance(string? text, string field)
    {
        if (!decimal.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || FormatWhole(value) != text)
            throw RequestException.Validation(field, "Use the reviewed whole-AMD balance as returned by the salary lookup.");
        return value;
    }

    public async Task<AdvanceReceipt> RecoverAdvanceAsync(Caller actor, Guid key, CancellationToken ct) =>
        await ReadAdvanceReceipt(actor, await RecoveryId(actor, SalaryAccess.RecordAdvance, SalaryAdvance.Purpose, key, ct), ct);

    public async Task<ApplicationReceipt> RecoverApplicationAsync(Caller actor, Guid key, CancellationToken ct) =>
        await ReadApplicationReceipt(actor, await RecoveryId(actor, SalaryAccess.ApplyAdvance, ApplicationResource, key, ct), ct);

    private async Task<Guid> RecoveryId(Caller actor, string action, string type, Guid key, CancellationToken ct)
    {
        await RequireAccess(actor, action, ct);
        var saved = await runner.ReadCommittedResourceAsync(actor.UserId, action, key, ct);
        return saved is { } resource && resource.ResourceType == type ? resource.ResourceId : throw Missing();
    }

    private Task<AdvanceReceipt> ReadAdvanceReceipt(Caller actor, Guid id, CancellationToken ct) =>
        runner.ReadSnapshotAsync(async token =>
        {
            var recorder = await RequireAccess(actor, SalaryAccess.RecordAdvance, token);
            var advance = await Balances().SingleOrDefaultAsync(a => a.Id == id, token) ?? throw Missing();
            if (recorder == advance.EmployeeId) throw Denied();
            var funding = await (from a in db.SalaryAdvances
                                 join m in db.Movements on a.MovementId equals m.Id
                                 where a.Id == id && m.ActorUserId == actor.UserId
                                 select new { m.AccountId, m.Id }).SingleOrDefaultAsync(token) ?? throw Missing();
            return new AdvanceReceipt(advance.Detail(), funding.AccountId, funding.Id);
        }, ct);

    private Task<ApplicationReceipt> ReadApplicationReceipt(Caller actor, Guid id, CancellationToken ct) =>
        runner.ReadSnapshotAsync(async token =>
        {
            var applicator = await RequireAccess(actor, SalaryAccess.ApplyAdvance, token);
            var application = await db.SalaryAdvanceApplications.AsNoTracking()
                .SingleOrDefaultAsync(a => a.Id == id && a.ActorUserId == actor.UserId, token) ?? throw Missing();
            var advance = await Balances().SingleOrDefaultAsync(a => a.Id == application.AdvanceId, token) ?? throw Missing();
            if (applicator == advance.EmployeeId) throw Denied();
            var due = await Dues(advance.EmployeeId).SingleAsync(d => d.Id == application.PeriodId, token);
            return new ApplicationReceipt(Line(application), FormatWhole(advance.Unapplied), FormatWhole(due.Remaining));
        }, ct);
}
