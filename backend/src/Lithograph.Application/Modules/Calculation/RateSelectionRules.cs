using Lithograph.Application.Modules.Calculation.Engine;
using Lithograph.Domain.Modules.Calculation;

namespace Lithograph.Application.Modules.Calculation;

/// <summary>
/// Manual rate checks for an order calculation (A-PUR-14, A-PUR-19, A-CAL-23, A-CAL-18).
/// A batch total is not divided into a unit rate. Tax is not added or subtracted.
/// </summary>
public static class RateSelectionRules
{
    public const string CurrencyMismatch = "The rate currency does not match this field.";

    public const string BatchAsUnit = "A batch total cannot be used as a unit rate.";

    public const string NotABatch = "This amount is not a batch total.";

    public const string ConfirmQuantity = "Confirm the quantity unit before using this rate.";

    public const string ConfirmCostBasis = "Confirm the calculation-cost basis before using this rate.";

    public static string? EngineRefusal(int engineMajor, int engineMinor)
    {
        if (engineMajor == EngineVersion.Major)
        {
            return null;
        }

        return "This published calculator was sealed with engine "
            + engineMajor.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + "."
            + engineMinor.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " and is not evaluated by engine "
            + EngineVersion.Text
            + ".";
    }

    public static string? CurrencyIssue(string? slotUnit, string currency)
    {
        if (string.IsNullOrEmpty(slotUnit) || !UnitTag.TryParse(slotUnit, out var tag) || tag is null)
        {
            return CurrencyMismatch;
        }

        string? matched = null;
        foreach (var factor in tag.Factors)
        {
            if (factor.Exponent <= 0 || !TemplateCurrency.IsCurrency(factor.Code))
            {
                continue;
            }

            if (matched is not null)
            {
                return CurrencyMismatch;
            }

            matched = factor.Code;
        }

        return string.Equals(matched, currency, StringComparison.Ordinal) ? null : CurrencyMismatch;
    }

    /// <summary>
    /// A quoted batch quantity means the amount is the batch total. An empty batch quantity means a unit rate.
    /// Internal rates have no batch quantity, so they are unit rates.
    /// </summary>
    public static string? BasisIssue(string? slotBasis, bool hasBatchQuantity)
    {
        if (slotBasis == CalculationRules.BatchBasis)
        {
            return hasBatchQuantity ? null : NotABatch;
        }

        if (slotBasis == CalculationRules.UnitBasis)
        {
            return hasBatchQuantity ? BatchAsUnit : null;
        }

        return NotABatch;
    }

    public static string? ConfirmationIssue(bool quantityUnitConfirmed, bool costBasisConfirmed)
    {
        if (!quantityUnitConfirmed)
        {
            return ConfirmQuantity;
        }

        if (!costBasisConfirmed)
        {
            return ConfirmCostBasis;
        }

        return null;
    }
}
