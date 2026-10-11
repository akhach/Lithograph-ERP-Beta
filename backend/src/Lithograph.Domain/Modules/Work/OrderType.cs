namespace Lithograph.Domain.Modules.Work;

/// <summary>A named order type. <see cref="CalculatorTemplateId"/> is a placeholder with no calculator table yet.</summary>
public sealed class OrderType
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; }

    public Guid? CalculatorTemplateId { get; set; }

    public int Version { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
