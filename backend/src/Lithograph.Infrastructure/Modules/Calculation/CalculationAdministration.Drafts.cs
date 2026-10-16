using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Application.Modules.Calculation.Engine;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Calculation;
using Microsoft.AspNetCore.Http;

namespace Lithograph.Infrastructure.Modules.Calculation;

public sealed partial class CalculationAdministration
{
    private static List<DraftElement> Merge(Caller actor, TemplateElementWrite[] requested, List<TemplateElement> existing)
    {
        var stored = existing.ToDictionary(item => item.FieldId, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var merged = new List<DraftElement>();
        foreach (var request in requested)
        {
            var fieldId = Blank(request.FieldId);
            if (fieldId is null)
            {
                var created = FromRequest(request, NewFieldId());
                if (!CanSee(actor, created))
                {
                    throw Restricted();
                }

                merged.Add(created);
                continue;
            }

            if (!seen.Add(fieldId))
            {
                throw RequestException.Validation("fieldId", "A field is listed more than once.");
            }

            if (!stored.TryGetValue(fieldId, out var current))
            {
                throw RequestException.Validation("fieldId", "The server assigns field ids.");
            }

            if (!CanSee(actor, current))
            {
                merged.Add(KeepRestricted(request, current));
                continue;
            }

            merged.Add(FromRequest(request, fieldId));
        }

        foreach (var current in existing)
        {
            if (!seen.Contains(current.FieldId) && !CanSee(actor, current))
            {
                merged.Add(Copy(current));
            }
        }

        ResolveParents(merged);
        return merged;
    }

    private static DraftElement KeepRestricted(TemplateElementWrite request, TemplateElement stored)
    {
        if (Differs(request.Role, stored.Role)
            || Differs(request.Kind, stored.Kind)
            || Differs(request.Unit, stored.Unit)
            || Differs(request.SensitivityClass, stored.SensitivityClass)
            || Differs(request.RoundingMode, stored.RoundingMode)
            || request.RoundingDigits != stored.RoundingDigits
            || request.ForCustomerPrice != stored.ForCustomerPrice
            || request.ForEstimatedTotal != stored.ForEstimatedTotal
            || request.CatalogFieldId != stored.CatalogFieldId
            || request.CatalogVersionId != stored.CatalogVersionId
            || request.BindingReviewed != stored.BindingReviewed
            || Differs(request.RateSourceKind, stored.RateSourceKind)
            || Differs(request.RateBasis, stored.RateBasis)
            || Differs(request.ParentFieldId, stored.ParentFieldId)
            || request.InputDecimalPlaces != stored.InputDecimalPlaces
            || HasText(request.ConstantValue)
            || HasText(request.DefaultValue)
            || HasText(request.PinnedValue))
        {
            throw Restricted();
        }

        var copy = Copy(stored);
        copy.Label = CleanLabel(request.Label);
        var key = Blank(request.Key);
        if (key is not null)
        {
            copy.Key = key;
        }

        copy.SortOrder = request.SortOrder;
        if (stored.Role == CalculationRules.Calculated && request.Formula is not null)
        {
            copy.Formula = request.Formula.Trim();
        }

        return copy;
    }

    private static void ResolveParents(List<DraftElement> elements)
    {
        var permanentIds = new HashSet<string>(elements.Select(element => element.FieldId), StringComparer.Ordinal);
        var localIds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var element in elements)
        {
            if (element.LocalId is null || permanentIds.Contains(element.LocalId))
            {
                continue;
            }

            if (!localIds.TryAdd(element.LocalId, element.FieldId))
            {
                throw RequestException.Validation("localId", "A field is listed more than once.");
            }
        }

        var byKey = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var element in elements)
        {
            if (element.Key is not null)
            {
                if (!byKey.TryAdd(element.Key, element.FieldId))
                {
                    throw RequestException.Validation("key", "A field key is used more than once.");
                }
            }
        }

        foreach (var element in elements)
        {
            if (element.ParentFieldId is not null
                && !permanentIds.Contains(element.ParentFieldId)
                && localIds.TryGetValue(element.ParentFieldId, out var mapped))
            {
                element.ParentFieldId = mapped;
                continue;
            }

            if (element.ParentFieldId is null && element.ParentKey is not null)
            {
                if (!byKey.TryGetValue(element.ParentKey, out var parentId))
                {
                    throw RequestException.Validation("parentKey", "Choose a table for this column.");
                }

                element.ParentFieldId = parentId;
            }
        }
    }

    private static void ValidateShape(List<DraftElement> elements)
    {
        var problems = new Problems();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var byId = elements.ToDictionary(item => item.FieldId, StringComparer.Ordinal);
        foreach (var element in elements)
        {
            var key = element.Key ?? "template";
            if (!ids.Add(element.FieldId))
            {
                problems.Add("fieldId", "A field is listed more than once.");
            }

            if (!CalculationRules.IsValueRole(element.Role) && !CalculationRules.IsLayoutRole(element.Role))
            {
                problems.Add(key, "Choose a field role.");
                continue;
            }

            if (element.Label.Length is 0 or > CalculationRules.LabelMax)
            {
                problems.Add(key, "Enter a label of at most 200 characters.");
            }

            if (element.Key is not null)
            {
                if (!TemplateIntegrity.IsDesignerKey(element.Key) || !keys.Add(element.Key))
                {
                    problems.Add(key, "Enter a field key that is not a function name.");
                }
            }
            else if (CalculationRules.IsValueRole(element.Role))
            {
                problems.Add("key", "Enter a field key.");
            }

            if (CalculationRules.IsLayoutRole(element.Role))
            {
                RejectValueSettings(problems, key, element);
                if (element.Role == CalculationRules.TableColumn && !IsTable(byId, element.ParentFieldId))
                {
                    problems.Add(key, "Choose a table for this column.");
                }

                continue;
            }

            if (element.Kind is not CalculationRules.Number and not CalculationRules.Boolean)
            {
                problems.Add(key, "Choose a number or a yes or no value.");
            }

            if (element.SensitivityClass is not null
                && element.SensitivityClass is not CalculationRules.SellingPrice
                and not CalculationRules.EstimatedCost
                and not CalculationRules.SupplierPrice)
            {
                problems.Add(key, "Choose a sensitivity class.");
            }

            if (element.Kind == CalculationRules.Boolean && element.Unit is not null)
            {
                problems.Add(key, "A yes or no field has no unit.");
            }

            if (element.Unit is not null && !UnitTag.TryParse(element.Unit, out _))
            {
                problems.Add(key, "Enter a valid unit.");
            }

            ValidateRounding(problems, key, element);
            switch (element.Role)
            {
                case CalculationRules.Input:
                    ValidateInput(problems, key, element);
                    break;
                case CalculationRules.Constant:
                    ValidateConstant(problems, key, element);
                    break;
                case CalculationRules.Calculated:
                    if (string.IsNullOrWhiteSpace(element.Formula))
                    {
                        problems.Add(key, "Enter a formula.");
                    }

                    RejectUnless(problems, key, element.ConstantNumber is null && element.ConstantBoolean is null && element.DefaultNumber is null && element.DefaultBoolean is null && element.PinnedNumber is null && element.CatalogFieldId is null && element.RateSourceKind is null, "A calculated field does not store a separate value.");
                    break;
                case CalculationRules.CatalogValue:
                    if (element.CatalogFieldId is null || element.CatalogVersionId is null)
                    {
                        problems.Add(key, "Choose a catalog field version.");
                    }

                    RejectUnless(problems, key, element.Formula is null && element.ConstantNumber is null && element.RateSourceKind is null, "A catalog value does not have a formula.");
                    break;
                case CalculationRules.RateValue:
                    if (element.Kind != CalculationRules.Number)
                    {
                        problems.Add(key, "A rate is a number.");
                    }

                    if (element.RateSourceKind is not CalculationRules.SupplierQuotation and not CalculationRules.InternalRate and not CalculationRules.PurchasePrice)
                    {
                        problems.Add(key, "Choose a supplier quotation, a purchase price, or an internal rate.");
                    }

                    if (element.RateBasis is not CalculationRules.UnitBasis and not CalculationRules.BatchBasis)
                    {
                        problems.Add(key, "Choose a unit rate or a batch rate.");
                    }

                    RejectUnless(problems, key, element.Formula is null && element.CatalogFieldId is null && element.ConstantNumber is null, "A rate slot does not have a formula.");
                    break;
            }

            var total = TemplateIntegrity.EstimatedTotalIssue(element.ToCheck());
            if (total is not null)
            {
                problems.Add(key, total);
            }
        }

        var designated = elements.Where(item => item.ForEstimatedTotal).ToArray();
        if (designated.Length > 1)
        {
            foreach (var element in designated)
            {
                problems.Add(element.Key ?? "template", TemplateIntegrity.MultipleEstimatedTotalMessage);
            }
        }

        problems.ThrowIfAny();
    }

    private static void ValidateInput(Problems problems, string key, DraftElement element)
    {
        RejectUnless(problems, key, element.Formula is null && element.ConstantNumber is null && element.ConstantBoolean is null && element.PinnedNumber is null && element.CatalogFieldId is null && element.RateSourceKind is null && element.RoundingMode is null, "An input does not have a formula.");
        if (element.Kind == CalculationRules.Number)
        {
            if (element.InputDecimalPlaces is not int places || places is < 0 or > 8)
            {
                problems.Add(key, "Enter the number of decimal places, from 0 through 8.");
            }
            else if (element.DefaultNumber is decimal number && Scale(number) > element.InputDecimalPlaces)
            {
                problems.Add(key, "The default has more decimal places than this input allows.");
            }
        }
        else if (element.InputDecimalPlaces is not null || element.DefaultNumber is not null)
        {
            problems.Add(key, "A yes or no input has no decimal places.");
        }
    }

    private static void ValidateConstant(Problems problems, string key, DraftElement element)
    {
        RejectUnless(
            problems,
            key,
            element.Formula is null && element.DefaultNumber is null && element.DefaultBoolean is null && element.PinnedNumber is null && element.CatalogFieldId is null && element.RateSourceKind is null && element.InputDecimalPlaces is null && element.RoundingMode is null,
            "A constant stores one value.");
        if (element.Kind == CalculationRules.Number && element.ConstantNumber is null)
        {
            problems.Add(key, "Enter a constant value.");
        }

        if (element.Kind == CalculationRules.Boolean && element.ConstantBoolean is null)
        {
            problems.Add(key, "Enter a yes or no constant.");
        }
    }

    private static void ValidateRounding(Problems problems, string key, DraftElement element)
    {
        var hasMode = element.RoundingMode is not null;
        var hasDigits = element.RoundingDigits is not null;
        if (!hasMode && !hasDigits)
        {
            return;
        }

        if (element.Role != CalculationRules.Calculated || !hasMode || !hasDigits)
        {
            problems.Add(key, "Enter both a rounding mode and a number of digits.");
            return;
        }

        if (element.RoundingMode is not CalculationRules.MidpointAwayFromZero
            and not CalculationRules.AwayFromZero
            and not CalculationRules.TowardZero)
        {
            problems.Add(key, "Choose a rounding mode.");
        }

        if (element.RoundingDigits is < -28 or > 28)
        {
            problems.Add(key, "Enter rounding digits from -28 through 28.");
        }
    }

    private static void RejectValueSettings(Problems problems, string key, DraftElement element)
    {
        if (element.Kind is not null || element.Unit is not null || element.Formula is not null || element.SensitivityClass is not null
            || element.ConstantNumber is not null || element.DefaultNumber is not null || element.PinnedNumber is not null
            || element.ForCustomerPrice || element.ForEstimatedTotal || element.CatalogFieldId is not null || element.RateSourceKind is not null)
        {
            problems.Add(key, "A layout element is not a calculated value.");
        }
    }

    private static CalculationField ToEngine(DraftElement element)
    {
        var places = element.Role switch
        {
            CalculationRules.Input => element.InputDecimalPlaces,
            CalculationRules.Calculated => null,
            _ => element.Kind == CalculationRules.Number ? 8 : null,
        };
        FinalRounding? rounding = null;
        if (element.Role == CalculationRules.Calculated && element.RoundingMode is not null && element.RoundingDigits is int digits)
        {
            rounding = new FinalRounding(ToMode(element.RoundingMode), digits);
        }

        return new CalculationField
        {
            Id = element.FieldId,
            Key = element.Key,
            Role = element.Role == CalculationRules.Calculated ? FieldRole.Calculated : FieldRole.Input,
            Kind = element.Kind == CalculationRules.Boolean ? ValueKind.Boolean : ValueKind.Number,
            Unit = element.Kind == CalculationRules.Boolean ? null : EngineUnit(element.Unit),
            Formula = element.Role == CalculationRules.Calculated ? element.Formula : null,
            InputDecimalPlaces = places,
            FinalRounding = rounding,
            IsRateInput = element.Role == CalculationRules.RateValue,
        };
    }

    private static UnitTag EngineUnit(string? unit) =>
        string.IsNullOrEmpty(unit) ? UnitTag.Dimensionless : UnitTag.Parse(unit);

    private static RoundingMode ToMode(string mode) => mode switch
    {
        CalculationRules.MidpointAwayFromZero => RoundingMode.MidpointAwayFromZero,
        CalculationRules.AwayFromZero => RoundingMode.AwayFromZero,
        _ => RoundingMode.TowardZero,
    };

    private static DraftElement FromRequest(TemplateElementWrite request, string fieldId)
    {
        var kind = Blank(request.Kind);
        ParseValue(request.ConstantValue, kind, out var constantNumber, out var constantBoolean);
        ParseValue(request.DefaultValue, kind, out var defaultNumber, out var defaultBoolean);
        ParseValue(request.PinnedValue, CalculationRules.Number, out var pinnedNumber, out _);
        return new DraftElement
        {
            FieldId = fieldId,
            Key = Blank(request.Key),
            Label = CleanLabel(request.Label),
            Role = Blank(request.Role) ?? string.Empty,
            Kind = kind,
            Unit = Blank(request.Unit),
            Formula = Blank(request.Formula),
            InputDecimalPlaces = request.InputDecimalPlaces,
            ConstantNumber = constantNumber,
            ConstantBoolean = constantBoolean,
            DefaultNumber = defaultNumber,
            DefaultBoolean = defaultBoolean,
            PinnedNumber = pinnedNumber,
            SensitivityClass = Blank(request.SensitivityClass),
            RoundingMode = Blank(request.RoundingMode),
            RoundingDigits = request.RoundingDigits,
            ForCustomerPrice = request.ForCustomerPrice,
            ForEstimatedTotal = request.ForEstimatedTotal,
            CatalogFieldId = request.CatalogFieldId,
            CatalogVersionId = request.CatalogVersionId,
            BindingReviewed = request.BindingReviewed,
            RateSourceKind = Blank(request.RateSourceKind),
            RateBasis = Blank(request.RateBasis),
            ParentFieldId = Blank(request.ParentFieldId),
            ParentKey = Blank(request.ParentKey),
            LocalId = Blank(request.LocalId),
            SortOrder = request.SortOrder,
        };
    }

    private static void ParseValue(string? text, string? kind, out decimal? number, out bool? boolean)
    {
        number = null;
        boolean = null;
        if (!HasText(text))
        {
            return;
        }

        var value = text!.Trim();
        if (kind == CalculationRules.Boolean)
        {
            if (value is not "true" and not "false")
            {
                throw RequestException.Validation("value", "Enter yes or no.");
            }

            boolean = value == "true";
            return;
        }

        if (!TryDecimal(value, out var parsed) || Scale(parsed) > 8)
        {
            throw RequestException.Validation("value", "Enter a number with at most 8 decimal places.");
        }

        number = parsed;
    }

    private static bool TryDecimal(string text, out decimal value)
    {
        value = 0;
        if (text.Contains('e') || text.Contains('E') || text.Contains(','))
        {
            return false;
        }

        var digits = text.TrimStart('-', '+').Replace(".", "", StringComparison.Ordinal).TrimStart('0');
        if (digits.Length > 28)
        {
            return false;
        }

        return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
    }

    private static int Scale(decimal value) => (decimal.GetBits(value)[3] >> 16) & 0xFF;

    private static IReadOnlyDictionary<string, string[]> ProjectErrors(Caller actor, List<DraftElement> elements, IReadOnlyList<CompileError> errors)
    {
        var problems = new Problems();
        foreach (var error in errors)
        {
            var element = elements.SingleOrDefault(item => item.FieldId == error.FieldId);
            if (element is null || !CanSee(actor, element))
            {
                problems.Add("template", EngineMessages.Unavailable);
                continue;
            }

            problems.Add(element.Key ?? "template", EngineMessages.For(error.Code));
        }

        return problems.Items;
    }

    private static string ErrorKey(Caller actor, TemplateElement element) =>
        CanSee(actor, element) ? element.Key ?? "template" : "template";

    private static string ErrorKey(Caller actor, DraftElement element) =>
        CanSee(actor, element) ? element.Key ?? "template" : "template";

    private static bool CanSee(Caller actor, TemplateElement element) =>
        CanSee(actor, element.Role, element.SensitivityClass, element.RateSourceKind);

    private static bool CanSee(Caller actor, DraftElement element) =>
        CanSee(actor, element.Role, element.SensitivityClass, element.RateSourceKind);

    private static bool CanSee(Caller actor, string? role, string? sensitivity, string? rateSourceKind)
    {
        foreach (var requirement in TemplateIntegrity.EffectiveClasses(role, sensitivity, rateSourceKind))
        {
            var code = PermissionCatalog.ViewPermissionFor(requirement);
            if (code is null || !actor.Permissions.Contains(code))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsTable(IReadOnlyDictionary<string, DraftElement> elements, string? parentId) =>
        parentId is not null && elements.TryGetValue(parentId, out var parent) && parent.Role == CalculationRules.Table;

    private static bool Differs(string? requested, string? stored) =>
        !string.Equals(Blank(requested) ?? string.Empty, stored ?? string.Empty, StringComparison.Ordinal);

    private static bool HasText(string? text) => !string.IsNullOrWhiteSpace(text);

    private static string? Blank(string? text)
    {
        var trimmed = text?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static string CleanName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > CalculationRules.NameMax)
        {
            throw RequestException.Validation("name", "Enter a template name of at most 200 characters.");
        }

        return trimmed;
    }

    private static string CleanLabel(string? label)
    {
        var trimmed = label?.Trim() ?? string.Empty;
        return trimmed;
    }

    private static string CleanUnitCode(string? code)
    {
        var trimmed = code?.Trim() ?? string.Empty;
        if (!UnitTag.TryParse(trimmed, out var tag)
            || tag is null
            || tag.Factors.Count != 1
            || tag.Factors[0].Exponent != 1
            || !string.Equals(tag.Factors[0].Code, trimmed, StringComparison.Ordinal)
            || TemplateCurrency.IsCurrency(trimmed))
        {
            throw RequestException.Validation("code", "Enter a unit code. Currency codes are not unit codes.");
        }

        return trimmed;
    }

    private static string CleanUnitLabel(string? label)
    {
        var trimmed = label?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > CalculationRules.UnitLabelMax)
        {
            throw RequestException.Validation("label", "Enter a unit label of at most 80 characters.");
        }

        return trimmed;
    }

    private static string FormatDecimal(decimal value)
    {
        var scale = (decimal.GetBits(value)[3] >> 16) & 0xFF;
        return value.ToString("F" + scale.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    private static string? Format(decimal? number, bool? boolean)
    {
        if (boolean is bool value)
        {
            return value ? "true" : "false";
        }

        return number is decimal amount ? FormatDecimal(amount) : null;
    }

    private static void RejectUnless(Problems problems, string key, bool condition, string message)
    {
        if (!condition)
        {
            problems.Add(key, message);
        }
    }

    private static RequestException Restricted() =>
        new(ErrorCodes.Forbidden, "You cannot change a restricted value.", StatusCodes.Status403Forbidden);

    private static string NewFieldId() => "f" + Guid.CreateVersion7().ToString("N");

    private static DraftElement Copy(TemplateElement element) =>
        new()
        {
            FieldId = element.FieldId,
            Key = element.Key,
            Label = element.Label,
            Role = element.Role,
            Kind = element.Kind,
            Unit = element.Unit,
            Formula = element.Formula,
            InputDecimalPlaces = element.InputDecimalPlaces,
            ConstantNumber = element.ConstantNumber,
            ConstantBoolean = element.ConstantBoolean,
            DefaultNumber = element.DefaultNumber,
            DefaultBoolean = element.DefaultBoolean,
            PinnedNumber = element.PinnedNumber,
            SensitivityClass = element.SensitivityClass,
            RoundingMode = element.RoundingMode,
            RoundingDigits = element.RoundingDigits,
            ForCustomerPrice = element.ForCustomerPrice,
            ForEstimatedTotal = element.ForEstimatedTotal,
            CatalogFieldId = element.CatalogFieldId,
            CatalogVersionId = element.CatalogVersionId,
            BindingReviewed = element.BindingReviewed,
            RateSourceKind = element.RateSourceKind,
            RateBasis = element.RateBasis,
            ParentFieldId = element.ParentFieldId,
            SortOrder = element.SortOrder,
        };

    private sealed class DraftElement
    {
        public string FieldId { get; set; } = string.Empty;

        public string? Key { get; set; }

        public string Label { get; set; } = string.Empty;

        public string Role { get; set; } = string.Empty;

        public string? Kind { get; set; }

        public string? Unit { get; set; }

        public string? Formula { get; set; }

        public int? InputDecimalPlaces { get; set; }

        public decimal? ConstantNumber { get; set; }

        public bool? ConstantBoolean { get; set; }

        public decimal? DefaultNumber { get; set; }

        public bool? DefaultBoolean { get; set; }

        public decimal? PinnedNumber { get; set; }

        public string? SensitivityClass { get; set; }

        public string? RoundingMode { get; set; }

        public int? RoundingDigits { get; set; }

        public bool ForCustomerPrice { get; set; }

        public bool ForEstimatedTotal { get; set; }

        public Guid? CatalogFieldId { get; set; }

        public Guid? CatalogVersionId { get; set; }

        public bool BindingReviewed { get; set; }

        public string? RateSourceKind { get; set; }

        public string? RateBasis { get; set; }

        public string? ParentFieldId { get; set; }

        public string? ParentKey { get; set; }

        public string? LocalId { get; set; }

        public int SortOrder { get; set; }

        public TemplateCheckField ToCheck() =>
            new(
                FieldId,
                Key,
                Role,
                Kind,
                Unit,
                Formula,
                SensitivityClass,
                ConstantNumber,
                ConstantBoolean,
                DefaultNumber,
                DefaultBoolean,
                PinnedNumber,
                InputDecimalPlaces,
                RoundingMode,
                RoundingDigits,
                ForCustomerPrice,
                CatalogFieldId,
                CatalogVersionId,
                BindingReviewed,
                RateSourceKind,
                RateBasis,
                ForEstimatedTotal);
    }

    private sealed class Problems
    {
        private readonly Dictionary<string, List<string>> _items = new(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, string[]> Items =>
            _items.ToDictionary(item => item.Key, item => item.Value.Distinct().ToArray(), StringComparer.Ordinal);

        public void Add(string field, string message)
        {
            if (!_items.TryGetValue(field, out var messages))
            {
                messages = [];
                _items[field] = messages;
            }

            messages.Add(message);
        }

        public void ThrowIfAny()
        {
            if (_items.Count == 0)
            {
                return;
            }

            throw new RequestException(ErrorCodes.ValidationFailed, "One or more fields are invalid.", StatusCodes.Status400BadRequest, Items);
        }
    }
}

internal static class CalculationElementMapping
{
    public static TemplateCheckField ToCheck(this TemplateElement element) =>
        new(
            element.FieldId,
            element.Key,
            element.Role,
            element.Kind,
            element.Unit,
            element.Formula,
            element.SensitivityClass,
            element.ConstantNumber,
            element.ConstantBoolean,
            element.DefaultNumber,
            element.DefaultBoolean,
            element.PinnedNumber,
            element.InputDecimalPlaces,
            element.RoundingMode,
            element.RoundingDigits,
            element.ForCustomerPrice,
            element.CatalogFieldId,
            element.CatalogVersionId,
            element.BindingReviewed,
            element.RateSourceKind,
            element.RateBasis,
            element.ForEstimatedTotal);
}
