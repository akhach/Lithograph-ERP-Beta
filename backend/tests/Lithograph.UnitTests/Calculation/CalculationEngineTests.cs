using System.Globalization;
using Lithograph.Application.Modules.Calculation.Engine;

namespace Lithograph.UnitTests.Calculation;

/// <summary>
/// Prerelease expectations changed with Q-38 and the confirmed P-39–P-43 amendments:
/// COUNT is not a function; POWER rejects a non-whole exponent, including POWER(4, 0.5);
/// MOD follows the divisor's sign (MOD(-10, 3) = 2); the % operator is a syntax error;
/// missing and error messages do not contain field keys; IF branch kinds and comparisons
/// are checked at compile time; SQRT and CEILING/FLOOR do not snap; a missing input is
/// not replaced by a default; a supplied value does not replace a calculated formula;
/// evaluation order is ordinal field-id postorder, not insertion order.
/// </summary>
public sealed class CalculationEngineTests
{
    private static readonly string[] Catalog =
    [
        "ABS", "AND", "AVERAGE", "CEILING", "FLOOR", "IF", "MAX", "MIN", "MOD",
        "NOT", "OR", "POWER", "ROUND", "ROUNDDOWN", "ROUNDUP", "SQRT", "SUM",
    ];

    [Fact]
    public void Version_IsTheCorrectedEngine()
    {
        // 3.0 records input states. That changes the state set, so the major increases.
        // 2.0 remains the major recorded on versions published before this change.
        Assert.Equal(3, CalculationEngine.Major);
        Assert.Equal(0, CalculationEngine.Minor);
        Assert.Equal("3.0", CalculationEngine.Version);
    }

    [Fact]
    public void Catalog_ContainsTheSeventeenApprovedFunctions()
    {
        Assert.Equal(Catalog, CalculationEngine.FunctionNames.OrderBy(name => name, StringComparer.Ordinal));
        Assert.Equal(17, CalculationEngine.FunctionNames.Count);
        Assert.DoesNotContain(CalculationEngine.FunctionNames, name => string.Equals(name, "COUNT", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(CalculationEngine.FunctionNames, name => string.Equals(name, "VLOOKUP", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Functions_CoverNormalCasesBoundariesAndDomainErrors()
    {
        Assert.Equal(6m, Number("SUM(1, 2, 3)"));
        Assert.Equal(1m, Number("SUM(1)"));
        Assert.Equal(6m, Number("SUM(1, SUM(2, 3))"));
        Assert.Equal(2.5m, Number("AVERAGE(1, 2, 3, 4)"));
        Assert.Equal(5m, Number("AVERAGE(5)"));
        Assert.Equal(1m, Number("MIN(3, 1, 2)"));
        Assert.Equal(3m, Number("MAX(3, 1, 2)"));
        Assert.Equal(-2m, Number("MIN(-2, 4)"));
        Assert.Equal(EngineCodes.UnknownFunction, Failure("COUNT(1, 2, 3)"));
        Assert.Equal(EngineCodes.UnknownFunction, Failure("COUNT(true)"));
        Assert.Equal(EngineCodes.TypeMismatch, Failure("SUM(true)"));
        Assert.Equal(EngineCodes.ArgumentCount, Failure("SUM()"));

        Assert.Equal(3m, Number("ROUND(2.5, 0)"));
        Assert.Equal(-3m, Number("ROUND(-2.5, 0)"));
        Assert.Equal(-2m, Number("ROUND(-1.5, 0)"));
        Assert.Equal(1.3m, Number("ROUND(1.25, 1)"));
        Assert.Equal(150m, Number("ROUND(148.5, -1)"));
        Assert.Equal(100m, Number("ROUND(100, 27)"));
        Assert.Equal(100m, Number("ROUND(100, 28)"));
        Assert.Equal(0m, Number("ROUND(100, -28)"));
        Assert.Equal(10000000000000000000000000000m, Number("ROUND(5000000000000000000000000000, -28)"));
        Assert.Equal(EngineCodes.InvalidArgument, Failure("ROUND(1.2, 1.5)"));
        Assert.Equal(EngineCodes.InvalidArgument, Failure("ROUND(1, 29)"));
        Assert.Equal(EngineCodes.InvalidArgument, Failure("ROUND(1, -29)"));

        Assert.Equal(2m, Number("ROUNDUP(1.01, 0)"));
        Assert.Equal(-2m, Number("ROUNDUP(-1.01, 0)"));
        Assert.Equal(1.24m, Number("ROUNDUP(1.231, 2)"));
        Assert.Equal(2m, Number("ROUNDUP(2, 0)"));
        Assert.Equal(1m, Number("ROUNDDOWN(1.99, 0)"));
        Assert.Equal(-1m, Number("ROUNDDOWN(-1.99, 0)"));
        Assert.Equal(1.23m, Number("ROUNDDOWN(1.239, 2)"));

        Assert.Equal(3m, Number("CEILING(2.1)"));
        Assert.Equal(2m, Number("CEILING(2)"));
        Assert.Equal(-2m, Number("CEILING(-2.5)"));
        Assert.Equal(6m, Number("CEILING(5.5, 2)"));
        Assert.Equal(1m, Number("FLOOR(1.9)"));
        Assert.Equal(2m, Number("FLOOR(2)"));
        Assert.Equal(-3m, Number("FLOOR(-2.5)"));
        Assert.Equal(4m, Number("FLOOR(5.5, 2)"));
        Assert.Equal(EngineCodes.InvalidArgument, Failure("CEILING(1, 0)"));
        Assert.Equal(EngineCodes.InvalidArgument, Failure("FLOOR(1, -1)"));
        Assert.Equal(3.5m, Number("ABS(-3.5)"));
        Assert.Equal(0m, Number("ABS(0)"));

        Assert.Equal(0m, Number("SQRT(0)"));
        Assert.Equal(1m, Number("SQRT(1)"));
        Assert.Equal(2m, Number("SQRT(4)"));
        Assert.Equal(1.5m, Number("SQRT(2.25)"));
        Assert.Equal(Pow10(14), Number("SQRT(" + Pow10(28).ToString(CultureInfo.InvariantCulture) + ")"));
        Assert.Equal(EngineCodes.InvalidArgument, Failure("SQRT(-1)"));

        Assert.Equal(8m, Number("POWER(2, 3)"));
        Assert.Equal(1m, Number("POWER(5, 0)"));
        Assert.Equal(0m, Number("POWER(0, 5)"));
        Assert.Equal(0.25m, Number("POWER(2, -2)"));
        Assert.Equal(-8m, Number("POWER(-2, 3)"));
        Assert.Equal(1m, Number("POWER(1, 1000)"));
        Assert.Equal(1m, Number("POWER(-1, 1000)"));
        Assert.Equal(-1m, Number("POWER(-1, 999)"));
        Assert.Equal(EngineCodes.InvalidArgument, Failure("POWER(4, 0.5)"));
        Assert.Equal(EngineCodes.InvalidArgument, Failure("POWER(9, 0.5)"));
        Assert.Equal(EngineCodes.InvalidArgument, Failure("POWER(-2, 0.5)"));
        Assert.Equal(EngineCodes.InvalidArgument, Failure("POWER(0, 0)"));
        Assert.Equal(EngineCodes.InvalidArgument, Failure("POWER(10, 1001)"));
        Assert.Equal(EngineCodes.InvalidArgument, Failure("POWER(10, -1001)"));
        Assert.Equal(EngineCodes.DivisionByZero, Failure("POWER(0, -1)"));
        Assert.Equal(EngineCodes.NumericOverflow, Failure("POWER(10, 40)"));
        Assert.Equal(EngineCodes.NumericOverflow, Failure("POWER(10, 1000)"));

        Assert.Equal(1m, Number("MOD(10, 3)"));
        Assert.Equal(2m, Number("MOD(-10, 3)"));
        Assert.Equal(-2m, Number("MOD(10, -3)"));
        Assert.Equal(-1m, Number("MOD(-10, -3)"));
        Assert.Equal(0.5m, Number("MOD(-5.5, 2)"));
        Assert.Equal(EngineCodes.DivisionByZero, Failure("MOD(10, 0)"));

        Assert.Equal(0.9m, Number("IF(quantity > 100, 0.9, 1)", ("quantity", 150m)));
        Assert.Equal(1m, Number("IF(quantity > 100, 0.9, 1)", ("quantity", 50m)));
        Assert.True(Boolean("AND(true, true)"));
        Assert.False(Boolean("AND(true, true, false)"));
        Assert.True(Boolean("OR(false, false, true)"));
        Assert.False(Boolean("OR(false, false)"));
        Assert.True(Boolean("NOT(false)"));
        Assert.False(Boolean("NOT(true)"));
        Assert.Equal(EngineCodes.TypeMismatch, Failure("IF(1, 2, 3)"));
        Assert.Equal(EngineCodes.TypeMismatch, Failure("IF(true, 1, false)"));
        Assert.Equal(EngineCodes.TypeMismatch, Failure("AND(1, true)"));
        Assert.Equal(EngineCodes.TypeMismatch, Failure("NOT(1)"));
        Assert.Equal(EngineCodes.TypeMismatch, Failure("true > 1"));
    }

    [Fact]
    public void CeilingAndFloor_DoNotSnapANearMultiple()
    {
        Assert.Equal(0.2m, Number("CEILING(0.10000000000001, 0.1)"));
        Assert.Equal(0.1m, Number("FLOOR(0.19999999999999, 0.1)"));
        Assert.Equal(0.2m, Number("CEILING(0.2, 0.1)"));
        Assert.Equal(0.2m, Number("FLOOR(0.2, 0.1)"));
    }

    [Fact]
    public void SquareRoot_KeepsMoreThanTwelveDecimals_AndFailsInsteadOfGuessing()
    {
        var root = Number("SQRT(2)");
        var text = root.ToString(CultureInfo.InvariantCulture);
        Assert.StartsWith("1.414213562373", text, StringComparison.Ordinal);
        Assert.True(text.Length > "1.414213562373".Length);
        Assert.NotEqual(decimal.Round(root, 12, MidpointRounding.AwayFromZero), root);

        var converged = DecimalArithmetic.SquareRoot(2.25m, EngineLimits.SqrtIterations);
        Assert.True(converged.IsValue);
        Assert.Equal(1.5m, converged.Value);

        var unfinished = DecimalArithmetic.SquareRoot(2m, 0);
        Assert.False(unfinished.IsValue);
        Assert.Equal(EngineCodes.NumericConvergence, unfinished.ErrorCode);
        Assert.Equal(0m, unfinished.Value);

        Assert.Equal(1.4m, DecimalArithmetic.ChooseOscillatingRoot(2m, 1.4m, 1.5m));
        Assert.Equal(1m, DecimalArithmetic.ChooseOscillatingRoot(2.5m, 2m, 1m));
    }

    [Fact]
    public void Power_KeepsARepresentableNegativeExponent()
    {
        decimal expected = 1m;
        for (var step = 0; step < 95; step++)
        {
            expected *= 2m;
        }

        Assert.Equal(expected, Number("POWER(0.5, -95)"));
        Assert.Equal(Pow10(20), Number("POWER(0.1, -20)"));
        Assert.Equal(1e-20m, Number("POWER(10, -20)"));
        Assert.Equal(1e28m, Number("POWER(10, 28)"));
        Assert.Equal(1e-28m, Number("POWER(10, -28)"));
        Assert.Equal(EngineCodes.NumericOverflow, Failure("POWER(10, 29)"));
        Assert.Equal(EngineCodes.NumericUnderflow, Failure("POWER(10, -29)"));
        Assert.Equal(EngineCodes.NumericUnderflow, Failure("POWER(0.5, 95)"));
    }

    [Fact]
    public void Arithmetic_PreservesExactDecimalsAndTypedFailures()
    {
        Assert.Equal(3m, Number("1 + 2"));
        Assert.Equal(2m, Number("5 - 3"));
        Assert.Equal(8m, Number("4 * 2"));
        Assert.Equal(5m, Number("10 / 2"));
        Assert.Equal(14m, Number("2 + 3 * 4"));
        Assert.Equal(20m, Number("(2 + 3) * 4"));
        Assert.Equal(-6m, Number("-2 * 3"));
        Assert.Equal(-6m, Number("2 * -3"));
        Assert.Equal(1m, Number("10 / 2 / 5"));
        Assert.Equal(0.3m, Number("0.1 + 0.2"));
        Assert.NotEqual(1m, Number("(1 / 3) * 3"));
        Assert.True(Boolean("1.0 = 1.00"));
        Assert.True(Boolean("1 = 1"));
        Assert.True(Boolean("1 != 2"));
        Assert.True(Boolean("2 > 1"));
        Assert.True(Boolean("2 >= 2"));
        Assert.True(Boolean("1 < 2"));
        Assert.False(Boolean("2 <= 1"));
        Assert.False(Boolean("true = false"));
        Assert.True(Boolean("true != false"));
        Assert.Equal(0.5m, Number("(width_mm * height_mm) / 1000000", ("width_mm", 1000m), ("height_mm", 500m)));

        Assert.Equal(EngineCodes.Syntax, Failure("10 % 3"));
        Assert.Equal(EngineCodes.Syntax, Failure("10 % 3 + 1"));
        Assert.Equal(EngineCodes.Syntax, Failure("10 % 0"));
        Assert.Equal(EngineCodes.DivisionByZero, Failure("1 / 0"));
        Assert.Equal(EngineCodes.DivisionByZero, Failure("MOD(1, 0)"));
        var divided = Assert.IsType<FieldState.Error>(Runtime("1 / 0"));
        Assert.Equal("Division by zero.", divided.Message);
        Assert.DoesNotContain("1 / 0", divided.Message, StringComparison.Ordinal);

        Assert.Equal(0m, Number("0 * 5"));
        Assert.Equal(EngineCodes.NumericUnderflow, Failure("0.00000000000000000001 * 0.00000000000000000001"));
        Assert.Equal(EngineCodes.NumericUnderflow, Failure(Tiny() + " / 10"));
        Assert.Equal(EngineCodes.NumericOverflow, Failure("width + 1", ("width", decimal.MaxValue)));
    }

    [Fact]
    public void MissingInputs_StayMissing_AndLazyBranchesSkipThem()
    {
        var missing = Runtime("width_mm + 1", inputs: [], declared: ["width_mm"]);
        var missingState = Assert.IsType<FieldState.Missing>(missing);
        Assert.Equal(["width_mm"], missingState.FieldIds);
        Assert.Equal(EngineMessages.Missing, missingState.Message);
        Assert.DoesNotContain("width_mm", missingState.Message, StringComparison.Ordinal);
        Assert.NotEqual(0m, missingState.FieldIds.Count);

        Assert.Equal(2m, Number("IF(false, 1 / 0, 2)"));
        Assert.False(Boolean("AND(false, 1 / 0 > 1)"));
        Assert.True(Boolean("OR(true, 1 / 0 > 1)"));
        Assert.Equal(2m, Number("IF(false, width_mm, 2)", [], ["width_mm"]));
        var taken = Runtime("IF(true, width_mm, 2)", inputs: [], declared: ["width_mm"]);
        Assert.Equal(["width_mm"], Assert.IsType<FieldState.Missing>(taken).FieldIds);

        var harness = Program()
            .Input("flag", places: 0)
            .Set("flag", 0m)
            .Calculated("danger", "1 / 0")
            .Calculated("ok", "IF(flag = 0, 2, danger)");
        var evaluated = harness.Evaluate();
        Assert.Equal(2m, Amount(evaluated, "ok"));
        Assert.Equal(EngineCodes.DivisionByZero, Assert.IsType<FieldState.Error>(evaluated.States["danger"]).Code);
        Assert.Equal(1, evaluated.EvaluationCounts["danger"]);
        Assert.Equal(1, evaluated.EvaluationCounts["ok"]);

        var shared = Program()
            .Input("x", places: 0)
            .Set("x", 3m)
            .Calculated("shared", "x * 2")
            .Calculated("left", "shared + 1")
            .Calculated("right", "shared + shared");
        var once = shared.Evaluate();
        Assert.Equal(6m, Amount(once, "shared"));
        Assert.Equal(7m, Amount(once, "left"));
        Assert.Equal(12m, Amount(once, "right"));
        Assert.Equal(1, once.EvaluationCounts["shared"]);
        Assert.Equal(["shared", "left", "right"], once.EvaluationOrder);
    }

    [Fact]
    public void UpstreamErrors_KeepTheOriginAndFixedMessage()
    {
        var harness = Program()
            .Calculated("zz_origin", "1 / 0")
            .Calculated("zz_next", "zz_origin + 1")
            .Calculated("zz_later", "zz_next + 1");
        var evaluated = harness.Evaluate();
        var origin = Assert.IsType<FieldState.Error>(evaluated.States["zz_origin"]);
        Assert.Equal(EngineCodes.DivisionByZero, origin.Code);
        Assert.Null(origin.OriginFieldId);
        var first = Assert.IsType<FieldState.Error>(evaluated.States["zz_next"]);
        var second = Assert.IsType<FieldState.Error>(evaluated.States["zz_later"]);
        Assert.Equal(EngineCodes.UpstreamError, first.Code);
        Assert.Equal("zz_origin", first.OriginFieldId);
        Assert.Equal(EngineCodes.UpstreamError, second.Code);
        Assert.Equal("zz_origin", second.OriginFieldId);
        Assert.Equal(EngineMessages.Upstream, first.Message);
        Assert.DoesNotContain("zz_origin", first.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("1 / 0", second.Message, StringComparison.Ordinal);

        var mixed = Program()
            .Input("missing", places: 0)
            .Calculated("boom", "1 / 0")
            .Calculated("total", "missing + boom");
        var state = Assert.IsType<FieldState.Error>(mixed.Evaluate().States["total"]);
        Assert.Equal(EngineCodes.UpstreamError, state.Code);
        Assert.Equal("boom", state.OriginFieldId);
    }

    [Fact]
    public void Cycles_AreDeterministic_IncludingAnUntakenBranch()
    {
        var self = Program().Calculated("a", "a + 1").Compile();
        Assert.Equal(["a", "a"], Assert.Single(self.Errors).CyclePath);

        var reversed = Program().Calculated("b", "a").Calculated("a", "b").Compile();
        Assert.Equal(["a", "b", "a"], Assert.Single(reversed.Errors).CyclePath);
        Assert.Equal(EngineMessages.Cycle, reversed.Errors[0].Message);
        var named = Program().Calculated("zz_secret", "zz_secret + 1").Compile();
        Assert.Equal(["zz_secret", "zz_secret"], Assert.Single(named.Errors).CyclePath);
        Assert.DoesNotContain("zz_secret", named.Errors[0].Message, StringComparison.Ordinal);

        var untaken = Program().Calculated("a", "IF(false, b, 1)").Calculated("b", "a").Compile();
        Assert.Equal(EngineCodes.Cycle, Assert.Single(untaken.Errors).Code);
        Assert.Equal(["a", "b", "a"], untaken.Errors[0].CyclePath);

        var first = Program().Calculated("m", "m").Calculated("a", "a").Compile();
        Assert.Equal(["a", "a"], Assert.Single(first.Errors).CyclePath);

        var chain = Program()
            .Input("d", places: 0)
            .Calculated("c", "d")
            .Calculated("b", "c")
            .Calculated("a", "b");
        var compiled = chain.Compile();
        Assert.True(compiled.Succeeded);
        Assert.Equal(["c", "b", "a"], compiled.Program!.EvaluationOrder);
        var insertedBackwards = Program()
            .Calculated("d", "c")
            .Calculated("c", "b")
            .Input("a", places: 0)
            .Calculated("b", "a");
        Assert.Equal(["b", "c", "d"], insertedBackwards.Compile().Program!.EvaluationOrder);

        var display = Program()
            .Input("quantity", places: 0)
            .Calculated("selling_price", "line_total * 2")
            .Calculated("line_total", "quantity * 4");
        var order = display.Compile().Program!.EvaluationOrder;
        Assert.True(order.ToList().IndexOf("line_total") < order.ToList().IndexOf("selling_price"));
        display.Set("quantity", 3m);
        var values = display.Evaluate();
        Assert.Equal(12m, Amount(values, "line_total"));
        Assert.Equal(24m, Amount(values, "selling_price"));
    }

    [Fact]
    public void Compile_RejectsUnknownReferencesWrongKindsWrongArityAndUnits()
    {
        var unknown = Program().Calculated("area", "width + 1").Compile();
        var error = Assert.Single(unknown.Errors);
        Assert.Equal(EngineCodes.UnknownReference, error.Code);
        Assert.Equal(EngineMessages.UnknownReference, error.Message);
        Assert.DoesNotContain("width", error.Message, StringComparison.Ordinal);
        Assert.NotNull(error.Offset);

        Assert.Equal(EngineCodes.ArgumentCount, Failure("NOT(true, false)"));
        Assert.Equal(EngineCodes.ArgumentCount, Failure("IF(true, 1)"));
        Assert.Equal(EngineCodes.TypeMismatch, Failure("1 + true"));

        var sheet = Program()
            .Input("rate", unit: "AMD/sheet")
            .Input("sheets", unit: "sheet")
            .Calculated("cost", "rate * sheets", unit: "AMD");
        Assert.True(sheet.Compile().Succeeded);
        sheet.Set("rate", 12.5m);
        sheet.Set("sheets", 4m);
        Assert.Equal(50m, Amount(sheet.Evaluate(), "cost"));

        var converted = Program()
            .Input("area_mm2", unit: "mm^2")
            .Input("mm2_per_m2", unit: "mm^2/m^2")
            .Calculated("area_m2", "area_mm2 / mm2_per_m2", unit: "m^2");
        Assert.True(converted.Compile().Succeeded);
        converted.Set("area_mm2", 2_000_000m);
        converted.Set("mm2_per_m2", 1_000_000m);
        var area = Assert.IsType<EngineValue.Number>(Assert.IsType<FieldState.Value>(converted.Evaluate().States["area_m2"]).Content);
        Assert.Equal(2m, area.Amount);
        Assert.Equal(UnitTag.Parse("m^2"), area.Unit);

        var scaled = Program().Input("width_mm", unit: "mm").Calculated("doubled", "width_mm * 2", unit: "mm");
        Assert.True(scaled.Compile().Succeeded);

        Assert.Equal(EngineCodes.UnitMismatch, Program().Input("amd", unit: "AMD").Input("usd", unit: "USD").Calculated("total", "amd + usd", unit: "AMD").Compile().Errors[0].Code);
        Assert.Equal(EngineCodes.UnitMismatch, Program().Input("length", unit: "mm").Calculated("root", "SQRT(length)").Compile().Errors[0].Code);
        Assert.Equal(EngineCodes.UnitMismatch, Program().Input("length", unit: "mm").Calculated("step", "CEILING(length, 1)", unit: "mm").Compile().Errors[0].Code);
        Assert.True(Program().Input("length", unit: "mm").Calculated("step", "CEILING(length)", unit: "mm").Compile().Succeeded);
        Assert.Equal(EngineCodes.UnitMismatch, Program().Input("left", unit: "mm").Input("right", unit: "m").Calculated("either", "IF(true, left, right)", unit: "mm").Compile().Errors[0].Code);
        Assert.Equal(EngineCodes.LimitExceeded, Program()
            .Input("a", unit: "a")
            .Input("b", unit: "b")
            .Input("c", unit: "c")
            .Input("d", unit: "d")
            .Input("e", unit: "e")
            .Calculated("product", "a * b * c * d * e")
            .Compile().Errors[0].Code);
        Assert.False(UnitTag.TryParse("mm^5", out _));
        Assert.True(UnitTag.TryParse("mm^4/m^4", out var tag));
        Assert.NotNull(tag);
    }

    [Fact]
    public void Limits_AcceptTheMaximumAndRejectTheNextValue()
    {
        Assert.True(Program().Calculated("result", new string(' ', 3999) + "1").Compile().Succeeded);
        var longFormula = Program().Calculated("result", new string(' ', 4000) + "1").Compile();
        Assert.Equal(EngineLimitNames.FormulaLength, Assert.Single(longFormula.Errors).LimitName);

        Assert.True(Program().Calculated("result", Nest(32)).Compile().Succeeded);
        Assert.Equal(1m, Number(Nest(32)));
        var deep = Program().Calculated("result", Nest(33)).Compile();
        Assert.Equal(EngineLimitNames.NestingDepth, Assert.Single(deep.Errors).LimitName);

        Assert.True(Program().Calculated("result", "-" + Chain(500)).Compile().Succeeded);
        Assert.Equal(EngineLimitNames.NodesPerFormula, Assert.Single(Program().Calculated("result", Chain(501)).Compile().Errors).LimitName);

        Assert.True(Program().Calculated("result", Call("SUM", 100)).Compile().Succeeded);
        Assert.Equal(100m, Number(Call("SUM", 100)));
        Assert.Equal(EngineLimitNames.Arguments, Assert.Single(Program().Calculated("result", Call("SUM", 101)).Compile().Errors).LimitName);

        var fields = new List<CalculationField> { Input("i") };
        for (var index = 1; index <= 64; index++)
        {
            var source = index == 1 ? "i" : "c" + (index - 1).ToString("00", CultureInfo.InvariantCulture);
            fields.Add(CalculatedField("c" + index.ToString("00", CultureInfo.InvariantCulture), source));
        }

        var deepChain = CalculationEngine.Compile(fields);
        Assert.True(deepChain.Succeeded);
        var inputs = new Dictionary<string, EngineInput>(StringComparer.Ordinal) { ["i"] = EngineInput.FromNumber(7m) };
        var chained = CalculationEngine.Evaluate(deepChain.Program!, inputs);
        Assert.Equal(7m, Amount(chained, "c64"));

        fields.Add(CalculatedField("c65", "c64"));
        Assert.Equal(EngineLimitNames.DependencyDepth, Assert.Single(CalculationEngine.Compile(fields).Errors).LimitName);

        var many = new List<CalculationField>();
        for (var index = 0; index < 200; index++)
        {
            many.Add(Input("n" + index.ToString("000", CultureInfo.InvariantCulture)));
        }

        Assert.True(CalculationEngine.Compile(many).Succeeded);
        many.Add(Input("n200"));
        Assert.Equal(EngineLimitNames.TemplateElements, Assert.Single(CalculationEngine.Compile(many).Errors).LimitName);

        var budget = new List<CalculationField>();
        for (var index = 0; index < 20; index++)
        {
            budget.Add(CalculatedField("p" + index.ToString("00", CultureInfo.InvariantCulture), Chain(500)));
        }

        budget.Add(CalculatedField("extra", Chain(10)));
        budget.Add(CalculatedField("one", "1"));
        Assert.True(CalculationEngine.Compile(budget).Succeeded);
        budget.Add(CalculatedField("overflow", "1"));
        Assert.Equal(EngineLimitNames.NodesPerTemplate, CalculationEngine.Compile(budget).Errors[0].LimitName);

        Assert.True(Program().Input("wide", places: 8).Compile().Succeeded);
        Assert.True(Program().Input("whole", places: 0).Compile().Succeeded);
        Assert.Equal(EngineLimitNames.InputDecimalPlaces, Assert.Single(Program().Input("too_fine", places: 9).Compile().Errors).LimitName);
        var precise = Program().Input("value", places: 8).Calculated("copy", "value");
        precise.Set("value", 1.12345678m);
        Assert.Equal(1.12345678m, Amount(precise.Evaluate(), "copy"));
        precise.Set("value", 1.123456789m);
        Assert.Equal(EngineCodes.InvalidArgument, Assert.IsType<FieldState.Error>(precise.Evaluate().States["copy"]).Code);

        var rounded = Program().Calculated("price", "2.5", rounding: new FinalRounding(RoundingMode.MidpointAwayFromZero, 0));
        var recorded = Assert.Single(rounded.Compile().Program!.Fields, field => field.Id == "price");
        Assert.Equal(new FinalRounding(RoundingMode.MidpointAwayFromZero, 0), recorded.FinalRounding);
        Assert.Equal(3m, Amount(rounded.Evaluate(), "price"));
        Assert.Equal(EngineLimitNames.RoundingDigits, Assert.Single(Program().Calculated("price", "1", rounding: new FinalRounding(RoundingMode.TowardZero, 29)).Compile().Errors).LimitName);
    }

    [Fact]
    public void LiteralsAndCharacters_RejectWhatCannotBeStoredExactly()
    {
        Assert.Equal(EngineCodes.Syntax, Failure("1 + 2" + "\u00A0"));
        Assert.Equal(EngineCodes.Syntax, Failure("1e3"));
        Assert.Equal(EngineCodes.Syntax, Failure("1,000"));
        Assert.Equal(EngineCodes.LiteralPrecision, Failure("12345678901234567890123456789"));
        Assert.Equal(EngineCodes.LiteralPrecision, Failure("1." + new string('0', 29) + "1"));
        Assert.Equal(1000000000000000000000000000m, Number("1000000000000000000000000000"));
        Assert.Equal(0.0000000000000000000000000001m, Number(Tiny()));
    }

    [Fact]
    public void CanonicalReferences_SurviveAKeyRename()
    {
        var authored = Program()
            .Field(Input("field-1", key: "width"))
            .Calculated("area", "width + 1");
        var first = authored.Compile();
        Assert.Equal("{field-1} + 1", first.Program!.Fields.Single(field => field.Id == "area").CanonicalFormula);

        var renamed = Program()
            .Field(Input("field-1", key: "span"))
            .Calculated("area", "{field-1} + 1");
        var second = renamed.Compile();
        Assert.Equal("{field-1} + 1", second.Program!.Fields.Single(field => field.Id == "area").CanonicalFormula);
        renamed.Set("field-1", 4m);
        Assert.Equal(5m, Amount(renamed.Evaluate(), "area"));
    }

    [Fact]
    public void Evaluation_IsDeterministicForTheSameProgramAndInputs()
    {
        var harness = Program().Input("width_mm").Calculated("length", "width_mm + 1");
        harness.Set("width_mm", 2m);
        var compiled = harness.Compile();
        var first = CalculationEngine.Evaluate(compiled.Program!, harness.Inputs);
        var second = CalculationEngine.Evaluate(compiled.Program!, new Dictionary<string, EngineInput>(harness.Inputs, StringComparer.Ordinal));
        Assert.Equal("3.0", first.EngineVersion);
        Assert.Equal(first.EvaluationOrder, second.EvaluationOrder);
        Assert.Equal(Amount(first, "length"), Amount(second, "length"));
        Assert.Equal(3m, Amount(second, "length"));

        harness.Set("length", 999m);
        Assert.Equal(3m, Amount(harness.Evaluate(), "length"));
        var withoutDefault = Program().Input("width_mm").Calculated("length", "width_mm + 1").Evaluate();
        Assert.IsType<FieldState.Missing>(withoutDefault.States["length"]);
    }

    [Fact]
    public void UnreferencedInput_IsReturnedWithItsSampleAndUnit()
    {
        var only = Program().Input("width", places: 0, unit: "mm").Set("width", 100m).Evaluate();
        var width = Assert.IsType<EngineValue.Number>(Assert.IsType<FieldState.Value>(only.States["width"]).Content);
        Assert.Equal(100m, width.Amount);
        Assert.Equal(UnitTag.Parse("mm"), width.Unit);

        var doubled = Program().Input("width", places: 0, unit: "mm").Calculated("span", "width * 2", unit: "mm").Set("width", 100m).Evaluate();
        var span = Assert.IsType<EngineValue.Number>(Assert.IsType<FieldState.Value>(doubled.States["span"]).Content);
        Assert.Equal(200m, span.Amount);
        Assert.Equal(UnitTag.Parse("mm"), span.Unit);
        var echoed = Assert.IsType<EngineValue.Number>(Assert.IsType<FieldState.Value>(doubled.States["width"]).Content);
        Assert.Equal(100m, echoed.Amount);
        Assert.Equal(UnitTag.Parse("mm"), echoed.Unit);
    }

    [Fact]
    public void Projection_HidesIdentifiersTheCallerCannotSee()
    {
        const string rate = "rate_secret";
        const string cost = "cost_secret";
        var visible = new HashSet<string>(StringComparer.Ordinal) { "width" };
        var knownRate = new HashSet<string>(StringComparer.Ordinal) { rate };

        var shown = Assert.IsType<ProjectedState.Shown>(CalculationEngine.Project(
            new FieldState.Missing(["width"]), visible, knownRate));
        Assert.Equal(["width"], Assert.IsType<FieldState.Missing>(shown.State).FieldIds);

        var awaiting = Assert.IsType<ProjectedState.AwaitingPriceSelection>(CalculationEngine.Project(
            new FieldState.Missing([rate]), visible, knownRate));
        Assert.Equal(EngineMessages.AwaitingPriceSelection, awaiting.Message);
        Assert.DoesNotContain(rate, awaiting.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(rate, awaiting.ToString(), StringComparison.Ordinal);

        var hiddenRate = Assert.IsType<ProjectedState.Unavailable>(CalculationEngine.Project(
            new FieldState.Missing([rate]), visible, new HashSet<string>(StringComparer.Ordinal)));
        Assert.DoesNotContain(rate, hiddenRate.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Awaiting", hiddenRate.Message, StringComparison.Ordinal);

        var mixed = Assert.IsType<ProjectedState.Unavailable>(CalculationEngine.Project(
            new FieldState.Missing([cost, rate]), visible, knownRate));
        Assert.DoesNotContain(cost, mixed.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(rate, mixed.ToString(), StringComparison.Ordinal);

        var failedRate = Assert.IsType<ProjectedState.Unavailable>(CalculationEngine.Project(
            new FieldState.Error(EngineCodes.UpstreamError, EngineMessages.Upstream, rate),
            visible,
            knownRate));
        Assert.DoesNotContain(rate, failedRate.ToString(), StringComparison.Ordinal);

        var visibleOrigin = Assert.IsType<ProjectedState.Shown>(CalculationEngine.Project(
            new FieldState.Error(EngineCodes.UpstreamError, EngineMessages.Upstream, "width"),
            visible,
            knownRate));
        Assert.Equal("width", Assert.IsType<FieldState.Error>(visibleOrigin.State).OriginFieldId);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("10.5")]
    [InlineData("width_mm")]
    [InlineData("true")]
    [InlineData("FALSE")]
    [InlineData("(1 + 2)")]
    public void Parser_AcceptsDocumentedTokens(string formula)
    {
        var parsed = FormulaParser.Parse(formula, new NodeBudget());
        Assert.Null(parsed.Failure);
        Assert.NotNull(parsed.Expression);
    }

    [Fact]
    public void Parser_BuildsPrecedenceCallsAndFieldReferences()
    {
        var multiplied = Assert.IsType<BinaryExpr>(FormulaParser.Parse("2 + 3 * 4", new NodeBudget()).Expression);
        Assert.Equal("+", multiplied.Operator);
        Assert.Equal(2m, Assert.IsType<NumberExpr>(multiplied.Left).Value);
        var product = Assert.IsType<BinaryExpr>(multiplied.Right);
        Assert.Equal("*", product.Operator);

        var grouped = Assert.IsType<BinaryExpr>(FormulaParser.Parse("(2 + 3) * 4", new NodeBudget()).Expression);
        Assert.Equal("*", grouped.Operator);
        Assert.IsType<BinaryExpr>(grouped.Left);

        var call = Assert.IsType<CallExpr>(FormulaParser.Parse("sum(width_mm, 2)", new NodeBudget()).Expression);
        Assert.Equal("SUM", call.Name);
        Assert.Equal("width_mm", Assert.IsType<ReferenceExpr>(call.Arguments[0]).Text);
    }

    [Theory]
    [InlineData("1 +")]
    [InlineData("SUM(")]
    [InlineData("width_mm **")]
    [InlineData("(1 + 2")]
    [InlineData("1 == 2")]
    [InlineData("1 < 2 < 3")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("System.IO.File.Delete(1)")]
    [InlineData("process.start(1)")]
    [InlineData("SELECT * FROM users")]
    public void Parser_RejectsInvalidSyntax(string formula)
    {
        Assert.Equal(EngineCodes.Syntax, Failure(formula));
    }

    [Theory]
    [InlineData("VLOOKUP(a, b, 1)")]
    [InlineData("fetch(1)")]
    [InlineData("FOOBAR(1)")]
    public void Parser_RejectsUnknownFunctions(string formula)
    {
        var compiled = Program().Calculated("result", formula).Compile();
        var error = Assert.Single(compiled.Errors);
        Assert.Equal(EngineCodes.UnknownFunction, error.Code);
        Assert.Equal("The formula uses an unsupported function.", error.Message);
    }

    [Fact]
    public void Power_TwoToTheNinetyFive_IsAnExactTwentyNineDigitDecimal()
    {
        const string exact = "39614081257132168796771975168";
        var expected = decimal.Parse(exact, CultureInfo.InvariantCulture);
        var actual = Number("POWER(2, 95)");
        Assert.Equal(expected, actual);
        Assert.Equal(exact, actual.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Tokenizer_ReadsNumbersIdentifiersAndOperators()
    {
        var tokens = FormulaTokenizer.Tokenize("10.5 + width_mm >= 1");
        Assert.Null(tokens.Failure);
        Assert.Equal(
            [
                TokenKind.Number,
                TokenKind.Plus,
                TokenKind.Identifier,
                TokenKind.GreaterOrEqual,
                TokenKind.Number,
                TokenKind.End,
            ],
            tokens.Tokens.Select(token => token.Kind));
        Assert.Equal(10.5m, tokens.Tokens[0].Number);
    }

    private static decimal Number(string formula, params (string Key, decimal Value)[] inputs) =>
        Number(formula, inputs, []);

    private static decimal Number(string formula, (string Key, decimal Value)[] inputs, string[] declared)
    {
        var state = Runtime(formula, inputs, declared.Length == 0 ? inputs.Select(input => input.Key).Distinct().ToArray() : declared);
        var number = Assert.IsType<EngineValue.Number>(Assert.IsType<FieldState.Value>(state).Content);
        return number.Amount;
    }

    private static bool Boolean(string formula)
    {
        var compiled = CalculationEngine.Compile([CalculatedField("result", formula, ValueKind.Boolean)]);
        Assert.True(compiled.Succeeded, compiled.Errors.FirstOrDefault()?.Code);
        var state = CalculationEngine.Evaluate(compiled.Program!, new Dictionary<string, EngineInput>()).States["result"];
        return Assert.IsType<EngineValue.Boolean>(Assert.IsType<FieldState.Value>(state).Content).Value;
    }

    private static string Failure(string formula, params (string Key, decimal Value)[] inputs)
    {
        var keys = inputs.Select(input => input.Key).Distinct().ToArray();
        var fields = keys.Select(key => Input(key)).Append(CalculatedField("result", formula)).ToArray();
        var compiled = CalculationEngine.Compile(fields);
        if (!compiled.Succeeded)
        {
            return compiled.Errors[0].Code;
        }

        var values = inputs.ToDictionary(input => input.Key, input => EngineInput.FromNumber(input.Value), StringComparer.Ordinal);
        var state = CalculationEngine.Evaluate(compiled.Program!, values).States["result"];
        return Assert.IsType<FieldState.Error>(state).Code;
    }

    private static FieldState Runtime(string formula, (string Key, decimal Value)[]? inputs = null, string[]? declared = null)
    {
        var keys = new HashSet<string>(declared ?? inputs?.Select(input => input.Key) ?? [], StringComparer.Ordinal);
        var fields = keys.Select(key => Input(key)).Append(CalculatedField("result", formula)).ToArray();
        var compiled = CalculationEngine.Compile(fields);
        Assert.True(compiled.Succeeded, compiled.Errors.FirstOrDefault()?.Code);
        var values = (inputs ?? []).ToDictionary(input => input.Key, input => EngineInput.FromNumber(input.Value), StringComparer.Ordinal);
        return CalculationEngine.Evaluate(compiled.Program!, values).States["result"];
    }

    private static CalculationField Input(string id, int places = 8, string unit = "", string? key = null) =>
        new()
        {
            Id = id,
            Key = key ?? id,
            Role = FieldRole.Input,
            Kind = ValueKind.Number,
            Unit = UnitTag.Parse(unit),
            InputDecimalPlaces = places,
        };

    private static CalculationField CalculatedField(
        string id,
        string formula,
        ValueKind kind = ValueKind.Number,
        string unit = "",
        FinalRounding? rounding = null) =>
        new()
        {
            Id = id,
            Key = id,
            Role = FieldRole.Calculated,
            Kind = kind,
            Unit = kind == ValueKind.Number ? UnitTag.Parse(unit) : null,
            Formula = formula,
            FinalRounding = rounding,
        };

    private static Builder Program() => new();

    private static string Nest(int depth) => new string('(', depth) + "1" + new string(')', depth);

    private static string Chain(int numbers)
    {
        var text = new System.Text.StringBuilder();
        for (var index = 0; index < numbers; index++)
        {
            if (index > 0)
            {
                text.Append("+");
            }

            text.Append('1');
        }

        return text.ToString();
    }

    private static string Call(string name, int arguments) =>
        name + "(" + string.Join(",", Enumerable.Repeat("1", arguments)) + ")";

    private static string Tiny() => "0." + new string('0', 27) + "1";

    private static decimal Pow10(int exponent)
    {
        decimal value = 1m;
        for (var index = 0; index < exponent; index++)
        {
            value *= 10m;
        }

        return value;
    }

    private static decimal Amount(EvaluationResult result, string id) =>
        Assert.IsType<EngineValue.Number>(Assert.IsType<FieldState.Value>(result.States[id]).Content).Amount;

    private sealed class Builder
    {
        private readonly List<CalculationField> _fields = [];
        private readonly Dictionary<string, EngineInput> _inputs = new(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, EngineInput> Inputs => _inputs;

        public Builder Input(string id, int places = 8, string unit = "", bool rate = false)
        {
            _fields.Add(new CalculationField
            {
                Id = id,
                Key = id,
                Role = FieldRole.Input,
                Kind = ValueKind.Number,
                Unit = UnitTag.Parse(unit),
                InputDecimalPlaces = places,
                IsRateInput = rate,
            });
            return this;
        }

        public Builder Field(CalculationField field)
        {
            _fields.Add(field);
            return this;
        }

        public Builder Set(string id, decimal value)
        {
            _inputs[id] = EngineInput.FromNumber(value);
            return this;
        }

        public Builder Calculated(string id, string formula, string unit = "", FinalRounding? rounding = null)
        {
            _fields.Add(CalculatedField(id, formula, unit: unit, rounding: rounding));
            return this;
        }

        public CompileResult Compile() => CalculationEngine.Compile(_fields);

        public EvaluationResult Evaluate()
        {
            var compiled = Compile();
            Assert.True(compiled.Succeeded, Describe(compiled));
            return CalculationEngine.Evaluate(compiled.Program!, _inputs);
        }

        private static string Describe(CompileResult compiled) =>
            string.Join("; ", compiled.Errors.Select(error => error.Code + " " + error.LimitName));
    }
}
