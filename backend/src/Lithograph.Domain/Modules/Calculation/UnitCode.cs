namespace Lithograph.Domain.Modules.Calculation;

/// <summary>A Director-maintained unit code (Q-40). The code is stable. A used code is retired, not deleted.</summary>
public sealed class UnitCode
{
    public Guid Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;

    public DateTimeOffset? RetiredAt { get; set; }

    public int Version { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
