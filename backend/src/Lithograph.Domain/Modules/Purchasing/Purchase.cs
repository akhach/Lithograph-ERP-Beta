using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Purchasing;

/// <summary>Purchase amounts for this beta slice (A-PUR-29). Quotation amounts stay in <see cref="PurchasingRules"/>.</summary>
public static class PurchaseRules
{
    public const string Currency = "AMD";

    public const string Unconfirmed = "unconfirmed";

    public const string Confirmed = "confirmed";

    public const string RecordCommand = "purchasing.record_purchase";

    public const string AllocateCommand = "purchasing.allocate_purchase_cost";

    public const string CorrectCommand = "purchasing.correct_purchase";

    public const string Resource = "purchase";

    /// <summary>The original purchase command included a payment. A later payment on the purchase does not use this type.</summary>
    public const string PaidResource = "purchase-with-payment";

    public const string AllocationResource = "purchase_cost_allocation";

    public const string CorrectionResource = "purchase_correction";

    public const int MaximumLines = 50;

    public const int MaximumAllocations = 50;

    public const int ReasonMax = 500;

    public const decimal MaximumWhole = 999_999_999_999m;

    public const string WholeAmountMessage =
        "Enter a whole AMD amount from 1 through 999,999,999,999. Fractions are not rounded.";

    public const string RecoverableAmountMessage =
        "Enter a whole AMD recoverable amount from 0 through the supplier total. Fractions are not rounded.";

    public const string DiscrepancyMessage =
        "The supplier line total differs from the reference amount. Confirm the difference and enter a reason. The difference is not rounded.";

    public const string AboveSupplierTotalMessage = "Recoverable tax cannot be more than the supplier total.";

    public const string BelowAllocatedMessage =
        "Corrected actual cost is below the allocated cost. Reduce the allocations explicitly first.";

    public static bool IsWhole(decimal amount, bool allowZero) =>
        amount == decimal.Truncate(amount)
        && amount <= MaximumWhole
        && (allowZero ? amount >= 0 : amount >= 1);
}

/// <summary>One posted purchase. Corrections are later rows, not edits of this row (A-PUR-25).</summary>
public sealed class Purchase : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid SupplierId { get; set; }

    public DateOnly PurchasedOn { get; set; }

    public string Currency { get; set; } = PurchaseRules.Currency;

    public decimal SupplierTotal { get; set; }

    public string TaxState { get; set; } = PurchaseRules.Unconfirmed;

    public decimal? RecoverableAmount { get; set; }

    public decimal ActualCost { get; set; }

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}

/// <summary>One posted purchase line. The reference amount is quantity times unit price (A-PUR-29).</summary>
public sealed class PurchaseLine : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid PurchaseId { get; set; }

    public int SortOrder { get; set; }

    public string? Specifications { get; set; }

    /// <summary>What <see cref="Quantity"/> measures. Null on a line recorded before this text was stored.</summary>
    public string? QuantityUnit { get; set; }

    /// <summary>What quantity one <see cref="UnitPrice"/> applies to. Null on a line recorded before this text was stored.</summary>
    public string? PriceBasis { get; set; }

    public decimal Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    /// <summary>Exact quantity times unit price, as a canonical decimal string (A-PUR-29).</summary>
    public string ReferenceAmount { get; set; } = "";

    public decimal LineTotal { get; set; }

    public string? DiscrepancyReason { get; set; }
}

/// <summary>One immutable correction of the current purchase figures. The original purchase stays (A-PUR-25).</summary>
public sealed class PurchaseCorrection : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid PurchaseId { get; set; }

    public int Sequence { get; set; }

    public decimal SupplierTotal { get; set; }

    public string TaxState { get; set; } = PurchaseRules.Unconfirmed;

    public decimal? RecoverableAmount { get; set; }

    public decimal ActualCost { get; set; }

    public string Reason { get; set; } = "";

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}
