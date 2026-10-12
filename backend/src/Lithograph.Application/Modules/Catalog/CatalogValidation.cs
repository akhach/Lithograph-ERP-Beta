using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Catalog;

namespace Lithograph.Application.Modules.Catalog;

public static class CatalogValidation
{
    public const string NewVersionMessage = "This field has stored values. Save a new version so those values keep the current type and unit.";

    public const string PinnedVersionMessage = "This field is used by a calculator template. Save a new version so that template keeps the current type and unit.";

    public const string CategoryStaysMessage = "An item stays in its category. There is no approved way to move its values.";

    public const string CurrentVersionMessage = "Save this value on the current field version. Older versions stay as they were saved.";

    public static string CleanName(string? name, string field)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > CatalogRules.NameMax)
        {
            throw RequestException.Validation(field, $"Enter a name up to {CatalogRules.NameMax} characters.");
        }

        return trimmed;
    }

    public static string CleanKind(string? kind)
    {
        var trimmed = kind?.Trim() ?? string.Empty;
        if (trimmed is not (CatalogRules.Material or CatalogRules.Service))
        {
            throw RequestException.Validation("kind", "Choose material or service.");
        }

        return trimmed;
    }

    public static string Normalize(string name) => name.ToLowerInvariant();

    public static string CleanFieldType(string? fieldType)
    {
        var trimmed = fieldType?.Trim() ?? string.Empty;
        if (trimmed is not (CatalogRules.Text or CatalogRules.Number or CatalogRules.Choice or CatalogRules.Dimensions or CatalogRules.YesNo))
        {
            throw RequestException.Validation("fieldType", "Choose a field type.");
        }

        return trimmed;
    }

    public static string? CleanUnit(string fieldType, string? unit)
    {
        var trimmed = string.IsNullOrWhiteSpace(unit) ? null : unit.Trim();
        if (CatalogRules.HasUnit(fieldType))
        {
            if (trimmed is null || trimmed.Length > CatalogRules.UnitMax)
            {
                throw RequestException.Validation("unit", $"Enter a unit up to {CatalogRules.UnitMax} characters.");
            }

            return trimmed;
        }

        if (trimmed is not null)
        {
            throw RequestException.Validation("unit", "This field type does not use a unit.");
        }

        return null;
    }

    public static string? CleanOptionalText(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > CatalogRules.TextMax)
        {
            throw RequestException.Validation(field, $"Enter text up to {CatalogRules.TextMax} characters.");
        }

        return trimmed;
    }

    public static decimal? CleanOptionalNumber(decimal? value, string field)
    {
        if (value is null)
        {
            return null;
        }

        if (decimal.Round(value.Value, 6) != value.Value || value.Value is <= -1_000_000_000_000m or >= 1_000_000_000_000m)
        {
            throw RequestException.Validation(field, "Enter a number with at most 6 decimal places.");
        }

        return value;
    }

    public static (decimal Width, decimal Height)? CleanOptionalDimensions(decimal? width, decimal? height)
    {
        if (width is null && height is null)
        {
            return null;
        }

        var cleanWidth = CleanOptionalNumber(width, "defaultWidth") ?? throw RequestException.Validation("defaultWidth", "Enter both width and height.");
        var cleanHeight = CleanOptionalNumber(height, "defaultHeight") ?? throw RequestException.Validation("defaultHeight", "Enter both width and height.");
        if (cleanWidth <= 0)
        {
            throw RequestException.Validation("defaultWidth", "Enter a width greater than 0.");
        }

        if (cleanHeight <= 0)
        {
            throw RequestException.Validation("defaultHeight", "Enter a height greater than 0.");
        }

        return (cleanWidth, cleanHeight);
    }
}
