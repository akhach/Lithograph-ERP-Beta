using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Company;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;

namespace Lithograph.Application.Modules.Finance;

public static class AccountValidation
{
    public static bool CanView(Caller actor) => actor.Permissions.Contains(PermissionCatalog.ViewAccountsCode);

    public static bool CanManage(Caller actor) =>
        CanView(actor) && actor.Permissions.Contains(PermissionCatalog.ManageAccountsCode);

    public static bool CanNameEmployee(Caller actor) => actor.Permissions.Contains(PermissionCatalog.ViewEmployees.Code);

    public static AccountDraft Normalize(AccountInput input, DateOnly today)
    {
        var name = CleanName(input.Name);
        var kind = CleanKind(input.Kind);
        var currency = CleanCurrency(input.Currency);
        var openingAmount = ParseOpening(input.OpeningAmount);
        var openingOn = ParseDate(input.OpeningOn, today);
        var employeeId = input.ResponsibleEmployeeId is Guid id && id != Guid.Empty ? id : (Guid?)null;
        return new AccountDraft(name, kind, currency, openingAmount, openingOn, employeeId);
    }

    public static DateOnly Today(DateTimeOffset utcNow, string? timeZoneId)
    {
        var zoneId = string.IsNullOrWhiteSpace(timeZoneId) ? CompanyRules.DefaultTimeZone : timeZoneId;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, zone).DateTime);
    }

    public static string Fingerprint(AccountDraft draft)
    {
        return RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["name"] = draft.Name,
            ["kind"] = draft.Kind,
            ["currency"] = draft.Currency,
            ["openingAmount"] = FormatWhole(draft.OpeningAmount),
            ["openingOn"] = draft.OpeningOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["responsibleEmployeeId"] = draft.ResponsibleEmployeeId?.ToString("D"),
        });
    }

    public static IdempotencyScope Scope(Guid actorUserId, Guid idempotencyKey, AccountDraft draft) =>
        new(actorUserId, AccountRules.CreateCommand, idempotencyKey, Fingerprint(draft), IdempotencyRecord.Financial);

    public static string FormatWhole(decimal amount)
    {
        if (amount != decimal.Truncate(amount))
        {
            throw new InvalidOperationException("An account amount is a whole number of drams.");
        }

        return amount.ToString("0", CultureInfo.InvariantCulture);
    }

    private static string CleanName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw RequestException.Validation("name", AccountRules.NameMessage);
        }

        var trimmed = value.Trim();
        if (trimmed.Length > AccountRules.NameMax || trimmed.Any(char.IsControl))
        {
            throw RequestException.Validation("name", AccountRules.NameMessage);
        }

        return trimmed;
    }

    private static string CleanKind(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (!AccountRules.IsKind(trimmed))
        {
            throw RequestException.Validation("kind", AccountRules.KindMessage);
        }

        return trimmed;
    }

    private static string CleanCurrency(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (!string.Equals(trimmed, AccountRules.Amd, StringComparison.Ordinal))
        {
            throw RequestException.Validation("currency", AccountRules.CurrencyMessage);
        }

        return AccountRules.Amd;
    }

    private static decimal ParseOpening(string? text)
    {
        var trimmed = text?.Trim() ?? string.Empty;
        if (!IsCanonicalWhole(trimmed)
            || !decimal.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
            || !AccountRules.IsOpeningAmount(amount))
        {
            throw RequestException.Validation("openingAmount", AccountRules.OpeningAmountMessage);
        }

        return amount;
    }

    private static DateOnly ParseDate(string? text, DateOnly today)
    {
        var trimmed = text?.Trim() ?? string.Empty;
        if (!DateOnly.TryParseExact(trimmed, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            throw RequestException.Validation("openingOn", "Enter the opening date.");
        }

        if (date > today)
        {
            throw RequestException.Validation("openingOn", AccountRules.FutureDateMessage);
        }

        return date;
    }

    private static bool IsCanonicalWhole(string text) =>
        System.Text.RegularExpressions.Regex.IsMatch(text, @"^(?:0|[1-9]\d{0,11})$");
}

public sealed record AccountDraft(
    string Name,
    string Kind,
    string Currency,
    decimal OpeningAmount,
    DateOnly OpeningOn,
    Guid? ResponsibleEmployeeId);
