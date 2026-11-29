using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;

namespace Lithograph.Application.Modules.Finance;

public sealed record ReimbursementPayoutCorrectionInput(
    Guid? TargetPayoutId,
    Guid? TargetCorrectionId,
    string? Action,
    Guid? AccountId,
    string? Amount,
    string? BusinessOn,
    string? Reason,
    bool? CorrectionDeclared,
    Guid? ReimbursementId);

public sealed record ReimbursementPayoutCorrectionDraft(
    Guid? TargetPayoutId,
    Guid? TargetCorrectionId,
    string Action,
    Guid? AccountId,
    decimal? Amount,
    DateOnly? BusinessOn,
    string Reason);

public sealed record ReimbursementPayoutCorrectionResponse(
    Guid Id,
    string Action,
    Guid? TargetPayoutId,
    Guid? TargetCorrectionId,
    Guid PayoutId,
    Guid ReimbursementId,
    string Reason,
    string Declaration,
    DateTimeOffset RecordedAt,
    Guid? AccountId,
    string? Amount,
    string? BusinessOn,
    string ApprovedAmount,
    string PaidAmount,
    string RemainingAmount);

public sealed record ReimbursementPayoutCorrectionEntry(
    Guid PayoutId,
    Guid? TargetPayoutId,
    Guid? TargetCorrectionId,
    bool Voided,
    Guid? AccountId,
    string? AccountName,
    string? Amount,
    string? BusinessOn);

public sealed record ReimbursementPayoutCorrectionList(
    Guid ReimbursementId,
    string ApprovedAmount,
    string PaidAmount,
    string RemainingAmount,
    string Currency,
    IReadOnlyList<ReimbursementPayoutCorrectionEntry> Entries);

public interface IReimbursementPayoutCorrections
{
    Task<ReimbursementPayoutCorrectionResponse> CreateAsync(
        Caller actor,
        ReimbursementPayoutCorrectionInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<ReimbursementPayoutCorrectionResponse> ResolveAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<ReimbursementPayoutCorrectionList> ReadReimbursementAsync(
        Caller actor,
        Guid reimbursementId,
        CancellationToken cancellationToken = default);
}

public interface IReimbursementPayoutCorrectionFault
{
    void BeforeCorrectionCommit();
}

public sealed class NullReimbursementPayoutCorrectionFault : IReimbursementPayoutCorrectionFault
{
    public void BeforeCorrectionCommit()
    {
    }
}

public static class ReimbursementPayoutCorrectionValidation
{
    public static bool CanCorrect(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.ViewAccountsCode)
        && actor.Permissions.Contains(PermissionCatalog.ViewEmployeeMoneyCode);

    public static ReimbursementPayoutCorrectionDraft Normalize(ReimbursementPayoutCorrectionInput input, DateOnly today)
    {
        if (input.ReimbursementId is Guid reimbursementId && reimbursementId != Guid.Empty)
        {
            throw RequestException.Validation("reimbursementId", ReimbursementPayoutCorrectionRules.ReimbursementMessage);
        }

        var targetPayoutId = OptionalId(input.TargetPayoutId);
        var targetCorrectionId = OptionalId(input.TargetCorrectionId);
        if ((targetPayoutId is null && targetCorrectionId is null) || (targetPayoutId is not null && targetCorrectionId is not null))
        {
            throw RequestException.Validation("targetPayoutId", ReimbursementPayoutCorrectionRules.TargetMessage);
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
            if (input.AccountId is not null
                || !string.IsNullOrWhiteSpace(input.Amount)
                || !string.IsNullOrWhiteSpace(input.BusinessOn))
            {
                throw RequestException.Validation("action", ReimbursementPayoutCorrectionRules.VoidFactsMessage);
            }

            return new ReimbursementPayoutCorrectionDraft(targetPayoutId, targetCorrectionId, action, null, null, null, reason);
        }

        var (accountId, amount, businessOn) = SupplierPaymentValidation.RequireFunding(
            input.AccountId,
            input.Amount,
            input.BusinessOn,
            today);
        return new ReimbursementPayoutCorrectionDraft(targetPayoutId, targetCorrectionId, action, accountId, amount, businessOn, reason);
    }

    public static IdempotencyScope Scope(Guid userId, Guid key, ReimbursementPayoutCorrectionDraft draft)
    {
        var values = new Dictionary<string, string?>
        {
            ["targetPayoutId"] = draft.TargetPayoutId?.ToString("D"),
            ["targetCorrectionId"] = draft.TargetCorrectionId?.ToString("D"),
            ["action"] = draft.Action,
            ["accountId"] = draft.AccountId?.ToString("D"),
            ["amount"] = draft.Amount is decimal amount ? AccountValidation.FormatWhole(amount) : null,
            ["businessOn"] = draft.BusinessOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["reason"] = draft.Reason,
            ["confirmation"] = CorrectionRules.Declaration,
        };
        return new IdempotencyScope(
            userId,
            ReimbursementPayoutCorrectionRules.Command,
            key,
            RequestFingerprint.Of(values),
            IdempotencyRecord.Financial);
    }

    private static Guid? OptionalId(Guid? id) => id is Guid value && value != Guid.Empty ? value : null;
}
