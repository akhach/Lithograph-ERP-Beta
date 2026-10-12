using System.Collections.ObjectModel;

namespace Lithograph.Application.Modules.Calculation.Engine;

public enum FieldRole
{
    Input,
    Calculated,
}

public enum ValueKind
{
    Number,
    Boolean,
}

public enum RoundingMode
{
    MidpointAwayFromZero,
    AwayFromZero,
    TowardZero,
}

public sealed record FinalRounding(RoundingMode Mode, int Digits);

public sealed record CalculationField
{
    public required string Id { get; init; }

    public string? Key { get; init; }

    public required FieldRole Role { get; init; }

    public required ValueKind Kind { get; init; }

    public UnitTag? Unit { get; init; }

    public string? Formula { get; init; }

    public int? InputDecimalPlaces { get; init; }

    public FinalRounding? FinalRounding { get; init; }

    public bool IsRateInput { get; init; }
}

public sealed class EngineInput
{
    private EngineInput(decimal? number, bool? boolean)
    {
        Number = number;
        Boolean = boolean;
    }

    public decimal? Number { get; }

    public bool? Boolean { get; }

    public static EngineInput FromNumber(decimal value) => new(value, null);

    public static EngineInput FromBoolean(bool value) => new(null, value);
}

public abstract record EngineValue
{
    private EngineValue()
    {
    }

    public sealed record Number(decimal Amount, UnitTag Unit) : EngineValue;

    public sealed record Boolean(bool Value) : EngineValue;
}

public abstract record FieldState
{
    private FieldState()
    {
    }

    public sealed record Value(EngineValue Content) : FieldState;

    public sealed record Missing(IReadOnlyList<string> FieldIds) : FieldState
    {
        public string Message => EngineMessages.Missing;
    }

    public sealed record Error(string Code, string Message, string? OriginFieldId) : FieldState;
}

public abstract record ProjectedState
{
    private ProjectedState()
    {
    }

    public sealed record Shown(FieldState State) : ProjectedState;

    public sealed record Unavailable : ProjectedState
    {
        public string Code => EngineCodes.CalculationUnavailable;

        public string Message => EngineMessages.Unavailable;

        public override string ToString() => Code;
    }

    public sealed record AwaitingPriceSelection : ProjectedState
    {
        public string Code => EngineCodes.AwaitingPriceSelection;

        public string Message => EngineMessages.AwaitingPriceSelection;

        public override string ToString() => Code;
    }
}

public sealed record CompileError(
    string FieldId,
    string Code,
    string Message,
    int? Offset,
    string? LimitName,
    IReadOnlyList<string>? CyclePath);

public sealed class CompiledField
{
    public required string Id { get; init; }

    public string? Key { get; init; }

    public required FieldRole Role { get; init; }

    public required ValueKind Kind { get; init; }

    public UnitTag? Unit { get; init; }

    public string? CanonicalFormula { get; init; }

    public int? InputDecimalPlaces { get; init; }

    public FinalRounding? FinalRounding { get; init; }

    public bool IsRateInput { get; init; }
}

public sealed class CompiledProgram
{
    internal CompiledProgram(
        string engineVersion,
        IReadOnlyList<CompiledField> fields,
        IReadOnlyList<string> evaluationOrder,
        IReadOnlyDictionary<string, CompiledField> byId,
        IReadOnlyDictionary<string, Expr> expressions)
    {
        EngineVersion = engineVersion;
        Fields = new ReadOnlyCollection<CompiledField>(fields.ToArray());
        EvaluationOrder = new ReadOnlyCollection<string>(evaluationOrder.ToArray());
        ById = new ReadOnlyDictionary<string, CompiledField>(new Dictionary<string, CompiledField>(byId, StringComparer.Ordinal));
        Expressions = new ReadOnlyDictionary<string, Expr>(new Dictionary<string, Expr>(expressions, StringComparer.Ordinal));
    }

    public string EngineVersion { get; }

    public IReadOnlyList<CompiledField> Fields { get; }

    public IReadOnlyList<string> EvaluationOrder { get; }

    internal IReadOnlyDictionary<string, CompiledField> ById { get; }

    internal IReadOnlyDictionary<string, Expr> Expressions { get; }
}

public sealed class CompileResult
{
    internal CompileResult(CompiledProgram? program, IReadOnlyList<CompileError> errors)
    {
        Program = program;
        Errors = errors;
    }

    public CompiledProgram? Program { get; }

    public IReadOnlyList<CompileError> Errors { get; }

    public bool Succeeded => Program is not null && Errors.Count == 0;
}

public sealed class EvaluationResult
{
    public required string EngineVersion { get; init; }

    public required IReadOnlyList<string> EvaluationOrder { get; init; }

    public required IReadOnlyDictionary<string, FieldState> States { get; init; }

    public required IReadOnlyDictionary<string, int> EvaluationCounts { get; init; }
}
