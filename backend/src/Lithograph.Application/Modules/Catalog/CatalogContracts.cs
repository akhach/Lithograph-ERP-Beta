using Lithograph.Application.Modules.Access;

namespace Lithograph.Application.Modules.Catalog;

public interface ICatalogAdministration
{
    Task<CategoryResponse[]> ListAsync(CancellationToken cancellationToken = default);

    Task<CategoryResponse[]> CreateCategoryAsync(Caller actor, CategoryWrite request, CancellationToken cancellationToken = default);

    Task<CategoryResponse[]> RenameCategoryAsync(Caller actor, Guid categoryId, CategoryRename request, CancellationToken cancellationToken = default);

    Task<CategoryResponse[]> RemoveCategoryAsync(Caller actor, Guid categoryId, int expectedVersion, CancellationToken cancellationToken = default);

    Task<CategoryResponse[]> ReorderCategoriesAsync(Caller actor, CategoryOrderWrite request, CancellationToken cancellationToken = default);

    Task<CategoryResponse[]> AddFieldAsync(Caller actor, Guid categoryId, FieldWrite request, CancellationToken cancellationToken = default);

    Task<CategoryResponse[]> UpdateFieldAsync(Caller actor, Guid categoryId, Guid fieldId, FieldWrite request, CancellationToken cancellationToken = default);

    Task<CategoryResponse[]> RemoveFieldAsync(Caller actor, Guid categoryId, Guid fieldId, int expectedVersion, CancellationToken cancellationToken = default);

    Task<CategoryResponse[]> ReorderFieldsAsync(Caller actor, Guid categoryId, FieldOrderWrite request, CancellationToken cancellationToken = default);

    Task<CategoryResponse[]> RecordValueAsync(Caller actor, Guid fieldId, FieldValueWrite request, CancellationToken cancellationToken = default);

    Task<CatalogPage<ItemSummaryResponse>> ListItemsAsync(ItemListQuery query, CancellationToken cancellationToken = default);

    Task<CatalogPage<CategoryOptionResponse>> ListCategoryOptionsAsync(CategoryOptionQuery query, CancellationToken cancellationToken = default);

    Task<ItemDetailResponse> GetItemAsync(Guid itemId, CancellationToken cancellationToken = default);

    Task<ItemDetailResponse> CreateItemAsync(Caller actor, ItemWrite request, CancellationToken cancellationToken = default);

    Task<ItemDetailResponse> UpdateItemAsync(Caller actor, Guid itemId, ItemUpdate request, CancellationToken cancellationToken = default);
}

public sealed record CatalogPage<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

public sealed record ItemListQuery(string? Search, string? Kind, Guid? CategoryId, int Page, int PageSize);

public sealed record CategoryOptionQuery(string? Search, string? Kind, bool IncludeArchived, int Page, int PageSize);

public sealed record CategoryOptionResponse(Guid Id, string Name, string Kind, bool Archived, int Version);

public sealed record ItemValueInput(
    Guid FieldId,
    Guid? VersionId,
    string? Text,
    decimal? Number,
    bool? Boolean,
    decimal? Width,
    decimal? Height,
    Guid? ChoiceId);

public sealed record ItemWrite(string? Name, Guid CategoryId, IReadOnlyList<ItemValueInput>? Values);

public sealed record ItemUpdate(string? Name, Guid CategoryId, int ExpectedVersion, IReadOnlyList<ItemValueInput>? Values);

public sealed record ItemSummaryResponse(Guid Id, string Name, string Kind, Guid CategoryId, string CategoryName, int Version);

public sealed record ItemChoiceResponse(Guid Id, string Label, bool Archived);

public sealed record ItemStoredValueResponse(
    Guid? Id,
    Guid VersionId,
    int Sequence,
    string FieldType,
    string? Unit,
    bool IsCurrent,
    bool ReadOnly,
    string? Text,
    decimal? Number,
    bool? Boolean,
    decimal? Width,
    decimal? Height,
    Guid? ChoiceId,
    string? ChoiceLabel);

public sealed record ItemFieldResponse(
    Guid Id,
    string Label,
    int SortOrder,
    bool IsRequired,
    bool Archived,
    string? DefaultText,
    decimal? DefaultNumber,
    bool? DefaultBoolean,
    decimal? DefaultWidth,
    decimal? DefaultHeight,
    Guid? DefaultChoiceId,
    ItemChoiceResponse[] Choices,
    ItemStoredValueResponse[] Values);

public sealed record ItemDetailResponse(
    Guid Id,
    string Name,
    string Kind,
    Guid CategoryId,
    string CategoryName,
    bool CategoryArchived,
    int Version,
    ItemFieldResponse[] Fields);

public sealed record CategoryWrite(string? Name, string? Kind);

public sealed record CategoryRename(string? Name, int ExpectedVersion);

public sealed record CategoryOrderItem(Guid Id, int ExpectedVersion);

public sealed record CategoryOrderWrite(string? Kind, IReadOnlyList<CategoryOrderItem>? Items);

public sealed record ChoiceWrite(Guid? Id, string? Label, bool IsDefault = false);

public sealed record FieldWrite(
    int ExpectedVersion,
    string? Label,
    string? FieldType,
    string? Unit,
    bool IsRequired,
    bool NewVersion,
    string? DefaultText,
    decimal? DefaultNumber,
    bool? DefaultBoolean,
    decimal? DefaultWidth,
    decimal? DefaultHeight,
    Guid? DefaultChoiceId,
    IReadOnlyList<ChoiceWrite>? Choices);

public sealed record FieldOrderWrite(int ExpectedVersion, IReadOnlyList<Guid>? FieldIds);

public sealed record FieldValueWrite(
    string? Text,
    decimal? Number,
    bool? Boolean,
    decimal? Width,
    decimal? Height,
    Guid? ChoiceId);

public sealed record CategoryResponse(
    Guid Id,
    string Name,
    string Kind,
    int SortOrder,
    int Version,
    DateTimeOffset? ArchivedAt,
    FieldResponse[] Fields);

public sealed record FieldResponse(
    Guid Id,
    string Label,
    int SortOrder,
    bool IsRequired,
    DateTimeOffset? ArchivedAt,
    string? DefaultText,
    decimal? DefaultNumber,
    bool? DefaultBoolean,
    decimal? DefaultWidth,
    decimal? DefaultHeight,
    Guid? DefaultChoiceId,
    FieldVersionResponse[] Versions);

public sealed record FieldVersionResponse(
    Guid Id,
    int Sequence,
    string FieldType,
    string? Unit,
    bool IsCurrent,
    FieldChoiceResponse[] Choices,
    FieldValueResponse[] Values);

public sealed record FieldChoiceResponse(Guid Id, string Label, int SortOrder, DateTimeOffset? ArchivedAt);

public sealed record FieldValueResponse(
    Guid Id,
    string? Text,
    decimal? Number,
    bool? Boolean,
    decimal? Width,
    decimal? Height,
    Guid? ChoiceId,
    Guid? ItemId);
