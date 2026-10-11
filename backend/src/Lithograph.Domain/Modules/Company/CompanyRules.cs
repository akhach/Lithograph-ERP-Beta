using System.Globalization;

namespace Lithograph.Domain.Modules.Company;

/// <summary>Normalized company settings. The version is checked separately and is not copied from the client.</summary>
public sealed record CompanySettingsFields(
    string Name,
    string PrimaryColor,
    string AccentColor,
    string TimeZone,
    TimeOnly DefaultDeadline,
    Guid? LogoFileId);

/// <summary>Validation for the single company profile. Colors are uppercase <c>#RRGGBB</c>.</summary>
public static class CompanyRules
{
    public const int MaxNameLength = 200;

    public const int MaxTimeZoneLength = 64;

    public const string OwnerType = "company";

    public const string DefaultName = "Lithograph";

    public const string DefaultPrimary = "#000032";

    public const string DefaultAccent = "#FF3700";

    public const string DefaultTimeZone = "Asia/Yerevan";

    public static readonly TimeOnly DefaultDeadline = new(18, 0);

    public static bool TryNormalize(
        string? name,
        string? primaryColor,
        string? accentColor,
        string? timeZone,
        string? deadline,
        Guid? logoFileId,
        int version,
        out CompanySettingsFields fields,
        out IReadOnlyDictionary<string, string[]> errors)
    {
        var found = new Dictionary<string, string[]>(StringComparer.Ordinal);

        var cleanName = NormalizeName(name, found);
        var cleanPrimary = NormalizeColor(primaryColor, "primaryColor", found);
        var cleanAccent = NormalizeColor(accentColor, "accentColor", found);
        var cleanZone = NormalizeTimeZone(timeZone, found);
        var cleanDeadline = NormalizeDeadline(deadline, found);
        if (logoFileId == Guid.Empty)
        {
            found["logoFileId"] = ["Choose an image."];
        }

        if (version < 1)
        {
            found["version"] = ["Reload the settings and try again."];
        }

        if (found.Count > 0 || cleanName is null || cleanPrimary is null || cleanAccent is null || cleanZone is null || cleanDeadline is null)
        {
            fields = new CompanySettingsFields(string.Empty, string.Empty, string.Empty, string.Empty, default, null);
            errors = found;
            return false;
        }

        fields = new CompanySettingsFields(cleanName, cleanPrimary, cleanAccent, cleanZone, cleanDeadline.Value, logoFileId);
        errors = found;
        return true;
    }

    public static string FormatDeadline(TimeOnly deadline) =>
        deadline.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static string? NormalizeName(string? value, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors["name"] = ["Enter the company name."];
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Any(char.IsControl))
        {
            errors["name"] = ["The company name cannot include control characters."];
            return null;
        }

        if (trimmed.Length > MaxNameLength)
        {
            errors["name"] = ["The company name can be at most 200 characters."];
            return null;
        }

        return trimmed;
    }

    private static string? NormalizeColor(string? value, string field, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors[field] = ["Enter a color as #RRGGBB."];
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length != 7 || trimmed[0] != '#')
        {
            errors[field] = ["Enter a color as #RRGGBB."];
            return null;
        }

        for (var index = 1; index < trimmed.Length; index++)
        {
            if (!Uri.IsHexDigit(trimmed[index]))
            {
                errors[field] = ["Enter a color as #RRGGBB."];
                return null;
            }
        }

        return trimmed.ToUpperInvariant();
    }

    private static string? NormalizeTimeZone(string? value, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors["timeZone"] = ["Enter an IANA time zone, such as Asia/Yerevan."];
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > MaxTimeZoneLength || trimmed.Any(char.IsControl))
        {
            errors["timeZone"] = ["Enter an IANA time zone, such as Asia/Yerevan."];
            return null;
        }

        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(trimmed);
        }
        catch (TimeZoneNotFoundException)
        {
            errors["timeZone"] = ["Enter an IANA time zone, such as Asia/Yerevan."];
            return null;
        }
        catch (InvalidTimeZoneException)
        {
            errors["timeZone"] = ["Enter an IANA time zone, such as Asia/Yerevan."];
            return null;
        }

        return trimmed;
    }

    private static TimeOnly? NormalizeDeadline(string? value, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors["defaultDeadline"] = ["Enter a time as HH:mm."];
            return null;
        }

        var trimmed = value.Trim();
        if (TimeOnly.TryParseExact(trimmed, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            || TimeOnly.TryParseExact(trimmed, "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
        {
            return time;
        }

        errors["defaultDeadline"] = ["Enter a time as HH:mm."];
        return null;
    }
}
