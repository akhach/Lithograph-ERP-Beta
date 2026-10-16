using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Lithograph.Application.Modules.Calculation.Engine;
using Lithograph.Domain.Modules.Calculation;

namespace Lithograph.Application.Modules.Calculation;

/// <summary>One field as stored, including values that a response may withhold.</summary>
public sealed record TemplateCheckField(
    string FieldId,
    string? Key,
    string Role,
    string? Kind,
    string? Unit,
    string? Formula,
    string? SensitivityClass,
    decimal? ConstantNumber,
    bool? ConstantBoolean,
    decimal? DefaultNumber,
    bool? DefaultBoolean,
    decimal? PinnedNumber,
    int? InputDecimalPlaces,
    string? RoundingMode,
    int? RoundingDigits,
    bool ForCustomerPrice,
    Guid? CatalogFieldId,
    Guid? CatalogVersionId,
    bool BindingReviewed,
    string? RateSourceKind,
    string? RateBasis,
    bool ForEstimatedTotal = false);

/// <summary>The catalog version a template field is pinned to, plus the field's current version.</summary>
public sealed record CatalogPinView(
    Guid FieldId,
    Guid VersionId,
    string FieldType,
    string? Unit,
    bool Archived,
    Guid CurrentVersionId,
    string CurrentFieldType,
    string? CurrentUnit);

/// <summary>
/// Requirement sets, release fingerprints, and publish rules that do not read the database.
/// Formulas are the canonical stored form, so both branches of a conditional are visible.
/// </summary>
public static class TemplateIntegrity
{
    private static readonly Regex References = new(@"\{([A-Za-z0-9_-]{1,64})\}", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool ExceedsElementLimit(int elementCount) => elementCount > CalculationRules.ElementLimit;

    public static bool IsDesignerKey(string key) => FunctionCatalog.IsKey(key) && !FunctionCatalog.IsReserved(key);

    public static IReadOnlySet<string> Requirements(string fieldId, IReadOnlyDictionary<string, TemplateCheckField> fields)
    {
        var set = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var id in Closure(fieldId, fields))
        {
            if (!fields.TryGetValue(id, out var field))
            {
                continue;
            }

            foreach (var requirement in EffectiveClasses(field.Role, field.SensitivityClass, field.RateSourceKind))
            {
                set.Add(requirement);
            }
        }

        return set;
    }

    public static IReadOnlySet<string> EffectiveClasses(string? role, string? sensitivity, string? rateSourceKind)
    {
        var set = new SortedSet<string>(StringComparer.Ordinal);
        if (!string.IsNullOrEmpty(sensitivity))
        {
            set.Add(sensitivity);
        }

        if (role == CalculationRules.RateValue
            || rateSourceKind is CalculationRules.SupplierQuotation or CalculationRules.InternalRate or CalculationRules.PurchasePrice)
        {
            set.Add(CalculationRules.SupplierPrice);
        }

        return set;
    }

    public static bool NeedsRelease(TemplateCheckField field, IReadOnlySet<string> requirements) =>
        field.Role == CalculationRules.Calculated
        && (field.ForCustomerPrice || field.SensitivityClass == CalculationRules.SellingPrice)
        && requirements.Any(item => !string.Equals(item, CalculationRules.SellingPrice, StringComparison.Ordinal));

    public static string Fingerprint(
        string outputFieldId,
        IReadOnlyDictionary<string, TemplateCheckField> fields,
        IReadOnlyDictionary<Guid, CatalogPinView>? pins = null,
        int engineMajor = EngineVersion.Major)
    {
        if (engineMajor < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(engineMajor));
        }

        var lines = Closure(outputFieldId, fields)
            .OrderBy(id => id, StringComparer.Ordinal)
            .Select(id => fields.TryGetValue(id, out var field) ? Line(field, pins) : id);
        var text = "c5-3\n" + engineMajor.ToString(CultureInfo.InvariantCulture) + "\n" + string.Join('\n', lines);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }

    public const string EstimatedTotalMessage = "Total estimated cost must be a calculated number.";

    public const string MultipleEstimatedTotalMessage = "Choose at most one total estimated cost.";

    public static string? EstimatedTotalIssue(TemplateCheckField field)
    {
        if (!field.ForEstimatedTotal)
        {
            return null;
        }

        return field.Role == CalculationRules.Calculated && field.Kind == CalculationRules.Number
            ? null
            : EstimatedTotalMessage;
    }

    public static string? CustomerPriceIssue(TemplateCheckField field)
    {
        if (!field.ForCustomerPrice)
        {
            return null;
        }

        if (field.Role != CalculationRules.Calculated || field.Kind != CalculationRules.Number)
        {
            return "A customer-price output must be a calculated number.";
        }

        if (!string.Equals(field.Unit, "AMD", StringComparison.Ordinal))
        {
            return "A customer-price output must be in AMD.";
        }

        if (field.RoundingMode is not CalculationRules.MidpointAwayFromZero
            and not CalculationRules.AwayFromZero
            and not CalculationRules.TowardZero)
        {
            return "Choose a rounding mode for the customer-price output.";
        }

        if (field.RoundingDigits != 0)
        {
            return "A customer-price output must round to a whole AMD amount.";
        }

        return null;
    }

    public static string? BindingIssue(
        TemplateCheckField field,
        CatalogPinView? pin,
        TemplateCheckField? previous,
        CatalogPinView? previousPin)
    {
        if (field.Role != CalculationRules.CatalogValue)
        {
            return null;
        }

        if (field.CatalogFieldId is null || field.CatalogVersionId is null || pin is null || pin.FieldId != field.CatalogFieldId || pin.VersionId != field.CatalogVersionId)
        {
            return "The catalog binding was not found.";
        }

        var sameHistoricalPin = previous is not null
            && previous.CatalogFieldId == field.CatalogFieldId
            && previous.CatalogVersionId == field.CatalogVersionId;
        if (pin.Archived && !sameHistoricalPin)
        {
            return "An archived catalog field cannot be newly bound.";
        }

        if (!TypeMatches(pin.FieldType, field.Kind))
        {
            return "The catalog field type cannot be used in a calculation.";
        }

        var currentDiffers = !string.Equals(pin.FieldType, pin.CurrentFieldType, StringComparison.Ordinal)
            || !string.Equals(pin.Unit, pin.CurrentUnit, StringComparison.Ordinal);
        if (currentDiffers)
        {
            return "The catalog binding needs review before publication.";
        }

        var typeChanged = previous is not null
            && previous.CatalogFieldId == field.CatalogFieldId
            && previous.CatalogVersionId != field.CatalogVersionId
            && previousPin is not null
            && (!string.Equals(previousPin.FieldType, pin.FieldType, StringComparison.Ordinal)
                || !string.Equals(previousPin.Unit, pin.Unit, StringComparison.Ordinal));
        if (typeChanged && !field.BindingReviewed)
        {
            return "The catalog binding needs review before publication.";
        }

        return null;
    }

    public static bool SameHistoricalPin(TemplateCheckField field, TemplateCheckField? previous) =>
        previous is not null
        && previous.CatalogFieldId == field.CatalogFieldId
        && previous.CatalogVersionId == field.CatalogVersionId;

    public static bool UnitAllowed(string? unitText, string? previousUnitText, IReadOnlySet<string> activeCodes)
    {
        if (string.IsNullOrEmpty(unitText))
        {
            return true;
        }

        if (previousUnitText is not null && string.Equals(unitText, previousUnitText, StringComparison.Ordinal))
        {
            return true;
        }

        if (!Engine.UnitTag.TryParse(unitText, out var tag) || tag is null)
        {
            return false;
        }

        foreach (var factor in tag.Factors)
        {
            if (TemplateCurrency.IsCurrency(factor.Code))
            {
                continue;
            }

            if (!activeCodes.Contains(factor.Code))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TypeMatches(string fieldType, string? kind) =>
        fieldType switch
        {
            "number" => kind == CalculationRules.Number,
            "yes_no" => kind == CalculationRules.Boolean,
            _ => false,
        };

    private static IReadOnlySet<string> Closure(string fieldId, IReadOnlyDictionary<string, TemplateCheckField> fields)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        Walk(fieldId, fields, result);
        return result;
    }

    private static void Walk(string fieldId, IReadOnlyDictionary<string, TemplateCheckField> fields, HashSet<string> result)
    {
        if (!result.Add(fieldId) || !fields.TryGetValue(fieldId, out var field) || field.Formula is null)
        {
            return;
        }

        foreach (Match match in References.Matches(field.Formula))
        {
            Walk(match.Groups[1].Value, fields, result);
        }
    }

    private static string Line(TemplateCheckField field, IReadOnlyDictionary<Guid, CatalogPinView>? pins)
    {
        CatalogPinView? pin = null;
        if (field.CatalogVersionId is Guid versionId && pins is not null)
        {
            pins.TryGetValue(versionId, out pin);
        }

        var line = string.Join(
            '\u001f',
            field.FieldId,
            field.Role,
            field.Kind ?? string.Empty,
            field.Unit ?? string.Empty,
            field.Formula ?? string.Empty,
            field.SensitivityClass ?? string.Empty,
            Decimal(field.ConstantNumber),
            Bool(field.ConstantBoolean),
            Decimal(field.DefaultNumber),
            Bool(field.DefaultBoolean),
            Decimal(field.PinnedNumber),
            field.InputDecimalPlaces?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            field.RoundingMode ?? string.Empty,
            field.RoundingDigits?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            field.ForCustomerPrice ? "1" : "0",
            field.CatalogFieldId?.ToString("D") ?? string.Empty,
            field.CatalogVersionId?.ToString("D") ?? string.Empty,
            pin?.FieldType ?? string.Empty,
            pin?.Unit ?? string.Empty,
            field.BindingReviewed ? "1" : "0",
            field.RateSourceKind ?? string.Empty,
            field.RateBasis ?? string.Empty);
        return field.ForEstimatedTotal ? line + "\u001festimated_total" : line;
    }

    private static string Decimal(decimal? value) =>
        value?.ToString("G29", CultureInfo.InvariantCulture) ?? string.Empty;

    private static string Bool(bool? value) =>
        value switch
        {
            true => "true",
            false => "false",
            _ => string.Empty,
        };
}
