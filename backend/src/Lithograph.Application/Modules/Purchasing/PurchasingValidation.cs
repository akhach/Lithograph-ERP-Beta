using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Purchasing;

namespace Lithograph.Application.Modules.Purchasing;

public static class PurchasingValidation
{
    public const string PurchaseSourceMessage = "A purchase-sourced price is recorded with its purchase. That link is not available yet.";

    public const string ValidityMessage = "The valid-to date cannot be earlier than the valid-from date.";

    public const string RangeMessage = "The quantity range end cannot be smaller than its start.";

    public const string SpecificationMessage = "Choose an item or enter a specification.";

    public static string CleanBasis(string? value) => CleanBasis(value, "priceBasis", "price basis");

    public static string CleanBasis(string? value, string field, string label)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > PurchasingRules.BasisMax || HasForbiddenControl(trimmed))
        {
            throw RequestException.Validation(field, $"Enter a {label} up to {PurchasingRules.BasisMax} characters.");
        }

        return trimmed;
    }

    public static string CleanName(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > PurchasingRules.NameMax || HasForbiddenControl(trimmed))
        {
            throw RequestException.Validation("name", $"Enter a name up to {PurchasingRules.NameMax} characters.");
        }

        return trimmed;
    }

    public static string? CleanOptional(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > PurchasingRules.TextMax || HasForbiddenControl(trimmed))
        {
            throw RequestException.Validation(field, $"Enter text up to {PurchasingRules.TextMax} characters.");
        }

        return trimmed;
    }

    public static string CleanSource(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            throw RequestException.Validation("source", "Choose a source.");
        }

        if (trimmed != PurchasingRules.QuotationSource)
        {
            throw RequestException.Validation("source", PurchaseSourceMessage);
        }

        return trimmed;
    }

    public static string CleanTax(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (!PurchasingRules.IsTax(trimmed))
        {
            throw RequestException.Validation("taxTreatment", "Choose included, excluded, or unknown.");
        }

        return trimmed;
    }

    public static string CleanCurrency(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (!PurchasingRules.IsCurrency(trimmed))
        {
            throw RequestException.Validation("currency", "Choose AMD, USD, EUR, RUB, GBP, or CNY.");
        }

        return trimmed;
    }

    public static string CleanKind(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (!PurchasingRules.IsKind(trimmed))
        {
            throw RequestException.Validation("kind", "Choose machine or labor.");
        }

        return trimmed;
    }

    public static decimal ParseAmount(string? text)
    {
        var trimmed = text?.Trim() ?? string.Empty;
        if (!decimal.TryParse(trimmed, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
            || !PurchasingRules.IsAmount(amount))
        {
            throw RequestException.Validation("amount", PurchasingRules.AmountMessage);
        }

        return amount;
    }

    public static decimal? ParseQuantity(string? text, string field)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (!decimal.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var quantity)
            || !PurchasingRules.IsQuantity(quantity))
        {
            throw RequestException.Validation(field, PurchasingRules.QuantityMessage);
        }

        return quantity;
    }

    public static DateOnly RequireDate(DateOnly? value, string field, string message)
    {
        if (value is null || value.Value == DateOnly.MinValue)
        {
            throw RequestException.Validation(field, message);
        }

        return value.Value;
    }

    public static void RequireValidity(DateOnly? from, DateOnly? to)
    {
        if (from is not null && to is not null && to.Value < from.Value)
        {
            throw RequestException.Validation("validTo", ValidityMessage);
        }
    }

    public static void RequireRange(decimal? from, decimal? to)
    {
        if (from is not null && to is not null && to.Value < from.Value)
        {
            throw RequestException.Validation("quantityTo", RangeMessage);
        }
    }

    public static string FormatAmount(decimal amount) => amount.ToString(CultureInfo.InvariantCulture);

    public static string? FormatQuantity(decimal? quantity) =>
        quantity?.ToString(CultureInfo.InvariantCulture);

    public static (string? Pattern, int Page, int PageSize) CleanPage(string? search, int page, int pageSize)
    {
        if (page < 1)
        {
            throw RequestException.Validation("page", "Page must be 1 or greater.");
        }

        if (pageSize is not (50 or 100))
        {
            throw RequestException.Validation("pageSize", "Choose a page size of 50 or 100.");
        }

        var term = search?.Trim();
        if (term is { Length: > PurchasingRules.NameMax })
        {
            throw RequestException.Validation("search", $"Enter a search up to {PurchasingRules.NameMax} characters.");
        }

        var pattern = string.IsNullOrEmpty(term)
            ? null
            : "%" + term.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
        return (pattern, page, pageSize);
    }

    private static bool HasForbiddenControl(string value) =>
        value.Any(character => char.IsControl(character) && character is not '\n' and not '\r');
}
