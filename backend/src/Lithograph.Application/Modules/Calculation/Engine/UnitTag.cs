using System.Collections.ObjectModel;

namespace Lithograph.Application.Modules.Calculation.Engine;

/// <summary>
/// A unit is a map of opaque codes to non-zero whole exponents.
/// There are no conversion factors. Dimensionless is the empty map.
/// </summary>
public sealed class UnitTag : IEquatable<UnitTag>
{
    private static readonly HashSet<string> Currencies = new(StringComparer.Ordinal)
    {
        "AMD", "USD", "EUR", "RUB", "GBP", "CNY",
    };

    private readonly (string Code, int Exponent)[] _factors;
    private readonly string _key;

    private UnitTag(SortedDictionary<string, int> factors)
    {
        _factors = new (string Code, int Exponent)[factors.Count];
        var index = 0;
        foreach (var factor in factors)
        {
            _factors[index++] = (factor.Key, factor.Value);
        }

        _key = string.Join("*", _factors.Select(factor => factor.Code + "^" + factor.Exponent.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Factors = new ReadOnlyCollection<(string Code, int Exponent)>(_factors.ToArray());
    }

    public static UnitTag Dimensionless { get; } = new(new SortedDictionary<string, int>(StringComparer.Ordinal));

    public bool IsDimensionless => _factors.Length == 0;

    public IReadOnlyList<(string Code, int Exponent)> Factors { get; }

    public static UnitTag Of(params (string Code, int Exponent)[] factors)
    {
        if (!TryCreate(factors, out var tag) || tag is null)
        {
            throw new ArgumentException("The unit tag is not valid.");
        }

        return tag;
    }

    public static bool TryParse(string text, out UnitTag? tag)
    {
        if (text.Length == 0)
        {
            tag = Dimensionless;
            return true;
        }

        var factors = new List<(string Code, int Exponent)>();
        var negate = false;
        foreach (var part in text.Split('/'))
        {
            if (part.Length == 0)
            {
                tag = null;
                return false;
            }

            foreach (var piece in part.Split('*'))
            {
                if (!TryFactor(piece, out var code, out var exponent))
                {
                    tag = null;
                    return false;
                }

                factors.Add((code, negate ? -exponent : exponent));
            }

            negate = true;
        }

        return TryCreate(factors, out tag);
    }

    public static UnitTag Parse(string text)
    {
        if (!TryParse(text, out var tag) || tag is null)
        {
            throw new ArgumentException("The unit tag is not valid.");
        }

        return tag;
    }

    public static bool TryCreate(IReadOnlyList<(string Code, int Exponent)> factors, out UnitTag? tag)
    {
        var map = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var factor in factors)
        {
            if (!IsCode(factor.Code))
            {
                tag = null;
                return false;
            }

            if (factor.Exponent == 0)
            {
                continue;
            }

            map.TryGetValue(factor.Code, out var current);
            var sum = current + factor.Exponent;
            if (sum == 0)
            {
                map.Remove(factor.Code);
            }
            else
            {
                map[factor.Code] = sum;
            }
        }

        if (map.Count > EngineLimits.UnitCodes)
        {
            tag = null;
            return false;
        }

        foreach (var exponent in map.Values)
        {
            if (exponent < -EngineLimits.UnitExponent || exponent > EngineLimits.UnitExponent)
            {
                tag = null;
                return false;
            }
        }

        tag = map.Count == 0 ? Dimensionless : new UnitTag(map);
        return true;
    }

    public bool TryMultiply(UnitTag other, out UnitTag? result) =>
        TryCreate(Combine(other, subtract: false), out result);

    public bool TryDivide(UnitTag other, out UnitTag? result) =>
        TryCreate(Combine(other, subtract: true), out result);

    public bool Equals(UnitTag? other) => other is not null && string.Equals(_key, other._key, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as UnitTag);

    public override int GetHashCode() => string.GetHashCode(_key, StringComparison.Ordinal);

    public override string ToString() => IsDimensionless ? "1" : _key;

    private List<(string Code, int Exponent)> Combine(UnitTag other, bool subtract)
    {
        var combined = new List<(string Code, int Exponent)>(_factors.Length + other._factors.Length);
        foreach (var factor in _factors)
        {
            combined.Add(factor);
        }

        foreach (var factor in other._factors)
        {
            combined.Add((factor.Code, subtract ? -factor.Exponent : factor.Exponent));
        }

        return combined;
    }

    private static bool TryFactor(string text, out string code, out int exponent)
    {
        code = "";
        exponent = 1;
        var caret = text.IndexOf('^');
        var codeText = caret < 0 ? text : text[..caret];
        if (!IsCode(codeText))
        {
            return false;
        }

        code = codeText;
        if (caret < 0)
        {
            return true;
        }

        var power = text[(caret + 1)..];
        if (power.Length == 0)
        {
            return false;
        }

        var negative = power[0] == '-';
        if (negative)
        {
            power = power[1..];
        }

        if (power.Length == 0 || power.Length > 2)
        {
            return false;
        }

        var magnitude = 0;
        foreach (var character in power)
        {
            if (character is < '0' or > '9')
            {
                return false;
            }

            magnitude = (magnitude * 10) + (character - '0');
        }

        exponent = negative ? -magnitude : magnitude;
        return true;
    }

    private static bool IsCode(string code)
    {
        if (Currencies.Contains(code))
        {
            return true;
        }

        if (code.Length is < 1 or > EngineLimits.UnitCodeLength)
        {
            return false;
        }

        if (code[0] is < 'a' or > 'z')
        {
            return false;
        }

        for (var index = 1; index < code.Length; index++)
        {
            var character = code[index];
            if (character is (< 'a' or > 'z') and (< '0' or > '9') && character != '_')
            {
                return false;
            }
        }

        return true;
    }
}
