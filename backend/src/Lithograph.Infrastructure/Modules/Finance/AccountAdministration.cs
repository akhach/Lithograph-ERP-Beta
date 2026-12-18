using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed class AccountAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    TimeProvider clock,
    IAccountCreateFault faults,
    IAccountReadFault reads) : IAccountAdministration
{
    public Task<AccountListResponse> ListAsync(
        Caller actor,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        RequireView(actor);
        var list = CleanPage(search, page, pageSize);
        return runner.ReadSnapshotAsync(token => ReadListAsync(actor, list, token), cancellationToken);
    }

    public Task<AccountResponse> ReadAsync(Caller actor, Guid accountId, CancellationToken cancellationToken = default)
    {
        RequireView(actor);
        return ReadOneAsync(actor, accountId, cancellationToken);
    }

    public async Task<AccountResponse> CreateAsync(
        Caller actor,
        AccountInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        RequireManage(actor);
        var today = AccountValidation.Today(clock.GetUtcNow(), await TimeZoneIdAsync(cancellationToken));
        var draft = AccountValidation.Normalize(input, today);
        RequireEmployeePermission(actor, draft.ResponsibleEmployeeId);
        var scope = AccountValidation.Scope(actor.UserId, idempotencyKey, draft);
        return await runner.RunIdempotentAsync(
            scope,
            async (context, token) =>
            {
                RequireManage(actor);
                var currentToday = AccountValidation.Today(context.UtcNow, await TimeZoneIdAsync(token));
                if (draft.OpeningOn > currentToday)
                {
                    throw RequestException.Validation("openingOn", AccountRules.FutureDateMessage);
                }
                if (await db.OpeningRevisions.AnyAsync(r => r.Action == "confirm" && r.StartingOn > draft.OpeningOn, token))
                    throw RequestException.Validation("openingOn", "Accounts cannot predate financial initialization.");

                RequireEmployeePermission(actor, draft.ResponsibleEmployeeId);
                var accountId = Guid.CreateVersion7();
                await context.AcquireAsync(FinanceAdvisoryLocks.Account(accountId), token);
                if (draft.ResponsibleEmployeeId is Guid employeeId
                    && !await db.Employees.AnyAsync(employee => employee.Id == employeeId, token))
                {
                    throw RequestException.Validation("responsibleEmployeeId", "Choose a responsible employee.");
                }

                db.Accounts.Add(NewAccount(accountId, draft, actor.UserId, idempotencyKey, context.UtcNow));
                await context.FlushAsync(ModuleNames.Finance, token);
                faults.AfterAccountFlush();
                await faults.AfterAccountHeldAsync(token);
                return new IdempotencyOutcome(AccountRules.Resource, accountId);
            },
            (accountId, token) => ReadForActorAsync(actor, accountId, token),
            cancellationToken);
    }

    internal static MoneyAccount NewAccount(Guid id, AccountDraft draft, Guid actor, Guid key, DateTimeOffset now) =>
        new()
        {
            Id = id,
            Name = draft.Name,
            Kind = draft.Kind,
            Currency = draft.Currency,
            OpeningAmount = draft.OpeningAmount,
            OpeningOn = draft.OpeningOn,
            ResponsibleEmployeeId = draft.ResponsibleEmployeeId,
            ActorUserId = actor,
            IdempotencyKey = key,
            RecordedAt = now,
        };

    public async Task<AccountResponse> ResolveAsync(Caller actor, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        RequireManage(actor);
        var committed = await runner.ReadCommittedResourceAsync(actor.UserId, AccountRules.CreateCommand, idempotencyKey, cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != AccountRules.Resource)
        {
            throw NotMatched();
        }

        return await ReadForActorAsync(actor, resource.ResourceId, cancellationToken);
    }

    private async Task<AccountResponse> ReadForActorAsync(Caller actor, Guid accountId, CancellationToken cancellationToken)
    {
        RequireManage(actor);
        return await ReadOneAsync(actor, accountId, cancellationToken);
    }

    private Task<AccountResponse> ReadOneAsync(Caller actor, Guid accountId, CancellationToken cancellationToken) =>
        runner.ReadSnapshotAsync(
            async token =>
            {
                var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == accountId, token);
                if (account is null)
                {
                    throw NotMatched();
                }

                return await ProjectAsync(actor, account, token);
            },
            cancellationToken);

    private async Task<AccountListResponse> ReadListAsync(Caller actor, AccountPage list, CancellationToken cancellationToken)
    {
        var query = db.Accounts.AsNoTracking();
        if (list.Pattern is not null)
        {
            query = query.Where(account => EF.Functions.ILike(account.Name, list.Pattern, "\\"));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        await reads.AfterAccountListCountAsync(cancellationToken);
        var openingTotal = totalCount == 0
            ? 0m
            : await query.SumAsync(account => account.OpeningAmount, cancellationToken);
        var filteredIds = totalCount == 0
            ? new List<Guid>()
            : await query.Select(account => account.Id).ToListAsync(cancellationToken);
        var filteredSnapshot = await FinanceLedger.LoadAsync(db, filteredIds, cancellationToken);
        var movementTotal = filteredIds.Sum(accountId => FinanceLedger.Signed(filteredSnapshot, accountId));
        var balanceTotal = AccountBalances.Current(openingTotal, movementTotal);
        var rows = await query
            .OrderBy(account => account.Name)
            .ThenBy(account => account.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .ToListAsync(cancellationToken);
        var sums = await MovementSumsAsync(rows.Select(account => account.Id).ToArray(), cancellationToken);
        var employees = await EmployeesAsync(actor, rows, cancellationToken);
        var accounts = rows.Select(account => Project(account, employees, sums.GetValueOrDefault(account.Id))).ToArray();
        return new AccountListResponse(
            accounts,
            AccountRules.Amd,
            AccountValidation.FormatWhole(balanceTotal),
            list.Page,
            list.PageSize,
            totalCount);
    }

    public Task<AccountHistoryResponse> HistoryAsync(
        Caller actor,
        Guid accountId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        RequireView(actor);
        var list = CleanPage(null, page, pageSize);
        // Naming only the employee return would identify a loan receipt by elimination.
        var canDistinguishReturns = actor.Permissions.Contains(PermissionCatalog.ViewEmployeeMoneyCode)
            && actor.Permissions.Contains(LoanAccess.View);
        return runner.ReadSnapshotAsync(token => ReadHistoryAsync(accountId, list, canDistinguishReturns, token), cancellationToken);
    }

    private async Task<AccountHistoryResponse> ReadHistoryAsync(Guid accountId, AccountPage list, bool canDistinguishReturns, CancellationToken cancellationToken)
    {
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == accountId, cancellationToken);
        if (account is null)
        {
            throw NotMatched();
        }

        var snapshot = await FinanceLedger.LoadAsync(db, [accountId], cancellationToken);
        var ordered = FinanceLedger.Entries(snapshot, accountId);
        var walked = EffectiveHistory.WithBalances(account.OpeningAmount, ordered);
        var signed = EffectiveHistory.SignedTotal(ordered);
        var rows = walked
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .ToArray();
        var counterpartyIds = rows
            .Select(row => row.Entry.CounterpartyAccountId)
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();
        var names = counterpartyIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await db.Accounts.AsNoTracking()
                .Where(candidate => counterpartyIds.Contains(candidate.Id))
                .Select(candidate => new { candidate.Id, candidate.Name })
                .ToDictionaryAsync(candidate => candidate.Id, candidate => candidate.Name, cancellationToken);
        var entries = rows.Select(row =>
        {
            var supplierPayment = row.Entry.Source == SupplierPaymentRules.Source;
            var supplierAdvance = row.Entry.Source == SupplierAdvanceRules.Source;
            var supplierRefund = row.Entry.Source == SupplierRefundRules.Source;
            var customerRefund = row.Entry.Source == CustomerRefundRules.Source;
            var expenseAdvance = row.Entry.Source == ExpenseAdvanceRules.Source;
            var expenseReturn = row.Entry.Source == ExpenseAdvanceReturnRules.Source;
            var receipt = row.Entry.Source == ReceiptRules.Source;
            var incoming = row.Entry.Direction == AccountMovementDirection.In;
            var privatePurpose = row.Entry.Source is ReimbursementPayoutRules.Purpose or SalaryPayment.Purpose or SalaryAdvance.Purpose or LoanEvent.Purpose
                || (expenseReturn && !canDistinguishReturns);
            var label = privatePurpose
                ? (incoming ? "Incoming payment" : "Outgoing payment")
                : expenseReturn
                ? ExpenseAdvanceReturnRules.Label
                : expenseAdvance
                ? ExpenseAdvanceRules.Label
                : customerRefund
                ? CustomerRefundRules.Label
                : supplierRefund
                ? SupplierRefundRules.Label
                : supplierAdvance
                    ? SupplierAdvanceRules.Label
                    : supplierPayment
                        ? SupplierPaymentRules.Label
                        : receipt
                            ? ReceiptRules.Label
                            : incoming ? "Transfer in" : "Transfer out";
            return new AccountHistoryEntry(
                row.Entry.MovementId,
                supplierPayment || supplierAdvance || supplierRefund || customerRefund || receipt || expenseAdvance || expenseReturn || privatePurpose ? null : row.Entry.RootId,
                row.Entry.Direction,
                label,
                AccountValidation.FormatWhole(row.Entry.Amount),
                AccountRules.Amd,
                row.Entry.BusinessOn.ToString("yyyy-MM-dd"),
                row.Entry.EconomicSequence,
                row.Entry.CounterpartyAccountId,
                row.Entry.CounterpartyAccountId is Guid counterpartyId ? names[counterpartyId] : null,
                AccountValidation.FormatWhole(row.BalanceAfter));
        }).ToArray();
        return new AccountHistoryResponse(
            account.Id,
            AccountValidation.FormatWhole(account.OpeningAmount),
            account.OpeningOn.ToString("yyyy-MM-dd"),
            AccountValidation.FormatWhole(AccountBalances.Current(account.OpeningAmount, signed)),
            account.Currency,
            entries,
            list.Page,
            list.PageSize,
            walked.Count);
    }

    private async Task<Dictionary<Guid, decimal>> MovementSumsAsync(IReadOnlyCollection<Guid> accountIds, CancellationToken cancellationToken)
    {
        if (accountIds.Count == 0)
        {
            return [];
        }

        var snapshot = await FinanceLedger.LoadAsync(db, accountIds, cancellationToken);
        return accountIds.ToDictionary(accountId => accountId, accountId => FinanceLedger.Signed(snapshot, accountId));
    }

    private async Task<AccountResponse> ProjectAsync(Caller actor, MoneyAccount account, CancellationToken cancellationToken)
    {
        var employees = await EmployeesAsync(actor, [account], cancellationToken);
        var sums = await MovementSumsAsync([account.Id], cancellationToken);
        return Project(account, employees, sums.GetValueOrDefault(account.Id));
    }

    private async Task<Dictionary<Guid, AccountEmployeeResponse>> EmployeesAsync(
        Caller actor,
        IReadOnlyList<MoneyAccount> accounts,
        CancellationToken cancellationToken)
    {
        if (!AccountValidation.CanNameEmployee(actor))
        {
            return [];
        }

        var ids = accounts
            .Where(account => account.ResponsibleEmployeeId is not null)
            .Select(account => account.ResponsibleEmployeeId!.Value)
            .Distinct()
            .ToArray();
        if (ids.Length == 0)
        {
            return [];
        }

        var rows = await db.Employees.AsNoTracking()
            .Where(employee => ids.Contains(employee.Id))
            .Select(employee => new AccountEmployeeResponse(
                employee.Id,
                employee.FullName,
                employee.Initials,
                employee.AvatarColor,
                employee.IsActive))
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(employee => employee.Id);
    }

    private static AccountResponse Project(
        MoneyAccount account,
        IReadOnlyDictionary<Guid, AccountEmployeeResponse> employees,
        decimal signedMovements)
    {
        var balance = AccountBalances.Current(account.OpeningAmount, signedMovements);
        AccountEmployeeResponse? employee = null;
        if (account.ResponsibleEmployeeId is Guid employeeId)
        {
            employees.TryGetValue(employeeId, out employee);
        }

        return new AccountResponse(
            account.Id,
            account.Name,
            account.Kind,
            account.Currency,
            AccountValidation.FormatWhole(account.OpeningAmount),
            account.OpeningOn.ToString("yyyy-MM-dd"),
            AccountValidation.FormatWhole(balance),
            account.RecordedAt,
            employee);
    }

    private Task<string?> TimeZoneIdAsync(CancellationToken cancellationToken) =>
        db.CompanyProfiles.AsNoTracking().Select(profile => profile.TimeZone).SingleOrDefaultAsync(cancellationToken);

    private static void RequireView(Caller actor)
    {
        if (!AccountValidation.CanView(actor))
        {
            throw Forbidden();
        }
    }

    private static void RequireManage(Caller actor)
    {
        if (!AccountValidation.CanManage(actor))
        {
            throw Forbidden();
        }
    }

    private static void RequireEmployeePermission(Caller actor, Guid? employeeId)
    {
        if (employeeId is not null && !AccountValidation.CanNameEmployee(actor))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission to name a responsible employee.", 403);
        }
    }

    private static AccountPage CleanPage(string? search, int page, int pageSize)
    {
        if (page < 1)
        {
            throw RequestException.Validation("page", "Page must be 1 or greater.");
        }

        if (pageSize is not (50 or 100))
        {
            throw RequestException.Validation("pageSize", "Choose a page size of 50 or 100.");
        }

        var term = search?.Trim();
        if (term is { Length: > AccountRules.NameMax })
        {
            throw RequestException.Validation("search", AccountRules.NameMessage);
        }

        var pattern = string.IsNullOrEmpty(term)
            ? null
            : "%" + term.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
        return new AccountPage(pattern, page, pageSize);
    }

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission for this action.", 403);

    private static RequestException NotMatched() =>
        new(ErrorCodes.NotFound, "This account could not be matched.", 404);

    private sealed record AccountPage(string? Pattern, int Page, int PageSize);
}
