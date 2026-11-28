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

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed class ExpenseAdvanceAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    TimeProvider clock,
    IExpenseAdvanceFault faults) : IExpenseAdvances
{
    public async Task<ExpenseAdvanceResponse> CreateAsync(
        Caller actor,
        ExpenseAdvanceInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        RequireKey(idempotencyKey);
        await RequireRecordAsync(actor, cancellationToken);
        var today = AccountValidation.Today(clock.GetUtcNow(), await TimeZoneIdAsync(cancellationToken));
        var draft = ExpenseAdvanceValidation.NormalizeIssue(input, today);
        return await runner.RunIdempotentAsync(
            ExpenseAdvanceValidation.IssueScope(actor.UserId, idempotencyKey, draft),
            (context, token) => PostIssueAsync(actor, draft, idempotencyKey, context, token),
            (advanceId, token) => ReadIssueAsync(actor, advanceId, token),
            cancellationToken);
    }

    public async Task<ExpenseAdvanceResponse> ResolveIssueAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        await RequireRecordAsync(actor, cancellationToken);
        var committed = await CommittedAsync(actor, ExpenseAdvanceRules.Command, ExpenseAdvanceRules.Resource, idempotencyKey, cancellationToken);
        return await ReadIssueAsync(actor, committed, cancellationToken);
    }

    public Task<ExpenseAdvanceBalanceResponse> ReadAsync(
        Caller actor,
        Guid advanceId,
        CancellationToken cancellationToken = default)
    {
        return runner.ReadSnapshotAsync(
            async token =>
            {
                await RequireEmployeeMoneyAsync(actor, token);
                var advance = await db.ExpenseAdvances.AsNoTracking()
                    .SingleOrDefaultAsync(row => row.Id == advanceId, token)
                    ?? throw NotFound(ExpenseAdvanceRules.NotFoundMessage);
                var figures = await FiguresAsync(advance.Id, token);
                return ProjectBalance(advance, figures);
            },
            cancellationToken);
    }

    public async Task<ExpenseAdvanceListPage> ListAsync(
        Caller actor,
        bool outstandingOnly,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        await RequireEmployeeMoneyAsync(actor, cancellationToken);
        var list = PurchasingValidation.CleanPage(search, page, pageSize);
        var applications = db.ExpenseAdvanceApplications.AsNoTracking();
        var returns = db.ExpenseAdvanceReturns.AsNoTracking();
        var query =
            from advance in db.ExpenseAdvances.AsNoTracking()
            join employee in db.Employees.AsNoTracking() on advance.EmployeeId equals employee.Id
            select new
            {
                advance.Id,
                advance.EmployeeId,
                EmployeeName = employee.FullName,
                advance.BusinessOn,
                advance.Currency,
                Issued = advance.Amount,
                Applied = applications.Where(row => row.AdvanceId == advance.Id).Sum(row => (decimal?)row.Amount) ?? 0m,
                Returned = returns.Where(row => row.AdvanceId == advance.Id).Sum(row => (decimal?)row.Amount) ?? 0m,
            };
        if (list.Pattern is string pattern)
        {
            query = query.Where(row => EF.Functions.ILike(row.EmployeeName, pattern, "\\"));
        }

        if (outstandingOnly)
        {
            query = query.Where(row => row.Issued - row.Applied - row.Returned > 0m);
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderBy(row => row.EmployeeName)
            .ThenByDescending(row => row.BusinessOn)
            .ThenBy(row => row.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .ToListAsync(cancellationToken);
        var items = rows.Select(row => new ExpenseAdvanceListItem(
            row.Id,
            row.EmployeeId,
            row.EmployeeName,
            AccountValidation.FormatWhole(row.Issued),
            AccountValidation.FormatWhole(row.Applied),
            AccountValidation.FormatWhole(row.Returned),
            AccountValidation.FormatWhole(row.Issued - row.Applied - row.Returned),
            row.Currency,
            row.BusinessOn.ToString("yyyy-MM-dd"))).ToArray();
        return new ExpenseAdvanceListPage(items, list.Page, list.PageSize, total);
    }

    public async Task<ExpenseAdvanceEmployeePage> ListEmployeesAsync(
        Caller actor,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        await RequireRecordAsync(actor, cancellationToken);
        var list = PurchasingValidation.CleanPage(search, page, pageSize);
        var query = db.Employees.AsNoTracking().Where(employee => employee.IsActive);
        if (list.Pattern is string pattern)
        {
            query = query.Where(employee => EF.Functions.ILike(employee.FullName, pattern, "\\"));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(employee => employee.FullName)
            .ThenBy(employee => employee.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .Select(employee => new ExpenseAdvanceEmployeeOption(employee.Id, employee.FullName))
            .ToListAsync(cancellationToken);
        return new ExpenseAdvanceEmployeePage(items, list.Page, list.PageSize, total);
    }

    public async Task<ExpenseAdvanceApplicationResponse> ApplyAsync(
        Caller actor,
        ExpenseAdvanceApplicationInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        RequireKey(idempotencyKey);
        await RequireApplyAsync(actor, cancellationToken);
        var draft = ExpenseAdvanceValidation.NormalizeApplication(input);
        return await runner.RunIdempotentAsync(
            ExpenseAdvanceValidation.ApplicationScope(actor.UserId, idempotencyKey, draft),
            (context, token) => PostApplicationAsync(actor, draft, idempotencyKey, context, token),
            (applicationId, token) => ReadApplicationAsync(actor, applicationId, token),
            cancellationToken);
    }

    public async Task<ExpenseAdvanceApplicationResponse> ResolveApplicationAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        await RequireApplyAsync(actor, cancellationToken);
        var committed = await CommittedAsync(
            actor,
            ExpenseAdvanceApplicationRules.Command,
            ExpenseAdvanceApplicationRules.Resource,
            idempotencyKey,
            cancellationToken);
        return await ReadApplicationAsync(actor, committed, cancellationToken);
    }

    public async Task<ExpenseAdvanceReturnResponse> ReturnAsync(
        Caller actor,
        ExpenseAdvanceReturnInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        RequireKey(idempotencyKey);
        await RequireRecordAsync(actor, cancellationToken);
        var today = AccountValidation.Today(clock.GetUtcNow(), await TimeZoneIdAsync(cancellationToken));
        var draft = ExpenseAdvanceValidation.NormalizeReturn(input, today);
        return await runner.RunIdempotentAsync(
            ExpenseAdvanceValidation.ReturnScope(actor.UserId, idempotencyKey, draft),
            (context, token) => PostReturnAsync(actor, draft, idempotencyKey, context, token),
            (returnId, token) => ReadReturnAsync(actor, returnId, token),
            cancellationToken);
    }

    public async Task<ExpenseAdvanceReturnResponse> ResolveReturnAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        await RequireRecordAsync(actor, cancellationToken);
        var committed = await CommittedAsync(actor, ExpenseAdvanceReturnRules.Command, ExpenseAdvanceReturnRules.Resource, idempotencyKey, cancellationToken);
        return await ReadReturnAsync(actor, committed, cancellationToken);
    }

    private async Task<IdempotencyOutcome> PostIssueAsync(
        Caller actor,
        ExpenseAdvanceDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        await RequireRecordAsync(actor, cancellationToken);
        await context.AcquireAsync(FinanceAdvisoryLocks.Account(draft.AccountId), cancellationToken);
        var today = AccountValidation.Today(context.UtcNow, await TimeZoneIdAsync(cancellationToken));
        if (draft.BusinessOn > today)
        {
            throw RequestException.Validation("businessOn", TransferRules.FutureDateMessage);
        }

        var account = await RequireAccountAsync(draft.AccountId, cancellationToken);
        if (draft.BusinessOn < account.OpeningOn)
        {
            throw RequestException.Validation("businessOn", ReceiptRules.OpeningDateMessage);
        }

        var employee = await db.Employees.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == draft.EmployeeId, cancellationToken);
        if (employee is null || !employee.IsActive)
        {
            throw RequestException.Validation("employeeId", ExpenseAdvanceRules.EmployeeMessage);
        }

        var advanceId = Guid.CreateVersion7();
        var sequence = await NextSequenceAsync(account.Id, cancellationToken);
        await RejectBalanceAsync(
            account,
            new LedgerMovement(
                Guid.CreateVersion7(),
                account.Id,
                null,
                null,
                AccountMovementDirection.Out,
                ExpenseAdvanceRules.Purpose,
                null,
                draft.Amount,
                draft.BusinessOn,
                sequence,
                ExpenseAdvanceId: advanceId),
            cancellationToken);

        db.ExpenseAdvances.Add(new ExpenseAdvance
        {
            Id = advanceId,
            EmployeeId = employee.Id,
            AccountId = account.Id,
            Amount = draft.Amount,
            Currency = draft.Currency,
            BusinessOn = draft.BusinessOn,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = context.UtcNow,
        });
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        AccountMovementWriter.AddExpenseAdvance(
            db,
            account.Id,
            advanceId,
            draft.Amount,
            draft.Currency,
            draft.BusinessOn,
            sequence,
            actor.UserId,
            context.UtcNow);
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        faults.BeforeCommit();
        return new IdempotencyOutcome(ExpenseAdvanceRules.Resource, advanceId);
    }

    private async Task<IdempotencyOutcome> PostApplicationAsync(
        Caller actor,
        ExpenseAdvanceApplicationDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        await RequireApplyAsync(actor, cancellationToken);
        await context.AcquireAsync(FinanceAdvisoryLocks.ExpenseAdvance(draft.AdvanceId), cancellationToken);
        await context.AcquireAsync(FinanceAdvisoryLocks.Payable(draft.PurchaseId), cancellationToken);
        var advance = await db.ExpenseAdvances.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == draft.AdvanceId, cancellationToken)
            ?? throw NotFound(ExpenseAdvanceRules.NotFoundMessage);
        var obligation = await db.Obligations.AsNoTracking().SingleOrDefaultAsync(
            row => row.Kind == FinanceRules.SupplierPayable && row.OwnerId == draft.PurchaseId,
            cancellationToken) ?? throw NotFound(ExpenseAdvanceApplicationRules.NotFoundMessage);
        var figures = await FiguresAsync(advance.Id, cancellationToken);
        if (draft.Amount > figures.Held)
        {
            throw RequestException.Validation("amount", ExpenseAdvanceRules.OverHeldMessage);
        }

        var payable = await db.ObligationAdjustments.AsNoTracking()
            .Where(row => row.ObligationId == obligation.Id)
            .SumAsync(row => (decimal?)row.Delta, cancellationToken) ?? 0m;
        var applied = await SupplierPayableBalance.AppliedAsync(db, obligation.Id, cancellationToken);
        if (draft.Amount > payable - applied)
        {
            throw RequestException.Validation("amount", ExpenseAdvanceApplicationRules.OverPayableMessage);
        }

        var applicationId = Guid.CreateVersion7();
        db.ExpenseAdvanceApplications.Add(new ExpenseAdvanceApplication
        {
            Id = applicationId,
            AdvanceId = advance.Id,
            PurchaseId = draft.PurchaseId,
            ObligationId = obligation.Id,
            Amount = draft.Amount,
            Currency = AccountRules.Amd,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = context.UtcNow,
        });
        try
        {
            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        }
        catch (DbUpdateException exception) when (Capacity(exception) is string field)
        {
            throw RequestException.Validation(
                "amount",
                field == "payable" ? ExpenseAdvanceApplicationRules.OverPayableMessage : ExpenseAdvanceRules.OverHeldMessage);
        }

        faults.BeforeCommit();
        return new IdempotencyOutcome(ExpenseAdvanceApplicationRules.Resource, applicationId);
    }

    private async Task<IdempotencyOutcome> PostReturnAsync(
        Caller actor,
        ExpenseAdvanceReturnDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        await RequireRecordAsync(actor, cancellationToken);
        await context.AcquireAsync(FinanceAdvisoryLocks.Account(draft.AccountId), cancellationToken);
        await context.AcquireAsync(FinanceAdvisoryLocks.ExpenseAdvance(draft.AdvanceId), cancellationToken);
        var today = AccountValidation.Today(context.UtcNow, await TimeZoneIdAsync(cancellationToken));
        if (draft.BusinessOn > today)
        {
            throw RequestException.Validation("businessOn", TransferRules.FutureDateMessage);
        }

        var account = await RequireAccountAsync(draft.AccountId, cancellationToken);
        if (draft.BusinessOn < account.OpeningOn)
        {
            throw RequestException.Validation("businessOn", ReceiptRules.OpeningDateMessage);
        }

        var advance = await db.ExpenseAdvances.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == draft.AdvanceId, cancellationToken)
            ?? throw NotFound(ExpenseAdvanceRules.NotFoundMessage);
        var figures = await FiguresAsync(advance.Id, cancellationToken);
        if (draft.Amount > figures.Held)
        {
            throw RequestException.Validation("amount", ExpenseAdvanceRules.OverHeldMessage);
        }

        var returnId = Guid.CreateVersion7();
        var sequence = await NextSequenceAsync(account.Id, cancellationToken);
        await RejectBalanceAsync(
            account,
            new LedgerMovement(
                Guid.CreateVersion7(),
                account.Id,
                null,
                null,
                AccountMovementDirection.In,
                ExpenseAdvanceReturnRules.Purpose,
                null,
                draft.Amount,
                draft.BusinessOn,
                sequence,
                ExpenseAdvanceReturnId: returnId),
            cancellationToken);
        db.ExpenseAdvanceReturns.Add(new ExpenseAdvanceReturn
        {
            Id = returnId,
            AdvanceId = advance.Id,
            AccountId = account.Id,
            Amount = draft.Amount,
            Currency = draft.Currency,
            BusinessOn = draft.BusinessOn,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = context.UtcNow,
        });
        try
        {
            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        }
        catch (DbUpdateException exception) when (Capacity(exception) is not null)
        {
            throw RequestException.Validation("amount", ExpenseAdvanceRules.OverHeldMessage);
        }

        AccountMovementWriter.AddExpenseAdvanceReturn(
            db,
            account.Id,
            returnId,
            draft.Amount,
            draft.Currency,
            draft.BusinessOn,
            sequence,
            actor.UserId,
            context.UtcNow);
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        faults.BeforeCommit();
        return new IdempotencyOutcome(ExpenseAdvanceReturnRules.Resource, returnId);
    }

    private async Task RejectBalanceAsync(
        MoneyAccount account,
        LedgerMovement prospective,
        CancellationToken cancellationToken)
    {
        var snapshot = await FinanceLedger.LoadAsync(db, [account.Id], cancellationToken);
        var entries = EffectiveHistory.ForAccount(
            account.Id,
            snapshot.Movements.Append(prospective).ToArray(),
            snapshot.Transfers,
            snapshot.Corrections,
            snapshot.Receipts,
            snapshot.ReceiptCorrections,
            snapshot.SupplierPayments,
            snapshot.SupplierPaymentCorrections,
            snapshot.SupplierAdvances,
            snapshot.SupplierAdvanceCorrections,
            snapshot.SupplierRefunds,
            snapshot.SupplierRefundCorrections,
            snapshot.CustomerRefunds,
            snapshot.CustomerRefundCorrections);
        var breach = EffectiveHistory.FirstBreach(account.OpeningAmount, entries);
        if (breach is not null)
        {
            var message = breach < 0m ? SupplierPaymentRules.BelowZeroMessage : SupplierPaymentRules.AboveCeilingMessage;
            throw RequestException.Validation("accountId", $"{account.Name}: {message}");
        }
    }

    private async Task<ExpenseAdvanceResponse> ReadIssueAsync(Caller actor, Guid advanceId, CancellationToken cancellationToken)
    {
        await RequireRecordAsync(actor, cancellationToken);
        return await runner.ReadSnapshotAsync(
            async token =>
            {
                var advance = await db.ExpenseAdvances.AsNoTracking()
                    .SingleOrDefaultAsync(row => row.Id == advanceId, token)
                    ?? throw NotFound(ExpenseAdvanceRules.NotFoundMessage);
                var figures = await FiguresAsync(advance.Id, token);
                return new ExpenseAdvanceResponse(
                    advance.Id,
                    advance.EmployeeId,
                    advance.AccountId,
                    AccountValidation.FormatWhole(advance.Amount),
                    advance.Currency,
                    advance.BusinessOn.ToString("yyyy-MM-dd"),
                    AccountValidation.FormatWhole(figures.Held),
                    advance.RecordedAt.ToString("O"));
            },
            cancellationToken);
    }

    private async Task<ExpenseAdvanceApplicationResponse> ReadApplicationAsync(
        Caller actor,
        Guid applicationId,
        CancellationToken cancellationToken)
    {
        await RequireApplyAsync(actor, cancellationToken);
        return await runner.ReadSnapshotAsync(
            async token =>
            {
                var application = await db.ExpenseAdvanceApplications.AsNoTracking()
                    .SingleOrDefaultAsync(row => row.Id == applicationId, token)
                    ?? throw NotFound(ExpenseAdvanceApplicationRules.NotFoundMessage);
                var figures = await FiguresAsync(application.AdvanceId, token);
                var payable = await db.ObligationAdjustments.AsNoTracking()
                    .Where(row => row.ObligationId == application.ObligationId)
                    .SumAsync(row => (decimal?)row.Delta, token) ?? 0m;
                var applied = await SupplierPayableBalance.AppliedAsync(db, application.ObligationId, token);
                return new ExpenseAdvanceApplicationResponse(
                    application.Id,
                    application.AdvanceId,
                    application.PurchaseId,
                    AccountValidation.FormatWhole(application.Amount),
                    application.Currency,
                    AccountValidation.FormatWhole(figures.Held),
                    AccountValidation.FormatWhole(payable - applied));
            },
            cancellationToken);
    }

    private async Task<ExpenseAdvanceReturnResponse> ReadReturnAsync(Caller actor, Guid returnId, CancellationToken cancellationToken)
    {
        await RequireRecordAsync(actor, cancellationToken);
        return await runner.ReadSnapshotAsync(
            async token =>
            {
                var row = await db.ExpenseAdvanceReturns.AsNoTracking()
                    .SingleOrDefaultAsync(candidate => candidate.Id == returnId, token)
                    ?? throw NotFound(ExpenseAdvanceReturnRules.NotFoundMessage);
                var figures = await FiguresAsync(row.AdvanceId, token);
                return new ExpenseAdvanceReturnResponse(
                    row.Id,
                    row.AdvanceId,
                    row.AccountId,
                    AccountValidation.FormatWhole(row.Amount),
                    row.Currency,
                    row.BusinessOn.ToString("yyyy-MM-dd"),
                    AccountValidation.FormatWhole(figures.Held),
                    row.RecordedAt.ToString("O"));
            },
            cancellationToken);
    }

    private static ExpenseAdvanceBalanceResponse ProjectBalance(ExpenseAdvance advance, ExpenseAdvanceFigures figures) =>
        new(
            advance.Id,
            advance.EmployeeId,
            AccountValidation.FormatWhole(figures.Issued),
            AccountValidation.FormatWhole(figures.Applied),
            AccountValidation.FormatWhole(figures.Returned),
            AccountValidation.FormatWhole(figures.Held),
            advance.Currency);

    private async Task<ExpenseAdvanceFigures> FiguresAsync(Guid advanceId, CancellationToken cancellationToken)
    {
        var issued = await db.ExpenseAdvances.AsNoTracking()
            .Where(row => row.Id == advanceId)
            .Select(row => row.Amount)
            .SingleAsync(cancellationToken);
        var applied = await db.ExpenseAdvanceApplications.AsNoTracking()
            .Where(row => row.AdvanceId == advanceId)
            .SumAsync(row => (decimal?)row.Amount, cancellationToken) ?? 0m;
        var returned = await db.ExpenseAdvanceReturns.AsNoTracking()
            .Where(row => row.AdvanceId == advanceId)
            .SumAsync(row => (decimal?)row.Amount, cancellationToken) ?? 0m;
        return new ExpenseAdvanceFigures(issued, applied, returned);
    }

    private async Task<MoneyAccount> RequireAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(row => row.Id == accountId, cancellationToken);
        if (account is null
            || !string.Equals(account.Currency, AccountRules.Amd, StringComparison.Ordinal)
            || account.Kind is not (AccountRules.Cash or AccountRules.Bank))
        {
            throw RequestException.Validation("accountId", SupplierPaymentRules.AccountMessage);
        }

        return account;
    }

    private async Task<int> NextSequenceAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var max = await db.Movements
            .Where(movement => movement.AccountId == accountId)
            .MaxAsync(movement => (int?)movement.PostingSequence, cancellationToken);
        return (max ?? 0) + 1;
    }

    private async Task<Guid> CommittedAsync(
        Caller actor,
        string command,
        string resource,
        Guid idempotencyKey,
        CancellationToken cancellationToken)
    {
        var committed = await runner.ReadCommittedResourceAsync(actor.UserId, command, idempotencyKey, cancellationToken);
        if (committed is not CommittedResource found || found.ResourceType != resource)
        {
            throw NotFound(ExpenseAdvanceRules.NotFoundMessage);
        }

        return found.ResourceId;
    }

    private async Task RequireRecordAsync(Caller actor, CancellationToken cancellationToken)
    {
        var current = await ReloadAsync(actor, cancellationToken);
        if (current is null || !ExpenseAdvanceValidation.CanRecord(current))
        {
            throw Forbidden(ExpenseAdvanceRules.PermissionMessage);
        }
    }

    private async Task RequireApplyAsync(Caller actor, CancellationToken cancellationToken)
    {
        var current = await ReloadAsync(actor, cancellationToken);
        if (current is null || !ExpenseAdvanceValidation.CanApply(current))
        {
            throw Forbidden(ExpenseAdvanceApplicationRules.PermissionMessage);
        }
    }

    private async Task RequireEmployeeMoneyAsync(Caller actor, CancellationToken cancellationToken)
    {
        var current = await ReloadAsync(actor, cancellationToken);
        if (current is null || !ExpenseAdvanceValidation.CanReadEmployeeMoney(current))
        {
            throw Forbidden("Viewing an expense advance requires permission to view employee money.");
        }
    }

    private async Task<Caller?> ReloadAsync(Caller actor, CancellationToken cancellationToken)
    {
        var active = await db.Users.AsNoTracking().AnyAsync(
            user => user.Id == actor.UserId && user.IsActive,
            cancellationToken);
        if (!active)
        {
            return null;
        }

        var codes = await (
            from userRole in db.UserRoles.AsNoTracking()
            join grant in db.RolePermissions.AsNoTracking() on userRole.RoleId equals grant.RoleId
            join permission in db.Permissions.AsNoTracking() on grant.PermissionId equals permission.Id
            where userRole.UserId == actor.UserId
            select permission.Code).ToListAsync(cancellationToken);
        return new Caller(actor.UserId, actor.Username, codes.ToHashSet(StringComparer.Ordinal));
    }

    private Task<string?> TimeZoneIdAsync(CancellationToken cancellationToken) =>
        db.CompanyProfiles.AsNoTracking().Select(profile => profile.TimeZone).SingleOrDefaultAsync(cancellationToken);

    private static void RequireKey(Guid idempotencyKey)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }
    }

    private static string? Capacity(DbUpdateException exception)
    {
        var message = exception.GetBaseException().Message;
        if (message.Contains("still held", StringComparison.OrdinalIgnoreCase))
        {
            return "held";
        }

        if (message.Contains("exceed the payable", StringComparison.OrdinalIgnoreCase))
        {
            return "payable";
        }

        return null;
    }

    private static RequestException Forbidden(string message) =>
        new(ErrorCodes.Forbidden, message, StatusCodes.Status403Forbidden);

    private static RequestException NotFound(string message) =>
        new(ErrorCodes.NotFound, message, StatusCodes.Status404NotFound);
}
