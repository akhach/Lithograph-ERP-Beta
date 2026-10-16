namespace Lithograph.Domain.Modules.Calculation;

/// <summary>
/// One element of a template version. <see cref="FieldId"/> is stable across drafts of the same template.
/// Layout elements and table columns count toward the element limit.
/// </summary>
public sealed class TemplateElement
{
    public Guid Id { get; set; }

    public Guid VersionId { get; set; }

    public string FieldId { get; set; } = string.Empty;

    public string? Key { get; set; }

    public string Label { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public string? Kind { get; set; }

    public string? Unit { get; set; }

    public string? Formula { get; set; }

    public int? InputDecimalPlaces { get; set; }

    public decimal? ConstantNumber { get; set; }

    public bool? ConstantBoolean { get; set; }

    public decimal? DefaultNumber { get; set; }

    public bool? DefaultBoolean { get; set; }

    public decimal? PinnedNumber { get; set; }

    public string? SensitivityClass { get; set; }

    public string? RoundingMode { get; set; }

    public int? RoundingDigits { get; set; }

    public bool ForCustomerPrice { get; set; }

    /// <summary>At most one calculated number per template version is the total estimated cost (A-CAL-24).</summary>
    public bool ForEstimatedTotal { get; set; }

    public Guid? CatalogFieldId { get; set; }

    public Guid? CatalogVersionId { get; set; }

    public bool BindingReviewed { get; set; }

    public string? RateSourceKind { get; set; }

    public string? RateBasis { get; set; }

    public string? ParentFieldId { get; set; }

    public int SortOrder { get; set; }
}
