using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Application.Modules.Calculation.Engine;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Calculation;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Calculation;

public sealed partial class CalculationAdministration
{
    public async Task CheckDraftAsync(Caller actor, Guid templateId, TemplateDraftWrite request, CancellationToken cancellationToken = default)
    {
        RequireDesign(actor);
        _ = CleanName(request.Name);
        var expected = request.Token ?? throw RequestException.Validation("token", "Reload this template before saving.");
        var draft = await db.CalculatorTemplateVersions.AsNoTracking().SingleOrDefaultAsync(
            item => item.TemplateId == templateId && item.Status == CalculationRules.Draft,
            cancellationToken) ?? throw Conflict();
        if (draft.Token != expected)
        {
            throw Conflict();
        }

        var existing = await db.TemplateElements.AsNoTracking().Where(item => item.VersionId == draft.Id).ToListAsync(cancellationToken);
        var previous = await PublishedElementsAsync(templateId, cancellationToken);
        _ = await PrepareAsync(actor, request.Elements ?? [], existing, previous, cancellationToken);
    }

    public async Task<TemplateTestResponse> TestDraftAsync(
        Caller actor,
        Guid templateId,
        TemplateTestWrite request,
        CancellationToken cancellationToken = default)
    {
        RequireDesign(actor);
        var expected = request.Token ?? throw RequestException.Validation("token", "Reload this template before testing.");
        var draft = await db.CalculatorTemplateVersions.AsNoTracking().SingleOrDefaultAsync(
            item => item.TemplateId == templateId && item.Status == CalculationRules.Draft,
            cancellationToken) ?? throw Conflict();
        if (draft.Token != expected)
        {
            throw Conflict();
        }

        var elements = await db.TemplateElements.AsNoTracking()
            .Where(item => item.VersionId == draft.Id)
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.FieldId)
            .ToListAsync(cancellationToken);
        var releases = await db.ReleaseAuthorizations.AsNoTracking()
            .Where(item => item.VersionId == draft.Id)
            .ToListAsync(cancellationToken);
        var checks = CheckMap(elements);
        var pinIds = elements.Select(item => item.CatalogVersionId).Where(id => id is not null).Select(id => id!.Value).ToArray();
        var pins = await LoadPinsAsync(pinIds, cancellationToken);
        var authors = new Dictionary<Guid, bool>();
        var visible = new HashSet<string>(StringComparer.Ordinal);
        var knownRates = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in elements)
        {
            if (await ReleaseVisibleAsync(actor, element, checks, pins, releases, authors, cancellationToken))
            {
                visible.Add(element.FieldId);
            }

            if (element.Role == CalculationRules.RateValue && CanSee(actor, element))
            {
                knownRates.Add(element.FieldId);
            }
        }

        var supplied = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var input in request.Inputs ?? [])
        {
            var fieldId = Blank(input.FieldId) ?? throw RequestException.Validation("fieldId", "Choose a field.");
            if (!supplied.TryAdd(fieldId, input.Value))
            {
                throw RequestException.Validation("fieldId", "A field is listed more than once.");
            }

            var element = elements.SingleOrDefault(item => item.FieldId == fieldId)
                ?? throw RequestException.Validation("fieldId", "Choose a field from this draft.");
            if (element.Role != CalculationRules.Input)
            {
                throw RequestException.Validation(visible.Contains(element.FieldId) ? element.Key ?? "template" : "template", "You cannot replace this field.");
            }

            if (!visible.Contains(element.FieldId))
            {
                throw Restricted();
            }
        }

        var drafts = elements.Select(Copy).ToList();
        var compiled = CalculationEngine.Compile(drafts.Where(item => CalculationRules.IsValueRole(item.Role)).Select(ToEngine).ToList());
        if (compiled.Program is null)
        {
            throw new RequestException(
                ErrorCodes.ValidationFailed,
                "One or more fields are invalid.",
                StatusCodes.Status400BadRequest,
                ProjectErrors(actor, drafts, compiled.Errors));
        }

        if (TemplateCurrency.HasExchangeRate(compiled.Program))
        {
            throw RequestException.Validation("template", "A calculation cannot convert one currency into another.");
        }

        var inputs = new Dictionary<string, EngineInput>(StringComparer.Ordinal);
        foreach (var element in elements.Where(item => CalculationRules.IsValueRole(item.Role)))
        {
            if (element.Role == CalculationRules.Input)
            {
                if (supplied.TryGetValue(element.FieldId, out var sample) && HasText(sample))
                {
                    inputs[element.FieldId] = ParseSample(element, sample!);
                }
                else if (element.DefaultNumber is decimal defaultNumber)
                {
                    inputs[element.FieldId] = EngineInput.FromNumber(defaultNumber);
                }
                else if (element.DefaultBoolean is bool defaultBoolean)
                {
                    inputs[element.FieldId] = EngineInput.FromBoolean(defaultBoolean);
                }
            }
            else if (element.Role == CalculationRules.Constant)
            {
                if (element.ConstantNumber is decimal constantNumber)
                {
                    inputs[element.FieldId] = EngineInput.FromNumber(constantNumber);
                }
                else if (element.ConstantBoolean is bool constantBoolean)
                {
                    inputs[element.FieldId] = EngineInput.FromBoolean(constantBoolean);
                }
            }
            else if (element.Role == CalculationRules.RateValue && element.PinnedNumber is decimal pinned)
            {
                inputs[element.FieldId] = EngineInput.FromNumber(pinned);
            }
        }

        var evaluation = CalculationEngine.Evaluate(compiled.Program, inputs);
        var fields = new List<TemplateTestFieldResponse>();
        foreach (var element in elements.Where(item => CalculationRules.IsValueRole(item.Role) && visible.Contains(item.FieldId)))
        {
            if (!evaluation.States.TryGetValue(element.FieldId, out var state))
            {
                continue;
            }

            fields.Add(ProjectTestField(element, state, visible, knownRates));
        }

        return new TemplateTestResponse(true, draft.Id, draft.Token, CalculationEngine.Version, fields.ToArray());
    }

    private async Task<bool> ReleaseVisibleAsync(
        Caller actor,
        TemplateElement element,
        IReadOnlyDictionary<string, TemplateCheckField> checks,
        IReadOnlyDictionary<Guid, CatalogPinView> pins,
        IReadOnlyList<ReleaseAuthorization> releases,
        Dictionary<Guid, bool> authors,
        CancellationToken cancellationToken)
    {
        var requirements = TemplateIntegrity.Requirements(element.FieldId, checks);
        var release = releases.SingleOrDefault(item => item.FieldId == element.FieldId);
        var current = false;
        if (release is not null
            && string.Equals(release.ConfigurationHash, TemplateIntegrity.Fingerprint(element.FieldId, checks, pins, EngineVersion.Major), StringComparison.Ordinal))
        {
            if (!authors.TryGetValue(release.AuthorizedByUserId, out current))
            {
                current = await directors.IsActiveDirectorAsync(release.AuthorizedByUserId, cancellationToken);
                authors[release.AuthorizedByUserId] = current;
            }
        }

        var required = current
            ? new SortedSet<string>(StringComparer.Ordinal) { CalculationRules.SellingPrice }
            : requirements;
        foreach (var requirement in required)
        {
            var code = PermissionCatalog.ViewPermissionFor(requirement);
            if (code is null || !actor.Permissions.Contains(code))
            {
                return false;
            }
        }

        return true;
    }

    private static EngineInput ParseSample(TemplateElement element, string text)
    {
        var value = text.Trim();
        var key = element.Key ?? "template";
        if (element.Kind == CalculationRules.Boolean)
        {
            if (value is not "true" and not "false")
            {
                throw RequestException.Validation(key, "Enter yes or no.");
            }

            return EngineInput.FromBoolean(value == "true");
        }

        if (!TryDecimal(value, out var parsed))
        {
            throw RequestException.Validation(key, "Enter a number with at most 8 decimal places.");
        }

        return EngineInput.FromNumber(parsed);
    }

    private static TemplateTestFieldResponse ProjectTestField(
        TemplateElement element,
        FieldState state,
        IReadOnlySet<string> visibleIds,
        IReadOnlySet<string> knownRateIds)
    {
        var projected = CalculationEngine.Project(state, visibleIds, knownRateIds);
        return projected switch
        {
            ProjectedState.Unavailable => TestField(element, "unavailable", null, EngineCodes.CalculationUnavailable, EngineMessages.Unavailable),
            ProjectedState.AwaitingPriceSelection => TestField(element, "awaiting_price", null, EngineCodes.AwaitingPriceSelection, EngineMessages.AwaitingPriceSelection),
            ProjectedState.Shown shown => shown.State switch
            {
                FieldState.Value value => TestField(element, "value", TestValue(value.Content), null, null),
                FieldState.Missing => TestField(element, "missing", null, null, EngineMessages.Missing),
                FieldState.Error error => TestField(element, "error", null, error.Code, error.Message),
                _ => TestField(element, "unavailable", null, EngineCodes.CalculationUnavailable, EngineMessages.Unavailable),
            },
            _ => TestField(element, "unavailable", null, EngineCodes.CalculationUnavailable, EngineMessages.Unavailable),
        };
    }

    private static string? TestValue(EngineValue value) => value switch
    {
        EngineValue.Number number => FormatDecimal(number.Amount),
        EngineValue.Boolean boolean => boolean.Value ? "true" : "false",
        _ => null,
    };

    private static TemplateTestFieldResponse TestField(TemplateElement element, string state, string? value, string? code, string? message) =>
        new(element.FieldId, element.Key, element.Label, element.Role, state, value, element.Unit, code, message);
}
