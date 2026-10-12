namespace Lithograph.Application.Modules.Calculation.Engine;

internal enum FunctionKind
{
    Aggregate,
    Round,
    Ceiling,
    Floor,
    Absolute,
    SquareRoot,
    Power,
    Modulo,
    If,
    And,
    Or,
    Not,
}

internal readonly record struct FunctionSignature(string Name, int Minimum, int Maximum, FunctionKind Kind);

internal static class FunctionCatalog
{
    public static readonly FunctionSignature[] All =
    [
        new("SUM", 1, EngineLimits.Arguments, FunctionKind.Aggregate),
        new("AVERAGE", 1, EngineLimits.Arguments, FunctionKind.Aggregate),
        new("MIN", 1, EngineLimits.Arguments, FunctionKind.Aggregate),
        new("MAX", 1, EngineLimits.Arguments, FunctionKind.Aggregate),
        new("ROUND", 2, 2, FunctionKind.Round),
        new("ROUNDUP", 2, 2, FunctionKind.Round),
        new("ROUNDDOWN", 2, 2, FunctionKind.Round),
        new("POWER", 2, 2, FunctionKind.Power),
        new("MOD", 2, 2, FunctionKind.Modulo),
        new("CEILING", 1, 2, FunctionKind.Ceiling),
        new("FLOOR", 1, 2, FunctionKind.Floor),
        new("ABS", 1, 1, FunctionKind.Absolute),
        new("SQRT", 1, 1, FunctionKind.SquareRoot),
        new("IF", 3, 3, FunctionKind.If),
        new("AND", 2, EngineLimits.Arguments, FunctionKind.And),
        new("OR", 2, EngineLimits.Arguments, FunctionKind.Or),
        new("NOT", 1, 1, FunctionKind.Not),
    ];

    public static IReadOnlyList<string> Names { get; } = All.Select(signature => signature.Name).ToArray();

    public static bool TryFind(string name, out FunctionSignature signature)
    {
        foreach (var candidate in All)
        {
            if (string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                signature = candidate;
                return true;
            }
        }

        signature = default;
        return false;
    }

    public static bool IsReserved(string key) =>
        IsBoolean(key, out _) || TryFind(key, out _);

    public static bool IsBoolean(string text, out bool value)
    {
        if (string.Equals(text, "true", StringComparison.OrdinalIgnoreCase))
        {
            value = true;
            return true;
        }

        if (string.Equals(text, "false", StringComparison.OrdinalIgnoreCase))
        {
            value = false;
            return true;
        }

        value = false;
        return false;
    }

    public static bool IsKey(string text)
    {
        if (text.Length is < 1 or > EngineLimits.KeyLength)
        {
            return false;
        }

        if (text[0] is < 'a' or > 'z')
        {
            return false;
        }

        for (var index = 1; index < text.Length; index++)
        {
            var character = text[index];
            if (character is (< 'a' or > 'z') and (< '0' or > '9') && character != '_')
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsFieldId(string text)
    {
        if (text.Length is < 1 or > EngineLimits.FieldIdLength)
        {
            return false;
        }

        foreach (var character in text)
        {
            if (character is (< 'A' or > 'Z') and (< 'a' or > 'z') and (< '0' or > '9') && character is not '_' and not '-')
            {
                return false;
            }
        }

        return true;
    }
}
