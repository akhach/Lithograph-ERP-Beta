namespace Lithograph.Domain.Modules.Catalog;

/// <summary>A choice value. Its id stays stable when the label changes.</summary>
public sealed class FieldChoice
{
    public Guid Id { get; set; }

    public Guid VersionId { get; set; }

    public string Label { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    public DateTimeOffset? ArchivedAt { get; set; }
}
