using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Work;

public static class AgreedPriceRules
{
    public const string Amd = "AMD";

    public const decimal MinimumAmount = 1m;

    public const decimal MaximumAmount = 999_999_999_999m;

    public const string IncludesTax = "includes_tax";

    public const string NoTax = "no_tax";

    public const string NotRecorded = "not_recorded";

    public const string Manual = "manual";

    public const string Calculation = "calculation";

    public static bool IsWholeAmount(decimal amount) =>
        amount == decimal.Truncate(amount) && amount >= MinimumAmount && amount <= MaximumAmount;

    public static bool IsTaxTreatment(string? value) =>
        value is IncludesTax or NoTax or NotRecorded;
}

/// <summary>One immutable agreed-price version for a standalone order or a project. Work owns it (A-PRC-11, A-PRC-19).</summary>
public sealed class AgreedPriceVersion : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid? OrderId { get; set; }

    public Guid? ProjectId { get; set; }

    public int Sequence { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = string.Empty;

    public string TaxTreatment { get; set; } = string.Empty;

    public string SourceKind { get; set; } = AgreedPriceRules.Manual;

    public Guid? CalculationResultId { get; set; }

    public string? OutputFieldId { get; set; }

    public string? Reason { get; set; }

    public Guid ActorUserId { get; set; }

    public DateTimeOffset AgreedAt { get; set; }

    public Guid IdempotencyKey { get; set; }
}
