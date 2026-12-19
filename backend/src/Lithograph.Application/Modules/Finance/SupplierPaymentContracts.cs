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

public sealed record SupplierPaymentCorrectionLine(
    Guid Id,
    string Action,
    string Reason,
    decimal? Amount,
    DateOnly? BusinessOn,
    Guid? AccountId,
    string? AccountName,
    bool Current);

public sealed record SupplierPaymentLine(
    Guid Id,
    decimal Amount,
    DateOnly BusinessOn,
    Guid AccountId,
    string AccountName,
    string State,
    IReadOnlyList<SupplierPaymentCorrectionLine> Corrections);

public sealed record SupplierAdvanceApplicationRead(
    Guid Id,
    Guid AdvanceId,
    decimal Amount,
    decimal Released);

public sealed record SupplierSettlementRead(
    decimal Applied,
    decimal Payable,
    IReadOnlyList<SupplierPaymentLine> Payments,
    IReadOnlyList<SupplierAdvanceApplicationRead> AdvanceApplications);

public sealed record SupplierDebtOption(Guid Id, string Reference, DateOnly BusinessOn, string SupplierName);

public sealed record SupplierDebtPayment(Guid? PaymentId, Guid? CorrectionId, string Amount, DateOnly BusinessOn, string AccountName);

public sealed record SupplierDebtDetail(Guid Id, string SupplierName, string PayableAmount, string AppliedAmount,
    string RemainingAmount, IReadOnlyList<SupplierDebtPayment> Payments);

/// <summary>A test seam. Production does nothing. A throw before commit leaves the payment uncommitted.</summary>
public interface ISupplierPaymentFault
{
    Task BeforePaymentWriteAsync(CancellationToken cancellationToken);

    void AfterPaymentFlush();

    void AfterApplicationFlush();

    void AfterMovementFlush();

    void AfterCommittedRead();

    Task AfterPayableTotalAsync(CancellationToken cancellationToken);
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

    public Task AfterPayableTotalAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public interface ISupplierPayments
{
    Task<IReadOnlyList<SupplierDebtOption>> ListDebtsAsync(Caller actor, CancellationToken ct);

    Task<SupplierDebtDetail> ReadDebtAsync(Caller actor, Guid sourceId, CancellationToken ct);

    Task<SupplierPaymentResponse> CreateAsync(
        Caller actor,
        SupplierPaymentInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<SupplierPaymentResponse> ResolveAsync(Caller actor, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<SupplierSettlementRead> ReadSettlementAsync(Guid purchaseId, CancellationToken cancellationToken = default);

    /// <summary>The company business date. It does not post a payment.</summary>
    Task<DateOnly> CompanyTodayAsync(CancellationToken cancellationToken = default);

    /// <summary>Rechecks the three payment gates against current role grants.</summary>
    Task EnsureCurrentPostAuthorityAsync(Caller actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes one payment inside the caller's open command. The caller holds the account and payable locks.
    /// This does not claim an idempotency key and does not commit.
    /// </summary>
    Task<IdempotencyOutcome> WriteAsync(
        ICommandContext context,
        Caller actor,
        SupplierPaymentDraft draft,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);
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

        var funding = RequireFunding(input.AccountId, input.Amount, input.BusinessOn, today);
        return new SupplierPaymentDraft(purchaseId, funding.AccountId, funding.Amount, AccountRules.Amd, funding.BusinessOn);
    }

    public static (Guid AccountId, decimal Amount, DateOnly BusinessOn) RequireFunding(
        Guid? accountId,
        string? amount,
        string? businessOn,
        DateOnly today)
    {
        if (accountId is not Guid parsedAccount || parsedAccount == Guid.Empty)
        {
            throw RequestException.Validation("accountId", SupplierPaymentRules.AccountMessage);
        }

        var parsedAmount = ParseAmount(amount);
        var parsedDate = ParseDate(businessOn);
        if (parsedDate > today)
        {
            throw RequestException.Validation("businessOn", TransferRules.FutureDateMessage);
        }

        return (parsedAccount, parsedAmount, parsedDate);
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

    public static decimal ParseAmount(string? text)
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
