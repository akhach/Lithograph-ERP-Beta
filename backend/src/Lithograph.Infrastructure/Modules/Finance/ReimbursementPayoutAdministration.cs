using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using static Lithograph.Application.Modules.Finance.AccountValidation;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed class ReimbursementPayoutAdministration(LithographDbContext db, ICommandRunner runner, TimeProvider clock) : IReimbursementPayouts
{
    public async Task<ReimbursementPage> ListAsync(Caller actor, Guid? employeeId, string? search,
        bool outstandingOnly, int page, int pageSize, CancellationToken token)
    {
        await RequireAsync(actor, recorder: false, token);
        var list = PurchasingValidation.CleanPage(search, page, pageSize);
        var query = ReimbursementBalances.Query(db);
        if (employeeId.HasValue)
        {
            query = query.Where(r => r.EmployeeId == employeeId);
        }

        if (list.Pattern is string pattern)
        {
            query = query.Where(r => EF.Functions.ILike(r.EmployeeName, pattern, "\\"));
        }

        if (outstandingOnly)
        {
            query = query.Where(r => r.Paid < r.Approved);
        }

        return await runner.ReadSnapshotAsync(async ct =>
        {
            var count = await query.CountAsync(ct);
            var rows = await query.OrderBy(r => r.EmployeeName).ThenBy(r => r.EmployeeId)
                .ThenBy(r => r.ApprovedAt).ThenBy(r => r.Id)
                .Skip((list.Page - 1) * list.PageSize).Take(list.PageSize).ToListAsync(ct);
            return new ReimbursementPage(rows.Select(Option).ToArray(), list.Page, list.PageSize, count);
        }, token);
    }

    public async Task<ReimbursementReceipt> RecordAsync(Caller actor, ReimbursementPayoutInput input, CancellationToken token)
    {
        await RequireAsync(actor, recorder: true, token);
        if (input.IdempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        if (input.ReimbursementId == Guid.Empty)
        {
            throw RequestException.Validation("reimbursementId", "Choose an approved reimbursement.");
        }

        var zone = await db.CompanyProfiles.Select(p => p.TimeZone).SingleOrDefaultAsync(token);
        var (accountId, amount, date) = SupplierPaymentValidation.RequireFunding(
            input.AccountId, input.Amount, input.BusinessOn, Today(clock.GetUtcNow(), zone));
        var scope = new IdempotencyScope(actor.UserId, ReimbursementPayoutRules.Command, input.IdempotencyKey,
            RequestFingerprint.Of(new Dictionary<string, string?>
            {
                ["reimbursementId"] = input.ReimbursementId.ToString("D"),
                ["accountId"] = accountId.ToString("D"),
                ["amount"] = FormatWhole(amount),
                ["businessOn"] = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            }), IdempotencyRecord.Financial);
        return await runner.RunIdempotentAsync(scope,
            (context, ct) => PostAsync(actor, input.ReimbursementId, accountId, amount, date, context, ct),
            (id, ct) => ReceiptAsync(actor, id, ct), token);
    }

    private async Task<IdempotencyOutcome> PostAsync(Caller actor, Guid reimbursementId, Guid accountId, decimal amount,
        DateOnly date, ICommandContext context, CancellationToken token)
    {
        await ReimbursementBalances.RequireOpeningRecorder(db, reimbursementId, actor.UserId, token, context);
        await context.AcquireAsync(FinanceAdvisoryLocks.Account(accountId), token);
        await context.AcquireAsync(FinanceAdvisoryLocks.Reimbursement(reimbursementId), token);
        await RequireAsync(actor, recorder: true, token);
        var balance = await ReimbursementBalances.Query(db).SingleOrDefaultAsync(r => r.Id == reimbursementId, token)
            ?? throw Missing();
        if (amount > balance.Approved - balance.Paid)
        {
            throw RequestException.Validation("amount", ReimbursementPayoutRules.OverRemaining);
        }

        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == accountId, token);
        if (account is null || account.Currency != AccountRules.Amd || account.Kind is not (AccountRules.Cash or AccountRules.Bank))
        {
            throw RequestException.Validation("accountId", SupplierPaymentRules.AccountMessage);
        }

        if (date < account.OpeningOn)
        {
            throw RequestException.Validation("businessOn", ReceiptRules.OpeningDateMessage);
        }

        var zone = await db.CompanyProfiles.Select(p => p.TimeZone).SingleOrDefaultAsync(token);
        if (date > Today(context.UtcNow, zone))
        {
            throw RequestException.Validation("businessOn", TransferRules.FutureDateMessage);
        }

        var last = await db.Movements.Where(m => m.AccountId == accountId).MaxAsync(m => (int?)m.PostingSequence, token);
        var movement = AccountMovementWriter.AddReimbursementPayout(db, reimbursementId, accountId, amount, date,
            (last ?? 0) + 1, actor.UserId, context.UtcNow);
        await context.FlushAsync(ModuleNames.Finance, token);

        // Validate the actual dated history including this uncommitted movement. A breach
        // rolls back the movement, its cap check and the runner's permanent claim together.
        var history = await FinanceLedger.LoadAsync(db, [accountId], token);
        var breach = EffectiveHistory.FirstBreach(account.OpeningAmount, FinanceLedger.Entries(history, accountId));
        if (breach.HasValue)
        {
            var reason = breach < 0m ? SupplierPaymentRules.BelowZeroMessage : SupplierPaymentRules.AboveCeilingMessage;
            throw RequestException.Validation("accountId", $"{account.Name}: {reason}");
        }

        return new IdempotencyOutcome(ReimbursementPayoutRules.Purpose, movement.Id);
    }

    public async Task<ReimbursementReceipt> RecoverAsync(Caller actor, Guid key, CancellationToken token)
    {
        await RequireAsync(actor, recorder: true, token);
        var resource = await runner.ReadCommittedResourceAsync(actor.UserId, ReimbursementPayoutRules.Command, key, token);
        return resource is CommittedResource { ResourceType: ReimbursementPayoutRules.Purpose } found
            ? await ReceiptAsync(actor, found.ResourceId, token) : throw Missing();
    }

    private Task<ReimbursementReceipt> ReceiptAsync(Caller actor, Guid id, CancellationToken token) =>
        runner.ReadSnapshotAsync(async ct =>
        {
            await RequireAsync(actor, recorder: true, ct);
            var movement = await db.Movements.AsNoTracking().SingleAsync(m => m.Id == id && m.ReimbursementId != null, ct);
            var row = await ReimbursementBalances.Query(db).SingleAsync(r => r.Id == movement.ReimbursementId, ct);
            await ReimbursementBalances.RequireOpeningRecorder(db, row.Id, actor.UserId, ct);
            return new ReimbursementReceipt(id, movement.AccountId, FormatWhole(movement.Amount), movement.BusinessOn, Option(row));
        }, token);

    private async Task RequireAsync(Caller actor, bool recorder, CancellationToken token)
    {
        var grants = await db.Users.Where(u => u.Id == actor.UserId && u.IsActive)
            .SelectMany(u => u.RoleAssignments).SelectMany(a => a.Role.PermissionAssignments)
            .Select(a => a.Permission.Code).ToListAsync(token);
        if (!grants.Contains(PermissionCatalog.ViewEmployeeMoneyCode)
            || (recorder && (!grants.Contains(PermissionCatalog.RecordReimbursementPayoutsCode) || !grants.Contains(PermissionCatalog.ViewAccountsCode))))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You cannot access this reimbursement operation.", StatusCodes.Status403Forbidden);
        }
    }

    private static ReimbursementOption Option(ReimbursementBalances.Row row) =>
        new(row.Id, row.EmployeeId, row.EmployeeName, row.ApprovedAt, FormatWhole(row.Approved), FormatWhole(row.Paid),
            FormatWhole(row.Approved - row.Paid), AccountRules.Amd);

    private static RequestException Missing() =>
        new(ErrorCodes.NotFound, "The reimbursement record was not found.", StatusCodes.Status404NotFound);
}
