using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Finance;
using Microsoft.EntityFrameworkCore;
using static Lithograph.Application.Modules.Finance.AccountValidation;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed partial class SalaryPeriodAdministration
{
    private sealed record Due(Guid Id, DateOnly Month, decimal Approved, decimal Remaining);

    private IQueryable<Due> Dues(Guid employeeId) =>
        db.Database.SqlQuery<Due>($"""
            SELECT period_id AS "Id", month AS "Month", approved AS "Approved", remaining AS "Remaining"
            FROM finance.salary_dues WHERE employee_id = {employeeId}
            """).OrderBy(d => d.Month);

    public Task<SalarySettlement> SettlementAsync(Caller actor, Guid employeeId, CancellationToken ct) =>
        runner.ReadSnapshotAsync(async token =>
        {
            await RequireAccess(actor, SalaryAccess.View, token);
            await RequireActive(employeeId, token);
            var dues = await Dues(employeeId).ToListAsync(token);
            var lines = await (from pay in db.SalaryPayments
                               join a in db.SalaryPaymentAllocations on pay.MovementId equals a.MovementId
                               join m in db.Movements on pay.MovementId equals m.Id
                               where pay.EmployeeId == employeeId
                               orderby m.BusinessOn, m.RecordedAt, m.Id
                               select new { a.PeriodId, m.BusinessOn, m.Amount, Allocated = a.Amount }).ToListAsync(token);
            var byPeriod = lines.ToLookup(l => l.PeriodId, l =>
                new SalaryPaymentLine(l.BusinessOn, FormatWhole(l.Amount), FormatWhole(l.Allocated)));
            return new SalarySettlement(employeeId, dues.Select(d => new SalaryPeriodSettlement(d.Id,
                d.Month.ToString("yyyy-MM", CultureInfo.InvariantCulture), FormatWhole(d.Approved),
                FormatWhole(d.Remaining), byPeriod[d.Id].ToArray())).ToArray());
        }, ct);

    public async Task<SalaryPaymentReceipt> RecordAsync(Caller actor, RecordSalaryPayment input, CancellationToken ct)
    {
        var recorder = await RequireSalaryActor(actor, SalaryAccess.RecordPayment, input.EmployeeId, ct);
        var fields = new Dictionary<string, string?>
        {
            ["employeeId"] = input.EmployeeId.ToString("D"), ["accountId"] = input.AccountId.ToString("D"),
            ["amount"] = input.Amount.Trim(), ["businessOn"] = input.BusinessOn.Trim(),
            ["allocationMode"] = input.Allocations is null ? "oldest" : "explicit",
        };
        Dictionary<Guid, decimal>? split = null;
        if (input.Allocations is not null)
        {
            split = [];
            foreach (var line in input.Allocations)
            {
                if (line is null || !split.TryAdd(line.PeriodId, SupplierPaymentValidation.ParseAmount(line.Amount)))
                    throw InvalidSplit();
                fields[line.PeriodId.ToString("D")] = FormatWhole(split[line.PeriodId]);
            }
            if (split.Count == 0) throw InvalidSplit();
        }
        var scope = Scope(actor, SalaryAccess.RecordPayment, input.IdempotencyKey, fields);
        return await runner.RunIdempotentAsync(scope, async (ctx, token) =>
        {
            await LockSalaryActors(ctx, actor, SalaryAccess.RecordPayment, recorder, input.EmployeeId, input.AccountId, token);
            var (move, account) = await SalaryOutflow(ctx, actor, SalaryPayment.Purpose, input.AccountId, input.Amount, input.BusinessOn, token);
            var dues = await Dues(input.EmployeeId).ToListAsync(token);
            var allocations = Allocate(dues, move.Amount, split);
            db.SalaryPayments.Add(new SalaryPayment { MovementId = move.Id, EmployeeId = input.EmployeeId, RecorderEmployeeId = recorder });
            foreach (var (period, allocated) in allocations)
                db.SalaryPaymentAllocations.Add(new SalaryPaymentAllocation { MovementId = move.Id, PeriodId = period, Amount = allocated });
            await ctx.FlushAsync(ModuleNames.Finance, token);

            await CheckSalaryFunding(account, token);
            return new IdempotencyOutcome(SalaryPayment.Purpose, move.Id);
        }, (id, token) => PaymentReceipt(actor, id, token), ct);
    }

    private static Dictionary<Guid, decimal> Allocate(List<Due> dues, decimal amount, Dictionary<Guid, decimal>? requested)
    {
        if (requested is not null)
        {
            var remaining = dues.ToDictionary(d => d.Id, d => d.Remaining);
            if (requested.Values.Sum() != amount || requested.Any(a => a.Value > remaining.GetValueOrDefault(a.Key)))
                throw InvalidSplit();
            return requested;
        }
        var result = new Dictionary<Guid, decimal>();
        foreach (var d in dues)
        {
            var take = Math.Min(amount, d.Remaining);
            if (take > 0) result.Add(d.Id, take);
            amount -= take;
            if (amount == 0) return result;
        }
        throw RequestException.Validation("amount", "Payment exceeds unpaid approved salary.");
    }

    public async Task<SalaryPaymentReceipt> RecoverPaymentAsync(Caller actor, Guid key, CancellationToken ct)
    {
        await RequireAccess(actor, SalaryAccess.RecordPayment, ct);
        if (key == Guid.Empty) throw Missing();
        var resource = await runner.ReadCommittedResourceAsync(actor.UserId, SalaryAccess.RecordPayment, key, ct);
        return resource is { ResourceType: SalaryPayment.Purpose } saved
            ? await PaymentReceipt(actor, saved.ResourceId, ct) : throw Missing();
    }

    private Task<SalaryPaymentReceipt> PaymentReceipt(Caller actor, Guid id, CancellationToken ct) =>
        runner.ReadSnapshotAsync(async token =>
        {
            var recorder = await RequireAccess(actor, SalaryAccess.RecordPayment, token);
            var payment = await (from p in db.SalaryPayments
                                 join m in db.Movements on p.MovementId equals m.Id
                                 join e in db.Employees on p.EmployeeId equals e.Id
                                 where m.Id == id && m.ActorUserId == actor.UserId && e.IsActive
                                 select new { p.EmployeeId, m.AccountId, m.Amount, m.BusinessOn }).SingleOrDefaultAsync(token) ?? throw Missing();
            if (recorder == payment.EmployeeId) throw Denied();
            var dues = await Dues(payment.EmployeeId).ToListAsync(token);
            var split = await db.SalaryPaymentAllocations.Where(a => a.MovementId == id).ToDictionaryAsync(a => a.PeriodId, a => a.Amount, token);
            return new SalaryPaymentReceipt(id, payment.EmployeeId, payment.AccountId, FormatWhole(payment.Amount), payment.BusinessOn,
                dues.Where(d => split.ContainsKey(d.Id)).Select(d => new SettledAllocation(d.Id, FormatWhole(split[d.Id]), FormatWhole(d.Remaining))).ToArray());
        }, ct);

    private async Task<Guid> RequireSalaryActor(Caller actor, string action, Guid employeeId, CancellationToken ct)
    {
        var id = await RequireAccess(actor, action, ct);
        return id.HasValue && id != employeeId ? id.Value : throw Denied();
    }

    private async Task LockSalaryActors(ICommandContext ctx, Caller actor, string action, Guid verified,
        Guid employeeId, Guid? accountId, CancellationToken ct)
    {
        foreach (var item in new[] { verified, employeeId }.Select(PeopleAdvisoryLocks.Employee).Distinct().OrderBy(l => l.Key2))
            await ctx.AcquireAsync(item, ct);
        if (accountId.HasValue) await ctx.AcquireAsync(FinanceAdvisoryLocks.Account(accountId.Value), ct);
        if (await RequireSalaryActor(actor, action, employeeId, ct) != verified) throw Denied();
        await RequireActive(employeeId, ct);
    }

    private async Task<(AccountMovement, MoneyAccount)> SalaryOutflow(ICommandContext ctx, Caller actor,
        string purpose, Guid accountId, string amountText, string dateText, CancellationToken ct)
    {
        var zone = await db.CompanyProfiles.Select(p => p.TimeZone).SingleOrDefaultAsync(ct);
        var (_, amount, date) = SupplierPaymentValidation.RequireFunding(accountId, amountText, dateText, Today(ctx.UtcNow, zone));
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == accountId, ct);
        if (account is null || account.Currency != AccountRules.Amd || account.Kind is not (AccountRules.Cash or AccountRules.Bank))
            throw RequestException.Validation("accountId", SupplierPaymentRules.AccountMessage);
        if (date < account.OpeningOn) throw RequestException.Validation("businessOn", ReceiptRules.OpeningDateMessage);
        var last = await db.Movements.Where(m => m.AccountId == accountId).MaxAsync(m => (int?)m.PostingSequence, ct);
        return (AccountMovementWriter.AddSalaryOutflow(db, purpose, accountId, amount, date, (last ?? 0) + 1, actor.UserId, ctx.UtcNow), account);
    }

    private async Task CheckSalaryFunding(MoneyAccount account, CancellationToken ct)
    {
        var history = await FinanceLedger.LoadAsync(db, [account.Id], ct);
        if (EffectiveHistory.FirstBreach(account.OpeningAmount, FinanceLedger.Entries(history, account.Id)) is decimal breach)
            throw RequestException.Validation("accountId", breach < 0 ? SupplierPaymentRules.BelowZeroMessage : SupplierPaymentRules.AboveCeilingMessage);
    }

    private static RequestException InvalidSplit() =>
        RequestException.Validation("allocations", "Allocate the full payment within the unpaid approved periods of this employee.");
}
