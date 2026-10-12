using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Catalog;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Catalog;

[ApiController]
[Route("api/catalog")]
public sealed class CatalogController(ICatalogAdministration catalog, ICallerAccess callers) : ControllerBase
{
    [HttpGet("categories")]
    public async Task<CategoryResponse[]> List(CancellationToken cancellationToken)
    {
        var caller = await RequireCallerAsync(cancellationToken);
        if (!caller.Permissions.Contains(PermissionCatalog.ViewParametersCode)
            && !caller.Permissions.Contains(PermissionCatalog.ManageParametersCode))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission to do that.", StatusCodes.Status403Forbidden);
        }

        return await catalog.ListAsync(cancellationToken);
    }

    [HttpPost("categories")]
    [Authorize(Policy = PermissionCatalog.ManageParametersCode)]
    public async Task<CategoryResponse[]> Create([FromBody] CategoryBody request, CancellationToken cancellationToken) =>
        await catalog.CreateCategoryAsync(await RequireCallerAsync(cancellationToken), new CategoryWrite(request.Name, request.Kind), cancellationToken);

    [HttpPut("categories/{categoryId:guid}")]
    [Authorize(Policy = PermissionCatalog.ManageParametersCode)]
    public async Task<CategoryResponse[]> Rename(Guid categoryId, [FromBody] CategoryRenameBody request, CancellationToken cancellationToken) =>
        await catalog.RenameCategoryAsync(await RequireCallerAsync(cancellationToken), categoryId, new CategoryRename(request.Name, request.ExpectedVersion), cancellationToken);

    [HttpPost("categories/{categoryId:guid}/remove")]
    [Authorize(Policy = PermissionCatalog.ManageParametersCode)]
    public async Task<CategoryResponse[]> Remove(Guid categoryId, [FromBody] VersionBody request, CancellationToken cancellationToken) =>
        await catalog.RemoveCategoryAsync(await RequireCallerAsync(cancellationToken), categoryId, request.ExpectedVersion, cancellationToken);

    [HttpPut("categories/order")]
    [Authorize(Policy = PermissionCatalog.ManageParametersCode)]
    public async Task<CategoryResponse[]> ReorderCategories([FromBody] CategoryOrderBody request, CancellationToken cancellationToken) =>
        await catalog.ReorderCategoriesAsync(
            await RequireCallerAsync(cancellationToken),
            new CategoryOrderWrite(request.Kind, request.Items?.Select(item => new CategoryOrderItem(item.Id, item.ExpectedVersion)).ToArray()),
            cancellationToken);

    [HttpPost("categories/{categoryId:guid}/fields")]
    [Authorize(Policy = PermissionCatalog.ManageParametersCode)]
    public async Task<CategoryResponse[]> AddField(Guid categoryId, [FromBody] FieldBody request, CancellationToken cancellationToken) =>
        await catalog.AddFieldAsync(await RequireCallerAsync(cancellationToken), categoryId, request.ToWrite(), cancellationToken);

    [HttpPut("categories/{categoryId:guid}/fields/order")]
    [Authorize(Policy = PermissionCatalog.ManageParametersCode)]
    public async Task<CategoryResponse[]> ReorderFields(Guid categoryId, [FromBody] FieldOrderBody request, CancellationToken cancellationToken) =>
        await catalog.ReorderFieldsAsync(await RequireCallerAsync(cancellationToken), categoryId, new FieldOrderWrite(request.ExpectedVersion, request.FieldIds), cancellationToken);

    [HttpPut("categories/{categoryId:guid}/fields/{fieldId:guid}")]
    [Authorize(Policy = PermissionCatalog.ManageParametersCode)]
    public async Task<CategoryResponse[]> UpdateField(Guid categoryId, Guid fieldId, [FromBody] FieldBody request, CancellationToken cancellationToken) =>
        await catalog.UpdateFieldAsync(await RequireCallerAsync(cancellationToken), categoryId, fieldId, request.ToWrite(), cancellationToken);

    [HttpPost("categories/{categoryId:guid}/fields/{fieldId:guid}/remove")]
    [Authorize(Policy = PermissionCatalog.ManageParametersCode)]
    public async Task<CategoryResponse[]> RemoveField(Guid categoryId, Guid fieldId, [FromBody] VersionBody request, CancellationToken cancellationToken) =>
        await catalog.RemoveFieldAsync(await RequireCallerAsync(cancellationToken), categoryId, fieldId, request.ExpectedVersion, cancellationToken);

    [HttpGet("category-options")]
    public async Task<CatalogPage<CategoryOptionResponse>> CategoryOptions(
        [FromQuery] string? search,
        [FromQuery] string? kind,
        [FromQuery] bool includeArchived,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        await RequireReaderAsync(cancellationToken);
        return await catalog.ListCategoryOptionsAsync(new CategoryOptionQuery(search, kind, includeArchived, page, pageSize), cancellationToken);
    }

    [HttpGet("items")]
    public async Task<CatalogPage<ItemSummaryResponse>> ListItems(
        [FromQuery] string? search,
        [FromQuery] string? kind,
        [FromQuery] Guid? categoryId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        await RequireReaderAsync(cancellationToken);
        return await catalog.ListItemsAsync(new ItemListQuery(search, kind, categoryId, page, pageSize), cancellationToken);
    }

    [HttpGet("items/{itemId:guid}")]
    public async Task<ItemDetailResponse> GetItem(Guid itemId, CancellationToken cancellationToken)
    {
        await RequireReaderAsync(cancellationToken);
        return await catalog.GetItemAsync(itemId, cancellationToken);
    }

    [HttpPost("items")]
    [Authorize(Policy = PermissionCatalog.ManageParametersCode)]
    public async Task<ItemDetailResponse> CreateItem([FromBody] ItemBody request, CancellationToken cancellationToken) =>
        await catalog.CreateItemAsync(
            await RequireCallerAsync(cancellationToken),
            new ItemWrite(request.Name, request.CategoryId, request.Values?.Select(value => value.ToInput()).ToArray()),
            cancellationToken);

    [HttpPut("items/{itemId:guid}")]
    [Authorize(Policy = PermissionCatalog.ManageParametersCode)]
    public async Task<ItemDetailResponse> UpdateItem(Guid itemId, [FromBody] ItemUpdateBody request, CancellationToken cancellationToken) =>
        await catalog.UpdateItemAsync(
            await RequireCallerAsync(cancellationToken),
            itemId,
            new ItemUpdate(request.Name, request.CategoryId, request.ExpectedVersion, request.Values?.Select(value => value.ToInput()).ToArray()),
            cancellationToken);

    [HttpPost("fields/{fieldId:guid}/values")]
    [Authorize(Policy = PermissionCatalog.ManageParametersCode)]
    public async Task<CategoryResponse[]> RecordValue(Guid fieldId, [FromBody] FieldValueBody request, CancellationToken cancellationToken) =>
        await catalog.RecordValueAsync(
            await RequireCallerAsync(cancellationToken),
            fieldId,
            new FieldValueWrite(request.Text, request.Number, request.Boolean, request.Width, request.Height, request.ChoiceId),
            cancellationToken);

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    private async Task RequireReaderAsync(CancellationToken cancellationToken)
    {
        var caller = await RequireCallerAsync(cancellationToken);
        if (!caller.Permissions.Contains(PermissionCatalog.ViewParametersCode)
            && !caller.Permissions.Contains(PermissionCatalog.ManageParametersCode))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission to do that.", StatusCodes.Status403Forbidden);
        }
    }

    public sealed class CategoryBody
    {
        public string? Name { get; set; }

        public string? Kind { get; set; }
    }

    public sealed class CategoryRenameBody
    {
        public string? Name { get; set; }

        public int ExpectedVersion { get; set; }
    }

    public sealed class VersionBody
    {
        public int ExpectedVersion { get; set; }
    }

    public sealed class CategoryOrderItemBody
    {
        public Guid Id { get; set; }

        public int ExpectedVersion { get; set; }
    }

    public sealed class CategoryOrderBody
    {
        public string? Kind { get; set; }

        public CategoryOrderItemBody[]? Items { get; set; }
    }

    public sealed class ChoiceBody
    {
        public Guid? Id { get; set; }

        public string? Label { get; set; }

        public bool IsDefault { get; set; }
    }

    public sealed class FieldBody
    {
        public int ExpectedVersion { get; set; }

        public string? Label { get; set; }

        public string? FieldType { get; set; }

        public string? Unit { get; set; }

        public bool IsRequired { get; set; }

        public bool NewVersion { get; set; }

        public string? DefaultText { get; set; }

        public decimal? DefaultNumber { get; set; }

        public bool? DefaultBoolean { get; set; }

        public decimal? DefaultWidth { get; set; }

        public decimal? DefaultHeight { get; set; }

        public Guid? DefaultChoiceId { get; set; }

        public ChoiceBody[]? Choices { get; set; }

        public FieldWrite ToWrite() => new(
            ExpectedVersion,
            Label,
            FieldType,
            Unit,
            IsRequired,
            NewVersion,
            DefaultText,
            DefaultNumber,
            DefaultBoolean,
            DefaultWidth,
            DefaultHeight,
            DefaultChoiceId,
            Choices?.Select(choice => new ChoiceWrite(choice.Id, choice.Label, choice.IsDefault)).ToArray());
    }

    public sealed class FieldOrderBody
    {
        public int ExpectedVersion { get; set; }

        public Guid[]? FieldIds { get; set; }
    }

    public sealed class FieldValueBody
    {
        public string? Text { get; set; }

        public decimal? Number { get; set; }

        public bool? Boolean { get; set; }

        public decimal? Width { get; set; }

        public decimal? Height { get; set; }

        public Guid? ChoiceId { get; set; }
    }

    public sealed class ItemValueBody
    {
        public Guid FieldId { get; set; }

        public Guid? VersionId { get; set; }

        public string? Text { get; set; }

        public decimal? Number { get; set; }

        public bool? Boolean { get; set; }

        public decimal? Width { get; set; }

        public decimal? Height { get; set; }

        public Guid? ChoiceId { get; set; }

        public ItemValueInput ToInput() => new(FieldId, VersionId, Text, Number, Boolean, Width, Height, ChoiceId);
    }

    public sealed class ItemBody
    {
        public string? Name { get; set; }

        public Guid CategoryId { get; set; }

        public ItemValueBody[]? Values { get; set; }
    }

    public sealed class ItemUpdateBody
    {
        public string? Name { get; set; }

        public Guid CategoryId { get; set; }

        public int ExpectedVersion { get; set; }

        public ItemValueBody[]? Values { get; set; }
    }
}
