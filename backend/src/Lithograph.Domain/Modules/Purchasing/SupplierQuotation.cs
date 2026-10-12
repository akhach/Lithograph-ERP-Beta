namespace Lithograph.Domain.Modules.Purchasing;

/// <summary>One supplier quotation. Revisions add versions; they do not replace this row (A-PUR-13).</summary>
public sealed class SupplierQuotation
{
    public Guid Id { get; set; }

    public Guid SupplierId { get; set; }

    public Guid? CatalogItemId { get; set; }

    public int Version { get; set; } = 1;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
