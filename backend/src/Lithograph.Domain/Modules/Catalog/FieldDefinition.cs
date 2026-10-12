namespace Lithograph.Domain.Modules.Catalog;

/// <summary>
/// Stable identity of one category field. The label, order, required flag, and default can change
/// without replacing this id. Type and unit live on <see cref="FieldDefinitionVersion"/>.
/// </summary>
public sealed class FieldDefinition
{
    public Guid Id { get; set; }

    public Guid CategoryId { get; set; }

    public string Label { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    public bool IsRequired { get; set; }

    public string? DefaultText { get; set; }

    public decimal? DefaultNumber { get; set; }

    public bool? DefaultBoolean { get; set; }

    public decimal? DefaultWidth { get; set; }

    public decimal? DefaultHeight { get; set; }

    public Guid? DefaultChoiceId { get; set; }

    public DateTimeOffset? ArchivedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public List<FieldDefinitionVersion> Versions { get; } = [];
}
