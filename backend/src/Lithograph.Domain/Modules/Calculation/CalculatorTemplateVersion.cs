namespace Lithograph.Domain.Modules.Calculation;

/// <summary>
/// One draft, published, or retired template version (A-CAL-02).
/// Published and retired rows are immutable except the published-to-retired transition.
/// </summary>
public sealed class CalculatorTemplateVersion
{
    public Guid Id { get; set; }

    public Guid TemplateId { get; set; }

    public int Sequence { get; set; }

    public string Status { get; set; } = string.Empty;

    public int Token { get; set; }

    public int EngineMajor { get; set; }

    public int EngineMinor { get; set; }

    public Guid CreatedByUserId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }

    public Guid? PublishedByUserId { get; set; }

    public DateTimeOffset? RetiredAt { get; set; }
}
