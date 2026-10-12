namespace Lithograph.Domain.Modules.Purchasing;

/// <summary>A machine or labor rate. It is not a supplier quotation (A-PUR-17).</summary>
public sealed class InternalRate
{
    public Guid Id { get; set; }

    public string Kind { get; set; } = "";

    public int Version { get; set; } = 1;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
