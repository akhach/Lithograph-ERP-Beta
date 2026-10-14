using Lithograph.Application.Modules.Calculation;
using Lithograph.Application.Modules.Calculation.Engine;
using Lithograph.Domain.Modules.Calculation;

namespace Lithograph.UnitTests.Calculation;

public sealed class RateSelectionRulesTests
{
    [Fact]
    public void Currency_RequiresTheSinglePositiveCurrencyOnTheSlot()
    {
        Assert.Null(RateSelectionRules.CurrencyIssue("AMD", "AMD"));
        Assert.Equal(RateSelectionRules.CurrencyMismatch, RateSelectionRules.CurrencyIssue("AMD", "USD"));
        Assert.Equal(RateSelectionRules.CurrencyMismatch, RateSelectionRules.CurrencyIssue("mm", "AMD"));
        Assert.Equal(RateSelectionRules.CurrencyMismatch, RateSelectionRules.CurrencyIssue("AMD*USD", "AMD"));
        Assert.Equal(RateSelectionRules.CurrencyMismatch, RateSelectionRules.CurrencyIssue(null, "AMD"));
    }

    [Fact]
    public void Basis_KeepsABatchTotalDistinctFromAUnitRate()
    {
        Assert.Null(RateSelectionRules.BasisIssue(CalculationRules.UnitBasis, hasBatchQuantity: false));
        Assert.Equal(RateSelectionRules.BatchAsUnit, RateSelectionRules.BasisIssue(CalculationRules.UnitBasis, hasBatchQuantity: true));
        Assert.Null(RateSelectionRules.BasisIssue(CalculationRules.BatchBasis, hasBatchQuantity: true));
        Assert.Equal(RateSelectionRules.NotABatch, RateSelectionRules.BasisIssue(CalculationRules.BatchBasis, hasBatchQuantity: false));
        Assert.Equal(RateSelectionRules.NotABatch, RateSelectionRules.BasisIssue(null, hasBatchQuantity: false));
    }

    [Fact]
    public void Confirmation_RequiresQuantityAndCostBasisSeparately()
    {
        Assert.Equal(RateSelectionRules.ConfirmQuantity, RateSelectionRules.ConfirmationIssue(false, true));
        Assert.Equal(RateSelectionRules.ConfirmCostBasis, RateSelectionRules.ConfirmationIssue(true, false));
        Assert.Null(RateSelectionRules.ConfirmationIssue(true, true));
    }

    [Fact]
    public void EngineRefusal_KeepsAHistoricalMajorOffTheCurrentHost()
    {
        Assert.Null(RateSelectionRules.EngineRefusal(EngineVersion.Major, 0));
        var refusal = RateSelectionRules.EngineRefusal(EngineVersion.Major - 1, 0);
        Assert.NotNull(refusal);
        Assert.Contains("engine 2.0", refusal, StringComparison.Ordinal);
        Assert.Contains("engine " + EngineVersion.Text, refusal, StringComparison.Ordinal);
        Assert.DoesNotContain("formula", refusal, StringComparison.OrdinalIgnoreCase);
    }
}
