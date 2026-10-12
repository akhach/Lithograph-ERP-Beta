using Lithograph.Application.Modules.Calculation.Engine;

namespace Lithograph.UnitTests.Calculation;

/// <summary>
/// Regressions for the C4 source review: canonical reload, negative-digit rounding,
/// input-error identity, and immutability of compiled state.
/// </summary>
public sealed class CalculationCorrectionTests
{
    private const string BelowFive = "4.999999999999999999999999999";

    public static TheoryData<string, bool> Comparisons { get; } = new()
    {
        { "(1 < 2) = true", true },
        { "(1 = 1) = true", true },
        { "(1 < 2) = (3 < 4)", true },
        { "true = (1 < 2)", true },
        { "(1 = 1) = (2 > 0)", true },
        { "((1 < 2) = true) = (0 = 0)", true },
        { "(1 > 2) = (3 < 4)", false },
        { "false = (1 = 1)", false },
    };

    public static TheoryData<string, string> Arithmetic { get; } = new()
    {
        { "8 - (3 - 1)", "6" },
        { "8 / (4 / 2)", "4" },
        { "20 / (10 / (4 / 2))", "4" },
        { "1 - (2 - (3 - 4))", "-2" },
        { "1 - -(2 - 3)", "0" },
        { "8 - -(3 - 1)", "10" },
        { "8 / -(4 / -2)", "4" },
        { "--2", "2" },
        { "1 - -2", "3" },
        { "1 - --2", "-1" },
        { "8 - (-3 - 1)", "12" },
        { "-(8 / (4 / 2))", "-4" },
    };

    [Theory]
    [MemberData(nameof(Comparisons))]
    public void CanonicalFormula_RoundTripsComparisons(string formula, bool expected)
    {
        var first = Compile(formula, ValueKind.Boolean);
        Assert.True(first.Succeeded, first.Errors.FirstOrDefault()?.Code);
        var canonical = Canonical(first);
        Assert.Equal(expected, EvaluateBoolean(first));

        var second = Compile(canonical, ValueKind.Boolean);
        Assert.True(second.Succeeded, second.Errors.FirstOrDefault()?.Code + " from " + canonical);
        Assert.Equal(expected, EvaluateBoolean(second));
        Assert.Equal(canonical, Canonical(second));
    }

    [Theory]
    [MemberData(nameof(Arithmetic))]
    public void CanonicalFormula_RoundTripsSubtractionDivisionAndUnary(string formula, string expectedText)
    {
        var expected = decimal.Parse(expectedText, System.Globalization.CultureInfo.InvariantCulture);
        var first = Compile(formula, ValueKind.Number);
        Assert.True(first.Succeeded, first.Errors.FirstOrDefault()?.Code);
        var canonical = Canonical(first);
        Assert.Equal(expected, EvaluateNumber(first));

        var second = Compile(canonical, ValueKind.Number);
        Assert.True(second.Succeeded, second.Errors.FirstOrDefault()?.Code + " from " + canonical);
        Assert.Equal(expected, EvaluateNumber(second));
        Assert.Equal(canonical, Canonical(second));
    }

    [Fact]
    public void CanonicalFormula_ThatFitsTheStoredLimitReloads()
    {
        var id = new string('b', 64);
        var authoring = string.Join("+", Enumerable.Repeat("a", 58));
        Assert.True(authoring.Length <= EngineLimits.FormulaLength);

        var first = CompileReference(id, authoring);
        Assert.True(first.Succeeded, first.Errors.FirstOrDefault()?.Code);
        var canonical = Canonical(first);
        Assert.InRange(canonical.Length, authoring.Length, EngineLimits.FormulaLength);

        var second = CompileReference(id, canonical);
        Assert.True(second.Succeeded, second.Errors.FirstOrDefault()?.Code);
        Assert.Equal(EvaluateNumber(first, id, 1m), EvaluateNumber(second, id, 1m));
        Assert.Equal(canonical, Canonical(second));
    }

    [Fact]
    public void CanonicalFormula_RejectsStoredTextThatWouldExceedTheLengthLimit()
    {
        var id = new string('b', 64);
        var authoring = string.Join("+", Enumerable.Repeat("a", 59));
        Assert.True(authoring.Length <= EngineLimits.FormulaLength);

        var compiled = CompileReference(id, authoring);
        Assert.False(compiled.Succeeded);
        var error = Assert.Single(compiled.Errors);
        Assert.Equal(EngineCodes.LimitExceeded, error.Code);
        Assert.Equal(EngineLimitNames.FormulaLength, error.LimitName);
        Assert.Equal(EngineMessages.Limit, error.Message);
        Assert.DoesNotContain(id, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(authoring, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NegativeDigitRounding_PreservesTheChoiceAroundPowersOfTen()
    {
        Assert.Equal(Pow10(28), RoundFormula("ROUNDUP(0.1, -28)"));
        Assert.Equal(-Pow10(28), RoundFormula("ROUNDUP(-0.1, -28)"));
        Assert.Equal(0m, RoundFormula("ROUNDDOWN(0.1, -28)"));
        Assert.Equal(0m, RoundFormula("ROUNDDOWN(-0.1, -28)"));
        Assert.Equal(0m, RoundFormula("ROUND(0.1, -28)"));
        Assert.Equal(0m, RoundFormula("ROUND(-0.1, -28)"));
        Assert.Equal(0m, RoundFormula("ROUND(" + BelowFive + ", -1)"));
        Assert.Equal(0m, RoundFormula("ROUND(-" + BelowFive + ", -1)"));
        Assert.Equal(10m, RoundFormula("ROUNDUP(" + BelowFive + ", -1)"));
        Assert.Equal(-10m, RoundFormula("ROUNDUP(-" + BelowFive + ", -1)"));
        Assert.Equal(0m, RoundFormula("ROUNDDOWN(" + BelowFive + ", -1)"));
        Assert.Equal(0m, RoundFormula("ROUNDDOWN(-" + BelowFive + ", -1)"));

        Assert.Equal(0m, Round(5m * Pow10(27) - 1m, -28, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(Pow10(28), Round(5m * Pow10(27), -28, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(Pow10(28), Round(5m * Pow10(27) + 1m, -28, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(-Pow10(28), Round(-(5m * Pow10(27)), -28, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(0m, Round(-(5m * Pow10(27) - 1m), -28, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(Pow10(28), Round(5m * Pow10(27) - 1m, -28, RoundingMode.AwayFromZero));
        Assert.Equal(0m, Round(5m * Pow10(27) + 1m, -28, RoundingMode.TowardZero));
        Assert.Equal(-Pow10(28), Round(-(5m * Pow10(27) - 1m), -28, RoundingMode.AwayFromZero));
        Assert.Equal(0m, Round(-(5m * Pow10(27) + 1m), -28, RoundingMode.TowardZero));

        Assert.Equal(0m, Round(4m, -1, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(10m, Round(5m, -1, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(10m, Round(6m, -1, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(0m, Round(-4m, -1, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(-10m, Round(-5m, -1, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(-10m, Round(-6m, -1, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(10m, Round(4m, -1, RoundingMode.AwayFromZero));
        Assert.Equal(0m, Round(6m, -1, RoundingMode.TowardZero));
        Assert.Equal(-10m, Round(-4m, -1, RoundingMode.AwayFromZero));
        Assert.Equal(0m, Round(-6m, -1, RoundingMode.TowardZero));
        Assert.Equal(10m, Round(10m, -1, RoundingMode.AwayFromZero));
        Assert.Equal(-10m, Round(-10m, -1, RoundingMode.TowardZero));

        Assert.Equal(3m, Round(2.5m, 0, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(-3m, Round(-2.5m, 0, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(-2m, Round(-1.01m, 0, RoundingMode.AwayFromZero));
        Assert.Equal(-1m, Round(-1.99m, 0, RoundingMode.TowardZero));
        Assert.Equal(100m, Round(100m, 27, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(100m, Round(100m, 28, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(0m, Round(100m, -28, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(Pow10(28), Round(5m * Pow10(27), -28, RoundingMode.MidpointAwayFromZero));

        var roundedUp = Round(0.1m, -28, RoundingMode.AwayFromZero);
        var finalRounding = Compile(
            "0.1",
            ValueKind.Number,
            new FinalRounding(RoundingMode.AwayFromZero, -28));
        Assert.True(finalRounding.Succeeded, finalRounding.Errors.FirstOrDefault()?.Code);
        Assert.Equal(roundedUp, EvaluateNumber(finalRounding));

        Assert.Equal(EngineCodes.NumericOverflow, RoundCode(decimal.MaxValue, -1, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(EngineCodes.NumericOverflow, RoundCode(decimal.MaxValue, -1, RoundingMode.AwayFromZero));
        Assert.Equal(decimal.MaxValue - 5m, Round(decimal.MaxValue, -1, RoundingMode.TowardZero));
        Assert.Equal(EngineCodes.NumericOverflow, RoundCode(decimal.MinValue, -1, RoundingMode.MidpointAwayFromZero));
        Assert.Equal(EngineCodes.NumericOverflow, RoundCode(decimal.MinValue, -1, RoundingMode.AwayFromZero));
        Assert.Equal(decimal.MinValue + 5m, Round(decimal.MinValue, -1, RoundingMode.TowardZero));
        Assert.Equal(EngineCodes.NumericOverflow, RoundCode(decimal.MaxValue, -28, RoundingMode.AwayFromZero));
        Assert.Equal(7m * Pow10(28), Round(decimal.MaxValue, -28, RoundingMode.TowardZero));
        Assert.Equal(EngineCodes.NumericOverflow, RoundCode(decimal.MinValue, -28, RoundingMode.AwayFromZero));
        Assert.Equal(-7m * Pow10(28), Round(decimal.MinValue, -28, RoundingMode.TowardZero));
    }

    [Fact]
    public void InvalidInput_PreservesTheFailingInputThroughLaterFieldsAndProjection()
    {
        const string inputId = "zz_rate";
        var tooFine = EvaluateInput(inputId, ValueKind.Number, EngineInput.FromNumber(1.234m), places: 2);
        AssertInvalidInput(tooFine.Direct, inputId);
        AssertPropagated(tooFine.Outer, inputId);

        var wrongNumber = EvaluateInput(inputId, ValueKind.Number, EngineInput.FromBoolean(true), places: 2);
        AssertInvalidInput(wrongNumber.Direct, inputId);
        AssertPropagated(wrongNumber.Outer, inputId);

        var wrongBoolean = EvaluateInput(inputId, ValueKind.Boolean, EngineInput.FromNumber(1m), places: null);
        AssertInvalidInput(wrongBoolean.Direct, inputId);
        AssertPropagated(wrongBoolean.Outer, inputId);

        var visible = new HashSet<string>(StringComparer.Ordinal) { inputId, "direct", "middle", "outer" };
        var shown = Assert.IsType<ProjectedState.Shown>(CalculationEngine.Project(tooFine.Outer, visible, new HashSet<string>()));
        var shownError = Assert.IsType<FieldState.Error>(shown.State);
        Assert.Equal(inputId, shownError.OriginFieldId);

        var caller = new HashSet<string>(StringComparer.Ordinal) { "direct", "middle", "outer" };
        AssertUnavailable(CalculationEngine.Project(tooFine.Direct, caller, new HashSet<string>()), inputId);
        AssertUnavailable(CalculationEngine.Project(tooFine.Outer, caller, new HashSet<string>()), inputId);
        AssertUnavailable(
            CalculationEngine.Project(tooFine.Outer, caller, new HashSet<string>(StringComparer.Ordinal) { inputId }),
            inputId);
        AssertUnavailable(CalculationEngine.Project(wrongNumber.Direct, caller, new HashSet<string>()), inputId);
        AssertUnavailable(CalculationEngine.Project(wrongBoolean.Outer, caller, new HashSet<string>()), inputId);
    }

    [Fact]
    public void CompiledProgram_EvaluationOrderIsNotAMutableAlias()
    {
        var compiled = CompileChain();
        var program = compiled.Program!;
        var snapshot = program.EvaluationOrder.ToArray();
        MutateIfWritable(program.EvaluationOrder);
        Assert.Equal(snapshot, program.EvaluationOrder.ToArray());

        var inputs = new Dictionary<string, EngineInput>(StringComparer.Ordinal)
        {
            ["a"] = EngineInput.FromNumber(4m),
        };
        var first = CalculationEngine.Evaluate(program, inputs);
        MutateIfWritable(first.EvaluationOrder);
        var second = CalculationEngine.Evaluate(program, inputs);
        Assert.Equal(snapshot, second.EvaluationOrder.ToArray());
        Assert.Equal(4m, Amount(second, "c"));
        Assert.Equal(Amount(first, "c"), Amount(second, "c"));
    }

    [Fact]
    public void UnitTag_FactorsAreNotAMutableAlias()
    {
        var tag = UnitTag.Parse("mm");
        var unchanged = UnitTag.Parse("mm");
        if (tag.Factors is (string Code, int Exponent)[] raw)
        {
            raw[0] = ("sheet", 3);
        }

        Assert.Equal(unchanged, tag);
        Assert.True(tag.TryMultiply(tag, out var product));
        Assert.True(unchanged.TryMultiply(unchanged, out var expected));
        Assert.Equal(expected, product);
        Assert.True(tag.TryDivide(tag, out var quotient));
        Assert.Equal(UnitTag.Dimensionless, quotient);
    }

    [Fact]
    public void Construction_DoesNotKeepCallerCollectionsAsEngineState()
    {
        var factors = new List<(string Code, int Exponent)> { ("mm", 1) };
        Assert.True(UnitTag.TryCreate(factors, out var tag));
        factors[0] = ("sheet", 3);
        Assert.Equal(UnitTag.Parse("mm"), tag);

        var id = "width";
        var fields = new List<CalculationField>
        {
            NumberInput(id, 8),
            Calculated("area", id, ValueKind.Number, null),
        };
        var compiled = CalculationEngine.Compile(fields);
        Assert.True(compiled.Succeeded, compiled.Errors.FirstOrDefault()?.Code);
        fields.Clear();
        var inputs = new Dictionary<string, EngineInput>(StringComparer.Ordinal)
        {
            [id] = EngineInput.FromNumber(6m),
        };
        var result = CalculationEngine.Evaluate(compiled.Program!, inputs);
        inputs[id] = EngineInput.FromNumber(9m);
        Assert.Equal(6m, Amount(result, "area"));
        Assert.Equal(9m, Amount(CalculationEngine.Evaluate(compiled.Program!, inputs), "area"));
    }

    private static void AssertInvalidInput(FieldState state, string inputId)
    {
        var error = Assert.IsType<FieldState.Error>(state);
        Assert.Equal(EngineCodes.InvalidArgument, error.Code);
        Assert.Equal(inputId, error.OriginFieldId);
        Assert.Equal(EngineMessages.InvalidArgument, error.Message);
        Assert.DoesNotContain(inputId, error.Message, StringComparison.Ordinal);
    }

    private static void AssertPropagated(FieldState state, string inputId)
    {
        var error = Assert.IsType<FieldState.Error>(state);
        Assert.Equal(EngineCodes.UpstreamError, error.Code);
        Assert.Equal(inputId, error.OriginFieldId);
        Assert.Equal(EngineMessages.Upstream, error.Message);
        Assert.DoesNotContain(inputId, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(EngineMessages.InvalidArgument, error.Message, StringComparison.Ordinal);
    }

    private static void AssertUnavailable(ProjectedState projected, string inputId)
    {
        var unavailable = Assert.IsType<ProjectedState.Unavailable>(projected);
        Assert.Equal(EngineCodes.CalculationUnavailable, unavailable.Code);
        Assert.Equal(EngineMessages.Unavailable, unavailable.Message);
        Assert.Equal(EngineCodes.CalculationUnavailable, unavailable.ToString());
        Assert.DoesNotContain(inputId, unavailable.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(inputId, unavailable.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(EngineMessages.InvalidArgument, unavailable.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(EngineMessages.Upstream, unavailable.Message, StringComparison.Ordinal);
    }

    private static void MutateIfWritable<T>(IReadOnlyList<T> values)
    {
        if (values is IList<T> list && !list.IsReadOnly && list.Count > 0)
        {
            list[0] = list[^1];
            if (list.Count > 1)
            {
                var reversed = list.ToArray();
                Array.Reverse(reversed);
                for (var index = 0; index < reversed.Length; index++)
                {
                    list[index] = reversed[index];
                }
            }
        }
    }

    private static (FieldState Direct, FieldState Outer) EvaluateInput(
        string inputId,
        ValueKind kind,
        EngineInput supplied,
        int? places)
    {
        var fields = new List<CalculationField>
        {
            kind == ValueKind.Number ? NumberInput(inputId, places ?? 0) : BooleanInput(inputId),
            Calculated("direct", inputId, kind, null),
            Calculated("middle", "direct", kind, null),
            Calculated("outer", "middle", kind, null),
        };
        var compiled = CalculationEngine.Compile(fields);
        Assert.True(compiled.Succeeded, compiled.Errors.FirstOrDefault()?.Code);
        var result = CalculationEngine.Evaluate(
            compiled.Program!,
            new Dictionary<string, EngineInput>(StringComparer.Ordinal) { [inputId] = supplied });
        return (result.States["direct"], result.States["outer"]);
    }

    private static CompileResult CompileChain()
    {
        var compiled = CalculationEngine.Compile(
        [
            NumberInput("a", 0),
            Calculated("b", "a", ValueKind.Number, null),
            Calculated("c", "b", ValueKind.Number, null),
        ]);
        Assert.True(compiled.Succeeded, compiled.Errors.FirstOrDefault()?.Code);
        return compiled;
    }

    private static CompileResult Compile(string formula, ValueKind kind, FinalRounding? rounding = null) =>
        CalculationEngine.Compile([Calculated("result", formula, kind, rounding)]);

    private static CompileResult CompileReference(string id, string formula) =>
        CalculationEngine.Compile(
        [
            new CalculationField
            {
                Id = id,
                Key = "a",
                Role = FieldRole.Input,
                Kind = ValueKind.Number,
                Unit = UnitTag.Dimensionless,
                InputDecimalPlaces = 0,
            },
            Calculated("total", formula, ValueKind.Number, null),
        ]);

    private static string Canonical(CompileResult compiled) =>
        compiled.Program!.Fields.Single(field => field.Role == FieldRole.Calculated).CanonicalFormula!;

    private static bool EvaluateBoolean(CompileResult compiled) =>
        Assert.IsType<EngineValue.Boolean>(Assert.IsType<FieldState.Value>(
            CalculationEngine.Evaluate(compiled.Program!, new Dictionary<string, EngineInput>()).States["result"]).Content).Value;

    private static decimal EvaluateNumber(CompileResult compiled) =>
        Amount(CalculationEngine.Evaluate(compiled.Program!, new Dictionary<string, EngineInput>()), "result");

    private static decimal EvaluateNumber(CompileResult compiled, string inputId, decimal value) =>
        Amount(
            CalculationEngine.Evaluate(
                compiled.Program!,
                new Dictionary<string, EngineInput>(StringComparer.Ordinal) { [inputId] = EngineInput.FromNumber(value) }),
            "total");

    private static decimal RoundFormula(string formula) => EvaluateNumber(Compile(formula, ValueKind.Number));

    private static decimal Round(decimal value, int digits, RoundingMode mode)
    {
        var outcome = DecimalArithmetic.Round(value, digits, mode);
        Assert.True(outcome.IsValue, outcome.ErrorCode);
        return outcome.Value;
    }

    private static string RoundCode(decimal value, int digits, RoundingMode mode)
    {
        var outcome = DecimalArithmetic.Round(value, digits, mode);
        Assert.False(outcome.IsValue);
        return outcome.ErrorCode!;
    }

    private static decimal Amount(EvaluationResult result, string id) =>
        Assert.IsType<EngineValue.Number>(Assert.IsType<FieldState.Value>(result.States[id]).Content).Amount;

    private static decimal Pow10(int exponent)
    {
        var value = 1m;
        for (var index = 0; index < exponent; index++)
        {
            value *= 10m;
        }

        return value;
    }

    private static CalculationField NumberInput(string id, int places) =>
        new()
        {
            Id = id,
            Key = id,
            Role = FieldRole.Input,
            Kind = ValueKind.Number,
            Unit = UnitTag.Dimensionless,
            InputDecimalPlaces = places,
        };

    private static CalculationField BooleanInput(string id) =>
        new()
        {
            Id = id,
            Key = id,
            Role = FieldRole.Input,
            Kind = ValueKind.Boolean,
        };

    private static CalculationField Calculated(string id, string formula, ValueKind kind, FinalRounding? rounding) =>
        new()
        {
            Id = id,
            Key = id,
            Role = FieldRole.Calculated,
            Kind = kind,
            Unit = kind == ValueKind.Number ? UnitTag.Dimensionless : null,
            Formula = formula,
            FinalRounding = rounding,
        };
}
