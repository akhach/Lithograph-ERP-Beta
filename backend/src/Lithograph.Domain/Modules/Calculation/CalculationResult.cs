using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Calculation;

/// <summary>Stored provenance and output state codes for an immutable calculation result (C7b).</summary>
public static class CalculationResultRules
{
    public const string Entered = "entered";

    public const string Default = "default";

    public const string Catalog = "catalog";

    public const string Rate = "rate";

    public const string ValueState = "value";

    public const string MissingState = "missing";

    public const string ErrorState = "error";

    public const string SaveCommand = "calculation.save_result";

    public const string ResourceType = "calculation_result";
}

/// <summary>
/// One immutable calculation for an order. The current result is the highest sequence.
/// There is no mutable current flag.
/// </summary>
public sealed class CalculationResult : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid OrderId { get; set; }

    public int Sequence { get; set; }

    public Guid OrderTypeId { get; set; }

    public string OrderTypeName { get; set; } = "";

    public Guid TemplateVersionId { get; set; }

    public int EngineMajor { get; set; }

    public int EngineMinor { get; set; }

    public Guid ActorUserId { get; set; }

    public DateTimeOffset CalculatedAt { get; set; }

    public Guid IdempotencyKey { get; set; }
}

/// <summary>One exact input recorded with its provenance. Constants stay on the template version.</summary>
public sealed class CalculationResultInput : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid ResultId { get; set; }

    public string FieldId { get; set; } = "";

    public int SortOrder { get; set; }

    public string ValueKind { get; set; } = "";

    public string ValueText { get; set; } = "";

    public string Provenance { get; set; } = "";

    public Guid? CatalogItemId { get; set; }

    public Guid? CatalogFieldVersionId { get; set; }

    public Guid? RateVersionId { get; set; }
}

/// <summary>
/// The rate version used for one field, including the facts copied at save time.
/// A later quotation revision does not change this row.
/// </summary>
public sealed class CalculationResultRate : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid ResultId { get; set; }

    public string FieldId { get; set; } = "";

    public string SourceKind { get; set; } = "";

    public Guid? QuotationVersionId { get; set; }

    public Guid? InternalRateVersionId { get; set; }

    public Guid? PurchasePriceVersionId { get; set; }

    public int VersionSequence { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = "";

    public string PriceBasis { get; set; } = "";

    public decimal? QuotedBatchQuantity { get; set; }

    public decimal? QuantityFrom { get; set; }

    public decimal? QuantityTo { get; set; }

    public string? TaxTreatment { get; set; }

    public DateOnly? ValidFrom { get; set; }

    public DateOnly? ValidTo { get; set; }

    public bool QuantityUnitConfirmed { get; set; }

    public bool CostBasisConfirmed { get; set; }

    public Guid? SupplierId { get; set; }

    public string? SupplierName { get; set; }

    public bool? SupplierActive { get; set; }

    public Guid? ItemId { get; set; }

    public string? ItemName { get; set; }

    public string? RateName { get; set; }

    public Guid AuthorizedByUserId { get; set; }

    public DateTimeOffset AuthorizedAt { get; set; }

    public Guid? ReusedFromResultId { get; set; }
}

/// <summary>One raw engine state. Callers see it only after the current permission projection.</summary>
public sealed class CalculationResultOutput : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid ResultId { get; set; }

    public string FieldId { get; set; } = "";

    public string Role { get; set; } = "";

    public int SortOrder { get; set; }

    public string State { get; set; } = "";

    public string? ValueText { get; set; }

    public string? Code { get; set; }

    public string? Message { get; set; }

    public string? OriginFieldId { get; set; }

    public string? MissingFieldIds { get; set; }

    public string? Provenance { get; set; }

    public bool Released { get; set; }
}
