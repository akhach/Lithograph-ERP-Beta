using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Modules.Work;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Domain.Modules.Work;

namespace Lithograph.UnitTests.Purchasing;

public sealed class PurchasingRulesTests
{
    [Fact]
    public void Amount_AcceptsSixDecimalPlaces_AndRejectsExcessZeroAndNegatives()
    {
        Assert.Equal(1.123456m, PurchasingValidation.ParseAmount("1.123456"));
        Assert.Equal(0.000001m, PurchasingValidation.ParseAmount("0.000001"));
        Assert.Equal(PurchasingRules.MaximumAmount, PurchasingValidation.ParseAmount("999999999999.999999"));
        Assert.Equal(PurchasingRules.AmountMessage, Reject("1.1234567").Errors!["amount"][0]);
        Assert.Equal(PurchasingRules.AmountMessage, Reject("0").Errors!["amount"][0]);
        Assert.Equal(PurchasingRules.AmountMessage, Reject("-1").Errors!["amount"][0]);
        Assert.Equal(PurchasingRules.AmountMessage, Reject("1000000000000").Errors!["amount"][0]);
        Assert.Equal(PurchasingRules.AmountMessage, Reject("1.2.3").Errors!["amount"][0]);
    }

    [Fact]
    public void Quantity_AcceptsSixDecimalPlaces_AndRejectsExcessPrecision()
    {
        Assert.Equal(2.5m, PurchasingValidation.ParseQuantity("2.5", "quotedBatchQuantity"));
        Assert.Equal(0.000001m, PurchasingValidation.ParseQuantity("0.000001", "quantityFrom"));
        Assert.Equal(0.5m, PurchasingValidation.ParseQuantity("0.5", "quantityTo"));
        Assert.Equal(PurchasingRules.MaximumQuantity, PurchasingValidation.ParseQuantity("999999999999", "quotedBatchQuantity"));
        Assert.Equal(5000m, PurchasingValidation.ParseQuantity("5000", "quotedBatchQuantity"));
        var trailingZero = PurchasingValidation.ParseQuantity("5000.0", "quotedBatchQuantity");
        Assert.Equal(5000m, trailingZero);
        Assert.Equal(1, PurchasingRules.Scale(trailingZero!.Value));
        Assert.Null(PurchasingValidation.ParseQuantity("  ", "quotedBatchQuantity"));
        Assert.Equal("2.5", PurchasingValidation.FormatQuantity(2.5m));
        Assert.Equal("0.000001", PurchasingValidation.FormatQuantity(0.000001m));
        Assert.Equal("5000", PurchasingValidation.FormatQuantity(5000m));
        Assert.Equal("5000.0", PurchasingValidation.FormatQuantity(trailingZero));
        Assert.Null(PurchasingValidation.FormatQuantity(null));

        foreach (var text in new[] { "0.0000001", "2.5000000", "0", "-1", "1e3", "1,000", "999999999999.000001" })
        {
            var rejected = Assert.Throws<RequestException>(() => PurchasingValidation.ParseQuantity(text, "quotedBatchQuantity"));
            Assert.Equal("quotedBatchQuantity", rejected.Errors!.Keys.Single());
            Assert.Equal(PurchasingRules.QuantityMessage, rejected.Errors["quotedBatchQuantity"][0]);
        }

        var range = Assert.Throws<RequestException>(() => PurchasingValidation.RequireRange(2.5m, 0.5m));
        Assert.Equal("quantityTo", range.Errors!.Keys.Single());
        Assert.Equal(PurchasingValidation.RangeMessage, range.Errors["quantityTo"][0]);
    }

    [Fact]
    public void WorkOrderQuantity_StaysAWholeNumberUpToOneMillion()
    {
        Assert.Equal(1_000_000, WorkText.QuantityMax);
        var accepted = WorkFields.CleanOrderWrite(Order(1), creating: false);
        Assert.Equal(1, accepted.Quantity);
        Assert.Equal(WorkText.QuantityMax, WorkFields.CleanOrderWrite(Order(WorkText.QuantityMax), creating: false).Quantity);
        Assert.Equal("quantity", Field(Assert.Throws<RequestException>(() => WorkFields.CleanOrderWrite(Order(0), creating: false))));
        Assert.Equal(
            "Enter a quantity from 1 to 1000000.",
            Assert.Throws<RequestException>(() => WorkFields.CleanOrderWrite(Order(WorkText.QuantityMax + 1), creating: false)).Errors!["quantity"][0]);
    }

    private static OrderWrite Order(int quantity) => new(
        null,
        null,
        null,
        null,
        null,
        Guid.NewGuid(),
        "Cards",
        null,
        quantity,
        WorkStates.Pricing,
        null,
        false,
        null,
        null);

    [Fact]
    public void CurrencyTaxAndValidity_FollowTheQuotationRules()
    {
        Assert.Equal("USD", PurchasingValidation.CleanCurrency("USD"));
        Assert.Equal("currency", Field(Assert.Throws<RequestException>(() => PurchasingValidation.CleanCurrency("amd"))));
        Assert.Equal("unknown", PurchasingValidation.CleanTax("unknown"));
        Assert.Equal("taxTreatment", Field(Assert.Throws<RequestException>(() => PurchasingValidation.CleanTax(""))));
        Assert.Equal("source", Field(Assert.Throws<RequestException>(() => PurchasingValidation.CleanSource("purchase"))));
        PurchasingValidation.RequireValidity(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 1));
        PurchasingValidation.RequireValidity(new DateOnly(2026, 10, 1), null);
        Assert.Equal("validTo", Field(Assert.Throws<RequestException>(() => PurchasingValidation.RequireValidity(new DateOnly(2026, 10, 2), new DateOnly(2026, 10, 1)))));
    }

    private static RequestException Reject(string amount) =>
        Assert.Throws<RequestException>(() => PurchasingValidation.ParseAmount(amount));

    private static string Field(RequestException exception) => exception.Errors!.Keys.Single();
}
