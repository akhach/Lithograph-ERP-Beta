namespace Lithograph.Domain.Modules.Catalog;

/// <summary>A material or service category. Its fields are configured; items are not stored here.</summary>
public sealed class ParameterCategory
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string NormalizedName { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    public int Version { get; set; }

    public DateTimeOffset? ArchivedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public List<FieldDefinition> Fields { get; } = [];
}
