namespace Lithograph.Domain.Modules.Catalog;

/// <summary>A stored value for one field version. An item value also records which item it belongs to.</summary>
public sealed class FieldValue
{
    public Guid Id { get; set; }

    public Guid VersionId { get; set; }

    public Guid? ItemId { get; set; }

    public string? TextValue { get; set; }

    public decimal? NumberValue { get; set; }

    public bool? BooleanValue { get; set; }

    public decimal? WidthValue { get; set; }

    public decimal? HeightValue { get; set; }

    public Guid? ChoiceId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
