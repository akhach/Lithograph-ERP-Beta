namespace Lithograph.Domain.Modules.Catalog;

/// <summary>One immutable type and unit for a field once a stored value or a calculator template references it.</summary>
public sealed class FieldDefinitionVersion
{
    public Guid Id { get; set; }

    public Guid FieldId { get; set; }

    public int Sequence { get; set; }

    public string FieldType { get; set; } = string.Empty;

    public string? Unit { get; set; }

    public bool IsCurrent { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public List<FieldChoice> Choices { get; } = [];

    public List<FieldValue> Values { get; } = [];
}
