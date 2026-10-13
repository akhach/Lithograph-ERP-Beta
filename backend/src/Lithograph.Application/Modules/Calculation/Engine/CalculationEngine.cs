namespace Lithograph.Application.Modules.Calculation.Engine;

public static class EngineVersion
{
    public const int Major = 3;

    public const int Minor = 0;

    public const string Text = "3.0";
}

public static class CalculationEngine
{
    public const int Major = EngineVersion.Major;

    public const int Minor = EngineVersion.Minor;

    public static string Version => EngineVersion.Text;

    public static IReadOnlyList<string> FunctionNames => FunctionCatalog.Names;

    public static CompileResult Compile(IReadOnlyList<CalculationField> fields) =>
        FormulaCompiler.Compile(fields);

    public static EvaluationResult Evaluate(
        CompiledProgram program,
        IReadOnlyDictionary<string, EngineInput> inputs) =>
        FormulaEvaluator.Evaluate(program, inputs);

    public static ProjectedState Project(
        FieldState state,
        IReadOnlySet<string> visibleFieldIds,
        IReadOnlySet<string> knownRateIds)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(visibleFieldIds);
        ArgumentNullException.ThrowIfNull(knownRateIds);

        var hidden = new List<string>();
        switch (state)
        {
            case FieldState.Missing missing:
                foreach (var id in missing.FieldIds)
                {
                    if (!Contains(visibleFieldIds, id))
                    {
                        hidden.Add(id);
                    }
                }

                break;
            case FieldState.Error error when error.OriginFieldId is not null && !Contains(visibleFieldIds, error.OriginFieldId):
                hidden.Add(error.OriginFieldId);
                break;
        }

        if (hidden.Count == 0)
        {
            return new ProjectedState.Shown(state);
        }

        if (state is FieldState.Missing && hidden.All(id => Contains(knownRateIds, id)))
        {
            return new ProjectedState.AwaitingPriceSelection();
        }

        return new ProjectedState.Unavailable();
    }

    private static bool Contains(IReadOnlySet<string> ids, string id)
    {
        foreach (var candidate in ids)
        {
            if (string.Equals(candidate, id, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
