using System.Globalization;
using System.Numerics;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Purchasing;

namespace Lithograph.UnitTests.Purchasing;

public sealed class PurchaseValidationTests
{
    private static readonly Guid Supplier = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public void Normalize_PreservesFractionalQuantityAndPrice_AndRequiresADifferenceReason()
    {
        var draft = PurchaseValidation.Normalize(Input(
            PurchaseRules.Unconfirmed,
            null,
            Line("2.5", "10.50", "26", confirm: true, reason: "Supplier invoice says 26.")));

        var line = Assert.Single(draft.Lines);
        Assert.Equal("sheet", line.QuantityUnit);
        Assert.Equal("per sheet", line.PriceBasis);
        Assert.Equal(2.5m, line.Quantity);
        Assert.Equal(10.50m, line.UnitPrice);
        Assert.Equal("26.25", line.ReferenceAmount);
        Assert.Equal(26m, line.LineTotal);
        Assert.Equal("Supplier invoice says 26.", line.DiscrepancyReason);
        Assert.Equal(26m, draft.SupplierTotal);
        Assert.Null(draft.RecoverableAmount);
        Assert.Equal(26m, draft.ActualCost);
    }

    [Fact]
    public void Normalize_AcceptsAnExactWholeLine_AndRejectsSilentRounding()
    {
        var exact = PurchaseValidation.Normalize(Input(PurchaseRules.Unconfirmed, null, Line("2", "60000", "120000")));
        Assert.Equal("120000", Assert.Single(exact.Lines).ReferenceAmount);
        Assert.Null(Assert.Single(exact.Lines).DiscrepancyReason);

        var difference = Assert.Throws<RequestException>(() => PurchaseValidation.Normalize(Input(
            PurchaseRules.Unconfirmed,
            null,
            Line("2.5", "10.5", "26"))));
        Assert.Equal("lines[0].lineTotal", difference.Errors!.Keys.Single());

        var unused = Assert.Throws<RequestException>(() => PurchaseValidation.Normalize(Input(
            PurchaseRules.Unconfirmed,
            null,
            Line("2", "60000", "120000", confirm: true, reason: "Not needed"))));
        Assert.Equal("lines[0].lineTotal", unused.Errors!.Keys.Single());
    }

    [Theory]
    [InlineData("1.1234567", "1", "1")]
    [InlineData("0", "1", "1")]
    [InlineData("-1", "1", "1")]
    [InlineData("1", "1.1234567", "1")]
    [InlineData("1", "0", "1")]
    [InlineData("1", "1", "1.5")]
    [InlineData("1", "1", "0")]
    public void Normalize_RejectsExcessPrecisionAndInvalidAmounts(string quantity, string unitPrice, string lineTotal)
    {
        var error = Assert.Throws<RequestException>(() => PurchaseValidation.Normalize(Input(
            PurchaseRules.Unconfirmed,
            null,
            Line(quantity, unitPrice, lineTotal))));
        Assert.Equal(400, error.StatusCode);
    }

    [Fact]
    public void Normalize_KeepsUnknownTaxDistinct_AndComputesActualCost()
    {
        var unknown = PurchaseValidation.Normalize(Input(PurchaseRules.Unconfirmed, null, Line("2", "60000", "120000")));
        Assert.Null(unknown.RecoverableAmount);
        Assert.Equal(120000m, unknown.ActualCost);

        var zero = PurchaseValidation.Normalize(Input(PurchaseRules.Confirmed, "0", Line("2", "60000", "120000")));
        Assert.Equal(0m, zero.RecoverableAmount);
        Assert.Equal(120000m, zero.ActualCost);

        var partial = PurchaseValidation.Normalize(Input(PurchaseRules.Confirmed, "20000", Line("2", "60000", "120000")));
        Assert.Equal(20000m, partial.RecoverableAmount);
        Assert.Equal(100000m, partial.ActualCost);

        var summed = PurchaseValidation.Normalize(Input(
            PurchaseRules.Confirmed,
            "26",
            Line("2.5", "10.5", "26", confirm: true, reason: "Invoice"),
            Line("2", "60000", "120000")));
        Assert.Equal(120026m, summed.SupplierTotal);
        Assert.Equal(120000m, summed.ActualCost);

        var above = Assert.Throws<RequestException>(() => PurchaseValidation.Normalize(Input(
            PurchaseRules.Confirmed,
            "120001",
            Line("2", "60000", "120000"))));
        Assert.Equal("recoverableAmount", above.Errors!.Keys.Single());

        var mixed = Assert.Throws<RequestException>(() => PurchaseValidation.Normalize(Input(
            PurchaseRules.Unconfirmed,
            "0",
            Line("2", "60000", "120000"))));
        Assert.Equal("recoverableAmount", mixed.Errors!.Keys.Single());
    }

    [Fact]
    public void Normalize_KeepsAProductThatDecimalMultiplicationLoses()
    {
        const string quantity = "999999999999";
        const string unitPrice = "999999999999.999999";
        var exact = IndependentProduct(quantity, unitPrice);
        Assert.Equal("999999999998999999000000.000001", exact);
        var rounded = (decimal.Parse(quantity, CultureInfo.InvariantCulture) * decimal.Parse(unitPrice, CultureInfo.InvariantCulture))
            .ToString(CultureInfo.InvariantCulture);
        Assert.NotEqual(exact, rounded.TrimEnd('0').TrimEnd('.'));

        var draft = PurchaseValidation.Normalize(Input(
            PurchaseRules.Unconfirmed,
            null,
            Line(quantity, unitPrice, "1", confirm: true, reason: "The supplier total is whole AMD.")));
        Assert.Equal(exact, Assert.Single(draft.Lines).ReferenceAmount);
        Assert.Equal(PurchaseValidation.ReferenceAmount(decimal.Parse(quantity, CultureInfo.InvariantCulture), decimal.Parse(unitPrice, CultureInfo.InvariantCulture)), exact);
    }

    [Fact]
    public void Normalize_RequiresTheQuantityUnitAndPriceBasis()
    {
        var missingUnit = Assert.Throws<RequestException>(() => PurchaseValidation.Normalize(Input(
            PurchaseRules.Unconfirmed,
            null,
            Line("2", "60000", "120000", quantityUnit: " "))));
        Assert.Equal("lines[0].quantityUnit", missingUnit.Errors!.Keys.Single());

        var missingBasis = Assert.Throws<RequestException>(() => PurchaseValidation.Normalize(Input(
            PurchaseRules.Unconfirmed,
            null,
            Line("2", "60000", "120000", priceBasis: ""))));
        Assert.Equal("lines[0].priceBasis", missingBasis.Errors!.Keys.Single());
    }

    [Fact]
    public void Fingerprint_ChangesWhenTheLineTotalOrBasisChanges()
    {
        var first = PurchaseValidation.Normalize(Input(PurchaseRules.Unconfirmed, null, Line("2", "60000", "120000")));
        var second = PurchaseValidation.Normalize(Input(
            PurchaseRules.Unconfirmed,
            null,
            Line("2", "60000", "120001", confirm: true, reason: "Invoice differs")));
        Assert.NotEqual(PurchaseValidation.Fingerprint(first), PurchaseValidation.Fingerprint(second));
        var basis = PurchaseValidation.Normalize(Input(
            PurchaseRules.Unconfirmed,
            null,
            Line("2", "60000", "120000", priceBasis: "per 1000 sheets")));
        Assert.NotEqual(PurchaseValidation.Fingerprint(first), PurchaseValidation.Fingerprint(basis));
        Assert.Equal(PurchaseValidation.Fingerprint(first), PurchaseValidation.Fingerprint(first));
    }

    [Fact]
    public void Fingerprint_KeepsAnUnpaidPurchaseStable_AndIncludesEveryPaymentField()
    {
        var draft = PurchaseValidation.Normalize(Input(PurchaseRules.Unconfirmed, null, Line("2", "60000", "120000")));
        var line = Assert.Single(draft.Lines);
        var unpaid = new Dictionary<string, string?>
        {
            ["supplierId"] = draft.SupplierId.ToString("D"),
            ["purchasedOn"] = "2026-10-15",
            ["taxState"] = draft.TaxState,
            ["recoverableAmount"] = null,
            ["supplierTotal"] = "120000",
            ["actualCost"] = "120000",
            ["lineCount"] = "1",
            ["line.0.specifications"] = line.Specifications,
            ["line.0.quantityUnit"] = line.QuantityUnit,
            ["line.0.priceBasis"] = line.PriceBasis,
            ["line.0.quantity"] = PurchasingValidation.FormatAmount(line.Quantity),
            ["line.0.unitPrice"] = PurchasingValidation.FormatAmount(line.UnitPrice),
            ["line.0.referenceAmount"] = line.ReferenceAmount,
            ["line.0.lineTotal"] = "120000",
            ["line.0.confirmDiscrepancy"] = "false",
            ["line.0.reason"] = null,
        };
        Assert.Equal(RequestFingerprint.Of(unpaid), PurchaseValidation.Fingerprint(draft));
        Assert.Equal(PurchaseValidation.Fingerprint(draft), PurchaseValidation.Fingerprint(draft, null));

        var payment = new PurchasePaymentDraft(Guid.Parse("33333333-3333-3333-3333-333333333333"), 60000m, "AMD", new DateOnly(2026, 11, 18));
        var paid = PurchaseValidation.Fingerprint(draft, payment);
        Assert.NotEqual(PurchaseValidation.Fingerprint(draft), paid);
        Assert.NotEqual(paid, PurchaseValidation.Fingerprint(draft, payment with { AccountId = Guid.Parse("44444444-4444-4444-4444-444444444444") }));
        Assert.NotEqual(paid, PurchaseValidation.Fingerprint(draft, payment with { Amount = 60001m }));
        Assert.NotEqual(paid, PurchaseValidation.Fingerprint(draft, payment with { BusinessOn = new DateOnly(2026, 11, 17) }));
        Assert.NotEqual(paid, PurchaseValidation.Fingerprint(draft, payment with { Currency = "USD" }));
    }

    [Fact]
    public void NormalizeCorrection_KeepsUnresolvedTaxDistinctFromConfirmedZero()
    {
        var purchaseId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var unresolved = PurchaseValidation.NormalizeCorrection(purchaseId, new PurchaseCorrectionInput("80", PurchaseRules.Unconfirmed, null, "Supplier revised the invoice.", 0));
        Assert.Null(unresolved.RecoverableAmount);
        Assert.Equal(80m, unresolved.ActualCost);

        var zero = PurchaseValidation.NormalizeCorrection(purchaseId, new PurchaseCorrectionInput("80", PurchaseRules.Confirmed, "0", "None of this tax is recoverable.", 1));
        Assert.Equal(0m, zero.RecoverableAmount);
        Assert.Equal(80m, zero.ActualCost);

        var above = Assert.Throws<RequestException>(() => PurchaseValidation.NormalizeCorrection(
            purchaseId,
            new PurchaseCorrectionInput("80", PurchaseRules.Confirmed, "81", "Too much tax.", 1)));
        Assert.True(above.Errors!.ContainsKey("recoverableAmount"));
    }

    private static string IndependentProduct(string left, string right)
    {
        var (leftDigits, leftScale) = Scaled(left);
        var (rightDigits, rightScale) = Scaled(right);
        var digits = leftDigits * rightDigits;
        var scale = leftScale + rightScale;
        while (scale > 0 && digits % 10 == 0)
        {
            digits /= 10;
            scale--;
        }

        var text = digits.ToString(CultureInfo.InvariantCulture);
        if (scale == 0)
        {
            return text;
        }

        if (text.Length <= scale)
        {
            text = text.PadLeft(scale + 1, '0');
        }

        return string.Concat(text.AsSpan(0, text.Length - scale), ".", text.AsSpan(text.Length - scale));
    }

    private static (BigInteger Digits, int Scale) Scaled(string text)
    {
        var dot = text.IndexOf('.');
        var scale = dot < 0 ? 0 : text.Length - dot - 1;
        return (BigInteger.Parse(text.Replace(".", "", StringComparison.Ordinal), CultureInfo.InvariantCulture), scale);
    }

    private static PurchaseInput Input(string taxState, string? recoverable, params PurchaseLineInput[] lines) =>
        new(Supplier, new DateOnly(2026, 10, 15), taxState, recoverable, lines);

    private static PurchaseLineInput Line(
        string quantity,
        string unitPrice,
        string lineTotal,
        bool confirm = false,
        string? reason = null,
        string? quantityUnit = "sheet",
        string? priceBasis = "per sheet") =>
        new("Boards", quantityUnit, priceBasis, quantity, unitPrice, lineTotal, confirm, reason);
}
