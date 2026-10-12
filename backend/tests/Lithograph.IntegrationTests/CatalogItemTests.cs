using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Modules.Catalog;
using Lithograph.Domain.Modules.Access;
using Lithograph.IntegrationTests.Infrastructure;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class CatalogItemTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";

    [Fact]
    public async Task Items_StayInsideTheirCategory_AndRejectInvalidValues()
    {
        await fixture.ResetAsync();
        using var anonymous = fixture.Factory.CreateClient();
        var anon = await anonymous.GetAsync("/api/catalog/items", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(anon, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        var hiddenOptions = await anonymous.GetAsync("/api/catalog/category-options", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(hiddenOptions, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");

        using var director = await DirectorClientAsync();
        var paper = await AddFieldAsync(director, await CreateCategoryAsync(director, "Paper", "material"), "Weight", "number", "gsm", true);
        paper = await AddFieldAsync(director, paper, "Color", "text", null, false, defaultText: "White");
        paper = await AddFieldAsync(director, paper, "Finish", "choice", null, true, choices: [new { label = "Uncoated", isDefault = true }, new { label = "Gloss", isDefault = false }]);
        paper = await AddFieldAsync(director, paper, "Sheet", "dimensions", "mm", false);
        var finishing = await AddFieldAsync(director, await CreateCategoryAsync(director, "Finishing", "service"), "Task", "text", null, true);
        var categoryVersion = paper.Version;

        var weight = paper.Fields.Single(field => field.Label == "Weight");
        var finish = paper.Fields.Single(field => field.Label == "Finish");
        var uncoated = finish.Versions.Single().Choices.Single(choice => choice.Label == "Uncoated").Id;
        var missing = await AuthClient.PostAsync(director, "/api/catalog/items", new { name = "Offset paper", categoryId = paper.Id, values = Array.Empty<object>() });
        var missingError = await AuthClient.AssertErrorAsync(missing, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        Assert.Equal("Weight is required.", missingError.Errors!["values"][0]);

        var created = await CreateItemAsync(director, "Offset paper", paper.Id, [Value(weight.Id, weight.Versions.Single().Id, number: 80), Value(finish.Id, finish.Versions.Single().Id, choiceId: uncoated)]);
        Assert.Equal("White", created.Fields.Single(field => field.Label == "Color").Values.Single().Text);
        Assert.Equal(80m, created.Fields.Single(field => field.Label == "Weight").Values.Single().Number);
        Assert.Equal(uncoated, created.Fields.Single(field => field.Label == "Finish").Values.Single().ChoiceId);
        Assert.Equal(categoryVersion, (await GetCategoryAsync(director, paper.Id)).Version);

        var sheet = paper.Fields.Single(field => field.Label == "Sheet");
        var partialSize = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/catalog/items/{created.Id}", new
        {
            name = created.Name,
            categoryId = paper.Id,
            expectedVersion = created.Version,
            values = new[] { Value(sheet.Id, sheet.Versions.Single().Id, width: 10m) },
        });
        await AuthClient.AssertErrorAsync(partialSize, HttpStatusCode.BadRequest, "VALIDATION_FAILED");

        var badChoice = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/catalog/items/{created.Id}", new
        {
            name = created.Name,
            categoryId = paper.Id,
            expectedVersion = created.Version,
            values = new[] { Value(finish.Id, finish.Versions.Single().Id, choiceId: Guid.NewGuid()) },
        });
        var choiceError = await AuthClient.AssertErrorAsync(badChoice, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        Assert.Equal("Choose one of this field's choices.", choiceError.Errors!["choiceId"][0]);

        var task = finishing.Fields.Single();
        var serviceItem = await CreateItemAsync(director, "Wire binding", finishing.Id, [Value(task.Id, task.Versions.Single().Id, text: "Bind")]);
        var filtered = await ListItemsAsync(director, $"categoryId={paper.Id}");
        Assert.Equal(1, filtered.Total);
        Assert.Equal("Offset paper", filtered.Items[0].Name);
        Assert.DoesNotContain(filtered.Items, item => item.Id == serviceItem.Id);
        var services = await ListItemsAsync(director, "kind=service");
        Assert.Equal(new[] { serviceItem.Id }, services.Items.Select(item => item.Id).ToArray());

        var spare = await CreateCategoryAsync(director, "Spare", "material");
        var spareItem = await CreateItemAsync(director, "Spare item", spare.Id, []);
        var removed = await SendCategoriesAsync(director, HttpMethod.Post, $"/api/catalog/categories/{spare.Id}/remove", new { expectedVersion = spare.Version });
        Assert.NotNull(removed.Single(category => category.Id == spare.Id).ArchivedAt);
        Assert.Equal(spare.Id, (await GetItemAsync(director, spareItem.Id)).CategoryId);
    }

    [Fact]
    public async Task Items_KeepOldVersions_AndRejectCategoryMovesAndStaleSaves()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var paper = await AddFieldAsync(director, await CreateCategoryAsync(director, "Paper", "material"), "Weight", "number", "mm", true);
        var other = await CreateCategoryAsync(director, "Finishing", "service");
        var weight = paper.Fields.Single();
        var currentId = weight.Versions.Single().Id;
        var item = await CreateItemAsync(director, "Offset paper", paper.Id, [Value(weight.Id, currentId, number: 12)]);
        var stored = item.Fields.Single().Values.Single();
        Assert.Equal(12m, stored.Number);
        Assert.False(stored.ReadOnly);

        paper = (await SendCategoriesAsync(director, HttpMethod.Put, $"/api/catalog/categories/{paper.Id}/fields/{weight.Id}", FieldPayload(paper, "Weight", "number", "gsm", true, newVersion: true))).Single(category => category.Id == paper.Id);
        item = await GetItemAsync(director, item.Id);
        var oldValue = item.Fields.Single().Values.Single(value => value.Id == stored.Id);
        var currentSlot = item.Fields.Single().Values.Single(value => value.IsCurrent);
        Assert.Equal(12m, oldValue.Number);
        Assert.Equal("mm", oldValue.Unit);
        Assert.True(oldValue.ReadOnly);
        Assert.Equal("gsm", currentSlot.Unit);
        Assert.Null(currentSlot.Number);
        Assert.False(currentSlot.ReadOnly);

        var rejected = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/catalog/items/{item.Id}", new
        {
            name = item.Name,
            categoryId = paper.Id,
            expectedVersion = item.Version,
            values = new[] { Value(weight.Id, oldValue.VersionId, number: 5) },
        });
        var versionError = await AuthClient.AssertErrorAsync(rejected, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        Assert.Equal(CatalogValidation.CurrentVersionMessage, versionError.Errors!["versionId"][0]);
        Assert.Equal(stored.Id, (await GetItemAsync(director, item.Id)).Fields.Single().Values.Single(value => value.Id is not null).Id);

        item = await UpdateItemAsync(director, item, [Value(weight.Id, currentSlot.VersionId, number: 5)]);
        var values = item.Fields.Single().Values.OrderBy(value => value.Sequence).ToArray();
        Assert.Equal(stored.Id, values[0].Id);
        Assert.Equal(12m, values[0].Number);
        Assert.Equal("mm", values[0].Unit);
        Assert.Equal(5m, values[1].Number);
        Assert.Equal("gsm", values[1].Unit);

        paper = (await SendCategoriesAsync(director, HttpMethod.Post, $"/api/catalog/categories/{paper.Id}/fields/{weight.Id}/remove", new { expectedVersion = paper.Version })).Single(category => category.Id == paper.Id);
        item = await GetItemAsync(director, item.Id);
        Assert.All(item.Fields.Single().Values.Where(value => value.Id is not null), value => Assert.True(value.ReadOnly));
        var renamedResponse = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/catalog/items/{item.Id}", new
        {
            name = "Offset sheet",
            categoryId = paper.Id,
            expectedVersion = item.Version,
            values = Array.Empty<object>(),
        });
        var renamed = await ReadItemAsync(renamedResponse);
        Assert.Equal("Offset sheet", renamed.Name);
        var edited = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/catalog/items/{item.Id}", new
        {
            name = "Changed",
            categoryId = paper.Id,
            expectedVersion = renamed.Version,
            values = new[] { Value(weight.Id, currentSlot.VersionId, number: 9) },
        });
        await AuthClient.AssertErrorAsync(edited, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        var afterArchive = await GetItemAsync(director, item.Id);
        Assert.Equal("Offset sheet", afterArchive.Name);
        Assert.Equal(12m, afterArchive.Fields.Single().Values.Single(value => value.Sequence == 1).Number);
        Assert.Equal(5m, afterArchive.Fields.Single().Values.Single(value => value.Sequence == 2).Number);

        var moved = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/catalog/items/{item.Id}", new
        {
            name = afterArchive.Name,
            categoryId = other.Id,
            expectedVersion = afterArchive.Version,
            values = Array.Empty<object>(),
        });
        var moveError = await AuthClient.AssertErrorAsync(moved, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        Assert.Equal(CatalogValidation.CategoryStaysMessage, moveError.Errors!["categoryId"][0]);
        Assert.Equal(paper.Id, (await GetItemAsync(director, item.Id)).CategoryId);

        var stale = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/catalog/items/{item.Id}", new
        {
            name = "Someone else",
            categoryId = paper.Id,
            expectedVersion = item.Version,
            values = Array.Empty<object>(),
        });
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT");
        Assert.Equal("Offset sheet", (await GetItemAsync(director, item.Id)).Name);
    }

    [Fact]
    public async Task ItemsAndCategories_SearchPastTheFirstPage_AndEnforcePermissions()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var paper = await CreateCategoryAsync(director, "Paper", "material");
        var finishing = await CreateCategoryAsync(director, "Finishing", "service");
        for (var index = 1; index <= 51; index++)
        {
            await CreateItemAsync(director, $"Roll {index:000}", paper.Id, []);
        }

        await CreateItemAsync(director, "Wire binding", finishing.Id, []);
        var second = await ListItemsAsync(director, "page=2&pageSize=50");
        Assert.Equal(52, second.Total);
        Assert.Contains(second.Items, item => item.Name == "Roll 051");
        var found = await ListItemsAsync(director, "search=roll%20051&pageSize=50");
        Assert.Equal(1, found.Total);
        Assert.Equal("Roll 051", found.Items[0].Name);
        var paperOnly = await ListItemsAsync(director, $"categoryId={paper.Id}&pageSize=50&page=2");
        Assert.Equal(51, paperOnly.Total);
        Assert.DoesNotContain(paperOnly.Items, item => item.Name == "Wire binding");
        Assert.Contains(paperOnly.Items, item => item.Name == "Roll 051");
        var badPage = await director.GetAsync("/api/catalog/items?pageSize=20", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(badPage, HttpStatusCode.BadRequest, "VALIDATION_FAILED");

        for (var index = 1; index <= 51; index++)
        {
            await CreateCategoryAsync(director, $"Group {index:000}", "material");
        }

        var optionPage = await director.GetFromJsonAsync<OptionPage>("/api/catalog/category-options?kind=material&page=2&pageSize=50", TestContext.Current.CancellationToken);
        Assert.True(optionPage!.Total > 50);
        Assert.Contains(optionPage.Items, option => option.Name == "Group 051");
        var optionSearch = await director.GetFromJsonAsync<OptionPage>("/api/catalog/category-options?search=Group%20051&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Equal(1, optionSearch!.Total);
        Assert.Equal("Group 051", optionSearch.Items[0].Name);

        var viewId = await PermissionIdAsync(director, PermissionCatalog.ViewParametersCode);
        var viewRole = await CreateRoleAsync(director, "Catalog reader", [viewId]);
        await CreateUserAsync(director, "reader", ClerkPassword, [viewRole]);
        using var reader = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(reader, "/api/auth/login", new { username = "reader", password = ClerkPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/catalog/items?pageSize=50", TestContext.Current.CancellationToken)).StatusCode);
        var denied = await AuthClient.PostAsync(reader, "/api/catalog/items", new { name = "Other", categoryId = paper.Id, values = Array.Empty<object>() });
        await AuthClient.AssertErrorAsync(denied, HttpStatusCode.Forbidden, "FORBIDDEN");

        var none = await CreateRoleAsync(director, "No catalog", []);
        await CreateUserAsync(director, "outsider", ClerkPassword, [none]);
        using var outsider = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(outsider, "/api/auth/login", new { username = "outsider", password = ClerkPassword })).StatusCode);
        var hidden = await outsider.GetAsync("/api/catalog/items?pageSize=50", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(hidden, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    private async Task<HttpClient> DirectorClientAsync()
    {
        var client = fixture.Factory.CreateClient();
        var setup = await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password });
        Assert.Equal(HttpStatusCode.NoContent, setup.StatusCode);
        var login = await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private static async Task<Guid> PermissionIdAsync(HttpClient client, string code)
    {
        var permissions = await client.GetFromJsonAsync<PermissionBody[]>("/api/access/permissions", TestContext.Current.CancellationToken);
        return permissions!.Single(permission => permission.Code == code).Id;
    }

    private static async Task<Guid> CreateRoleAsync(HttpClient client, string name, Guid[] permissionIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/roles", new { name, permissionIds });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RoleBody>(TestContext.Current.CancellationToken))!.Id;
    }

    private static async Task CreateUserAsync(HttpClient client, string username, string password, Guid[] roleIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/users", new { username, password, isActive = true, roleIds });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.DoesNotContain(password, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    private static async Task<CategoryBody> CreateCategoryAsync(HttpClient client, string name, string kind)
    {
        var response = await AuthClient.PostAsync(client, "/api/catalog/categories", new { name, kind });
        var categories = await ReadCategoriesAsync(response);
        return categories.Single(category => category.Name == name && category.Kind == kind);
    }

    private static async Task<CategoryBody> GetCategoryAsync(HttpClient client, Guid id)
    {
        var response = await client.GetAsync("/api/catalog/categories", TestContext.Current.CancellationToken);
        return (await ReadCategoriesAsync(response)).Single(category => category.Id == id);
    }

    private static async Task<CategoryBody> AddFieldAsync(
        HttpClient client,
        CategoryBody category,
        string label,
        string fieldType,
        string? unit,
        bool isRequired,
        string? defaultText = null,
        object[]? choices = null)
    {
        var response = await AuthClient.PostAsync(client, $"/api/catalog/categories/{category.Id}/fields", FieldPayload(category, label, fieldType, unit, isRequired, defaultText: defaultText, choices: choices));
        return (await ReadCategoriesAsync(response)).Single(candidate => candidate.Id == category.Id);
    }

    private static object FieldPayload(CategoryBody category, string label, string fieldType, string? unit, bool isRequired, bool newVersion = false, string? defaultText = null, object[]? choices = null) => new
    {
        expectedVersion = category.Version,
        label,
        fieldType,
        unit,
        isRequired,
        newVersion,
        defaultText,
        choices = choices ?? [],
    };

    private static async Task<ItemDetail> CreateItemAsync(HttpClient client, string name, Guid categoryId, object[] values)
    {
        var response = await AuthClient.PostAsync(client, "/api/catalog/items", new { name, categoryId, values });
        return await ReadItemAsync(response);
    }

    private static async Task<ItemDetail> UpdateItemAsync(HttpClient client, ItemDetail item, object[] values)
    {
        var response = await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/catalog/items/{item.Id}", new { name = item.Name, categoryId = item.CategoryId, expectedVersion = item.Version, values });
        return await ReadItemAsync(response);
    }

    private static async Task<ItemDetail> GetItemAsync(HttpClient client, Guid id)
    {
        var response = await client.GetAsync($"/api/catalog/items/{id}", TestContext.Current.CancellationToken);
        return await ReadItemAsync(response);
    }

    private static async Task<ItemPage> ListItemsAsync(HttpClient client, string query)
    {
        var response = await client.GetAsync($"/api/catalog/items?{query}", TestContext.Current.CancellationToken);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<ItemPage>(TestContext.Current.CancellationToken))!;
    }

    private static object Value(Guid fieldId, Guid versionId, decimal? number = null, string? text = null, Guid? choiceId = null, decimal? width = null) => new
    {
        fieldId,
        versionId,
        number,
        text,
        choiceId,
        width,
    };

    private static async Task<CategoryBody[]> SendCategoriesAsync(HttpClient client, HttpMethod method, string path, object body)
    {
        var response = await AuthClient.SendAsync(client, method, path, body);
        return await ReadCategoriesAsync(response);
    }

    private static async Task<CategoryBody[]> ReadCategoriesAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<CategoryBody[]>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<ItemDetail> ReadItemAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<ItemDetail>(TestContext.Current.CancellationToken))!;
    }

    private sealed record PermissionBody(Guid Id, string Code);

    private sealed record RoleBody(Guid Id, string Name);

    private sealed record CategoryBody(Guid Id, string Name, string Kind, int Version, DateTimeOffset? ArchivedAt, FieldBody[] Fields);

    private sealed record FieldBody(Guid Id, string Label, VersionBody[] Versions);

    private sealed record VersionBody(Guid Id, string? Unit, bool IsCurrent, ChoiceBody[] Choices);

    private sealed record ChoiceBody(Guid Id, string Label);

    private sealed record ItemPage(ItemSummary[] Items, int Page, int PageSize, int Total);

    private sealed record ItemSummary(Guid Id, string Name, string Kind, Guid CategoryId);

    private sealed record ItemDetail(Guid Id, string Name, Guid CategoryId, int Version, ItemField[] Fields);

    private sealed record ItemField(Guid Id, string Label, bool Archived, ItemValue[] Values);

    private sealed record ItemValue(Guid? Id, Guid VersionId, int Sequence, string? Unit, bool IsCurrent, bool ReadOnly, decimal? Number, string? Text, Guid? ChoiceId);

    private sealed record OptionPage(OptionBody[] Items, int Total);

    private sealed record OptionBody(Guid Id, string Name);
}
