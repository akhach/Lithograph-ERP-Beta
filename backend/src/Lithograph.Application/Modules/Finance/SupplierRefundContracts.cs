using System.Globalization;
using System.Text.Json.Serialization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;

namespace Lithograph.Application.Modules.Finance;

public sealed record SupplierRefundInput(
    Guid? AdvanceId,
    Guid? AccountId,
    string? Amount,
    string? BusinessOn,
    Guid? SupplierId,
    Guid? PurchaseId);

public sealed record SupplierRefundDraft(Guid AdvanceId, Guid AccountId, decimal Amount, string Currency, DateOnly BusinessOn);

public sealed record SupplierRefundResponse(
    Guid Id,
    Guid AdvanceId,
    string Amount,
    string BusinessOn,
    string Available,
    string Applied,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AccountId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccountName);

public sealed record SupplierRefundCorrectionInput(
    Guid? TargetRefundId,
    Guid? TargetCorrectionId,
    string? Action,
    string? Reason,
    bool? CorrectionDeclared,
    Guid? AccountId,
    string? Amount,
    string? BusinessOn,
    Guid? SupplierId,
    Guid? PurchaseId);

public sealed record SupplierRefundCorrectionDraft(
    Guid? TargetRefundId,
    Guid? TargetCorrectionId,
    string Action,
    Guid? AccountId,
    decimal? Amount,
    DateOnly? BusinessOn,
    string Reason);

public sealed record SupplierRefundCorrectionResponse(
    Guid Id,
    string Action,
    Guid? TargetRefundId,
    Guid? TargetCorrectionId,
    Guid AdvanceId,
    string Reason,
    string Declaration,
    string Available,
    string Applied,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AccountId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccountName,
    string? Amount,
    string? BusinessOn);

public interface ISupplierRefunds
{
    Task<SupplierRefundResponse> CreateAsync(Caller actor, SupplierRefundInput input, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<SupplierRefundResponse> ResolveAsync(Caller actor, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<SupplierRefundCorrectionResponse> CorrectAsync(
        Caller actor,
        SupplierRefundCorrectionInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<SupplierRefundCorrectionResponse> ResolveCorrectionAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);
}

public interface ISupplierRefundFault
{
    Task BeforeRefundWriteAsync(CancellationToken cancellationToken);
}

public sealed class NoSupplierRefundFault : ISupplierRefundFault
{
    public Task BeforeRefundWriteAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public static class SupplierRefundValidation
{
    public static bool CanRecord(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.RecordSupplierRefundsCode)
        && AccountValidation.CanView(actor)
        && PurchaseValidation.CanRead(actor);

    public static bool CanCorrect(Caller actor) =>
        AccountValidation.CanView(actor) && PurchaseValidation.CanRead(actor);

    public static SupplierRefundDraft Normalize(SupplierRefundInput input, DateOnly today)
    {
        if (input.SupplierId is Guid supplierId && supplierId != Guid.Empty)
        {
            throw RequestException.Validation("supplierId", SupplierRefundRules.SupplierMessage);
        }

        if (input.PurchaseId is Guid purchaseId && purchaseId != Guid.Empty)
        {
            throw RequestException.Validation("purchaseId", SupplierRefundRules.PurchaseMessage);
        }

        if (input.AdvanceId is not Guid advanceId || advanceId == Guid.Empty)
        {
            throw RequestException.Validation("advanceId", SupplierRefundRules.AdvanceMessage);
        }

        var funding = SupplierPaymentValidation.RequireFunding(input.AccountId, input.Amount, input.BusinessOn, today);
        return new SupplierRefundDraft(advanceId, funding.AccountId, funding.Amount, AccountRules.Amd, funding.BusinessOn);
    }

    public static SupplierRefundCorrectionDraft Normalize(SupplierRefundCorrectionInput input, DateOnly today)
    {
        if (input.SupplierId is Guid supplierId && supplierId != Guid.Empty)
        {
            throw RequestException.Validation("supplierId", SupplierRefundRules.SupplierMessage);
        }

        if (input.PurchaseId is Guid purchaseId && purchaseId != Guid.Empty)
        {
            throw RequestException.Validation("purchaseId", SupplierRefundRules.PurchaseMessage);
        }

        var targetRefundId = OptionalId(input.TargetRefundId);
        var targetCorrectionId = OptionalId(input.TargetCorrectionId);
        if ((targetRefundId is null && targetCorrectionId is null) || (targetRefundId is not null && targetCorrectionId is not null))
        {
            throw RequestException.Validation("targetRefundId", SupplierRefundCorrectionRules.TargetMessage);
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
                throw RequestException.Validation("action", SupplierRefundCorrectionRules.VoidFactsMessage);
            }

            return new SupplierRefundCorrectionDraft(targetRefundId, targetCorrectionId, action, null, null, null, reason);
        }

        var funding = SupplierPaymentValidation.RequireFunding(input.AccountId, input.Amount, input.BusinessOn, today);
        return new SupplierRefundCorrectionDraft(
            targetRefundId,
            targetCorrectionId,
            action,
            funding.AccountId,
            funding.Amount,
            funding.BusinessOn,
            reason);
    }

    public static string Fingerprint(SupplierRefundDraft draft) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["accountId"] = draft.AccountId.ToString("D"),
            ["advanceId"] = draft.AdvanceId.ToString("D"),
            ["amount"] = AccountValidation.FormatWhole(draft.Amount),
            ["businessOn"] = draft.BusinessOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["currency"] = draft.Currency,
        });

    public static string Fingerprint(SupplierRefundCorrectionDraft draft) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["accountId"] = draft.AccountId?.ToString("D"),
            ["action"] = draft.Action,
            ["amount"] = draft.Amount is decimal amount ? AccountValidation.FormatWhole(amount) : null,
            ["businessOn"] = draft.BusinessOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["correctionDeclared"] = "true",
            ["declaration"] = CorrectionRules.Declaration,
            ["reason"] = draft.Reason,
            ["targetCorrectionId"] = draft.TargetCorrectionId?.ToString("D"),
            ["targetRefundId"] = draft.TargetRefundId?.ToString("D"),
        });

    public static IdempotencyScope Scope(Guid actorUserId, Guid idempotencyKey, SupplierRefundDraft draft) =>
        new(actorUserId, SupplierRefundRules.Command, idempotencyKey, Fingerprint(draft), IdempotencyRecord.Financial);

    public static IdempotencyScope Scope(Guid actorUserId, Guid idempotencyKey, SupplierRefundCorrectionDraft draft) =>
        new(actorUserId, SupplierRefundCorrectionRules.Command, idempotencyKey, Fingerprint(draft), IdempotencyRecord.Financial);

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
