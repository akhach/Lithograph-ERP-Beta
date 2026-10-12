namespace Lithograph.Application.Modules.Calculation.Engine;

/// <summary>Stable calculation codes. Messages live in <see cref="EngineMessages"/> and never include a key, label, value, or formula.</summary>
public static class EngineCodes
{
    public const string Syntax = "FORMULA_SYNTAX";
    public const string UnknownFunction = "FORMULA_UNKNOWN_FUNCTION";
    public const string ArgumentCount = "FORMULA_ARGUMENT_COUNT";
    public const string TypeMismatch = "FORMULA_TYPE_MISMATCH";
    public const string UnitMismatch = "FORMULA_UNIT_MISMATCH";
    public const string UnknownReference = "FORMULA_UNKNOWN_REFERENCE";
    public const string LiteralPrecision = "FORMULA_LITERAL_PRECISION";
    public const string Cycle = "FORMULA_CYCLE";
    public const string LimitExceeded = "FORMULA_LIMIT_EXCEEDED";

    public const string DivisionByZero = "DIVISION_BY_ZERO";
    public const string InvalidArgument = "INVALID_ARGUMENT";
    public const string NumericOverflow = "NUMERIC_OVERFLOW";
    public const string NumericUnderflow = "NUMERIC_UNDERFLOW";
    public const string NumericConvergence = "NUMERIC_CONVERGENCE";
    public const string UpstreamError = "UPSTREAM_ERROR";

    public const string CalculationUnavailable = "CALCULATION_UNAVAILABLE";
    public const string AwaitingPriceSelection = "AWAITING_PRICE_SELECTION";
}

/// <summary>Names of the structural limits recorded on <see cref="EngineCodes.LimitExceeded"/>.</summary>
public static class EngineLimitNames
{
    public const string FormulaLength = "formulaLength";
    public const string TemplateElements = "templateElements";
    public const string NestingDepth = "nestingDepth";
    public const string NodesPerFormula = "nodesPerFormula";
    public const string Arguments = "arguments";
    public const string DependencyDepth = "dependencyDepth";
    public const string NodesPerTemplate = "nodesPerTemplate";
    public const string UnitTag = "unitTag";
    public const string InputDecimalPlaces = "inputDecimalPlaces";
    public const string RoundingDigits = "roundingDigits";
}

/// <summary>Fixed sentences. None of these are formatted with caller data.</summary>
public static class EngineMessages
{
    public const string Syntax = "The formula could not be read.";
    public const string UnknownFunction = "The formula uses an unsupported function.";
    public const string ArgumentCount = "The formula calls a function with the wrong number of arguments.";
    public const string TypeMismatch = "The formula combines values of different kinds.";
    public const string UnitMismatch = "The formula combines incompatible units.";
    public const string UnknownReference = "The formula refers to an unknown field.";
    public const string LiteralPrecision = "The formula contains a number that is too precise.";
    public const string Cycle = "The formula refers to itself through other fields.";
    public const string Limit = "The formula exceeds a structural limit.";
    public const string DivisionByZero = "Division by zero.";
    public const string InvalidArgument = "The calculation received a value it cannot use.";
    public const string NumericOverflow = "The calculation is too large.";
    public const string NumericUnderflow = "The calculation is too small to represent.";
    public const string NumericConvergence = "The calculation did not converge.";
    public const string Upstream = "An earlier field could not be calculated.";
    public const string Missing = "A required input has no value.";
    public const string Unavailable = "The calculation is unavailable.";
    public const string AwaitingPriceSelection = "Awaiting price selection.";

    public static string For(string code) => code switch
    {
        EngineCodes.Syntax => Syntax,
        EngineCodes.UnknownFunction => UnknownFunction,
        EngineCodes.ArgumentCount => ArgumentCount,
        EngineCodes.TypeMismatch => TypeMismatch,
        EngineCodes.UnitMismatch => UnitMismatch,
        EngineCodes.UnknownReference => UnknownReference,
        EngineCodes.LiteralPrecision => LiteralPrecision,
        EngineCodes.Cycle => Cycle,
        EngineCodes.LimitExceeded => Limit,
        EngineCodes.DivisionByZero => DivisionByZero,
        EngineCodes.InvalidArgument => InvalidArgument,
        EngineCodes.NumericOverflow => NumericOverflow,
        EngineCodes.NumericUnderflow => NumericUnderflow,
        EngineCodes.NumericConvergence => NumericConvergence,
        EngineCodes.UpstreamError => Upstream,
        _ => InvalidArgument,
    };
}

internal static class EngineLimits
{
    public const int FormulaLength = 4_000;
    public const int TemplateElements = 200;
    public const int NestingDepth = 32;
    public const int NodesPerFormula = 1_000;
    public const int Arguments = 100;
    public const int DependencyDepth = 64;
    public const int NodesPerTemplate = 20_000;
    public const int SqrtIterations = 100;
    public const int PowerExponent = 1_000;
    public const int RoundingDigits = 28;
    public const int LiteralDigits = 28;
    public const int DecimalScale = 28;
    public const int UnitCodes = 4;
    public const int UnitExponent = 4;
    public const int InputDecimalPlaces = 8;
    public const int KeyLength = 64;
    public const int FieldIdLength = 64;
    public const int UnitCodeLength = 32;
}

internal sealed record EngineDiagnostic(string Code, string Message, int? Offset, string? LimitName);
