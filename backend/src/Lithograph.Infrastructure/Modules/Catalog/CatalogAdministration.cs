using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Application.Modules.Catalog;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Catalog;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Catalog;

public sealed partial class CatalogAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    ICalculationAdministration calculation) : ICatalogAdministration
{
    public async Task<CategoryResponse[]> ListAsync(CancellationToken cancellationToken = default)
    {
        var categories = await LoadQuery().AsNoTracking().ToListAsync(cancellationToken);
        return categories.OrderBy(category => category.Kind, StringComparer.Ordinal).ThenBy(category => category.SortOrder).ThenBy(category => category.Id).Select(ToResponse).ToArray();
    }

    public async Task<CategoryResponse[]> CreateCategoryAsync(Caller actor, CategoryWrite request, CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.ManageParametersCode);
        var name = CatalogValidation.CleanName(request.Name, "name");
        var kind = CatalogValidation.CleanKind(request.Kind);
        var normalized = CatalogValidation.Normalize(name);
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(CatalogAdvisoryLocks.Categories, token);
            var existing = await db.ParameterCategories.ToListAsync(token);
            if (existing.Count >= CatalogRules.MaxCategories)
            {
                throw RequestException.Validation("name", $"A category list can hold {CatalogRules.MaxCategories} categories.");
            }

            if (existing.Any(category => category.ArchivedAt is null && category.Kind == kind && category.NormalizedName == normalized))
            {
                throw RequestException.Validation("name", "A category with this name already exists.");
            }

            var sort = existing.Where(category => category.ArchivedAt is null && category.Kind == kind).Select(category => category.SortOrder).DefaultIfEmpty(-1).Max() + 1;
            db.ParameterCategories.Add(new ParameterCategory
            {
                Id = Guid.CreateVersion7(),
                Name = name,
                NormalizedName = normalized,
                Kind = kind,
                SortOrder = sort,
                Version = 1,
                CreatedAt = context.UtcNow,
                UpdatedAt = context.UtcNow,
            });
            await context.FlushAsync(ModuleNames.Catalog, token);
        }, cancellationToken);
        return await ListAsync(cancellationToken);
    }

    public async Task<CategoryResponse[]> RenameCategoryAsync(Caller actor, Guid categoryId, CategoryRename request, CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.ManageParametersCode);
        var name = CatalogValidation.CleanName(request.Name, "name");
        var normalized = CatalogValidation.Normalize(name);
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(CatalogAdvisoryLocks.Categories, token);
            var category = await db.ParameterCategories.SingleOrDefaultAsync(candidate => candidate.Id == categoryId, token) ?? throw NotFound();
            RequireVersion(category, request.ExpectedVersion);
            RequireActive(category);
            var taken = await db.ParameterCategories.AnyAsync(
                candidate => candidate.Id != category.Id && candidate.ArchivedAt == null && candidate.Kind == category.Kind && candidate.NormalizedName == normalized,
                token);
            if (taken)
            {
                throw RequestException.Validation("name", "A category with this name already exists.");
            }

            if (category.Name != name)
            {
                category.Name = name;
                category.NormalizedName = normalized;
                category.Version += 1;
                category.UpdatedAt = context.UtcNow;
            }

            await context.FlushAsync(ModuleNames.Catalog, token);
        }, cancellationToken);
        return await ListAsync(cancellationToken);
    }

    public async Task<CategoryResponse[]> RemoveCategoryAsync(Caller actor, Guid categoryId, int expectedVersion, CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.ManageParametersCode);
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(CatalogAdvisoryLocks.Categories, token);
            var category = await db.ParameterCategories.Include(candidate => candidate.Fields).SingleOrDefaultAsync(candidate => candidate.Id == categoryId, token) ?? throw NotFound();
            RequireVersion(category, expectedVersion);
            var hasItems = await db.CatalogItems.AnyAsync(item => item.CategoryId == category.Id, token);
            if (category.Fields.Count > 0 || hasItems)
            {
                if (category.ArchivedAt is null)
                {
                    category.ArchivedAt = context.UtcNow;
                    category.Version += 1;
                    category.UpdatedAt = context.UtcNow;
                }
            }
            else if (category.ArchivedAt is null)
            {
                db.ParameterCategories.Remove(category);
            }

            await context.FlushAsync(ModuleNames.Catalog, token);
        }, cancellationToken);
        return await ListAsync(cancellationToken);
    }

    public async Task<CategoryResponse[]> ReorderCategoriesAsync(Caller actor, CategoryOrderWrite request, CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.ManageParametersCode);
        var kind = CatalogValidation.CleanKind(request.Kind);
        var items = request.Items ?? throw RequestException.Validation("items", "Reload these categories before reordering.");
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(CatalogAdvisoryLocks.Categories, token);
            var active = await db.ParameterCategories.Where(category => category.ArchivedAt == null && category.Kind == kind).ToListAsync(token);
            if (items.Count != active.Count || items.Select(item => item.Id).Distinct().Count() != active.Count || active.Any(category => items.All(item => item.Id != category.Id)))
            {
                throw RequestException.Validation("items", "Reload these categories before reordering.");
            }

            foreach (var item in items)
            {
                var category = active.Single(candidate => candidate.Id == item.Id);
                RequireVersion(category, item.ExpectedVersion);
            }

            for (var index = 0; index < items.Count; index++)
            {
                var category = active.Single(candidate => candidate.Id == items[index].Id);
                if (category.SortOrder != index)
                {
                    category.SortOrder = index;
                    category.Version += 1;
                    category.UpdatedAt = context.UtcNow;
                }
            }

            await context.FlushAsync(ModuleNames.Catalog, token);
        }, cancellationToken);
        return await ListAsync(cancellationToken);
    }

    public async Task<CategoryResponse[]> AddFieldAsync(Caller actor, Guid categoryId, FieldWrite request, CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.ManageParametersCode);
        var label = CatalogValidation.CleanName(request.Label, "label");
        var fieldType = CatalogValidation.CleanFieldType(request.FieldType);
        var unit = CatalogValidation.CleanUnit(fieldType, request.Unit);
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(CatalogAdvisoryLocks.Categories, token);
            var category = await LoadTrackedAsync(categoryId, token);
            RequireVersion(category, request.ExpectedVersion);
            RequireActive(category);
            if (category.Fields.Count >= CatalogRules.MaxFields)
            {
                throw RequestException.Validation("label", $"A category can hold {CatalogRules.MaxFields} fields.");
            }

            var now = context.UtcNow;
            var version = new FieldDefinitionVersion
            {
                Id = Guid.CreateVersion7(),
                Sequence = 1,
                FieldType = fieldType,
                Unit = unit,
                IsCurrent = true,
                CreatedAt = now,
            };
            var field = new FieldDefinition
            {
                Id = Guid.CreateVersion7(),
                CategoryId = category.Id,
                Label = label,
                SortOrder = category.Fields.Where(candidate => candidate.ArchivedAt is null).Select(candidate => candidate.SortOrder).DefaultIfEmpty(-1).Max() + 1,
                IsRequired = request.IsRequired,
                CreatedAt = now,
                UpdatedAt = now,
            };
            version.FieldId = field.Id;
            field.Versions.Add(version);
            if (fieldType == CatalogRules.Choice)
            {
                CopyChoices(version, request.Choices);
            }
            else if (request.Choices is { Count: > 0 })
            {
                throw RequestException.Validation("choices", "Only a choice field has choices.");
            }

            ApplyDefaults(field, version, request);
            category.Fields.Add(field);
            db.FieldDefinitions.Add(field);
            Touch(category, context.UtcNow);
            await SaveFieldAsync(context, field, token);
        }, cancellationToken);
        return await ListAsync(cancellationToken);
    }

    public async Task<CategoryResponse[]> UpdateFieldAsync(Caller actor, Guid categoryId, Guid fieldId, FieldWrite request, CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.ManageParametersCode);
        var label = CatalogValidation.CleanName(request.Label, "label");
        var fieldType = CatalogValidation.CleanFieldType(request.FieldType);
        var unit = CatalogValidation.CleanUnit(fieldType, request.Unit);
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(CatalogAdvisoryLocks.Categories, token);
            var category = await LoadTrackedAsync(categoryId, token);
            RequireVersion(category, request.ExpectedVersion);
            RequireActive(category);
            var field = category.Fields.SingleOrDefault(candidate => candidate.Id == fieldId) ?? throw NotFound("field");
            if (field.ArchivedAt is not null)
            {
                throw RequestException.Validation("label", "This field is archived.");
            }

            var current = Current(field);
            var typeChanged = current.FieldType != fieldType || !string.Equals(current.Unit, unit, StringComparison.Ordinal);
            var hasValues = current.Values.Count > 0;
            var pinned = await calculation.CatalogVersionIsPinnedAsync(current.Id, token);
            var used = hasValues || pinned;
            if (typeChanged && used && !request.NewVersion)
            {
                var message = hasValues ? CatalogValidation.NewVersionMessage : CatalogValidation.PinnedVersionMessage;
                throw RequestException.Validation(current.Unit != unit ? "unit" : "fieldType", message);
            }

            var now = context.UtcNow;
            if (typeChanged && used)
            {
                current.IsCurrent = false;
                var next = new FieldDefinitionVersion
                {
                    Id = Guid.CreateVersion7(),
                    FieldId = field.Id,
                    Sequence = current.Sequence + 1,
                    FieldType = fieldType,
                    Unit = unit,
                    IsCurrent = true,
                    CreatedAt = now,
                };
                if (fieldType == CatalogRules.Choice)
                {
                    CopyChoices(next, request.Choices);
                }
                else if (request.Choices is { Count: > 0 })
                {
                    throw RequestException.Validation("choices", "Only a choice field has choices.");
                }

                field.Versions.Add(next);
                db.FieldDefinitionVersions.Add(next);
                ApplyDefaults(field, next, request, copiedFrom: current);
            }
            else
            {
                current.FieldType = fieldType;
                current.Unit = unit;
                field.DefaultChoiceId = null;
                if (fieldType == CatalogRules.Choice)
                {
                    SyncChoices(current, request.Choices, now);
                }
                else
                {
                    ClearChoices(field, current);
                }

                ApplyDefaults(field, current, request);
            }

            field.Label = label;
            field.IsRequired = request.IsRequired;
            field.UpdatedAt = now;
            Touch(category, now);
            await SaveFieldAsync(context, field, token);
        }, cancellationToken);
        return await ListAsync(cancellationToken);
    }

    public async Task<CategoryResponse[]> RemoveFieldAsync(Caller actor, Guid categoryId, Guid fieldId, int expectedVersion, CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.ManageParametersCode);
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(CatalogAdvisoryLocks.Categories, token);
            var category = await LoadTrackedAsync(categoryId, token);
            RequireVersion(category, expectedVersion);
            var field = category.Fields.SingleOrDefault(candidate => candidate.Id == fieldId) ?? throw NotFound("field");
            var pinned = await calculation.CatalogFieldIsPinnedAsync(field.Id, token);
            var used = pinned || field.Versions.Any(version => version.Values.Count > 0);
            if (used)
            {
                if (field.ArchivedAt is null)
                {
                    field.ArchivedAt = context.UtcNow;
                    field.UpdatedAt = context.UtcNow;
                    Touch(category, context.UtcNow);
                }
            }
            else
            {
                if (field.DefaultChoiceId is not null)
                {
                    field.DefaultChoiceId = null;
                    await context.FlushAsync(ModuleNames.Catalog, token);
                }

                foreach (var version in field.Versions.ToArray())
                {
                    db.FieldChoices.RemoveRange(version.Choices);
                    db.FieldDefinitionVersions.Remove(version);
                }

                db.FieldDefinitions.Remove(field);
                Touch(category, context.UtcNow);
            }

            await context.FlushAsync(ModuleNames.Catalog, token);
        }, cancellationToken);
        return await ListAsync(cancellationToken);
    }

    public async Task<CategoryResponse[]> ReorderFieldsAsync(Caller actor, Guid categoryId, FieldOrderWrite request, CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.ManageParametersCode);
        var ids = request.FieldIds ?? throw RequestException.Validation("fieldIds", "Reload this category before reordering.");
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(CatalogAdvisoryLocks.Categories, token);
            var category = await LoadTrackedAsync(categoryId, token);
            RequireVersion(category, request.ExpectedVersion);
            var active = category.Fields.Where(field => field.ArchivedAt is null).OrderBy(field => field.SortOrder).ThenBy(field => field.Id).ToList();
            if (ids.Count != active.Count || ids.Distinct().Count() != active.Count || active.Any(field => !ids.Contains(field.Id)))
            {
                throw RequestException.Validation("fieldIds", "Reload this category before reordering.");
            }

            for (var index = 0; index < ids.Count; index++)
            {
                active.Single(field => field.Id == ids[index]).SortOrder = index;
            }

            var archived = category.Fields.Where(field => field.ArchivedAt is not null).OrderBy(field => field.SortOrder).ThenBy(field => field.Id).ToList();
            for (var index = 0; index < archived.Count; index++)
            {
                archived[index].SortOrder = ids.Count + index;
            }

            Touch(category, context.UtcNow);
            await context.FlushAsync(ModuleNames.Catalog, token);
        }, cancellationToken);
        return await ListAsync(cancellationToken);
    }

    public async Task<CategoryResponse[]> RecordValueAsync(Caller actor, Guid fieldId, FieldValueWrite request, CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.ManageParametersCode);
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(CatalogAdvisoryLocks.Categories, token);
            var field = await db.FieldDefinitions
                .Include(candidate => candidate.Versions).ThenInclude(version => version.Choices)
                .Include(candidate => candidate.Versions).ThenInclude(version => version.Values)
                .SingleOrDefaultAsync(candidate => candidate.Id == fieldId, token) ?? throw NotFound("field");
            if (field.ArchivedAt is not null)
            {
                throw RequestException.Validation("fieldId", "This field is archived.");
            }

            var current = Current(field);
            var value = new FieldValue
            {
                Id = Guid.CreateVersion7(),
                VersionId = current.Id,
                CreatedAt = context.UtcNow,
            };
            switch (current.FieldType)
            {
                case CatalogRules.Text:
                    value.TextValue = CatalogValidation.CleanOptionalText(request.Text, "text") ?? throw RequestException.Validation("text", "Enter the text value.");
                    RejectExtra(request, text: true);
                    break;
                case CatalogRules.Number:
                    value.NumberValue = CatalogValidation.CleanOptionalNumber(request.Number, "number") ?? throw RequestException.Validation("number", "Enter the number.");
                    RejectExtra(request, number: true);
                    break;
                case CatalogRules.YesNo:
                    value.BooleanValue = request.Boolean ?? throw RequestException.Validation("boolean", "Choose yes or no.");
                    RejectExtra(request, boolean: true);
                    break;
                case CatalogRules.Dimensions:
                    var size = CatalogValidation.CleanOptionalDimensions(request.Width, request.Height) ?? throw RequestException.Validation("width", "Enter the width and height.");
                    value.WidthValue = size.Width;
                    value.HeightValue = size.Height;
                    RejectExtra(request, dimensions: true);
                    break;
                case CatalogRules.Choice:
                    var choice = current.Choices.SingleOrDefault(candidate => candidate.Id == request.ChoiceId && candidate.ArchivedAt is null) ?? throw RequestException.Validation("choiceId", "Choose one of this field's choices.");
                    value.ChoiceId = choice.Id;
                    RejectExtra(request, choice: true);
                    break;
                default:
                    throw RequestException.Validation("fieldType", "Choose a field type.");
            }

            db.FieldValues.Add(value);
            await context.FlushAsync(ModuleNames.Catalog, token);
        }, cancellationToken);
        return await ListAsync(cancellationToken);
    }

    private IQueryable<ParameterCategory> LoadQuery() =>
        db.ParameterCategories
            .AsSplitQuery()
            .Include(category => category.Fields).ThenInclude(field => field.Versions).ThenInclude(version => version.Choices)
            .Include(category => category.Fields).ThenInclude(field => field.Versions).ThenInclude(version => version.Values);

    private async Task<ParameterCategory> LoadTrackedAsync(Guid categoryId, CancellationToken cancellationToken) =>
        await LoadQuery().SingleOrDefaultAsync(category => category.Id == categoryId, cancellationToken) ?? throw NotFound();

    private static void CopyChoices(FieldDefinitionVersion version, IReadOnlyList<ChoiceWrite>? choices)
    {
        var labels = CleanChoiceLabels(choices);
        for (var index = 0; index < labels.Count; index++)
        {
            version.Choices.Add(new FieldChoice
            {
                Id = Guid.CreateVersion7(),
                VersionId = version.Id,
                Label = labels[index],
                SortOrder = index,
            });
        }
    }

    private void SyncChoices(FieldDefinitionVersion version, IReadOnlyList<ChoiceWrite>? choices, DateTimeOffset now)
    {
        var submitted = CleanChoiceItems(choices);
        var keep = submitted.Where(item => item.Id is not null).Select(item => item.Id!.Value).ToHashSet();
        foreach (var choice in version.Choices.ToArray())
        {
            if (keep.Contains(choice.Id))
            {
                continue;
            }

            var referenced = version.Values.Any(value => value.ChoiceId == choice.Id);
            if (referenced)
            {
                choice.ArchivedAt ??= now;
            }
            else
            {
                db.FieldChoices.Remove(choice);
            }
        }

        for (var index = 0; index < submitted.Count; index++)
        {
            var item = submitted[index];
            if (item.Id is Guid id)
            {
                var choice = version.Choices.SingleOrDefault(candidate => candidate.Id == id) ?? throw RequestException.Validation("choices", "Reload this field before saving its choices.");
                choice.Label = item.Label;
                choice.SortOrder = index;
                choice.ArchivedAt = null;
            }
            else
            {
                version.Choices.Add(new FieldChoice
                {
                    Id = Guid.CreateVersion7(),
                    VersionId = version.Id,
                    Label = item.Label,
                    SortOrder = index,
                });
            }
        }
    }

    private void ClearChoices(FieldDefinition field, FieldDefinitionVersion version)
    {
        if (field.DefaultChoiceId is not null)
        {
            field.DefaultChoiceId = null;
        }

        if (version.Choices.Count > 0)
        {
            db.FieldChoices.RemoveRange(version.Choices);
        }
    }

    private static void ApplyDefaults(FieldDefinition field, FieldDefinitionVersion version, FieldWrite request, FieldDefinitionVersion? copiedFrom = null)
    {
        field.DefaultText = null;
        field.DefaultNumber = null;
        field.DefaultBoolean = null;
        field.DefaultWidth = null;
        field.DefaultHeight = null;
        field.DefaultChoiceId = null;
        switch (version.FieldType)
        {
            case CatalogRules.Text:
                RejectOtherDefaults(request, text: true);
                field.DefaultText = CatalogValidation.CleanOptionalText(request.DefaultText, "defaultText");
                break;
            case CatalogRules.Number:
                RejectOtherDefaults(request, number: true);
                field.DefaultNumber = CatalogValidation.CleanOptionalNumber(request.DefaultNumber, "defaultNumber");
                break;
            case CatalogRules.YesNo:
                RejectOtherDefaults(request, boolean: true);
                field.DefaultBoolean = request.DefaultBoolean;
                break;
            case CatalogRules.Dimensions:
                RejectOtherDefaults(request, dimensions: true);
                var size = CatalogValidation.CleanOptionalDimensions(request.DefaultWidth, request.DefaultHeight);
                field.DefaultWidth = size?.Width;
                field.DefaultHeight = size?.Height;
                break;
            case CatalogRules.Choice:
                RejectOtherDefaults(request, choice: true);
                field.DefaultChoiceId = ResolveDefaultChoice(version, request, copiedFrom);
                break;
        }
    }

    private static Guid? ResolveDefaultChoice(FieldDefinitionVersion version, FieldWrite request, FieldDefinitionVersion? copiedFrom)
    {
        var submitted = CleanChoiceItems(request.Choices);
        var marked = submitted.Where(item => item.IsDefault).ToArray();
        if (marked.Length > 1)
        {
            throw RequestException.Validation("choices", "Choose one default.");
        }

        var active = version.Choices.Where(choice => choice.ArchivedAt is null).ToArray();
        if (marked.Length == 1)
        {
            return MatchDefaultChoice(active, marked[0], copiedFrom is not null);
        }

        if (request.DefaultChoiceId is null)
        {
            return null;
        }

        if (copiedFrom is null)
        {
            return active.Any(choice => choice.Id == request.DefaultChoiceId)
                ? request.DefaultChoiceId
                : throw RequestException.Validation("defaultChoiceId", "Choose an active choice as the default.");
        }

        var source = copiedFrom.Choices.SingleOrDefault(choice => choice.Id == request.DefaultChoiceId);
        var carried = source is null ? null : active.FirstOrDefault(choice => string.Equals(choice.Label, source.Label, StringComparison.Ordinal));
        return carried?.Id ?? throw RequestException.Validation("defaultChoiceId", "Choose an active choice as the default.");
    }

    private static Guid MatchDefaultChoice(FieldChoice[] active, (Guid? Id, string Label, bool IsDefault) wanted, bool newVersion)
    {
        if (!newVersion && wanted.Id is Guid id)
        {
            var byId = active.SingleOrDefault(choice => choice.Id == id);
            if (byId is not null)
            {
                return byId.Id;
            }
        }

        var byLabel = active.Where(choice => string.Equals(choice.Label, wanted.Label, StringComparison.Ordinal)).ToArray();
        if (byLabel.Length == 1)
        {
            return byLabel[0].Id;
        }

        throw RequestException.Validation("choices", "Choose an active choice as the default.");
    }

    private static List<string> CleanChoiceLabels(IReadOnlyList<ChoiceWrite>? choices) =>
        CleanChoiceItems(choices).Select(item => item.Label).ToList();

    private static List<(Guid? Id, string Label, bool IsDefault)> CleanChoiceItems(IReadOnlyList<ChoiceWrite>? choices)
    {
        if (choices is null || choices.Count == 0)
        {
            throw RequestException.Validation("choices", "Add at least one choice.");
        }

        if (choices.Count > CatalogRules.MaxChoices)
        {
            throw RequestException.Validation("choices", $"A choice field can hold {CatalogRules.MaxChoices} choices.");
        }

        var cleaned = new List<(Guid? Id, string Label, bool IsDefault)>();
        foreach (var choice in choices)
        {
            cleaned.Add((choice.Id, CatalogValidation.CleanName(choice.Label, "choices"), choice.IsDefault));
        }

        if (cleaned.Select(item => CatalogValidation.Normalize(item.Label)).Distinct(StringComparer.Ordinal).Count() != cleaned.Count)
        {
            throw RequestException.Validation("choices", "Choice names must be different.");
        }

        var ids = cleaned.Where(item => item.Id is not null).Select(item => item.Id!.Value).ToArray();
        if (ids.Distinct().Count() != ids.Length)
        {
            throw RequestException.Validation("choices", "Reload this field before saving its choices.");
        }

        return cleaned;
    }

    private static void RejectOtherDefaults(FieldWrite request, bool text = false, bool number = false, bool boolean = false, bool dimensions = false, bool choice = false)
    {
        if (!text && !string.IsNullOrWhiteSpace(request.DefaultText))
        {
            throw RequestException.Validation("defaultText", "This field type does not use a text default.");
        }

        if (!number && request.DefaultNumber is not null)
        {
            throw RequestException.Validation("defaultNumber", "This field type does not use a number default.");
        }

        if (!boolean && request.DefaultBoolean is not null)
        {
            throw RequestException.Validation("defaultBoolean", "This field type does not use a yes/no default.");
        }

        if (!dimensions && (request.DefaultWidth is not null || request.DefaultHeight is not null))
        {
            throw RequestException.Validation("defaultWidth", "This field type does not use dimensions.");
        }

        if (!choice && request.DefaultChoiceId is not null)
        {
            throw RequestException.Validation("defaultChoiceId", "This field type does not use a choice default.");
        }
    }

    private static void RejectExtra(FieldValueWrite request, bool text = false, bool number = false, bool boolean = false, bool dimensions = false, bool choice = false)
    {
        if (!text && !string.IsNullOrWhiteSpace(request.Text))
        {
            throw RequestException.Validation("text", "This field does not store text.");
        }

        if (!number && request.Number is not null)
        {
            throw RequestException.Validation("number", "This field does not store a number.");
        }

        if (!boolean && request.Boolean is not null)
        {
            throw RequestException.Validation("boolean", "This field does not store yes or no.");
        }

        if (!dimensions && (request.Width is not null || request.Height is not null))
        {
            throw RequestException.Validation("width", "This field does not store dimensions.");
        }

        if (!choice && request.ChoiceId is not null)
        {
            throw RequestException.Validation("choiceId", "This field does not store a choice.");
        }
    }

    private static async Task SaveFieldAsync(ICommandContext context, FieldDefinition field, CancellationToken cancellationToken)
    {
        var choiceId = field.DefaultChoiceId;
        field.DefaultChoiceId = null;
        await context.FlushAsync(ModuleNames.Catalog, cancellationToken);
        if (choiceId is not null)
        {
            field.DefaultChoiceId = choiceId;
            await context.FlushAsync(ModuleNames.Catalog, cancellationToken);
        }
    }

    private static FieldDefinitionVersion Current(FieldDefinition field) =>
        field.Versions.Single(version => version.IsCurrent);

    private static void Touch(ParameterCategory category, DateTimeOffset now)
    {
        category.Version += 1;
        category.UpdatedAt = now;
    }

    private static void Require(Caller actor, string permission)
    {
        if (!actor.Permissions.Contains(permission))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission to do that.", StatusCodes.Status403Forbidden);
        }
    }

    private static void RequireVersion(ParameterCategory category, int expectedVersion)
    {
        if (category.Version != expectedVersion)
        {
            throw new RequestException(ErrorCodes.ConcurrencyConflict, "This record was changed by someone else. Reload and try again.", StatusCodes.Status409Conflict);
        }
    }

    private static void RequireActive(ParameterCategory category)
    {
        if (category.ArchivedAt is not null)
        {
            throw RequestException.Validation("name", "This category is archived.");
        }
    }

    private static RequestException NotFound(string record = "category") =>
        new(ErrorCodes.NotFound, $"The {record} was not found.", StatusCodes.Status404NotFound);

    private static CategoryResponse ToResponse(ParameterCategory category) => new(
        category.Id,
        category.Name,
        category.Kind,
        category.SortOrder,
        category.Version,
        category.ArchivedAt,
        category.Fields
            .OrderBy(field => field.SortOrder)
            .ThenBy(field => field.Id)
            .Select(field => new FieldResponse(
                field.Id,
                field.Label,
                field.SortOrder,
                field.IsRequired,
                field.ArchivedAt,
                field.DefaultText,
                field.DefaultNumber,
                field.DefaultBoolean,
                field.DefaultWidth,
                field.DefaultHeight,
                field.DefaultChoiceId,
                field.Versions
                    .OrderBy(version => version.Sequence)
                    .Select(version => new FieldVersionResponse(
                        version.Id,
                        version.Sequence,
                        version.FieldType,
                        version.Unit,
                        version.IsCurrent,
                        version.Choices
                            .OrderBy(choice => choice.SortOrder)
                            .ThenBy(choice => choice.Id)
                            .Select(choice => new FieldChoiceResponse(choice.Id, choice.Label, choice.SortOrder, choice.ArchivedAt))
                            .ToArray(),
                        version.Values
                            .OrderBy(value => value.CreatedAt)
                            .ThenBy(value => value.Id)
                            .Select(value => new FieldValueResponse(value.Id, value.TextValue, value.NumberValue, value.BooleanValue, value.WidthValue, value.HeightValue, value.ChoiceId, value.ItemId))
                            .ToArray()))
                    .ToArray()))
            .ToArray());
}
