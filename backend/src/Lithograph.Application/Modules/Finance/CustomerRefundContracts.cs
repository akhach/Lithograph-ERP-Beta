using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;

namespace Lithograph.Application.Modules.Finance;

public interface ICustomerRefunds
{
    Task<CustomerRefundResponse> CreateAsync(
        Caller actor,
        CustomerRefundInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<CustomerRefundResponse> ResolveAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<CustomerRefundFacts> ReadOrderAsync(Caller actor, Guid orderId, CancellationToken cancellationToken = default);

    Task<CustomerRefundFacts> ReadProjectAsync(Caller actor, Guid projectId, CancellationToken cancellationToken = default);
}

public interface ICustomerRefundFault
{
    Task AfterLockedAsync(CancellationToken cancellationToken);

    void BeforeCommit();

    void BeforeCorrectionCommit();

    void AfterCorrectionRead();
}

public sealed class NoCustomerRefundFault : ICustomerRefundFault
{
    public Task AfterLockedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public void BeforeCommit()
    {
    }

    public void BeforeCorrectionCommit()
    {
    }

    public void AfterCorrectionRead()
    {
    }
}

public sealed record CustomerRefundInput(Guid? DecisionId, Guid? AccountId, string? Amount, string? BusinessOn);

public sealed record CustomerRefundFacts(
    Guid DecisionId,
    string AuthorizedAmount,
    string PaidAmount,
    string RemainingAmount,
    string Currency);

public sealed record CustomerRefundResponse(
    Guid RefundId,
    Guid DecisionId,
    Guid AccountId,
    string Amount,
    string Currency,
    string BusinessOn,
    string AuthorizedAmount,
    string PaidAmount,
    string RemainingAmount,
    string Recorded);

public static class CustomerRefundValidation
{
    public static bool CanRecord(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.RecordCustomerRefundsCode)
        && actor.Permissions.Contains(PermissionCatalog.ViewAccountsCode)
        && actor.Permissions.Contains(PermissionCatalog.ViewCustomerMoneyCode)
        && actor.Permissions.Contains(PermissionCatalog.ViewWorkCode);

    public static CustomerRefundDraft Normalize(CustomerRefundInput input, DateOnly today)
    {
        if (input.DecisionId is not Guid decisionId || decisionId == Guid.Empty)
        {
            throw RequestException.Validation("decisionId", CustomerRefundRules.DecisionMessage);
        }

        var funding = SupplierPaymentValidation.RequireFunding(input.AccountId, input.Amount, input.BusinessOn, today);
        return new CustomerRefundDraft(decisionId, funding.AccountId, funding.Amount, AccountRules.Amd, funding.BusinessOn);
    }

    public static IdempotencyScope Scope(Guid actorId, Guid idempotencyKey, CustomerRefundDraft draft) =>
        new(
            actorId,
            CustomerRefundRules.Command,
            idempotencyKey,
            RequestFingerprint.Of(new Dictionary<string, string?>
            {
                ["decisionId"] = draft.DecisionId.ToString("D"),
                ["accountId"] = draft.AccountId.ToString("D"),
                ["amount"] = AccountValidation.FormatWhole(draft.Amount),
                ["businessOn"] = draft.BusinessOn.ToString("yyyy-MM-dd"),
            }),
            IdempotencyRecord.Financial);
}

public sealed record CustomerRefundDraft(
    Guid DecisionId,
    Guid AccountId,
    decimal Amount,
    string Currency,
    DateOnly BusinessOn);
