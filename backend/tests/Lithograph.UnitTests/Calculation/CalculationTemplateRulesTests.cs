using Lithograph.Application.Modules.Calculation;
using Lithograph.Application.Modules.Calculation.Engine;
using Lithograph.Domain.Modules.Calculation;

namespace Lithograph.UnitTests.Calculation;

public sealed class CalculationTemplateRulesTests
{
    [Fact]
    public void RequirementSet_IncludesBothBranches_AndTransitiveFields()
    {
        var fields = new Dictionary<string, TemplateCheckField>(StringComparer.Ordinal)
        {
            ["flag"] = Check("flag", CalculationRules.Input, CalculationRules.Boolean, null, null),
            ["rate"] = Check("rate", CalculationRules.RateValue, CalculationRules.Number, "AMD", CalculationRules.SupplierPrice),
            ["inner"] = Check("inner", CalculationRules.Calculated, CalculationRules.Number, "AMD", null, "{rate}"),
            ["cost"] = Check("cost", CalculationRules.Constant, CalculationRules.Number, "AMD", CalculationRules.EstimatedCost, constant: 4m),
            ["price"] = Check("price", CalculationRules.Calculated, CalculationRules.Number, "AMD", CalculationRules.SellingPrice, "IF({flag}, {inner}, {cost})", forCustomerPrice: true),
        };

        var requirements = TemplateIntegrity.Requirements("price", fields);

        Assert.Contains(CalculationRules.SupplierPrice, requirements);
        Assert.Contains(CalculationRules.EstimatedCost, requirements);
        Assert.Contains(CalculationRules.SellingPrice, requirements);
        Assert.True(TemplateIntegrity.NeedsRelease(fields["price"], requirements));
    }

    [Fact]
    public void ReleaseFingerprint_ChangesForRelevantFields_AndIgnoresUnrelatedOnes()
    {
        var fields = Map(
            Check("rate", CalculationRules.RateValue, CalculationRules.Number, "AMD", CalculationRules.SupplierPrice),
            Check("price", CalculationRules.Calculated, CalculationRules.Number, "AMD", null, "{rate}", roundingMode: CalculationRules.MidpointAwayFromZero, roundingDigits: 0, forCustomerPrice: true));
        var original = TemplateIntegrity.Fingerprint("price", fields);

        var renamed = Map(
            Check("rate", CalculationRules.RateValue, CalculationRules.Number, "AMD", CalculationRules.SupplierPrice, key: "supplier_rate"),
            Check("price", CalculationRules.Calculated, CalculationRules.Number, "AMD", null, "{rate}", roundingMode: CalculationRules.MidpointAwayFromZero, roundingDigits: 0, forCustomerPrice: true, key: "selling"));
        Assert.Equal(original, TemplateIntegrity.Fingerprint("price", renamed));

        var rounded = Map(
            Check("rate", CalculationRules.RateValue, CalculationRules.Number, "AMD", CalculationRules.SupplierPrice),
            Check("price", CalculationRules.Calculated, CalculationRules.Number, "AMD", null, "{rate}", roundingMode: CalculationRules.TowardZero, roundingDigits: 0, forCustomerPrice: true));
        Assert.NotEqual(original, TemplateIntegrity.Fingerprint("price", rounded));

        var withBystander = Map(
            Check("rate", CalculationRules.RateValue, CalculationRules.Number, "AMD", CalculationRules.SupplierPrice),
            Check("note", CalculationRules.Constant, CalculationRules.Number, "AMD", CalculationRules.EstimatedCost, constant: 9m),
            Check("price", CalculationRules.Calculated, CalculationRules.Number, "AMD", null, "{rate}", roundingMode: CalculationRules.MidpointAwayFromZero, roundingDigits: 0, forCustomerPrice: true));
        Assert.Equal(original, TemplateIntegrity.Fingerprint("price", withBystander));

        var designatedPrice = Map(
            Check("rate", CalculationRules.RateValue, CalculationRules.Number, "AMD", CalculationRules.SupplierPrice),
            Check("price", CalculationRules.Calculated, CalculationRules.Number, "AMD", null, "{rate}", roundingMode: CalculationRules.MidpointAwayFromZero, roundingDigits: 0, forCustomerPrice: true, forEstimatedTotal: true));
        Assert.NotEqual(original, TemplateIntegrity.Fingerprint("price", designatedPrice));

        var designatedRate = Map(
            Check("rate", CalculationRules.RateValue, CalculationRules.Number, "AMD", CalculationRules.SupplierPrice, forEstimatedTotal: true),
            Check("price", CalculationRules.Calculated, CalculationRules.Number, "AMD", null, "{rate}", roundingMode: CalculationRules.MidpointAwayFromZero, roundingDigits: 0, forCustomerPrice: true));
        Assert.NotEqual(original, TemplateIntegrity.Fingerprint("price", designatedRate));

        var designatedBystander = Map(
            Check("rate", CalculationRules.RateValue, CalculationRules.Number, "AMD", CalculationRules.SupplierPrice),
            Check("note", CalculationRules.Constant, CalculationRules.Number, "AMD", CalculationRules.EstimatedCost, constant: 9m, forEstimatedTotal: true),
            Check("price", CalculationRules.Calculated, CalculationRules.Number, "AMD", null, "{rate}", roundingMode: CalculationRules.MidpointAwayFromZero, roundingDigits: 0, forCustomerPrice: true));
        Assert.Equal(original, TemplateIntegrity.Fingerprint("price", designatedBystander));
    }

    [Fact]
    public void EstimatedTotal_AcceptsOnlyOneCalculatedNumber()
    {
        Assert.Null(TemplateIntegrity.EstimatedTotalIssue(
            Check("price", CalculationRules.Calculated, CalculationRules.Number, "USD", CalculationRules.EstimatedCost, "{width}", forEstimatedTotal: true)));
        Assert.Null(TemplateIntegrity.EstimatedTotalIssue(
            Check("width", CalculationRules.Input, CalculationRules.Number, null, null)));
        Assert.Equal(
            TemplateIntegrity.EstimatedTotalMessage,
            TemplateIntegrity.EstimatedTotalIssue(Check("width", CalculationRules.Input, CalculationRules.Number, null, null, forEstimatedTotal: true)));
        Assert.Equal(
            TemplateIntegrity.EstimatedTotalMessage,
            TemplateIntegrity.EstimatedTotalIssue(Check("flag", CalculationRules.Calculated, CalculationRules.Boolean, null, null, "{width}", forEstimatedTotal: true)));
        Assert.False(TemplateIntegrity.NeedsRelease(
            Check("price", CalculationRules.Calculated, CalculationRules.Number, "USD", CalculationRules.EstimatedCost, "{width}", forEstimatedTotal: true),
            new HashSet<string>([CalculationRules.EstimatedCost], StringComparer.Ordinal)));
    }

    [Fact]
    public void ReleaseFingerprint_ChangesWhenTheEngineMajorChanges()
    {
        var fields = Map(
            Check("rate", CalculationRules.RateValue, CalculationRules.Number, "AMD", CalculationRules.SupplierPrice),
            Check("price", CalculationRules.Calculated, CalculationRules.Number, "AMD", null, "{rate}", roundingMode: CalculationRules.MidpointAwayFromZero, roundingDigits: 0, forCustomerPrice: true));
        var current = TemplateIntegrity.Fingerprint("price", fields, engineMajor: EngineVersion.Major);
        var upgraded = TemplateIntegrity.Fingerprint("price", fields, engineMajor: EngineVersion.Major + 1);

        Assert.NotEqual(current, upgraded);
        Assert.Equal(current, TemplateIntegrity.Fingerprint("price", fields, engineMajor: EngineVersion.Major));
        var recordedForMajorTwo = TemplateIntegrity.Fingerprint("price", fields, engineMajor: 2);
        Assert.NotEqual(2, EngineVersion.Major);
        Assert.NotEqual(recordedForMajorTwo, current);
    }

    [Fact]
    public void RateSource_RequiresSupplierPrice_OnEveryBranch()
    {
        var omitted = Map(
            Check("flag", CalculationRules.Input, CalculationRules.Boolean, null, null),
            Check("rate", CalculationRules.RateValue, CalculationRules.Number, "AMD", null),
            Check("quote", CalculationRules.RateValue, CalculationRules.Number, "AMD", CalculationRules.SellingPrice, rateSource: CalculationRules.InternalRate),
            Check("inner", CalculationRules.Calculated, CalculationRules.Number, "AMD", null, "{rate}"),
            Check("price", CalculationRules.Calculated, CalculationRules.Number, "AMD", null, "IF({flag}, {inner}, {quote})", roundingMode: CalculationRules.MidpointAwayFromZero, roundingDigits: 0, forCustomerPrice: true));

        var requirements = TemplateIntegrity.Requirements("price", omitted);

        Assert.Contains(CalculationRules.SupplierPrice, requirements);
        Assert.True(TemplateIntegrity.NeedsRelease(omitted["price"], requirements));
    }

    [Fact]
    public void ReleaseFingerprint_IncludesThePinnedCatalogTypeAndUnit()
    {
        var version = VersionA;
        var fields = Map(
            Check("weight", CalculationRules.CatalogValue, CalculationRules.Number, "AMD", CalculationRules.SupplierPrice, catalogField: FieldA, catalogVersion: version),
            Check("price", CalculationRules.Calculated, CalculationRules.Number, "AMD", null, "{weight}", roundingMode: CalculationRules.MidpointAwayFromZero, roundingDigits: 0, forCustomerPrice: true));
        var ream = Pin(version, "number", "ream", version, "number", "ream");
        var original = TemplateIntegrity.Fingerprint("price", fields, ream);

        var box = Pin(version, "number", "box", version, "number", "box");
        Assert.NotEqual(original, TemplateIntegrity.Fingerprint("price", fields, box));

        var text = Pin(version, "text", null, version, "text", null);
        Assert.NotEqual(original, TemplateIntegrity.Fingerprint("price", fields, text));

        var newerCurrent = Pin(version, "number", "ream", VersionB, "number", "box");
        Assert.Equal(original, TemplateIntegrity.Fingerprint("price", fields, newerCurrent));
    }

    [Fact]
    public void CustomerPriceOutput_RequiresAnExplicitWholeAmdMode()
    {
        var missing = Check("price", CalculationRules.Calculated, CalculationRules.Number, "AMD", null, "{pages}", forCustomerPrice: true);
        Assert.Equal("Choose a rounding mode for the customer-price output.", TemplateIntegrity.CustomerPriceIssue(missing));

        var fractional = Check("price", CalculationRules.Calculated, CalculationRules.Number, "AMD", null, "{pages}", roundingMode: CalculationRules.AwayFromZero, roundingDigits: 2, forCustomerPrice: true);
        Assert.Equal("A customer-price output must round to a whole AMD amount.", TemplateIntegrity.CustomerPriceIssue(fractional));

        var foreign = Check("price", CalculationRules.Calculated, CalculationRules.Number, "USD", null, "{pages}", roundingMode: CalculationRules.TowardZero, roundingDigits: 0, forCustomerPrice: true);
        Assert.Equal("A customer-price output must be in AMD.", TemplateIntegrity.CustomerPriceIssue(foreign));

        var ready = Check("price", CalculationRules.Calculated, CalculationRules.Number, "AMD", null, "{pages}", roundingMode: CalculationRules.MidpointAwayFromZero, roundingDigits: 0, forCustomerPrice: true);
        Assert.Null(TemplateIntegrity.CustomerPriceIssue(ready));
    }

    [Fact]
    public void ElementLimit_CountsEveryElement()
    {
        Assert.False(TemplateIntegrity.ExceedsElementLimit(200));
        Assert.True(TemplateIntegrity.ExceedsElementLimit(201));
    }

    [Theory]
    [InlineData("AMD", "USD", "AMD/USD", "/", true)]
    [InlineData("AMD", "AMD", null, "/", false)]
    [InlineData("USD", "USD", "USD", "+", false)]
    public void CurrencyGraph_RejectsAnExchangeRatio_AndAllowsOneCurrency(
        string leftUnit,
        string rightUnit,
        string? resultUnit,
        string op,
        bool rejected)
    {
        var fields = new List<CalculationField>
        {
            Number("left", "left_amount", leftUnit),
            Number("right", "right_amount", rightUnit),
            Calculated("ratio", "ratio", resultUnit, "{left} " + op + " {right}"),
        };

        Assert.Equal(rejected, TemplateCurrency.HasExchangeRate(fields));
    }

    [Fact]
    public void CurrencyGraph_RejectsAnIntermediateExchange_ThatCancelsLater()
    {
        var fields = new List<CalculationField>
        {
            Number("amd", "amd_amount", "AMD"),
            Number("usd", "usd_amount", "USD"),
            Calculated("mixed", "mixed", "AMD", "({amd} / {usd}) * {usd}"),
        };

        Assert.True(TemplateCurrency.HasExchangeRate(fields));
    }

    [Fact]
    public void CurrencyGraph_RejectsADeclaredTwoCurrencyUnit()
    {
        var fields = new List<CalculationField> { Number("fx", "fx_rate", "AMD/USD") };

        Assert.True(TemplateCurrency.HasExchangeRate(fields));
    }

    [Fact]
    public void ArchivedCatalogBinding_CanStayPinned_AndCannotBeAdded()
    {
        var historical = Check("paper", CalculationRules.CatalogValue, CalculationRules.Number, "sheet", null, catalogField: FieldA, catalogVersion: VersionA);
        var same = Check("paper", CalculationRules.CatalogValue, CalculationRules.Number, "sheet", null, catalogField: FieldA, catalogVersion: VersionA);
        var pin = new CatalogPinView(FieldA, VersionA, "number", "ream", true, VersionA, "number", "ream");

        Assert.Null(TemplateIntegrity.BindingIssue(same, pin, historical, pin));

        var added = Check("paper", CalculationRules.CatalogValue, CalculationRules.Number, "sheet", null, catalogField: FieldA, catalogVersion: VersionA);
        Assert.Equal("An archived catalog field cannot be newly bound.", TemplateIntegrity.BindingIssue(added, pin, null, null));
    }

    [Fact]
    public void IncompatibleCatalogVersion_RequiresTheReviewedCurrentPin()
    {
        var previous = Check("paper", CalculationRules.CatalogValue, CalculationRules.Number, "sheet", null, catalogField: FieldA, catalogVersion: VersionA);
        var previousPin = new CatalogPinView(FieldA, VersionA, "number", "ream", false, VersionB, "number", "box");
        var currentPin = new CatalogPinView(FieldA, VersionB, "number", "box", false, VersionB, "number", "box");
        var unreviewed = Check("paper", CalculationRules.CatalogValue, CalculationRules.Number, "sheet", null, catalogField: FieldA, catalogVersion: VersionB);
        var reviewed = Check("paper", CalculationRules.CatalogValue, CalculationRules.Number, "sheet", null, catalogField: FieldA, catalogVersion: VersionB, bindingReviewed: true);

        Assert.Equal("The catalog binding needs review before publication.", TemplateIntegrity.BindingIssue(unreviewed, currentPin, previous, previousPin));
        Assert.Null(TemplateIntegrity.BindingIssue(reviewed, currentPin, previous, previousPin));
        Assert.Equal(
            "The catalog binding needs review before publication.",
            TemplateIntegrity.BindingIssue(previous, previousPin, previous, previousPin));
    }

    private static readonly Guid FieldA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    private static readonly Guid VersionA = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private static readonly Guid VersionB = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    private static Dictionary<Guid, CatalogPinView> Pin(
        Guid versionId,
        string fieldType,
        string? unit,
        Guid currentVersionId,
        string currentFieldType,
        string? currentUnit) =>
        new()
        {
            [versionId] = new CatalogPinView(FieldA, versionId, fieldType, unit, false, currentVersionId, currentFieldType, currentUnit),
        };

    private static Dictionary<string, TemplateCheckField> Map(params TemplateCheckField[] fields) =>
        fields.ToDictionary(field => field.FieldId, StringComparer.Ordinal);

    private static TemplateCheckField Check(
        string id,
        string role,
        string kind,
        string? unit,
        string? sensitivity,
        string? formula = null,
        decimal? constant = null,
        string? roundingMode = null,
        int? roundingDigits = null,
        bool forCustomerPrice = false,
        string? key = null,
        Guid? catalogField = null,
        Guid? catalogVersion = null,
        bool bindingReviewed = false,
        string? rateSource = null,
        bool forEstimatedTotal = false) =>
        new(
            id,
            key ?? id,
            role,
            kind,
            unit,
            formula,
            sensitivity,
            constant,
            null,
            null,
            null,
            null,
            null,
            roundingMode,
            roundingDigits,
            forCustomerPrice,
            catalogField,
            catalogVersion,
            bindingReviewed,
            role == CalculationRules.RateValue ? rateSource ?? CalculationRules.SupplierQuotation : rateSource,
            role == CalculationRules.RateValue ? CalculationRules.UnitBasis : null,
            forEstimatedTotal);

    private static CalculationField Number(string id, string key, string unit) =>
        new()
        {
            Id = id,
            Key = key,
            Role = FieldRole.Input,
            Kind = ValueKind.Number,
            Unit = UnitTag.Parse(unit),
            InputDecimalPlaces = 2,
        };

    private static CalculationField Calculated(string id, string key, string? unit, string formula) =>
        new()
        {
            Id = id,
            Key = key,
            Role = FieldRole.Calculated,
            Kind = ValueKind.Number,
            Unit = unit is null ? UnitTag.Dimensionless : UnitTag.Parse(unit),
            Formula = formula,
        };
}
