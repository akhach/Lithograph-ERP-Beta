using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;

namespace Lithograph.Application.Modules.Finance;

public sealed record SupplierPaymentCorrectionInput(
    Guid? TargetPaymentId,
    Guid? TargetCorrectionId,
    string? Action,
    Guid? AccountId,
    string? Amount,
    string? BusinessOn,
    string? Reason,
    bool? CorrectionDeclared,
    Guid? PurchaseId,
    Guid? SupplierId);

public sealed record SupplierPaymentCorrectionDraft(
    Guid? TargetPaymentId,
    Guid? TargetCorrectionId,
    string Action,
    Guid? AccountId,
    decimal? Amount,
    DateOnly? BusinessOn,
    string Reason);

public sealed record SupplierPaymentCorrectionResponse(
    Guid Id,
    string Action,
    Guid? TargetPaymentId,
    Guid? TargetCorrectionId,
    Guid PaymentId,
    Guid PurchaseId,
    string Reason,
    string Declaration,
    DateTimeOffset RecordedAt,
    Guid? AccountId,
    string? AccountName,
    string? Amount,
    string? BusinessOn,
    string Effect);

public interface ISupplierPaymentCorrections
{
    Task<SupplierPaymentCorrectionResponse> CreateAsync(
        Caller actor,
        SupplierPaymentCorrectionInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<SupplierPaymentCorrectionResponse> ResolveAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);
}

/// <summary>A test seam. Production does nothing. A throw before commit leaves the correction uncommitted.</summary>
public interface ISupplierPaymentCorrectionFault
{
    void AfterOffsetFlush();

    void AfterCommittedRead();
}

public sealed class NoSupplierPaymentCorrectionFault : ISupplierPaymentCorrectionFault
{
    public void AfterOffsetFlush()
    {
    }

    public void AfterCommittedRead()
    {
    }
}

public static class SupplierPaymentCorrectionValidation
{
    public static bool CanCorrect(Caller actor) =>
        AccountValidation.CanView(actor) && PurchaseValidation.CanRead(actor);

    public static SupplierPaymentCorrectionDraft Normalize(SupplierPaymentCorrectionInput input, DateOnly today)
    {
        if (input.PurchaseId is Guid purchaseId && purchaseId != Guid.Empty)
        {
            throw RequestException.Validation("purchaseId", SupplierPaymentCorrectionRules.PurchaseMessage);
        }

        if (input.SupplierId is Guid supplierId && supplierId != Guid.Empty)
        {
            throw RequestException.Validation("supplierId", SupplierPaymentCorrectionRules.SupplierMessage);
        }

        var targetPaymentId = OptionalId(input.TargetPaymentId);
        var targetCorrectionId = OptionalId(input.TargetCorrectionId);
        if ((targetPaymentId is null && targetCorrectionId is null) || (targetPaymentId is not null && targetCorrectionId is not null))
        {
            throw RequestException.Validation("targetPaymentId", SupplierPaymentCorrectionRules.TargetMessage);
        }

        var action = input.Action?.Trim() ?? string.Empty;
        if (action is not (CorrectionRules.Void or CorrectionRules.Replace))
        {
            throw RequestException.Validation("action", CorrectionRules.ActionMessage);
        }

        var reason = CleanReason(input.Reason);
        if (input.CorrectionDeclared != true)
        {
            throw RequestException.Validation("correctionDeclared", CorrectionRules.ConfirmationMessage);
        }

        if (action == CorrectionRules.Void)
        {
            if (input.AccountId is not null || !string.IsNullOrWhiteSpace(input.Amount) || !string.IsNullOrWhiteSpace(input.BusinessOn))
            {
                throw RequestException.Validation("action", SupplierPaymentCorrectionRules.VoidFactsMessage);
            }

            return new SupplierPaymentCorrectionDraft(targetPaymentId, targetCorrectionId, action, null, null, null, reason);
        }

        var funding = SupplierPaymentValidation.RequireFunding(input.AccountId, input.Amount, input.BusinessOn, today);
        return new SupplierPaymentCorrectionDraft(
            targetPaymentId,
            targetCorrectionId,
            action,
            funding.AccountId,
            funding.Amount,
            funding.BusinessOn,
            reason);
    }

    public static string Fingerprint(SupplierPaymentCorrectionDraft draft) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["targetPaymentId"] = draft.TargetPaymentId?.ToString("D"),
            ["targetCorrectionId"] = draft.TargetCorrectionId?.ToString("D"),
            ["action"] = draft.Action,
            ["accountId"] = draft.AccountId?.ToString("D"),
            ["amount"] = draft.Amount is decimal amount ? AccountValidation.FormatWhole(amount) : null,
            ["businessOn"] = draft.BusinessOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["reason"] = draft.Reason,
            ["declaration"] = CorrectionRules.Declaration,
            ["correctionDeclared"] = "true",
        });

    public static IdempotencyScope Scope(Guid actorUserId, Guid idempotencyKey, SupplierPaymentCorrectionDraft draft) =>
        new(
            actorUserId,
            SupplierPaymentCorrectionRules.Command,
            idempotencyKey,
            Fingerprint(draft),
            IdempotencyRecord.Financial);

    private static Guid? OptionalId(Guid? value) => value is Guid id && id != Guid.Empty ? id : null;

    private static string CleanReason(string? reason)
    {
        var trimmed = reason?.Trim() ?? string.Empty;
        if (trimmed.Length < 1 || trimmed.Length > CorrectionRules.ReasonMax)
        {
            throw RequestException.Validation("reason", CorrectionRules.ReasonMessage);
        }

        return trimmed;
    }
}
