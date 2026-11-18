using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;

namespace Lithograph.Application.Modules.Finance;

public sealed record SupplierPaymentInput(
    Guid? PurchaseId,
    Guid? AccountId,
    string? Amount,
    string? BusinessOn);

public sealed record SupplierPaymentDraft(
    Guid PurchaseId,
    Guid AccountId,
    decimal Amount,
    string Currency,
    DateOnly BusinessOn);

public sealed record SupplierPaymentResponse(
    Guid Id,
    Guid PurchaseId,
    string Amount,
    string Currency,
    string BusinessOn,
    Guid AccountId,
    string AccountName,
    string AppliedAmount,
    string RemainingAmount);

public sealed record SupplierPaymentLine(
    Guid Id,
    decimal Amount,
    DateOnly BusinessOn,
    Guid AccountId,
    string AccountName);

public sealed record SupplierSettlementRead(
    decimal Applied,
    decimal Payable,
    IReadOnlyList<SupplierPaymentLine> Payments);

/// <summary>A test seam. Production does nothing. A throw before commit leaves the payment uncommitted.</summary>
public interface ISupplierPaymentFault
{
    Task BeforePaymentWriteAsync(CancellationToken cancellationToken);

    void AfterPaymentFlush();

    void AfterApplicationFlush();

    void AfterMovementFlush();

    void AfterCommittedRead();
}

public sealed class NoSupplierPaymentFault : ISupplierPaymentFault
{
    public Task BeforePaymentWriteAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public void AfterPaymentFlush()
    {
    }

    public void AfterApplicationFlush()
    {
    }

    public void AfterMovementFlush()
    {
    }

    public void AfterCommittedRead()
    {
    }
}

public interface ISupplierPayments
{
    Task<SupplierPaymentResponse> CreateAsync(
        Caller actor,
        SupplierPaymentInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<SupplierPaymentResponse> ResolveAsync(Caller actor, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<SupplierSettlementRead> ReadSettlementAsync(Guid purchaseId, CancellationToken cancellationToken = default);
}

public static class SupplierPaymentValidation
{
    public static bool CanPost(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.RecordSupplierPaymentsCode)
        && AccountValidation.CanView(actor)
        && PurchaseValidation.CanRead(actor);

    public static SupplierPaymentDraft Normalize(SupplierPaymentInput input, DateOnly today)
    {
        if (input.PurchaseId is not Guid purchaseId || purchaseId == Guid.Empty)
        {
            throw RequestException.Validation("purchaseId", "Choose a purchase.");
        }

        if (input.AccountId is not Guid accountId || accountId == Guid.Empty)
        {
            throw RequestException.Validation("accountId", SupplierPaymentRules.AccountMessage);
        }

        var amount = ParseAmount(input.Amount);
        var businessOn = ParseDate(input.BusinessOn);
        if (businessOn > today)
        {
            throw RequestException.Validation("businessOn", TransferRules.FutureDateMessage);
        }

        return new SupplierPaymentDraft(purchaseId, accountId, amount, AccountRules.Amd, businessOn);
    }

    public static string Fingerprint(SupplierPaymentDraft draft) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["accountId"] = draft.AccountId.ToString("D"),
            ["amount"] = AccountValidation.FormatWhole(draft.Amount),
            ["businessOn"] = draft.BusinessOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["currency"] = draft.Currency,
            ["purchaseId"] = draft.PurchaseId.ToString("D"),
        });

    public static IdempotencyScope Scope(Guid actorUserId, Guid idempotencyKey, SupplierPaymentDraft draft) =>
        new(actorUserId, SupplierPaymentRules.Command, idempotencyKey, Fingerprint(draft), IdempotencyRecord.Financial);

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

    private static DateOnly ParseDate(string? text)
    {
        var trimmed = text?.Trim() ?? string.Empty;
        if (!DateOnly.TryParseExact(trimmed, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            throw RequestException.Validation("businessOn", "Enter the business date.");
        }

        return date;
    }
}
