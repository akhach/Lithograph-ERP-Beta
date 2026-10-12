namespace Lithograph.Domain.Modules.Calculation;

/// <summary>One calculator template. Order types store this id (A-CAL-01). Versions hold the content.</summary>
public sealed class CalculatorTemplate
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
