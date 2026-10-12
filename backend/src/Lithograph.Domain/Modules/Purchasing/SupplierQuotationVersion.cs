using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Purchasing;

/// <summary>One immutable version of a supplier quotation (A-PUR-02, A-PUR-10…16).</summary>
public sealed class SupplierQuotationVersion : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid QuotationId { get; set; }

    public int Sequence { get; set; }

    public string? Specifications { get; set; }

    public string SourceKind { get; set; } = PurchasingRules.QuotationSource;

    public string PriceBasis { get; set; } = "";

    public decimal? QuotedBatchQuantity { get; set; }

    public decimal? QuantityFrom { get; set; }

    public decimal? QuantityTo { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = "";

    public string TaxTreatment { get; set; } = "";

    public DateOnly QuotedOn { get; set; }

    public DateOnly? ValidFrom { get; set; }

    public DateOnly? ValidTo { get; set; }

    public string? Inclusions { get; set; }

    public string? Exclusions { get; set; }

    public string? Notes { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}
