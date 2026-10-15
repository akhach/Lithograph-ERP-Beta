using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Purchasing;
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
        Assert.Equal(2.5m, line.Quantity);
        Assert.Equal(10.50m, line.UnitPrice);
        Assert.Equal(26.25m, line.ReferenceAmount);
        Assert.Equal(26m, line.LineTotal);
        Assert.Equal("Supplier invoice says 26.", line.DiscrepancyReason);
        Assert.Equal(26m, draft.SupplierTotal);
        Assert.Null(draft.RecoverableAmount);
        Assert.Equal(26m, draft.ActualCost);
        Assert.Equal("26.25", PurchaseValidation.FormatExact(line.ReferenceAmount));
    }

    [Fact]
    public void Normalize_AcceptsAnExactWholeLine_AndRejectsSilentRounding()
    {
        var exact = PurchaseValidation.Normalize(Input(PurchaseRules.Unconfirmed, null, Line("2", "60000", "120000")));
        Assert.Equal(120000m, Assert.Single(exact.Lines).ReferenceAmount);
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
    public void Fingerprint_ChangesWhenTheLineTotalChanges()
    {
        var first = PurchaseValidation.Normalize(Input(PurchaseRules.Unconfirmed, null, Line("2", "60000", "120000")));
        var second = PurchaseValidation.Normalize(Input(
            PurchaseRules.Unconfirmed,
            null,
            Line("2", "60000", "120001", confirm: true, reason: "Invoice differs")));
        Assert.NotEqual(PurchaseValidation.Fingerprint(first), PurchaseValidation.Fingerprint(second));
        Assert.Equal(PurchaseValidation.Fingerprint(first), PurchaseValidation.Fingerprint(first));
    }

    private static PurchaseInput Input(string taxState, string? recoverable, params PurchaseLineInput[] lines) =>
        new(Supplier, new DateOnly(2026, 10, 15), taxState, recoverable, lines);

    private static PurchaseLineInput Line(string quantity, string unitPrice, string lineTotal, bool confirm = false, string? reason = null) =>
        new("Boards", quantity, unitPrice, lineTotal, confirm, reason);
}
