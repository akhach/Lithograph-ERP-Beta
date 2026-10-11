namespace Lithograph.Domain.Modules.Work;

/// <summary>The last committed sequence for one kind and company-timezone year. Gaps are allowed. Values are never reused after commit.</summary>
public sealed class ReferenceCounter
{
    public string Kind { get; set; } = string.Empty;

    public int Year { get; set; }

    public int LastValue { get; set; }
}
