using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Purchasing;

/// <summary>One immutable version of an internal rate (A-PUR-15…17).</summary>
public sealed class InternalRateVersion : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid RateId { get; set; }

    public int Sequence { get; set; }

    public string Name { get; set; } = "";

    public string PriceBasis { get; set; } = "";

    public decimal Amount { get; set; }

    public string Currency { get; set; } = "";

    public DateOnly RecordedOn { get; set; }

    public DateOnly? ValidFrom { get; set; }

    public DateOnly? ValidTo { get; set; }

    public string? Notes { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}
