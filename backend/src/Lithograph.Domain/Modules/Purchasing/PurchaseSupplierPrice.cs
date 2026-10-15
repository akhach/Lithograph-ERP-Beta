using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Purchasing;

/// <summary>A supplier price recorded from a purchase line. It is not a quotation (A-PUR-02).</summary>
public static class PurchasePriceRules
{
    public const string Source = "purchase";

    public const string SaveCommand = "purchasing.save_purchase_supplier_price";

    public const string Resource = "purchase_supplier_price";

    public const string CurrencyMessage = "The supplier price uses the purchase currency.";

    public const string PermissionMessage =
        "Saving a supplier price from a purchase requires supplier-price management and access to the purchase.";
}

/// <summary>One purchase-sourced supplier price. Revisions add versions; they do not replace this row.</summary>
public sealed class PurchaseSupplierPrice
{
    public Guid Id { get; set; }

    public Guid PurchaseId { get; set; }

    public Guid PurchaseLineId { get; set; }

    public Guid SupplierId { get; set; }

    public int Version { get; set; } = 1;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>One immutable submitted price from an original purchase line (A-PUR-02, A-PUR-14).</summary>
public sealed class PurchaseSupplierPriceVersion : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid PriceId { get; set; }

    public int Sequence { get; set; }

    public string SourceKind { get; set; } = PurchasePriceRules.Source;

    public decimal Amount { get; set; }

    public string Currency { get; set; } = "";

    public string PriceBasis { get; set; } = "";

    public string QuantityUnit { get; set; } = "";

    public decimal? QuotedBatchQuantity { get; set; }

    public decimal? QuantityFrom { get; set; }

    public decimal? QuantityTo { get; set; }

    public string TaxTreatment { get; set; } = "";

    public int SourceLineSortOrder { get; set; }

    public decimal SourceQuantity { get; set; }

    public string? SourceQuantityUnit { get; set; }

    public string? SourcePriceBasis { get; set; }

    public decimal SourceUnitPrice { get; set; }

    public decimal SourceLineTotal { get; set; }

    public string? SourceSpecifications { get; set; }

    public DateOnly PurchasedOn { get; set; }

    public bool PurchaseHadCorrection { get; set; }

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}
