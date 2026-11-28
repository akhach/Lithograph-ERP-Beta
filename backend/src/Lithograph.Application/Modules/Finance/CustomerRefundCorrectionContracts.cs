using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;

namespace Lithograph.Application.Modules.Finance;

public sealed record CustomerRefundCorrectionInput(
    Guid? TargetRefundId,
    Guid? TargetCorrectionId,
    string? Action,
    Guid? AccountId,
    string? Amount,
    string? BusinessOn,
    string? Reason,
    bool? CorrectionDeclared,
    Guid? DecisionId);

public sealed record CustomerRefundCorrectionDraft(
    Guid? TargetRefundId,
    Guid? TargetCorrectionId,
    string Action,
    Guid? AccountId,
    decimal? Amount,
    DateOnly? BusinessOn,
    string Reason);

public sealed record CustomerRefundCorrectionResponse(
    Guid Id,
    string Action,
    Guid? TargetRefundId,
    Guid? TargetCorrectionId,
    Guid RefundId,
    Guid DecisionId,
    string Reason,
    string Declaration,
    DateTimeOffset RecordedAt,
    Guid? AccountId,
    string? Amount,
    string? BusinessOn,
    string AuthorizedAmount,
    string PaidAmount,
    string RemainingAmount);

public sealed record CustomerRefundCorrectionEntry(
    Guid RefundId,
    Guid? TargetRefundId,
    Guid? TargetCorrectionId,
    bool Voided,
    Guid? AccountId,
    string? AccountName,
    string? Amount,
    string? BusinessOn);

public sealed record CustomerRefundCorrectionList(
    Guid DecisionId,
    string AuthorizedAmount,
    string PaidAmount,
    string RemainingAmount,
    string Currency,
    IReadOnlyList<CustomerRefundCorrectionEntry> Entries);

public interface ICustomerRefundCorrections
{
    Task<CustomerRefundCorrectionResponse> CreateAsync(
        Caller actor,
        CustomerRefundCorrectionInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<CustomerRefundCorrectionResponse> ResolveAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<CustomerRefundCorrectionList> ReadOrderAsync(Caller actor, Guid orderId, CancellationToken cancellationToken = default);

    Task<CustomerRefundCorrectionList> ReadProjectAsync(Caller actor, Guid projectId, CancellationToken cancellationToken = default);
}

public static class CustomerRefundCorrectionValidation
{
    public static bool CanCorrect(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.ViewAccountsCode)
        && actor.Permissions.Contains(PermissionCatalog.ViewCustomerMoneyCode)
        && actor.Permissions.Contains(PermissionCatalog.ViewWorkCode);

    public static CustomerRefundCorrectionDraft Normalize(CustomerRefundCorrectionInput input, DateOnly today)
    {
        if (input.DecisionId is Guid decisionId && decisionId != Guid.Empty)
        {
            throw RequestException.Validation("decisionId", CustomerRefundCorrectionRules.DecisionMessage);
        }

        var targetRefundId = OptionalId(input.TargetRefundId);
        var targetCorrectionId = OptionalId(input.TargetCorrectionId);
        if ((targetRefundId is null && targetCorrectionId is null) || (targetRefundId is not null && targetCorrectionId is not null))
        {
            throw RequestException.Validation("targetRefundId", CustomerRefundCorrectionRules.TargetMessage);
        }

        var action = input.Action?.Trim() ?? string.Empty;
        if (action is not (CorrectionRules.Void or CorrectionRules.Replace))
        {
            throw RequestException.Validation("action", CorrectionRules.ActionMessage);
        }

        var reason = input.Reason?.Trim() ?? string.Empty;
        if (reason.Length < 1 || reason.Length > CorrectionRules.ReasonMax)
        {
            throw RequestException.Validation("reason", CorrectionRules.ReasonMessage);
        }

        if (input.CorrectionDeclared != true)
        {
            throw RequestException.Validation("correctionDeclared", CorrectionRules.ConfirmationMessage);
        }

        if (action == CorrectionRules.Void)
        {
            if (input.AccountId is not null || !string.IsNullOrWhiteSpace(input.Amount) || !string.IsNullOrWhiteSpace(input.BusinessOn))
            {
                throw RequestException.Validation("action", CustomerRefundCorrectionRules.VoidFactsMessage);
            }

            return new CustomerRefundCorrectionDraft(targetRefundId, targetCorrectionId, action, null, null, null, reason);
        }

        var funding = SupplierPaymentValidation.RequireFunding(input.AccountId, input.Amount, input.BusinessOn, today);
        return new CustomerRefundCorrectionDraft(
            targetRefundId,
            targetCorrectionId,
            action,
            funding.AccountId,
            funding.Amount,
            funding.BusinessOn,
            reason);
    }

    public static IdempotencyScope Scope(Guid actorUserId, Guid idempotencyKey, CustomerRefundCorrectionDraft draft) =>
        new(
            actorUserId,
            CustomerRefundCorrectionRules.Command,
            idempotencyKey,
            RequestFingerprint.Of(new Dictionary<string, string?>
            {
                ["targetRefundId"] = draft.TargetRefundId?.ToString("D"),
                ["targetCorrectionId"] = draft.TargetCorrectionId?.ToString("D"),
                ["action"] = draft.Action,
                ["accountId"] = draft.AccountId?.ToString("D"),
                ["amount"] = draft.Amount is decimal amount ? AccountValidation.FormatWhole(amount) : null,
                ["businessOn"] = draft.BusinessOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["reason"] = draft.Reason,
                ["declaration"] = CorrectionRules.Declaration,
                ["correctionDeclared"] = "true",
            }),
            IdempotencyRecord.Financial);

    private static Guid? OptionalId(Guid? value) => value is Guid id && id != Guid.Empty ? id : null;
}
