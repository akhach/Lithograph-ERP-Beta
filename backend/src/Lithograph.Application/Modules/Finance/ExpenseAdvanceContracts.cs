using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;

namespace Lithograph.Application.Modules.Finance;

public interface IExpenseAdvances
{
    Task<ExpenseAdvanceResponse> CreateAsync(
        Caller actor,
        ExpenseAdvanceInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<ExpenseAdvanceResponse> ResolveIssueAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<ExpenseAdvanceBalanceResponse> ReadAsync(
        Caller actor,
        Guid advanceId,
        CancellationToken cancellationToken = default);

    Task<ExpenseAdvanceListPage> ListAsync(
        Caller actor,
        bool outstandingOnly,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<ExpenseAdvanceEmployeePage> ListEmployeesAsync(
        Caller actor,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<ExpenseAdvanceApplicationResponse> ApplyAsync(
        Caller actor,
        ExpenseAdvanceApplicationInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<ExpenseAdvanceApplicationResponse> ResolveApplicationAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<ExpenseAdvanceReturnResponse> ReturnAsync(
        Caller actor,
        ExpenseAdvanceReturnInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<ExpenseAdvanceReturnResponse> ResolveReturnAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);
}

public interface IExpenseAdvanceFault
{
    void BeforeCommit();
}

public sealed class NoExpenseAdvanceFault : IExpenseAdvanceFault
{
    public void BeforeCommit()
    {
    }
}

public sealed record ExpenseAdvanceInput(Guid? EmployeeId, Guid? AccountId, string? Amount, string? BusinessOn);

public sealed record ExpenseAdvanceApplicationInput(Guid? AdvanceId, Guid? PurchaseId, string? Amount);

public sealed record ExpenseAdvanceReturnInput(Guid? AdvanceId, Guid? AccountId, string? Amount, string? BusinessOn);

public sealed record ExpenseAdvanceResponse(
    Guid AdvanceId,
    Guid EmployeeId,
    Guid AccountId,
    string Amount,
    string Currency,
    string BusinessOn,
    string Held,
    string Recorded);

public sealed record ExpenseAdvanceListItem(
    Guid AdvanceId,
    Guid EmployeeId,
    string EmployeeName,
    string Issued,
    string Applied,
    string Returned,
    string Held,
    string Currency,
    string BusinessOn);

public sealed record ExpenseAdvanceListPage(
    IReadOnlyList<ExpenseAdvanceListItem> Items,
    int Page,
    int PageSize,
    int Total);

public sealed record ExpenseAdvanceEmployeeOption(Guid Id, string FullName);

public sealed record ExpenseAdvanceEmployeePage(
    IReadOnlyList<ExpenseAdvanceEmployeeOption> Items,
    int Page,
    int PageSize,
    int Total);

public sealed record ExpenseAdvanceBalanceResponse(
    Guid AdvanceId,
    Guid EmployeeId,
    string Issued,
    string Applied,
    string Returned,
    string Held,
    string Currency);

public sealed record ExpenseAdvanceApplicationResponse(
    Guid ApplicationId,
    Guid AdvanceId,
    Guid PurchaseId,
    string Amount,
    string Currency,
    string Held,
    string PayableRemaining);

public sealed record ExpenseAdvanceReturnResponse(
    Guid ReturnId,
    Guid AdvanceId,
    Guid AccountId,
    string Amount,
    string Currency,
    string BusinessOn,
    string Held,
    string Recorded);

public static class ExpenseAdvanceValidation
{
    public static bool CanRecord(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.RecordExpenseAdvancesCode)
        && actor.Permissions.Contains(PermissionCatalog.ViewAccountsCode)
        && actor.Permissions.Contains(PermissionCatalog.ViewEmployeeMoneyCode);

    public static bool CanApply(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.ApplyExpenseAdvancesCode)
        && actor.Permissions.Contains(PermissionCatalog.ViewEmployeeMoneyCode)
        && PurchaseValidation.CanRead(actor);

    public static bool CanReadEmployeeMoney(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.ViewEmployeeMoneyCode);

    public static ExpenseAdvanceDraft NormalizeIssue(ExpenseAdvanceInput input, DateOnly today)
    {
        if (input.EmployeeId is not Guid employeeId || employeeId == Guid.Empty)
        {
            throw RequestException.Validation("employeeId", ExpenseAdvanceRules.EmployeeMessage);
        }

        var funding = SupplierPaymentValidation.RequireFunding(input.AccountId, input.Amount, input.BusinessOn, today);
        return new ExpenseAdvanceDraft(employeeId, funding.AccountId, funding.Amount, AccountRules.Amd, funding.BusinessOn);
    }

    public static ExpenseAdvanceApplicationDraft NormalizeApplication(ExpenseAdvanceApplicationInput input)
    {
        if (input.AdvanceId is not Guid advanceId || advanceId == Guid.Empty)
        {
            throw RequestException.Validation("advanceId", ExpenseAdvanceRules.NotFoundMessage);
        }

        if (input.PurchaseId is not Guid purchaseId || purchaseId == Guid.Empty)
        {
            throw RequestException.Validation("purchaseId", ExpenseAdvanceApplicationRules.NotFoundMessage);
        }

        return new ExpenseAdvanceApplicationDraft(
            advanceId,
            purchaseId,
            PurchaseValidation.RequirePositiveWhole(input.Amount, "amount"));
    }

    public static ExpenseAdvanceReturnDraft NormalizeReturn(ExpenseAdvanceReturnInput input, DateOnly today)
    {
        if (input.AdvanceId is not Guid advanceId || advanceId == Guid.Empty)
        {
            throw RequestException.Validation("advanceId", ExpenseAdvanceRules.NotFoundMessage);
        }

        var funding = SupplierPaymentValidation.RequireFunding(input.AccountId, input.Amount, input.BusinessOn, today);
        return new ExpenseAdvanceReturnDraft(advanceId, funding.AccountId, funding.Amount, AccountRules.Amd, funding.BusinessOn);
    }

    public static IdempotencyScope IssueScope(Guid actorId, Guid idempotencyKey, ExpenseAdvanceDraft draft) =>
        new(
            actorId,
            ExpenseAdvanceRules.Command,
            idempotencyKey,
            RequestFingerprint.Of(new Dictionary<string, string?>
            {
                ["employeeId"] = draft.EmployeeId.ToString("D"),
                ["accountId"] = draft.AccountId.ToString("D"),
                ["amount"] = AccountValidation.FormatWhole(draft.Amount),
                ["businessOn"] = draft.BusinessOn.ToString("yyyy-MM-dd"),
            }),
            IdempotencyRecord.Financial);

    public static IdempotencyScope ApplicationScope(Guid actorId, Guid idempotencyKey, ExpenseAdvanceApplicationDraft draft) =>
        new(
            actorId,
            ExpenseAdvanceApplicationRules.Command,
            idempotencyKey,
            RequestFingerprint.Of(new Dictionary<string, string?>
            {
                ["advanceId"] = draft.AdvanceId.ToString("D"),
                ["purchaseId"] = draft.PurchaseId.ToString("D"),
                ["amount"] = AccountValidation.FormatWhole(draft.Amount),
            }),
            IdempotencyRecord.Financial);

    public static IdempotencyScope ReturnScope(Guid actorId, Guid idempotencyKey, ExpenseAdvanceReturnDraft draft) =>
        new(
            actorId,
            ExpenseAdvanceReturnRules.Command,
            idempotencyKey,
            RequestFingerprint.Of(new Dictionary<string, string?>
            {
                ["advanceId"] = draft.AdvanceId.ToString("D"),
                ["accountId"] = draft.AccountId.ToString("D"),
                ["amount"] = AccountValidation.FormatWhole(draft.Amount),
                ["businessOn"] = draft.BusinessOn.ToString("yyyy-MM-dd"),
            }),
            IdempotencyRecord.Financial);
}

public sealed record ExpenseAdvanceDraft(Guid EmployeeId, Guid AccountId, decimal Amount, string Currency, DateOnly BusinessOn);

public sealed record ExpenseAdvanceApplicationDraft(Guid AdvanceId, Guid PurchaseId, decimal Amount);

public sealed record ExpenseAdvanceReturnDraft(Guid AdvanceId, Guid AccountId, decimal Amount, string Currency, DateOnly BusinessOn);

public sealed record ExpenseAdvanceFigures(decimal Issued, decimal Applied, decimal Returned)
{
    public decimal Held => Issued - Applied - Returned;
}
