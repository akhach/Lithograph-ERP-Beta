using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Purchasing;

namespace Lithograph.Application.Modules.Reporting;

public static class PilotFilters
{
    private static readonly string[] Supported = ["projectId", "orderId", "supplierId", "purchasedFrom", "purchasedTo"];

    public static PilotDefinition Define(PilotSettings settings)
    {
        if (settings is null || string.IsNullOrWhiteSpace(settings.Title) || settings.Title.Length > 200)
            throw RequestException.Validation("title", "Provide a title of at most 200 characters.");
        if (settings.Constraints is null || settings.EnabledInputs is null || settings.ReplaceableDefaults is null ||
            settings.EnabledInputs.Except(Supported).Any() || settings.EnabledInputs.Distinct().Count() != settings.EnabledInputs.Length ||
            settings.Constraints.Keys.Except(Supported).Any() || settings.ReplaceableDefaults.Keys.Except(settings.EnabledInputs).Any())
            throw RequestException.Validation("settings", "Use supported filters and place defaults only on enabled inputs.");

        // Validate even values that would otherwise be hidden by a narrower bound.
        _ = Resolve(settings, new Dictionary<string, string?[]>());
        return new(PilotLayout.AllocatedCosts, settings with { Title = settings.Title.Trim() });
    }

    public static AllocatedPurchaseCostFilter Resolve(PilotSettings settings, IReadOnlyDictionary<string, string?[]> inputs)
    {
        var runtime = new Dictionary<string, string>(settings.ReplaceableDefaults);
        int page = 1, size = 50;
        foreach (var (name, values) in inputs)
        {
            if (values.Length != 1)
                throw RequestException.Validation("query", "Supply each runtime input once.");
            if (name is "page" or "pageSize")
            {
                if (!int.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                    throw RequestException.Validation(name, "Use a positive integer.");
                if (name == "page") page = number; else size = number;
                continue;
            }
            if (!settings.EnabledInputs.Contains(name))
                throw RequestException.Validation("query", "This input is not enabled.");
            if (string.IsNullOrEmpty(values[0])) runtime.Remove(name);
            else runtime[name] = values[0]!;
        }

        Guid? Id(string key)
        {
            var saved = ParseId(settings.Constraints, key);
            var supplied = ParseId(runtime, key);
            if (saved.HasValue && supplied.HasValue && saved != supplied)
                throw RequestException.Validation(key, "The value conflicts with a saved constraint.");
            return saved ?? supplied;
        }

        var lower = Later(ParseDate(settings.Constraints, "purchasedFrom"), ParseDate(runtime, "purchasedFrom"));
        var upper = Earlier(ParseDate(settings.Constraints, "purchasedTo"), ParseDate(runtime, "purchasedTo"));
        if (lower > upper) throw RequestException.Validation("purchasedTo", "The intersected date range is inverted.");
        return new(Id("projectId"), Id("orderId"), Id("supplierId"), lower, upper, page, size);
    }

    private static Guid? ParseId(Dictionary<string, string> values, string key) =>
        !values.TryGetValue(key, out var value) ? null : Guid.TryParseExact(value, "D", out var id) ? id :
            throw RequestException.Validation(key, "Use a UUID.");

    private static DateOnly? ParseDate(Dictionary<string, string> values, string key) =>
        !values.TryGetValue(key, out var value) ? null :
            DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date :
            throw RequestException.Validation(key, "Use YYYY-MM-DD.");

    private static DateOnly? Later(DateOnly? a, DateOnly? b) => a > b ? a : b ?? a;
    private static DateOnly? Earlier(DateOnly? a, DateOnly? b) => a < b ? a : b ?? a;
}
