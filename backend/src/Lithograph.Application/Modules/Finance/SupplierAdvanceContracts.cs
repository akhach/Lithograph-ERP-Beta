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

public sealed record SupplierAdvanceInput(Guid? SupplierId, Guid? AccountId, string? Amount, string? BusinessOn);

public sealed record SupplierAdvanceDraft(Guid SupplierId, Guid AccountId, decimal Amount, string Currency, DateOnly BusinessOn);

public sealed record SupplierAdvanceResponse(
    Guid Id,
    Guid SupplierId,
    string Amount,
    string Currency,
    string BusinessOn,
    Guid AccountId,
    string AccountName,
    string Available);

public sealed record SupplierAdvanceApplicationInput(Guid? AdvanceId, Guid? PurchaseId, string? Amount);

public sealed record SupplierAdvanceApplicationDraft(Guid AdvanceId, Guid PurchaseId, decimal Amount, string Currency);

public sealed record SupplierAdvanceApplicationResponse(
    Guid Id,
    Guid AdvanceId,
    Guid PurchaseId,
    string Amount,
    string Available,
    string Applied,
    string Remaining);

public sealed record SupplierAdvanceReleaseInput(Guid? ApplicationId, string? Amount, string? Reason, bool? CorrectionDeclared);

public sealed record SupplierAdvanceReleaseDraft(Guid ApplicationId, decimal Amount, string Reason);

public sealed record SupplierAdvanceReleaseResponse(
    Guid Id,
    Guid ApplicationId,
    Guid AdvanceId,
    Guid PurchaseId,
    string Amount,
    string Available,
    string Applied,
    string Remaining,
    string Declaration);

public sealed record SupplierAdvanceCorrectionInput(
    Guid? TargetAdvanceId,
    Guid? TargetCorrectionId,
    string? Action,
    Guid? AccountId,
    string? Amount,
    string? BusinessOn,
    string? Reason,
    bool? CorrectionDeclared,
    Guid? PurchaseId,
    Guid? SupplierId);

public sealed record SupplierAdvanceCorrectionDraft(
    Guid? TargetAdvanceId,
    Guid? TargetCorrectionId,
    string Action,
    Guid? AccountId,
    decimal? Amount,
    DateOnly? BusinessOn,
    string Reason);

public sealed record SupplierAdvanceCorrectionResponse(
    Guid Id,
    string Action,
    Guid? TargetAdvanceId,
    Guid? TargetCorrectionId,
    Guid AdvanceId,
    string Reason,
    string Declaration,
    string Available,
    Guid? AccountId,
    string? AccountName,
    string? Amount,
    string? BusinessOn);

public interface ISupplierAdvances
{
    Task<SupplierAdvanceResponse> CreateAsync(
        Caller actor,
        SupplierAdvanceInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<SupplierAdvanceResponse> ResolveAsync(Caller actor, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<SupplierAdvanceApplicationResponse> ApplyAsync(
        Caller actor,
        SupplierAdvanceApplicationInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<SupplierAdvanceApplicationResponse> ResolveApplicationAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<SupplierAdvanceReleaseResponse> ReleaseAsync(
        Caller actor,
        SupplierAdvanceReleaseInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<SupplierAdvanceReleaseResponse> ResolveReleaseAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<SupplierAdvanceCorrectionResponse> CorrectAsync(
        Caller actor,
        SupplierAdvanceCorrectionInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<SupplierAdvanceCorrectionResponse> ResolveCorrectionAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<SupplierAdvanceSupplierPage> ListSuppliersAsync(
        Caller actor,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<SupplierAdvanceSelectionPage> ListAsync(
        Caller actor,
        Guid? supplierId,
        Guid? purchaseId,
        bool availableOnly,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<SupplierAdvanceDetail> ReadAsync(
        Caller actor,
        Guid advanceId,
        int applicationPage,
        int applicationPageSize,
        CancellationToken cancellationToken = default);
}

public sealed record SupplierAdvanceSupplierOption(Guid Id, string Name);

public sealed record SupplierAdvanceSupplierPage(
    IReadOnlyList<SupplierAdvanceSupplierOption> Items,
    int Page,
    int PageSize,
    int Total);

public sealed record SupplierAdvanceListItem(
    Guid Id,
    Guid SupplierId,
    string SupplierName,
    bool SupplierActive,
    string Amount,
    string BusinessOn,
    string Available,
    string Applied,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AccountId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccountName);

public sealed record SupplierAdvanceSelectionPage(
    IReadOnlyList<SupplierAdvanceListItem> Items,
    int Page,
    int PageSize,
    int Total,
    string? PurchaseApplied,
    string? PurchaseRemaining,
    string? PurchaseActualCost);

public sealed record SupplierAdvanceApplicationLine(
    Guid Id,
    Guid PurchaseId,
    string PurchasedOn,
    string Amount,
    string Released,
    string Releasable);

public sealed record SupplierAdvanceHistoryLine(
    Guid Id,
    string Action,
    string Reason,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AccountId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccountName,
    string? Amount,
    string? BusinessOn,
    bool Current);

public sealed record SupplierAdvanceDetail(
    Guid Id,
    Guid SupplierId,
    string SupplierName,
    bool SupplierActive,
    string Amount,
    string BusinessOn,
    string Available,
    string Applied,
    bool Voided,
    Guid? TargetAdvanceId,
    Guid? TargetCorrectionId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AccountId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccountName,
    IReadOnlyList<SupplierAdvanceApplicationLine> Applications,
    int ApplicationPage,
    int ApplicationPageSize,
    int ApplicationTotal,
    IReadOnlyList<SupplierAdvanceHistoryLine> Corrections,
    IReadOnlyList<SupplierRefundLine> Refunds);

public sealed record SupplierRefundLine(
    Guid Id,
    string Amount,
    string Effective,
    string BusinessOn,
    bool Voided,
    Guid? TargetRefundId,
    Guid? TargetCorrectionId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AccountId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccountName);

/// <summary>A test seam. Production does nothing. A throw before the write leaves the command uncommitted.</summary>
public interface ISupplierAdvanceFault
{
    Task BeforeAdvanceWriteAsync(CancellationToken cancellationToken);

    Task BeforeApplicationWriteAsync(CancellationToken cancellationToken);
}

public sealed class NoSupplierAdvanceFault : ISupplierAdvanceFault
{
    public Task BeforeAdvanceWriteAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task BeforeApplicationWriteAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public static class SupplierAdvanceValidation
{
    public static bool CanRecord(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.RecordSupplierAdvancesCode)
        && AccountValidation.CanView(actor)
        && PurchaseValidation.CanRead(actor);

    public static bool CanApply(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.ApplySupplierAdvancesCode)
        && PurchaseValidation.CanRead(actor);

    public static bool CanRelease(Caller actor) => PurchaseValidation.CanRead(actor);

    public static bool CanCorrect(Caller actor) =>
        AccountValidation.CanView(actor) && PurchaseValidation.CanRead(actor);

    public static SupplierAdvanceDraft Normalize(SupplierAdvanceInput input, DateOnly today)
    {
        if (input.SupplierId is not Guid supplierId || supplierId == Guid.Empty)
        {
            throw RequestException.Validation("supplierId", SupplierAdvanceRules.SupplierMessage);
        }

        var funding = SupplierPaymentValidation.RequireFunding(input.AccountId, input.Amount, input.BusinessOn, today);
        return new SupplierAdvanceDraft(supplierId, funding.AccountId, funding.Amount, AccountRules.Amd, funding.BusinessOn);
    }

    public static SupplierAdvanceApplicationDraft Normalize(SupplierAdvanceApplicationInput input)
    {
        if (input.AdvanceId is not Guid advanceId || advanceId == Guid.Empty)
        {
            throw RequestException.Validation("advanceId", SupplierAdvanceRules.NotFoundMessage);
        }

        if (input.PurchaseId is not Guid purchaseId || purchaseId == Guid.Empty)
        {
            throw RequestException.Validation("purchaseId", "Choose a purchase.");
        }

        return new SupplierAdvanceApplicationDraft(advanceId, purchaseId, ParseAmount(input.Amount), AccountRules.Amd);
    }

    public static SupplierAdvanceReleaseDraft Normalize(SupplierAdvanceReleaseInput input)
    {
        if (input.ApplicationId is not Guid applicationId || applicationId == Guid.Empty)
        {
            throw RequestException.Validation("applicationId", SupplierAdvanceApplicationRules.NotFoundMessage);
        }

        if (input.CorrectionDeclared != true)
        {
            throw RequestException.Validation("correctionDeclared", CorrectionRules.ConfirmationMessage);
        }

        return new SupplierAdvanceReleaseDraft(applicationId, ParseAmount(input.Amount), CleanReason(input.Reason));
    }

    public static SupplierAdvanceCorrectionDraft Normalize(SupplierAdvanceCorrectionInput input, DateOnly today)
    {
        if (input.PurchaseId is Guid purchaseId && purchaseId != Guid.Empty)
        {
            throw RequestException.Validation("purchaseId", SupplierAdvanceCorrectionRules.PurchaseMessage);
        }

        if (input.SupplierId is Guid supplierId && supplierId != Guid.Empty)
        {
            throw RequestException.Validation("supplierId", SupplierAdvanceCorrectionRules.SupplierMessage);
        }

        var targetAdvanceId = OptionalId(input.TargetAdvanceId);
        var targetCorrectionId = OptionalId(input.TargetCorrectionId);
        if ((targetAdvanceId is null && targetCorrectionId is null) || (targetAdvanceId is not null && targetCorrectionId is not null))
        {
            throw RequestException.Validation("targetAdvanceId", SupplierAdvanceCorrectionRules.TargetMessage);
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
                throw RequestException.Validation("action", SupplierAdvanceCorrectionRules.VoidFactsMessage);
            }

            return new SupplierAdvanceCorrectionDraft(targetAdvanceId, targetCorrectionId, action, null, null, null, reason);
        }

        var funding = SupplierPaymentValidation.RequireFunding(input.AccountId, input.Amount, input.BusinessOn, today);
        return new SupplierAdvanceCorrectionDraft(
            targetAdvanceId,
            targetCorrectionId,
            action,
            funding.AccountId,
            funding.Amount,
            funding.BusinessOn,
            reason);
    }

    public static string Fingerprint(SupplierAdvanceDraft draft) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["accountId"] = draft.AccountId.ToString("D"),
            ["amount"] = AccountValidation.FormatWhole(draft.Amount),
            ["businessOn"] = draft.BusinessOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["currency"] = draft.Currency,
            ["supplierId"] = draft.SupplierId.ToString("D"),
        });

    public static string Fingerprint(SupplierAdvanceApplicationDraft draft) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["advanceId"] = draft.AdvanceId.ToString("D"),
            ["amount"] = AccountValidation.FormatWhole(draft.Amount),
            ["currency"] = draft.Currency,
            ["purchaseId"] = draft.PurchaseId.ToString("D"),
        });

    public static string Fingerprint(SupplierAdvanceReleaseDraft draft) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["amount"] = AccountValidation.FormatWhole(draft.Amount),
            ["applicationId"] = draft.ApplicationId.ToString("D"),
            ["correctionDeclared"] = "true",
            ["declaration"] = CorrectionRules.Declaration,
            ["reason"] = draft.Reason,
        });

    public static string Fingerprint(SupplierAdvanceCorrectionDraft draft) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["accountId"] = draft.AccountId?.ToString("D"),
            ["action"] = draft.Action,
            ["amount"] = draft.Amount is decimal amount ? AccountValidation.FormatWhole(amount) : null,
            ["businessOn"] = draft.BusinessOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["correctionDeclared"] = "true",
            ["declaration"] = CorrectionRules.Declaration,
            ["reason"] = draft.Reason,
            ["targetAdvanceId"] = draft.TargetAdvanceId?.ToString("D"),
            ["targetCorrectionId"] = draft.TargetCorrectionId?.ToString("D"),
        });

    public static IdempotencyScope Scope(Guid actorUserId, Guid idempotencyKey, SupplierAdvanceDraft draft) =>
        new(actorUserId, SupplierAdvanceRules.Command, idempotencyKey, Fingerprint(draft), IdempotencyRecord.Financial);

    public static IdempotencyScope Scope(Guid actorUserId, Guid idempotencyKey, SupplierAdvanceApplicationDraft draft) =>
        new(actorUserId, SupplierAdvanceApplicationRules.Command, idempotencyKey, Fingerprint(draft), IdempotencyRecord.Financial);

    public static IdempotencyScope Scope(Guid actorUserId, Guid idempotencyKey, SupplierAdvanceReleaseDraft draft) =>
        new(actorUserId, SupplierAdvanceReleaseRules.Command, idempotencyKey, Fingerprint(draft), IdempotencyRecord.Financial);

    public static IdempotencyScope Scope(Guid actorUserId, Guid idempotencyKey, SupplierAdvanceCorrectionDraft draft) =>
        new(actorUserId, SupplierAdvanceCorrectionRules.Command, idempotencyKey, Fingerprint(draft), IdempotencyRecord.Financial);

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

    private static decimal ParseAmount(string? text)
    {
        var trimmed = text?.Trim() ?? string.Empty;
        if (!System.Text.RegularExpressions.Regex.IsMatch(trimmed, @"^[1-9]\d{0,11}$")
            || !decimal.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
            || amount < AccountRules.MinimumMovement
            || amount > AccountRules.MaximumMovement
            || amount != decimal.Truncate(amount))
        {
            throw RequestException.Validation("amount", SupplierPaymentRules.AmountMessage);
        }

        return amount;
    }
}
