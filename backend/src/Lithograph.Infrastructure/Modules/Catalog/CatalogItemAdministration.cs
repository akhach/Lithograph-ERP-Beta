using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Catalog;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Catalog;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Catalog;

public sealed partial class CatalogAdministration
{
    public async Task<CatalogPage<ItemSummaryResponse>> ListItemsAsync(ItemListQuery query, CancellationToken cancellationToken = default)
    {
        var list = CleanList(query.Search, query.Kind, query.Page, query.PageSize);
        if (query.CategoryId is Guid categoryId)
        {
            var exists = await db.ParameterCategories.AnyAsync(category => category.Id == categoryId, cancellationToken);
            if (!exists)
            {
                throw NotFound();
            }
        }

        var filtered = db.CatalogItems.AsNoTracking().AsQueryable();
        if (query.CategoryId is Guid selectedId)
        {
            filtered = filtered.Where(item => item.CategoryId == selectedId);
        }

        if (list.Kind is not null)
        {
            var kind = list.Kind;
            filtered = filtered.Where(item => db.ParameterCategories.Any(category => category.Id == item.CategoryId && category.Kind == kind));
        }

        if (list.Pattern is not null)
        {
            var pattern = list.Pattern;
            filtered = filtered.Where(item => EF.Functions.ILike(item.Name, pattern, "\\"));
        }

        var total = await filtered.CountAsync(cancellationToken);
        if (total == 0)
        {
            return new CatalogPage<ItemSummaryResponse>([], list.Page, list.PageSize, 0);
        }

        var pageItems = await filtered
            .OrderBy(item => item.Name)
            .ThenBy(item => item.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .ToListAsync(cancellationToken);
        if (pageItems.Count == 0)
        {
            return new CatalogPage<ItemSummaryResponse>([], list.Page, list.PageSize, total);
        }

        var categoryIds = pageItems.Select(item => item.CategoryId).Distinct().ToArray();
        var categories = await db.ParameterCategories.AsNoTracking()
            .Where(category => categoryIds.Contains(category.Id))
            .ToDictionaryAsync(category => category.Id, cancellationToken);
        var rows = pageItems
            .Select(item =>
            {
                var category = categories[item.CategoryId];
                return new ItemSummaryResponse(item.Id, item.Name, category.Kind, category.Id, category.Name, item.Version);
            })
            .ToList();
        return new CatalogPage<ItemSummaryResponse>(rows, list.Page, list.PageSize, total);
    }

    public async Task<CatalogPage<CategoryOptionResponse>> ListCategoryOptionsAsync(CategoryOptionQuery query, CancellationToken cancellationToken = default)
    {
        var list = CleanList(query.Search, query.Kind, query.Page, query.PageSize);
        var filtered = db.ParameterCategories.AsNoTracking().Where(category => query.IncludeArchived || category.ArchivedAt == null);
        if (list.Kind is not null)
        {
            filtered = filtered.Where(category => category.Kind == list.Kind);
        }

        if (list.Pattern is not null)
        {
            filtered = filtered.Where(category => EF.Functions.ILike(category.Name, list.Pattern, "\\"));
        }

        var total = await filtered.CountAsync(cancellationToken);
        var rows = await filtered
            .OrderBy(category => category.Kind)
            .ThenBy(category => category.SortOrder)
            .ThenBy(category => category.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .Select(category => new CategoryOptionResponse(category.Id, category.Name, category.Kind, category.ArchivedAt != null, category.Version))
            .ToListAsync(cancellationToken);
        return new CatalogPage<CategoryOptionResponse>(rows, list.Page, list.PageSize, total);
    }

    public Task<ItemDetailResponse> GetItemAsync(Guid itemId, CancellationToken cancellationToken = default) =>
        ReadItemAsync(itemId, cancellationToken);

    public async Task<ItemDetailResponse> CreateItemAsync(Caller actor, ItemWrite request, CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.ManageParametersCode);
        var name = CatalogValidation.CleanName(request.Name, "name");
        Guid itemId = Guid.Empty;
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(CatalogAdvisoryLocks.Categories, token);
            var category = await LoadItemCategoryAsync(request.CategoryId, token);
            if (category.ArchivedAt is not null)
            {
                throw RequestException.Validation("categoryId", "This category is archived.");
            }

            var now = context.UtcNow;
            var item = new CatalogItem
            {
                Id = Guid.CreateVersion7(),
                CategoryId = category.Id,
                Name = name,
                Version = 1,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.CatalogItems.Add(item);
            ApplyItemValues(category, item, [], request.Values, now);
            await context.FlushAsync(ModuleNames.Catalog, token);
            itemId = item.Id;
        }, cancellationToken);
        return await ReadItemAsync(itemId, cancellationToken);
    }

    public async Task<ItemDetailResponse> UpdateItemAsync(Caller actor, Guid itemId, ItemUpdate request, CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.ManageParametersCode);
        var name = CatalogValidation.CleanName(request.Name, "name");
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(CatalogAdvisoryLocks.Categories, token);
            var item = await db.CatalogItems.SingleOrDefaultAsync(candidate => candidate.Id == itemId, token) ?? throw NotFound("item");
            if (item.Version != request.ExpectedVersion)
            {
                throw new RequestException(ErrorCodes.ConcurrencyConflict, "This record was changed by someone else. Reload and try again.", StatusCodes.Status409Conflict);
            }

            if (request.CategoryId != Guid.Empty && request.CategoryId != item.CategoryId)
            {
                throw RequestException.Validation("categoryId", CatalogValidation.CategoryStaysMessage);
            }

            var category = await LoadItemCategoryAsync(item.CategoryId, token);
            var existing = await db.FieldValues.Where(value => value.ItemId == item.Id).ToListAsync(token);
            var changed = item.Name != name;
            if (changed)
            {
                item.Name = name;
            }

            changed |= ApplyItemValues(category, item, existing, request.Values, context.UtcNow);
            if (changed)
            {
                item.Version += 1;
                item.UpdatedAt = context.UtcNow;
            }

            await context.FlushAsync(ModuleNames.Catalog, token);
        }, cancellationToken);
        return await ReadItemAsync(itemId, cancellationToken);
    }

    private async Task<ParameterCategory> LoadItemCategoryAsync(Guid categoryId, CancellationToken cancellationToken) =>
        await db.ParameterCategories
            .Include(category => category.Fields).ThenInclude(field => field.Versions).ThenInclude(version => version.Choices)
            .SingleOrDefaultAsync(category => category.Id == categoryId, cancellationToken) ?? throw NotFound();

    private async Task<ItemDetailResponse> ReadItemAsync(Guid itemId, CancellationToken cancellationToken)
    {
        var item = await db.CatalogItems.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == itemId, cancellationToken) ?? throw NotFound("item");
        var category = await db.ParameterCategories.AsNoTracking()
            .Include(candidate => candidate.Fields).ThenInclude(field => field.Versions).ThenInclude(version => version.Choices)
            .SingleAsync(candidate => candidate.Id == item.CategoryId, cancellationToken);
        var values = await db.FieldValues.AsNoTracking().Where(value => value.ItemId == item.Id).ToListAsync(cancellationToken);
        return ToDetail(item, category, values);
    }

    private bool ApplyItemValues(
        ParameterCategory category,
        CatalogItem item,
        List<FieldValue> existing,
        IReadOnlyList<ItemValueInput>? submitted,
        DateTimeOffset now)
    {
        var inputs = submitted ?? [];
        if (inputs.Select(input => input.FieldId).Distinct().Count() != inputs.Count)
        {
            throw RequestException.Validation("values", "Each field can be saved once.");
        }

        var changed = false;
        foreach (var input in inputs)
        {
            var field = category.Fields.SingleOrDefault(candidate => candidate.Id == input.FieldId)
                ?? throw RequestException.Validation("values", "That field is not on this item's category.");
            if (field.ArchivedAt is not null)
            {
                throw RequestException.Validation("values", "An archived field keeps its saved value and cannot be edited.");
            }

            var current = Current(field);
            if (input.VersionId is Guid versionId && versionId != current.Id)
            {
                throw RequestException.Validation("versionId", CatalogValidation.CurrentVersionMessage);
            }

            var currentValue = existing.SingleOrDefault(value => value.VersionId == current.Id);
            var shape = CleanItemShape(current, input, currentValue);
            changed |= AssignCurrentValue(item, existing, current, currentValue, shape, field, now);
        }

        foreach (var field in category.Fields.Where(candidate => candidate.ArchivedAt is null))
        {
            if (inputs.Any(input => input.FieldId == field.Id))
            {
                continue;
            }

            var current = Current(field);
            if (existing.Any(value => value.VersionId == current.Id))
            {
                continue;
            }

            var fallback = DefaultShape(field, current);
            if (fallback is null)
            {
                if (field.IsRequired)
                {
                    throw RequestException.Validation("values", $"{field.Label} is required.");
                }

                continue;
            }

            changed |= AssignCurrentValue(item, existing, current, null, fallback, field, now);
        }

        return changed;
    }

    private bool AssignCurrentValue(
        CatalogItem item,
        List<FieldValue> existing,
        FieldDefinitionVersion current,
        FieldValue? currentValue,
        StoredShape? shape,
        FieldDefinition field,
        DateTimeOffset now)
    {
        if (shape is null)
        {
            if (field.IsRequired)
            {
                throw RequestException.Validation("values", $"{field.Label} is required.");
            }

            if (currentValue is null)
            {
                return false;
            }

            db.FieldValues.Remove(currentValue);
            existing.Remove(currentValue);
            return true;
        }

        if (currentValue is null)
        {
            var created = new FieldValue
            {
                Id = Guid.CreateVersion7(),
                VersionId = current.Id,
                ItemId = item.Id,
                TextValue = shape.Text,
                NumberValue = shape.Number,
                BooleanValue = shape.Boolean,
                WidthValue = shape.Width,
                HeightValue = shape.Height,
                ChoiceId = shape.ChoiceId,
                CreatedAt = now,
            };
            db.FieldValues.Add(created);
            existing.Add(created);
            return true;
        }

        if (SameShape(currentValue, shape))
        {
            return false;
        }

        currentValue.TextValue = shape.Text;
        currentValue.NumberValue = shape.Number;
        currentValue.BooleanValue = shape.Boolean;
        currentValue.WidthValue = shape.Width;
        currentValue.HeightValue = shape.Height;
        currentValue.ChoiceId = shape.ChoiceId;
        return true;
    }

    private static StoredShape? CleanItemShape(FieldDefinitionVersion current, ItemValueInput input, FieldValue? existing)
    {
        var probe = new FieldValueWrite(input.Text, input.Number, input.Boolean, input.Width, input.Height, input.ChoiceId);
        switch (current.FieldType)
        {
            case CatalogRules.Text:
                RejectExtra(probe, text: true);
                var text = CatalogValidation.CleanOptionalText(input.Text, "text");
                return text is null ? null : new StoredShape(text, null, null, null, null, null);
            case CatalogRules.Number:
                RejectExtra(probe, number: true);
                var number = CatalogValidation.CleanOptionalNumber(input.Number, "number");
                return number is null ? null : new StoredShape(null, number, null, null, null, null);
            case CatalogRules.YesNo:
                RejectExtra(probe, boolean: true);
                return input.Boolean is null ? null : new StoredShape(null, null, input.Boolean, null, null, null);
            case CatalogRules.Dimensions:
                RejectExtra(probe, dimensions: true);
                var size = CleanItemDimensions(input.Width, input.Height);
                return size is null ? null : new StoredShape(null, null, null, size.Value.Width, size.Value.Height, null);
            case CatalogRules.Choice:
                RejectExtra(probe, choice: true);
                if (input.ChoiceId is null)
                {
                    return null;
                }

                var choice = current.Choices.SingleOrDefault(candidate => candidate.Id == input.ChoiceId)
                    ?? throw RequestException.Validation("choiceId", "Choose one of this field's choices.");
                if (choice.ArchivedAt is not null && existing?.ChoiceId != choice.Id)
                {
                    throw RequestException.Validation("choiceId", "Choose one of this field's choices.");
                }

                return new StoredShape(null, null, null, null, null, choice.Id);
            default:
                throw RequestException.Validation("fieldType", "Choose a field type.");
        }
    }

    private static (decimal Width, decimal Height)? CleanItemDimensions(decimal? width, decimal? height)
    {
        if (width is null && height is null)
        {
            return null;
        }

        var cleanWidth = CatalogValidation.CleanOptionalNumber(width, "width") ?? throw RequestException.Validation("width", "Enter both width and height.");
        var cleanHeight = CatalogValidation.CleanOptionalNumber(height, "height") ?? throw RequestException.Validation("height", "Enter both width and height.");
        if (cleanWidth <= 0)
        {
            throw RequestException.Validation("width", "Enter a width greater than 0.");
        }

        if (cleanHeight <= 0)
        {
            throw RequestException.Validation("height", "Enter a height greater than 0.");
        }

        return (cleanWidth, cleanHeight);
    }

    private static StoredShape? DefaultShape(FieldDefinition field, FieldDefinitionVersion current) => current.FieldType switch
    {
        CatalogRules.Text when field.DefaultText is not null => new StoredShape(field.DefaultText, null, null, null, null, null),
        CatalogRules.Number when field.DefaultNumber is not null => new StoredShape(null, field.DefaultNumber, null, null, null, null),
        CatalogRules.YesNo when field.DefaultBoolean is not null => new StoredShape(null, null, field.DefaultBoolean, null, null, null),
        CatalogRules.Dimensions when field.DefaultWidth is not null && field.DefaultHeight is not null => new StoredShape(null, null, null, field.DefaultWidth, field.DefaultHeight, null),
        CatalogRules.Choice when current.Choices.Any(choice => choice.Id == field.DefaultChoiceId && choice.ArchivedAt is null) => new StoredShape(null, null, null, null, null, field.DefaultChoiceId),
        _ => null,
    };

    private static bool SameShape(FieldValue value, StoredShape shape) =>
        value.TextValue == shape.Text
        && value.NumberValue == shape.Number
        && value.BooleanValue == shape.Boolean
        && value.WidthValue == shape.Width
        && value.HeightValue == shape.Height
        && value.ChoiceId == shape.ChoiceId;

    private static ItemDetailResponse ToDetail(CatalogItem item, ParameterCategory category, List<FieldValue> values) => new(
        item.Id,
        item.Name,
        category.Kind,
        category.Id,
        category.Name,
        category.ArchivedAt is not null,
        item.Version,
        category.Fields
            .OrderBy(field => field.SortOrder)
            .ThenBy(field => field.Id)
            .Select(field => ToItemField(field, values))
            .ToArray());

    private static ItemFieldResponse ToItemField(FieldDefinition field, List<FieldValue> values)
    {
        var current = field.Versions.Single(version => version.IsCurrent);
        var stored = new List<ItemStoredValueResponse>();
        foreach (var version in field.Versions.OrderBy(version => version.Sequence))
        {
            var value = values.SingleOrDefault(candidate => candidate.VersionId == version.Id);
            var archived = field.ArchivedAt is not null;
            if (value is null)
            {
                if (!version.IsCurrent || archived)
                {
                    continue;
                }

                stored.Add(EmptySlot(version, readOnly: false));
                continue;
            }

            var choice = version.Choices.SingleOrDefault(candidate => candidate.Id == value.ChoiceId);
            stored.Add(new ItemStoredValueResponse(
                value.Id,
                version.Id,
                version.Sequence,
                version.FieldType,
                version.Unit,
                version.IsCurrent,
                archived || !version.IsCurrent,
                value.TextValue,
                value.NumberValue,
                value.BooleanValue,
                value.WidthValue,
                value.HeightValue,
                value.ChoiceId,
                choice?.Label));
        }

        if (field.ArchivedAt is not null && stored.Count == 0)
        {
            stored.Add(EmptySlot(current, readOnly: true));
        }

        return new ItemFieldResponse(
            field.Id,
            field.Label,
            field.SortOrder,
            field.IsRequired,
            field.ArchivedAt is not null,
            field.DefaultText,
            field.DefaultNumber,
            field.DefaultBoolean,
            field.DefaultWidth,
            field.DefaultHeight,
            field.DefaultChoiceId,
            current.Choices
                .OrderBy(choice => choice.SortOrder)
                .ThenBy(choice => choice.Id)
                .Select(choice => new ItemChoiceResponse(choice.Id, choice.Label, choice.ArchivedAt is not null))
                .ToArray(),
            stored.ToArray());
    }

    private static ItemStoredValueResponse EmptySlot(FieldDefinitionVersion version, bool readOnly) => new(
        null,
        version.Id,
        version.Sequence,
        version.FieldType,
        version.Unit,
        version.IsCurrent,
        readOnly,
        null,
        null,
        null,
        null,
        null,
        null,
        null);

    private static (string? Pattern, string? Kind, int Page, int PageSize) CleanList(string? search, string? kind, int page, int pageSize)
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
        if (term is { Length: > CatalogRules.NameMax })
        {
            throw RequestException.Validation("search", $"Enter a search up to {CatalogRules.NameMax} characters.");
        }

        var pattern = string.IsNullOrEmpty(term)
            ? null
            : "%" + term.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
        var cleanedKind = string.IsNullOrWhiteSpace(kind) || kind.Trim().Equals("all", StringComparison.OrdinalIgnoreCase)
            ? null
            : CatalogValidation.CleanKind(kind);
        return (pattern, cleanedKind, page, pageSize);
    }

    private sealed record StoredShape(string? Text, decimal? Number, bool? Boolean, decimal? Width, decimal? Height, Guid? ChoiceId);
}
