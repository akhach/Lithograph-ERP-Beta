namespace Lithograph.Domain.Modules.Catalog;

/// <summary>A material or service item in one category (A-CAT-02).</summary>
public sealed class CatalogItem
{
    public Guid Id { get; set; }

    public Guid CategoryId { get; set; }

    public string Name { get; set; } = string.Empty;

    public int Version { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
