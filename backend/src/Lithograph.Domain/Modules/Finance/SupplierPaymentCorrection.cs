using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Finance;

public static class SupplierPaymentCorrectionRules
{
    public const string Command = "finance.correct_supplier_payment";

    public const string Resource = "supplier-payment-correction";

    public const string Purpose = "supplier_payment_correction";

    public const string Offset = "offset";

    public const string Replacement = "replacement";

    public const string PermissionMessage =
        "Correcting a supplier payment requires the Director role, permission to view accounts, and permission to read the purchase.";

    public const string TargetMessage = "Choose the current supplier-payment record.";

    public const string PurchaseMessage = "A supplier-payment correction cannot change the purchase.";

    public const string SupplierMessage = "A supplier-payment correction cannot name a supplier.";

    public const string VoidFactsMessage = "A void has no replacement facts.";

    public const string NotFoundMessage = "This supplier-payment correction could not be matched.";

    public const string ShapeMessage = "A supplier-payment correction does not match its movements.";
}

/// <summary>
/// One immutable correction of a supplier payment. The original payment stays sealed.
/// A void or replacement is not a supplier refund.
/// </summary>
public sealed class SupplierPaymentCorrection : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid? TargetPaymentId { get; set; }

    public Guid? TargetCorrectionId { get; set; }

    public string Action { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;

    public string Declaration { get; set; } = CorrectionRules.Declaration;

    public Guid PurchaseId { get; set; }

    public Guid ObligationId { get; set; }

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }

    public Guid? ReplacementAccountId { get; set; }

    public decimal? ReplacementAmount { get; set; }

    public string? ReplacementCurrency { get; set; }

    public DateOnly? ReplacementBusinessOn { get; set; }
}

public sealed record LedgerSupplierPaymentCorrection(
    Guid Id,
    Guid? TargetPaymentId,
    Guid? TargetCorrectionId,
    string Action,
    Guid? ReplacementAccountId,
    decimal? ReplacementAmount,
    DateOnly? ReplacementBusinessOn,
    string Reason = "");

public readonly record struct SupplierPaymentTip(
    bool Voided,
    decimal Amount,
    Guid AccountId,
    DateOnly BusinessOn,
    Guid? CorrectionId);

/// <summary>
/// The current effect of a supplier payment. A void contributes nothing.
/// A replacement contributes its own amount once. A voided replacement does not revive a predecessor.
/// </summary>
public static class SupplierPaymentEffect
{
    public static SupplierPaymentTip Resolve(LedgerPayment payment, IReadOnlyList<LedgerSupplierPaymentCorrection> corrections)
    {
        var byTarget = Index(corrections);
        var amount = payment.Amount;
        var accountId = payment.AccountId;
        var date = payment.BusinessOn;
        Guid? correctionId = null;
        var cursor = payment.Id;
        for (var depth = 0; depth < 64; depth++)
        {
            if (!byTarget.TryGetValue(cursor, out var next))
            {
                return new SupplierPaymentTip(false, amount, accountId, date, correctionId);
            }

            if (next.Action == CorrectionRules.Void)
            {
                return new SupplierPaymentTip(true, 0m, accountId, date, next.Id);
            }

            if (next.Action != CorrectionRules.Replace
                || next.ReplacementAccountId is not Guid replacementAccount
                || next.ReplacementAmount is not decimal replacementAmount
                || next.ReplacementBusinessOn is not DateOnly replacementDate)
            {
                throw new InvalidOperationException("A supplier-payment replacement is incomplete.");
            }

            amount = replacementAmount;
            accountId = replacementAccount;
            date = replacementDate;
            correctionId = next.Id;
            cursor = next.Id;
        }

        throw new InvalidOperationException("A supplier-payment correction chain cannot cycle.");
    }

    public static decimal Applied(
        IEnumerable<LedgerPayment> payments,
        IReadOnlyList<LedgerSupplierPaymentCorrection> corrections)
    {
        var total = 0m;
        foreach (var payment in payments)
        {
            var tip = Resolve(payment, corrections);
            if (!tip.Voided)
            {
                total += tip.Amount;
            }
        }

        return total;
    }

    public static IReadOnlyList<LedgerSupplierPaymentCorrection> Chain(
        Guid paymentId,
        IReadOnlyList<LedgerSupplierPaymentCorrection> corrections)
    {
        var byTarget = Index(corrections);
        var rows = new List<LedgerSupplierPaymentCorrection>();
        var cursor = paymentId;
        for (var depth = 0; depth < 64; depth++)
        {
            if (!byTarget.TryGetValue(cursor, out var next))
            {
                return rows;
            }

            rows.Add(next);
            if (next.Action == CorrectionRules.Void)
            {
                return rows;
            }

            cursor = next.Id;
        }

        throw new InvalidOperationException("A supplier-payment correction chain cannot cycle.");
    }

    public static Guid RootPaymentId(
        LedgerSupplierPaymentCorrection correction,
        IReadOnlyDictionary<Guid, LedgerSupplierPaymentCorrection> byId)
    {
        var current = correction;
        for (var depth = 0; depth < 64; depth++)
        {
            if (current.TargetPaymentId is Guid paymentId)
            {
                return paymentId;
            }

            if (current.TargetCorrectionId is not Guid parentId || !byId.TryGetValue(parentId, out current))
            {
                throw new InvalidOperationException("A supplier-payment correction is missing its record.");
            }
        }

        throw new InvalidOperationException("A supplier-payment correction chain cannot cycle.");
    }

    private static Dictionary<Guid, LedgerSupplierPaymentCorrection> Index(
        IReadOnlyList<LedgerSupplierPaymentCorrection> corrections)
    {
        var byTarget = new Dictionary<Guid, LedgerSupplierPaymentCorrection>();
        foreach (var correction in corrections)
        {
            var targetId = correction.TargetPaymentId ?? correction.TargetCorrectionId
                ?? throw new InvalidOperationException("A supplier-payment correction must target one record.");
            if (!byTarget.TryAdd(targetId, correction))
            {
                throw new InvalidOperationException("A supplier-payment correction chain is ambiguous.");
            }
        }

        return byTarget;
    }
}
