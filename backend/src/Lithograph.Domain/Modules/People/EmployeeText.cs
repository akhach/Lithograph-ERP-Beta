namespace Lithograph.Domain.Modules.People;

/// <summary>Name and initials rules for an employee. Initials are suggested and may be edited.</summary>
public static class EmployeeText
{
    public const int MaxNameLength = 200;

    public static string? CleanName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length > MaxNameLength ? null : trimmed;
    }

    public static string? CleanInitials(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var cleaned = value.Trim().ToUpperInvariant();
        if (cleaned.Length is < 1 or > 2)
        {
            return null;
        }

        foreach (var character in cleaned)
        {
            if (!char.IsLetter(character))
            {
                return null;
            }
        }

        return cleaned;
    }

    public static string SuggestInitials(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            return string.Empty;
        }

        var words = fullName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var leading = new List<char>();
        foreach (var word in words)
        {
            foreach (var character in word)
            {
                if (char.IsLetter(character))
                {
                    leading.Add(character);
                    break;
                }
            }
        }

        if (leading.Count == 0)
        {
            return string.Empty;
        }

        if (leading.Count == 1)
        {
            return new string(words.SelectMany(word => word.Where(char.IsLetter)).Take(2).Select(char.ToUpperInvariant).ToArray());
        }

        return string.Concat(char.ToUpperInvariant(leading[0]), char.ToUpperInvariant(leading[^1]));
    }
}

/// <summary>Bright avatar colors that stay readable with white initials. The stored value is the key.</summary>
public static class AvatarColors
{
    public static readonly IReadOnlySet<string> Allowed = new HashSet<string>(StringComparer.Ordinal)
    {
        "orange",
        "violet",
        "teal",
        "pink",
        "blue",
        "red",
        "green",
        "amber",
    };

    public static bool IsAllowed(string? key) => key is not null && Allowed.Contains(key);
}
