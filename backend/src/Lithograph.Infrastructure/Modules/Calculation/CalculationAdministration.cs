using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Application.Modules.Calculation.Engine;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Calculation;
using Lithograph.Domain.Modules.Catalog;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Calculation;

public sealed partial class CalculationAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    IDirectorMembership directors) : ICalculationAdministration
{
    public async Task<TemplateSummaryResponse[]> ListTemplatesAsync(Caller actor, CancellationToken cancellationToken = default)
    {
        RequireReader(actor);
        var templates = await db.CalculatorTemplates.AsNoTracking()
            .OrderBy(template => template.Name)
            .ThenBy(template => template.Id)
            .ToListAsync(cancellationToken);
        var versions = await db.CalculatorTemplateVersions.AsNoTracking()
            .Where(version => version.Status == CalculationRules.Draft || version.Status == CalculationRules.Published)
            .ToListAsync(cancellationToken);
        return templates.Select(template =>
        {
            var draft = versions.SingleOrDefault(version => version.TemplateId == template.Id && version.Status == CalculationRules.Draft);
            var published = versions.SingleOrDefault(version => version.TemplateId == template.Id && version.Status == CalculationRules.Published);
            return new TemplateSummaryResponse(template.Id, template.Name, draft?.Token, draft?.Id, published?.Id);
        }).ToArray();
    }

    public async Task<TemplateDetailResponse> GetTemplateAsync(
        Caller actor,
        Guid templateId,
        Guid? versionId,
        CancellationToken cancellationToken = default)
    {
        RequireReader(actor);
        var template = await db.CalculatorTemplates.AsNoTracking().SingleOrDefaultAsync(item => item.Id == templateId, cancellationToken)
            ?? throw NotFound();
        var version = versionId is Guid requested
            ? await db.CalculatorTemplateVersions.AsNoTracking().SingleOrDefaultAsync(item => item.Id == requested && item.TemplateId == templateId, cancellationToken)
                ?? throw NotFound()
            : await CurrentVersionAsync(templateId, cancellationToken) ?? throw NotFound();
        return await ReadDetailAsync(actor, template, version, cancellationToken);
    }

    public Task<TemplateDetailResponse> CreateTemplateAsync(Caller actor, TemplateDraftWrite request, CancellationToken cancellationToken = default)
    {
        RequireDesign(actor);
        var name = CleanName(request.Name);
        return runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(CatalogAdvisoryLocks.Categories, token);
            await context.AcquireAsync(CalculationAdvisoryLocks.Units, token);
            var merged = await PrepareAsync(actor, request.Elements ?? [], null, null, token);
            var template = new CalculatorTemplate
            {
                Id = Guid.CreateVersion7(),
                Name = name,
                CreatedAt = context.UtcNow,
                UpdatedAt = context.UtcNow,
            };
            var version = NewVersion(template.Id, 1, actor.UserId, context.UtcNow);
            db.CalculatorTemplates.Add(template);
            db.CalculatorTemplateVersions.Add(version);
            AddElements(version.Id, merged);
            await context.FlushAsync(ModuleNames.Calculation, token);
            return await ReadDetailAsync(actor, template, version, token);
        }, cancellationToken);
    }

    public Task<TemplateDetailResponse> SaveDraftAsync(
        Caller actor,
        Guid templateId,
        TemplateDraftWrite request,
        CancellationToken cancellationToken = default)
    {
        RequireDesign(actor);
        var name = CleanName(request.Name);
        var expected = request.Token ?? throw RequestException.Validation("token", "Reload this template before saving.");
        return runner.RunAsync(async (context, token) =>
        {
            await LockTemplateAsync(context, templateId, token);
            var template = await db.CalculatorTemplates.SingleOrDefaultAsync(item => item.Id == templateId, token) ?? throw NotFound();
            var draft = await DraftAsync(templateId, token) ?? throw Conflict();
            if (draft.Token != expected)
            {
                throw Conflict();
            }

            var existing = await db.TemplateElements.Where(item => item.VersionId == draft.Id).ToListAsync(token);
            var previous = await PublishedElementsAsync(templateId, token);
            var merged = await PrepareAsync(actor, request.Elements ?? [], existing, previous, token);
            db.TemplateElements.RemoveRange(existing);
            AddElements(draft.Id, merged);
            draft.Token += 1;
            draft.EngineMajor = EngineVersion.Major;
            draft.EngineMinor = EngineVersion.Minor;
            template.Name = name;
            template.UpdatedAt = context.UtcNow;
            await context.FlushAsync(ModuleNames.Calculation, token);
            return await ReadDetailAsync(actor, template, draft, token);
        }, cancellationToken);
    }

    public Task<TemplateDetailResponse> PublishAsync(Caller actor, Guid templateId, int token, CancellationToken cancellationToken = default)
    {
        RequirePublish(actor);
        return runner.RunAsync(async (context, cancel) =>
        {
            await LockTemplateAsync(context, templateId, cancel);
            var template = await db.CalculatorTemplates.SingleOrDefaultAsync(item => item.Id == templateId, cancel) ?? throw NotFound();
            var draft = await DraftAsync(templateId, cancel) ?? throw Conflict();
            if (draft.Token != token)
            {
                throw Conflict();
            }

            var elements = await db.TemplateElements.Where(item => item.VersionId == draft.Id).ToListAsync(cancel);
            var previous = await PublishedElementsAsync(templateId, cancel);
            var releases = await db.ReleaseAuthorizations.Where(item => item.VersionId == draft.Id).ToListAsync(cancel);
            await ValidatePublicationAsync(actor, elements, previous, releases, cancel);
            var published = await db.CalculatorTemplateVersions.SingleOrDefaultAsync(
                item => item.TemplateId == templateId && item.Status == CalculationRules.Published,
                cancel);
            if (published is not null)
            {
                published.Status = CalculationRules.Retired;
                published.RetiredAt = context.UtcNow;
                await context.FlushAsync(ModuleNames.Calculation, cancel);
            }

            draft.Status = CalculationRules.Published;
            draft.PublishedAt = context.UtcNow;
            draft.PublishedByUserId = actor.UserId;
            draft.EngineMajor = EngineVersion.Major;
            draft.EngineMinor = EngineVersion.Minor;
            await context.FlushAsync(ModuleNames.Calculation, cancel);
            return await ReadDetailAsync(actor, template, draft, cancel);
        }, cancellationToken);
    }

    public Task<TemplateDetailResponse> ReviseAsync(Caller actor, Guid templateId, CancellationToken cancellationToken = default)
    {
        RequireDesign(actor);
        return runner.RunAsync(async (context, token) =>
        {
            await LockTemplateAsync(context, templateId, token);
            var template = await db.CalculatorTemplates.SingleOrDefaultAsync(item => item.Id == templateId, token) ?? throw NotFound();
            if (await DraftAsync(templateId, token) is not null)
            {
                throw Conflict();
            }

            var published = await db.CalculatorTemplateVersions.SingleOrDefaultAsync(
                item => item.TemplateId == templateId && item.Status == CalculationRules.Published,
                token) ?? throw RequestException.Validation("template", "Publish a version before starting a new draft.");
            var sequence = await db.CalculatorTemplateVersions.Where(item => item.TemplateId == templateId).MaxAsync(item => item.Sequence, token);
            var draft = NewVersion(template.Id, sequence + 1, actor.UserId, context.UtcNow);
            draft.EngineMajor = published.EngineMajor;
            draft.EngineMinor = published.EngineMinor;
            db.CalculatorTemplateVersions.Add(draft);
            var elements = await db.TemplateElements.AsNoTracking().Where(item => item.VersionId == published.Id).ToListAsync(token);
            AddElements(draft.Id, elements.Select(Copy).ToList());
            var releases = await db.ReleaseAuthorizations.AsNoTracking().Where(item => item.VersionId == published.Id).ToListAsync(token);
            foreach (var release in releases)
            {
                db.ReleaseAuthorizations.Add(new ReleaseAuthorization
                {
                    Id = Guid.CreateVersion7(),
                    VersionId = draft.Id,
                    FieldId = release.FieldId,
                    AuthorizedByUserId = release.AuthorizedByUserId,
                    AuthorizedAt = release.AuthorizedAt,
                    ConfigurationHash = release.ConfigurationHash,
                });
            }

            template.UpdatedAt = context.UtcNow;
            await context.FlushAsync(ModuleNames.Calculation, token);
            return await ReadDetailAsync(actor, template, draft, token);
        }, cancellationToken);
    }

    public Task<TemplateDetailResponse> AuthorizeReleaseAsync(
        Caller actor,
        Guid templateId,
        int token,
        string? fieldId,
        CancellationToken cancellationToken = default)
    {
        return runner.RunAsync(async (context, cancel) =>
        {
            if (!await directors.IsActiveDirectorAsync(actor.UserId, cancel))
            {
                throw Forbidden();
            }

            await LockTemplateAsync(context, templateId, cancel);
            var template = await db.CalculatorTemplates.SingleOrDefaultAsync(item => item.Id == templateId, cancel) ?? throw NotFound();
            var draft = await DraftAsync(templateId, cancel) ?? throw Conflict();
            if (draft.Token != token)
            {
                throw Conflict();
            }

            var elements = await db.TemplateElements.Where(item => item.VersionId == draft.Id).ToListAsync(cancel);
            var target = elements.SingleOrDefault(item => item.FieldId == fieldId);
            if (target is null || target.Role != CalculationRules.Calculated)
            {
                throw RequestException.Validation("fieldId", "Choose a calculated output to release.");
            }

            var checks = CheckMap(elements);
            var pins = await LoadPinsAsync(elements.Select(item => item.CatalogVersionId).Where(id => id is not null).Select(id => id!.Value), cancel);
            var hash = TemplateIntegrity.Fingerprint(target.FieldId, checks, pins, EngineVersion.Major);
            var existing = await db.ReleaseAuthorizations.SingleOrDefaultAsync(
                item => item.VersionId == draft.Id && item.FieldId == target.FieldId,
                cancel);
            if (existing is null)
            {
                db.ReleaseAuthorizations.Add(new ReleaseAuthorization
                {
                    Id = Guid.CreateVersion7(),
                    VersionId = draft.Id,
                    FieldId = target.FieldId,
                    AuthorizedByUserId = actor.UserId,
                    AuthorizedAt = context.UtcNow,
                    ConfigurationHash = hash,
                });
            }
            else
            {
                existing.AuthorizedByUserId = actor.UserId;
                existing.AuthorizedAt = context.UtcNow;
                existing.ConfigurationHash = hash;
            }

            await context.FlushAsync(ModuleNames.Calculation, cancel);
            return await ReadDetailAsync(actor, template, draft, cancel);
        }, cancellationToken);
    }

    public async Task<UnitCodeResponse[]> ListUnitsAsync(Caller actor, CancellationToken cancellationToken = default)
    {
        if (!CanRead(actor) && !await directors.IsActiveDirectorAsync(actor.UserId, cancellationToken))
        {
            throw Forbidden();
        }

        var units = await db.UnitCodes.AsNoTracking().OrderBy(unit => unit.Code).ToListAsync(cancellationToken);
        return units.Select(ToUnit).ToArray();
    }

    public Task<UnitCodeResponse> CreateUnitAsync(Caller actor, UnitCodeWrite request, CancellationToken cancellationToken = default)
    {
        var code = CleanUnitCode(request.Code);
        var label = CleanUnitLabel(request.Label);
        return runner.RunAsync(async (context, token) =>
        {
            if (!await directors.IsActiveDirectorAsync(actor.UserId, token))
            {
                throw Forbidden();
            }

            await context.AcquireAsync(CalculationAdvisoryLocks.Units, token);
            if (await db.UnitCodes.AnyAsync(unit => unit.Code == code, token))
            {
                throw RequestException.Validation("code", "This unit code already exists.");
            }

            var unit = new UnitCode
            {
                Id = Guid.CreateVersion7(),
                Code = code,
                Label = label,
                Version = 1,
                CreatedAt = context.UtcNow,
                UpdatedAt = context.UtcNow,
            };
            db.UnitCodes.Add(unit);
            await context.FlushAsync(ModuleNames.Calculation, token);
            return ToUnit(unit);
        }, cancellationToken);
    }

    public Task<UnitCodeResponse> RenameUnitAsync(Caller actor, Guid unitId, UnitLabelWrite request, CancellationToken cancellationToken = default)
    {
        var label = CleanUnitLabel(request.Label);
        var expected = request.Version ?? throw RequestException.Validation("version", "Reload this unit before saving.");
        return runner.RunAsync(async (context, token) =>
        {
            if (!await directors.IsActiveDirectorAsync(actor.UserId, token))
            {
                throw Forbidden();
            }

            await context.AcquireAsync(CalculationAdvisoryLocks.Units, token);
            var unit = await db.UnitCodes.SingleOrDefaultAsync(item => item.Id == unitId, token)
                ?? throw new RequestException(ErrorCodes.NotFound, "The unit was not found.", StatusCodes.Status404NotFound);
            if (unit.Version != expected)
            {
                throw Conflict();
            }

            unit.Label = label;
            unit.Version += 1;
            unit.UpdatedAt = context.UtcNow;
            await context.FlushAsync(ModuleNames.Calculation, token);
            return ToUnit(unit);
        }, cancellationToken);
    }

    public Task<UnitCodeResponse> RetireUnitAsync(Caller actor, Guid unitId, int version, CancellationToken cancellationToken = default) =>
        runner.RunAsync(async (context, token) =>
        {
            if (!await directors.IsActiveDirectorAsync(actor.UserId, token))
            {
                throw Forbidden();
            }

            await context.AcquireAsync(CalculationAdvisoryLocks.Units, token);
            var unit = await db.UnitCodes.SingleOrDefaultAsync(item => item.Id == unitId, token)
                ?? throw new RequestException(ErrorCodes.NotFound, "The unit was not found.", StatusCodes.Status404NotFound);
            if (unit.Version != version)
            {
                throw Conflict();
            }

            if (unit.RetiredAt is not null)
            {
                throw RequestException.Validation("code", "This unit code is already retired.");
            }

            unit.RetiredAt = context.UtcNow;
            unit.Version += 1;
            unit.UpdatedAt = context.UtcNow;
            await context.FlushAsync(ModuleNames.Calculation, token);
            return ToUnit(unit);
        }, cancellationToken);

    public Task<bool> TemplateExistsAsync(Guid templateId, CancellationToken cancellationToken = default) =>
        db.CalculatorTemplates.AsNoTracking().AnyAsync(template => template.Id == templateId, cancellationToken);

    public Task<bool> CatalogVersionIsPinnedAsync(Guid versionId, CancellationToken cancellationToken = default) =>
        db.TemplateElements.AsNoTracking().AnyAsync(element => element.CatalogVersionId == versionId, cancellationToken);

    public Task<bool> CatalogFieldIsPinnedAsync(Guid fieldId, CancellationToken cancellationToken = default) =>
        db.TemplateElements.AsNoTracking().AnyAsync(element => element.CatalogFieldId == fieldId, cancellationToken);

    private static async Task LockTemplateAsync(ICommandContext context, Guid templateId, CancellationToken cancellationToken)
    {
        await context.AcquireAsync(CatalogAdvisoryLocks.Categories, cancellationToken);
        await context.AcquireAsync(CalculationAdvisoryLocks.Template(templateId), cancellationToken);
        await context.AcquireAsync(CalculationAdvisoryLocks.Units, cancellationToken);
    }

    private async Task<List<DraftElement>> PrepareAsync(
        Caller actor,
        TemplateElementWrite[] requested,
        List<TemplateElement>? existing,
        List<TemplateElement>? previous,
        CancellationToken cancellationToken)
    {
        var merged = Merge(actor, requested, existing ?? []);
        if (TemplateIntegrity.ExceedsElementLimit(merged.Count))
        {
            throw RequestException.Validation("elements", "A template can contain at most 200 elements, including layout elements and table columns.");
        }

        ValidateShape(merged);
        var active = await ActiveUnitsAsync(cancellationToken);
        var pins = await LoadPinsAsync(merged.Select(item => item.CatalogVersionId).Where(id => id is not null).Select(id => id!.Value), cancellationToken);
        var previousById = (previous ?? []).ToDictionary(item => item.FieldId, StringComparer.Ordinal);
        var problems = new Problems();
        foreach (var element in merged)
        {
            var prior = previousById.GetValueOrDefault(element.FieldId);
            if (!TemplateIntegrity.UnitAllowed(element.Unit, prior?.Unit, active))
            {
                problems.Add(ErrorKey(actor, element), "Choose a unit code from the unit list.");
            }

            if (element.Role == CalculationRules.CatalogValue)
            {
                pins.TryGetValue(element.CatalogVersionId ?? Guid.Empty, out var pin);
                CatalogPinView? previousPin = null;
                if (prior?.CatalogVersionId is Guid previousVersionId)
                {
                    pins.TryGetValue(previousVersionId, out previousPin);
                    if (previousPin is null)
                    {
                        previousPin = await LoadPinAsync(previousVersionId, cancellationToken);
                    }
                }

                var issue = TemplateIntegrity.BindingIssue(element.ToCheck(), pin, prior?.ToCheck(), previousPin);
                if (issue is not null && issue != "The catalog binding needs review before publication.")
                {
                    problems.Add(ErrorKey(actor, element), issue);
                }
            }
        }

        problems.ThrowIfAny();
        Compile(actor, merged, rejectExchange: true);
        return merged;
    }

    private async Task ValidatePublicationAsync(
        Caller actor,
        List<TemplateElement> elements,
        List<TemplateElement> previous,
        List<ReleaseAuthorization> releases,
        CancellationToken cancellationToken)
    {
        if (TemplateIntegrity.ExceedsElementLimit(elements.Count))
        {
            throw RequestException.Validation("elements", "A template can contain at most 200 elements, including layout elements and table columns.");
        }

        var drafts = elements.Select(Copy).ToList();
        Compile(actor, drafts, rejectExchange: true);
        foreach (var element in elements.Where(item => item.Role == CalculationRules.Calculated))
        {
            var compiled = drafts.Single(item => item.FieldId == element.FieldId);
            if (!string.Equals(compiled.Formula, element.Formula, StringComparison.Ordinal))
            {
                throw RequestException.Validation(element.Key ?? "template", "The formula could not be read.");
            }
        }

        var active = await ActiveUnitsAsync(cancellationToken);
        var pinIds = elements.Select(item => item.CatalogVersionId).Concat(previous.Select(item => item.CatalogVersionId))
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();
        var pins = await LoadPinsAsync(pinIds, cancellationToken);
        var previousById = previous.ToDictionary(item => item.FieldId, StringComparer.Ordinal);
        var checks = CheckMap(elements);
        var problems = new Problems();
        foreach (var element in elements)
        {
            var prior = previousById.GetValueOrDefault(element.FieldId);
            if (!TemplateIntegrity.UnitAllowed(element.Unit, prior?.Unit, active))
            {
                problems.Add(ErrorKey(actor, element), "Choose a unit code from the unit list.");
            }

            var price = TemplateIntegrity.CustomerPriceIssue(element.ToCheck());
            if (price is not null)
            {
                problems.Add(ErrorKey(actor, element), price);
            }

            var total = TemplateIntegrity.EstimatedTotalIssue(element.ToCheck());
            if (total is not null)
            {
                problems.Add(ErrorKey(actor, element), total);
            }

            if (element.Role != CalculationRules.CatalogValue)
            {
                continue;
            }

            pins.TryGetValue(element.CatalogVersionId ?? Guid.Empty, out var pin);
            CatalogPinView? previousPin = null;
            if (prior?.CatalogVersionId is Guid previousVersionId)
            {
                pins.TryGetValue(previousVersionId, out previousPin);
            }

            var issue = TemplateIntegrity.BindingIssue(element.ToCheck(), pin, prior?.ToCheck(), previousPin);
            if (issue is not null)
            {
                problems.Add(ErrorKey(actor, element), issue);
            }
        }

        var designated = elements.Where(item => item.ForEstimatedTotal).ToArray();
        if (designated.Length > 1)
        {
            foreach (var element in designated)
            {
                problems.Add(ErrorKey(actor, element), TemplateIntegrity.MultipleEstimatedTotalMessage);
            }
        }

        foreach (var element in elements.Where(item => item.Role == CalculationRules.Calculated))
        {
            var requirements = TemplateIntegrity.Requirements(element.FieldId, checks);
            if (!TemplateIntegrity.NeedsRelease(element.ToCheck(), requirements))
            {
                continue;
            }

            var release = releases.SingleOrDefault(item => item.FieldId == element.FieldId);
            var hash = TemplateIntegrity.Fingerprint(element.FieldId, checks, pins, EngineVersion.Major);
            var current = release is not null
                && string.Equals(release.ConfigurationHash, hash, StringComparison.Ordinal)
                && await directors.IsActiveDirectorAsync(release.AuthorizedByUserId, cancellationToken);
            if (!current)
            {
                problems.Add(ErrorKey(actor, element), "A released output needs a current Director authorization.");
            }
        }

        problems.ThrowIfAny();
    }

    private static void Compile(Caller actor, List<DraftElement> elements, bool rejectExchange)
    {
        var engineFields = elements.Where(item => CalculationRules.IsValueRole(item.Role)).Select(ToEngine).ToList();
        var compiled = CalculationEngine.Compile(engineFields);
        if (compiled.Program is null)
        {
            throw new RequestException(
                ErrorCodes.ValidationFailed,
                "One or more fields are invalid.",
                StatusCodes.Status400BadRequest,
                ProjectErrors(actor, elements, compiled.Errors));
        }

        if (!string.Equals(compiled.Program.EngineVersion, CalculationEngine.Version, StringComparison.Ordinal))
        {
            throw RequestException.Validation("template", "The formula could not be read.");
        }

        foreach (var field in compiled.Program.Fields)
        {
            var element = elements.Single(item => item.FieldId == field.Id);
            if (field.CanonicalFormula is not null)
            {
                element.Formula = field.CanonicalFormula;
            }
        }

        if (rejectExchange && TemplateCurrency.HasExchangeRate(compiled.Program))
        {
            throw RequestException.Validation("template", "A calculation cannot convert one currency into another.");
        }
    }

    private async Task<TemplateDetailResponse> ReadDetailAsync(
        Caller actor,
        CalculatorTemplate template,
        CalculatorTemplateVersion version,
        CancellationToken cancellationToken)
    {
        var elements = await db.TemplateElements.AsNoTracking()
            .Where(item => item.VersionId == version.Id)
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.FieldId)
            .ToListAsync(cancellationToken);
        var releases = await db.ReleaseAuthorizations.AsNoTracking()
            .Where(item => item.VersionId == version.Id)
            .ToListAsync(cancellationToken);
        var checks = CheckMap(elements);
        var pinIds = elements.Select(item => item.CatalogVersionId).Where(id => id is not null).Select(id => id!.Value).ToArray();
        var pins = await LoadPinsAsync(pinIds, cancellationToken);
        var projected = elements.Select(element =>
        {
            var restricted = !CanSee(actor, element);
            pins.TryGetValue(element.CatalogVersionId ?? Guid.Empty, out var pin);
            var needsReview = pin is not null && element.Role == CalculationRules.CatalogValue && (
                !string.Equals(pin.FieldType, pin.CurrentFieldType, StringComparison.Ordinal)
                || !string.Equals(pin.Unit, pin.CurrentUnit, StringComparison.Ordinal));
            var release = releases.SingleOrDefault(item => item.FieldId == element.FieldId);
            var current = release is not null
                && string.Equals(release.ConfigurationHash, TemplateIntegrity.Fingerprint(element.FieldId, checks, pins, EngineVersion.Major), StringComparison.Ordinal);
            var releaseRequired = TemplateIntegrity.NeedsRelease(element.ToCheck(), TemplateIntegrity.Requirements(element.FieldId, checks));
            return new TemplateElementResponse(
                element.FieldId,
                element.Key,
                element.Label,
                element.Role,
                element.Kind,
                element.Unit,
                element.Formula,
                element.InputDecimalPlaces,
                restricted ? null : Format(element.ConstantNumber, element.ConstantBoolean),
                restricted ? null : Format(element.DefaultNumber, element.DefaultBoolean),
                restricted ? null : Format(element.PinnedNumber, null),
                restricted && (element.ConstantNumber is not null || element.ConstantBoolean is not null || element.DefaultNumber is not null || element.DefaultBoolean is not null || element.PinnedNumber is not null),
                element.SensitivityClass,
                element.RoundingMode,
                element.RoundingDigits,
                element.ForCustomerPrice,
                element.ForEstimatedTotal,
                element.CatalogFieldId,
                element.CatalogVersionId,
                element.BindingReviewed,
                needsReview,
                element.RateSourceKind,
                element.RateBasis,
                element.ParentFieldId,
                element.SortOrder,
                current,
                releaseRequired);
        }).ToArray();
        var versions = await db.CalculatorTemplateVersions.AsNoTracking()
            .Where(item => item.TemplateId == template.Id)
            .OrderBy(item => item.Sequence)
            .Select(item => new TemplateVersionSummary(item.Id, item.Sequence, item.Status))
            .ToArrayAsync(cancellationToken);
        return new TemplateDetailResponse(
            template.Id,
            template.Name,
            version.Id,
            version.Sequence,
            version.Status,
            version.Status == CalculationRules.Draft ? version.Token : null,
            version.EngineMajor.ToString(CultureInfo.InvariantCulture) + "." + version.EngineMinor.ToString(CultureInfo.InvariantCulture),
            projected,
            versions);
    }

    private async Task<CalculatorTemplateVersion?> CurrentVersionAsync(Guid templateId, CancellationToken cancellationToken)
    {
        var draft = await DraftAsync(templateId, cancellationToken);
        if (draft is not null)
        {
            return draft;
        }

        return await db.CalculatorTemplateVersions.AsNoTracking().SingleOrDefaultAsync(
            item => item.TemplateId == templateId && item.Status == CalculationRules.Published,
            cancellationToken);
    }

    private Task<CalculatorTemplateVersion?> DraftAsync(Guid templateId, CancellationToken cancellationToken) =>
        db.CalculatorTemplateVersions.SingleOrDefaultAsync(
            item => item.TemplateId == templateId && item.Status == CalculationRules.Draft,
            cancellationToken);

    private async Task<List<TemplateElement>> PublishedElementsAsync(Guid templateId, CancellationToken cancellationToken)
    {
        var published = await db.CalculatorTemplateVersions.AsNoTracking().SingleOrDefaultAsync(
            item => item.TemplateId == templateId && item.Status == CalculationRules.Published,
            cancellationToken);
        if (published is null)
        {
            return [];
        }

        return await db.TemplateElements.AsNoTracking().Where(item => item.VersionId == published.Id).ToListAsync(cancellationToken);
    }

    private async Task<HashSet<string>> ActiveUnitsAsync(CancellationToken cancellationToken)
    {
        var codes = await db.UnitCodes.AsNoTracking()
            .Where(unit => unit.RetiredAt == null)
            .Select(unit => unit.Code)
            .ToListAsync(cancellationToken);
        return codes.ToHashSet(StringComparer.Ordinal);
    }

    private async Task<Dictionary<Guid, CatalogPinView>> LoadPinsAsync(IEnumerable<Guid> versionIds, CancellationToken cancellationToken)
    {
        var ids = versionIds.Distinct().ToArray();
        var result = new Dictionary<Guid, CatalogPinView>();
        if (ids.Length == 0)
        {
            return result;
        }

        var versions = await db.FieldDefinitionVersions.AsNoTracking().Where(item => ids.Contains(item.Id)).ToListAsync(cancellationToken);
        var fieldIds = versions.Select(item => item.FieldId).Distinct().ToArray();
        var fields = await db.FieldDefinitions.AsNoTracking().Where(item => fieldIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var currents = await db.FieldDefinitionVersions.AsNoTracking()
            .Where(item => fieldIds.Contains(item.FieldId) && item.IsCurrent)
            .ToDictionaryAsync(item => item.FieldId, cancellationToken);
        foreach (var version in versions)
        {
            if (!fields.TryGetValue(version.FieldId, out var field) || !currents.TryGetValue(version.FieldId, out var current))
            {
                continue;
            }

            result[version.Id] = ToPin(field, version, current);
        }

        return result;
    }

    private async Task<CatalogPinView?> LoadPinAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var pins = await LoadPinsAsync([versionId], cancellationToken);
        return pins.GetValueOrDefault(versionId);
    }

    private static CatalogPinView ToPin(FieldDefinition field, FieldDefinitionVersion version, FieldDefinitionVersion current) =>
        new(
            field.Id,
            version.Id,
            version.FieldType,
            version.Unit,
            field.ArchivedAt is not null,
            current.Id,
            current.FieldType,
            current.Unit);

    private void AddElements(Guid versionId, IReadOnlyList<DraftElement> elements)
    {
        foreach (var element in elements)
        {
            db.TemplateElements.Add(new TemplateElement
            {
                Id = Guid.CreateVersion7(),
                VersionId = versionId,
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
            });
        }
    }

    private static CalculatorTemplateVersion NewVersion(Guid templateId, int sequence, Guid userId, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            TemplateId = templateId,
            Sequence = sequence,
            Status = CalculationRules.Draft,
            Token = 1,
            EngineMajor = EngineVersion.Major,
            EngineMinor = EngineVersion.Minor,
            CreatedByUserId = userId,
            CreatedAt = now,
        };

    private static Dictionary<string, TemplateCheckField> CheckMap(IEnumerable<TemplateElement> elements) =>
        elements.ToDictionary(item => item.FieldId, item => item.ToCheck(), StringComparer.Ordinal);

    private static UnitCodeResponse ToUnit(UnitCode unit) =>
        new(unit.Id, unit.Code, unit.Label, unit.RetiredAt is not null, unit.Version);

    private static bool CanRead(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.DesignTemplatesCode)
        || actor.Permissions.Contains(PermissionCatalog.PublishTemplatesCode);

    private static void RequireReader(Caller actor)
    {
        if (!CanRead(actor))
        {
            throw Forbidden();
        }
    }

    private static void RequireDesign(Caller actor)
    {
        if (!actor.Permissions.Contains(PermissionCatalog.DesignTemplatesCode))
        {
            throw Forbidden();
        }
    }

    private static void RequirePublish(Caller actor)
    {
        if (!actor.Permissions.Contains(PermissionCatalog.PublishTemplatesCode))
        {
            throw Forbidden();
        }
    }

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission for this action.", StatusCodes.Status403Forbidden);

    private static RequestException NotFound() =>
        new(ErrorCodes.NotFound, "The template was not found.", StatusCodes.Status404NotFound);

    private static RequestException Conflict() =>
        new(ErrorCodes.ConcurrencyConflict, "This record was changed by someone else. Reload and try again.", StatusCodes.Status409Conflict);
}
