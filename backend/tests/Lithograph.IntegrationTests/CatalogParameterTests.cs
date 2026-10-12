using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Modules.Catalog;
using Lithograph.Domain.Modules.Access;
using Lithograph.IntegrationTests.Infrastructure;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class CatalogParameterTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";

    [Fact]
    public async Task Categories_AreEmptyUntilCreated_AndStaySeparateByKind()
    {
        await fixture.ResetAsync();
        using var anonymous = fixture.Factory.CreateClient();
        var anon = await anonymous.GetAsync("/api/catalog/categories", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(anon, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");

        using var director = await DirectorClientAsync();
        var empty = await GetAsync(director);
        Assert.Empty(empty);

        var material = await PostCategoriesAsync(director, "Length group", "material");
        var both = await PostCategoriesAsync(director, "Labor group", "service");
        Assert.Equal(2, both.Length);
        Assert.Contains(both, category => category.Kind == "material" && category.Name == "Length group");
        Assert.Contains(both, category => category.Kind == "service" && category.Name == "Labor group");

        var duplicate = await AuthClient.PostAsync(director, "/api/catalog/categories", new { name = " length group ", kind = "material" });
        var duplicateError = await AuthClient.AssertErrorAsync(duplicate, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        Assert.Equal("A category with this name already exists.", duplicateError.Errors!["name"][0]);

        var renamed = await SendAsync(director, HttpMethod.Put, $"/api/catalog/categories/{material[0].Id}", new { name = "Size group", expectedVersion = material[0].Version });
        Assert.Equal("Size group", renamed.Single(category => category.Id == material[0].Id).Name);
        var stale = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/catalog/categories/{material[0].Id}", new { name = "Again", expectedVersion = material[0].Version });
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT");
    }

    [Fact]
    public async Task Fields_ArchiveWhenUsed_AndVersionAUnitOrTypeChange()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var categories = await PostCategoriesAsync(director, "Length group", "material");
        var category = categories.Single();

        categories = await AddFieldAsync(director, category, "Notes", "text", null, false);
        categories = await AddFieldAsync(director, categories.Single(), "Length", "number", "mm", true, defaultNumber: 10);
        categories = await AddFieldAsync(director, categories.Single(), "Coating", "choice", null, false, choices: [new { label = "Matte", isDefault = true }, new { label = "Gloss", isDefault = false }]);
        categories = await AddFieldAsync(director, categories.Single(), "Sheet", "dimensions", "mm", false, defaultWidth: 2m, defaultHeight: 3m);
        categories = await AddFieldAsync(director, categories.Single(), "Ready", "yes_no", null, false, defaultBoolean: true);
        category = categories.Single();
        Assert.Equal(5, category.Fields.Count(field => field.ArchivedAt is null));
        var length = category.Fields.Single(field => field.Label == "Length");
        Assert.Equal(10m, length.DefaultNumber);
        Assert.Equal("mm", length.Versions.Single().Unit);
        var sheet = category.Fields.Single(field => field.Label == "Sheet");
        Assert.Equal(2m, sheet.DefaultWidth);
        Assert.Equal(3m, sheet.DefaultHeight);

        var missingUnit = await AuthClient.PostAsync(director, $"/api/catalog/categories/{category.Id}/fields", FieldPayload(category, "Weight", "number", null, false));
        await AuthClient.AssertErrorAsync(missingUnit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        var missingChoices = await AuthClient.PostAsync(director, $"/api/catalog/categories/{category.Id}/fields", FieldPayload(category, "Finish", "choice", null, false));
        await AuthClient.AssertErrorAsync(missingChoices, HttpStatusCode.BadRequest, "VALIDATION_FAILED");

        var sheetVersion = sheet.Versions.Single().Id;
        categories = await SendAsync(director, HttpMethod.Put, $"/api/catalog/categories/{category.Id}/fields/{sheet.Id}", FieldPayload(category, "Sheet", "dimensions", "cm", false, defaultWidth: 2m, defaultHeight: 3m));
        category = categories.Single();
        sheet = category.Fields.Single(field => field.Id == sheet.Id);
        Assert.Equal(sheetVersion, sheet.Versions.Single().Id);
        Assert.Equal("cm", sheet.Versions.Single().Unit);

        var notes = category.Fields.Single(field => field.Label == "Notes");
        categories = await SendAsync(director, HttpMethod.Post, $"/api/catalog/categories/{category.Id}/fields/{notes.Id}/remove", new { expectedVersion = category.Version });
        Assert.DoesNotContain(categories.Single().Fields, field => field.Id == notes.Id);

        categories = await SendAsync(director, HttpMethod.Post, $"/api/catalog/fields/{length.Id}/values", new { number = 12.5m });
        category = categories.Single();
        length = category.Fields.Single(field => field.Id == length.Id);
        var stored = length.Versions.Single().Values.Single();
        Assert.Equal(12.5m, stored.Number);
        var versionId = length.Versions.Single().Id;

        var rejectedType = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/catalog/categories/{category.Id}/fields/{length.Id}", FieldPayload(category, "Length", "text", null, true, newVersion: false));
        var typeError = await AuthClient.AssertErrorAsync(rejectedType, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        Assert.Equal(CatalogValidation.NewVersionMessage, typeError.Errors!["unit"][0]);

        var rejectedUnit = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/catalog/categories/{category.Id}/fields/{length.Id}", FieldPayload(category, "Length", "number", "cm", true, newVersion: false));
        var unitError = await AuthClient.AssertErrorAsync(rejectedUnit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        Assert.Equal(CatalogValidation.NewVersionMessage, unitError.Errors!["unit"][0]);

        categories = await SendAsync(director, HttpMethod.Put, $"/api/catalog/categories/{category.Id}/fields/{length.Id}", FieldPayload(category, "Length", "number", "cm", true, newVersion: true));
        category = categories.Single();
        length = category.Fields.Single(field => field.Id == length.Id);
        Assert.Equal(2, length.Versions.Length);
        var previous = length.Versions.Single(version => version.Id == versionId);
        Assert.False(previous.IsCurrent);
        Assert.Equal("mm", previous.Unit);
        Assert.Equal(stored.Id, previous.Values.Single().Id);
        Assert.Equal(12.5m, previous.Values.Single().Number);
        var current = length.Versions.Single(version => version.IsCurrent);
        Assert.Equal("cm", current.Unit);
        Assert.Empty(current.Values);
        Assert.NotEqual(versionId, current.Id);

        var ready = category.Fields.Single(field => field.Label == "Ready");
        var readyVersion = ready.Versions.Single().Id;
        categories = await SendAsync(director, HttpMethod.Put, $"/api/catalog/categories/{category.Id}/fields/{ready.Id}", FieldPayload(category, "Ready", "yes_no", null, true));
        ready = categories.Single().Fields.Single(field => field.Id == ready.Id);
        Assert.Equal(readyVersion, ready.Versions.Single().Id);
        Assert.True(ready.IsRequired);

        categories = await SendAsync(director, HttpMethod.Post, $"/api/catalog/categories/{category.Id}/fields/{length.Id}/remove", new { expectedVersion = categories.Single().Version });
        length = categories.Single().Fields.Single(field => field.Id == length.Id);
        Assert.NotNull(length.ArchivedAt);
        Assert.Equal(stored.Id, length.Versions.SelectMany(version => version.Values).Single().Id);

        var removedCategory = await SendAsync(director, HttpMethod.Post, $"/api/catalog/categories/{category.Id}/remove", new { expectedVersion = categories.Single().Version });
        Assert.NotNull(removedCategory.Single().ArchivedAt);
        Assert.Contains(removedCategory.Single().Fields, field => field.Id == length.Id && field.Versions.SelectMany(version => version.Values).Any(value => value.Id == stored.Id));
    }

    [Fact]
    public async Task Reorder_DoesNotChangeStoredValues()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var categories = await PostCategoriesAsync(director, "Length group", "material");
        categories = await AddFieldAsync(director, categories.Single(), "Length", "number", "mm", false);
        categories = await AddFieldAsync(director, categories.Single(), "Notes", "text", null, false);
        var category = categories.Single();
        var length = category.Fields.Single(field => field.Label == "Length");
        var notes = category.Fields.Single(field => field.Label == "Notes");
        categories = await SendAsync(director, HttpMethod.Post, $"/api/catalog/fields/{length.Id}/values", new { number = 4m });
        categories = await SendAsync(director, HttpMethod.Post, $"/api/catalog/fields/{notes.Id}/values", new { text = "Keep this" });
        category = categories.Single();
        var before = category.Fields.SelectMany(field => field.Versions.SelectMany(version => version.Values.Select(value => (FieldId: field.Id, VersionId: version.Id, Value: value)))).ToArray();

        categories = await SendAsync(director, HttpMethod.Put, $"/api/catalog/categories/{category.Id}/fields/order", new { expectedVersion = category.Version, fieldIds = new[] { notes.Id, length.Id } });
        category = categories.Single();
        Assert.Equal(notes.Id, category.Fields.OrderBy(field => field.SortOrder).First().Id);
        var after = category.Fields.SelectMany(field => field.Versions.SelectMany(version => version.Values.Select(value => (FieldId: field.Id, VersionId: version.Id, Value: value)))).ToArray();
        Assert.Equal(
            before.OrderBy(row => row.Value.Id).Select(row => (row.FieldId, row.VersionId, row.Value.Id, row.Value.Number, row.Value.Text)).ToArray(),
            after.OrderBy(row => row.Value.Id).Select(row => (row.FieldId, row.VersionId, row.Value.Id, row.Value.Number, row.Value.Text)).ToArray());
    }

    [Fact]
    public async Task ChoiceRename_KeepsTheChoiceId_AndRemovalArchivesAUsedChoice()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var categories = await PostCategoriesAsync(director, "Finish group", "service");
        categories = await AddFieldAsync(director, categories.Single(), "Coating", "choice", null, true, choices: [new { label = "Matte", isDefault = true }, new { label = "Gloss", isDefault = false }]);
        var category = categories.Single();
        var field = category.Fields.Single();
        var matte = field.Versions.Single().Choices.Single(choice => choice.Label == "Matte");
        var gloss = field.Versions.Single().Choices.Single(choice => choice.Label == "Gloss");
        Assert.Equal(matte.Id, field.DefaultChoiceId);
        categories = await SendAsync(director, HttpMethod.Post, $"/api/catalog/fields/{field.Id}/values", new { choiceId = matte.Id });
        category = categories.Single();
        field = category.Fields.Single();

        categories = await SendAsync(
            director,
            HttpMethod.Put,
            $"/api/catalog/categories/{category.Id}/fields/{field.Id}",
            FieldPayload(category, "Surface", "choice", null, true, choices: [new { id = matte.Id, label = "Satin", isDefault = true }, new { id = gloss.Id, label = "Gloss", isDefault = false }]));
        field = categories.Single().Fields.Single();
        Assert.Equal(field.Id, category.Fields.Single().Id);
        Assert.Equal("Satin", field.Versions.Single().Choices.Single(choice => choice.Id == matte.Id).Label);
        Assert.Equal(matte.Id, field.Versions.Single().Values.Single().ChoiceId);
        Assert.Single(field.Versions);

        categories = await SendAsync(
            director,
            HttpMethod.Put,
            $"/api/catalog/categories/{categories.Single().Id}/fields/{field.Id}",
            FieldPayload(categories.Single(), "Surface", "choice", null, true, choices: [new { id = gloss.Id, label = "Gloss", isDefault = true }]));
        var choice = categories.Single().Fields.Single().Versions.Single().Choices.Single(item => item.Id == matte.Id);
        Assert.NotNull(choice.ArchivedAt);
        Assert.Equal(matte.Id, categories.Single().Fields.Single().Versions.Single().Values.Single().ChoiceId);
    }

    [Fact]
    public async Task ViewPermission_CanRead_AndCannotChange()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        await PostCategoriesAsync(director, "Length group", "material");
        var viewId = await PermissionIdAsync(director, PermissionCatalog.ViewParametersCode);
        var role = await CreateRoleAsync(director, "Catalog reader", [viewId]);
        await CreateUserAsync(director, "reader", ClerkPassword, [role]);

        using var reader = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(reader, "/api/auth/login", new { username = "reader", password = ClerkPassword })).StatusCode);
        var listed = await GetAsync(reader);
        Assert.Single(listed);
        var denied = await AuthClient.PostAsync(reader, "/api/catalog/categories", new { name = "Other", kind = "service" });
        await AuthClient.AssertErrorAsync(denied, HttpStatusCode.Forbidden, "FORBIDDEN");

        var none = await CreateRoleAsync(director, "No catalog", []);
        await CreateUserAsync(director, "outsider", ClerkPassword, [none]);
        using var outsider = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(outsider, "/api/auth/login", new { username = "outsider", password = ClerkPassword })).StatusCode);
        var hidden = await outsider.GetAsync("/api/catalog/categories", TestContext.Current.CancellationToken);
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
        var role = await response.Content.ReadFromJsonAsync<RoleBody>(TestContext.Current.CancellationToken);
        return role!.Id;
    }

    private static async Task CreateUserAsync(HttpClient client, string username, string password, Guid[] roleIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/users", new { username, password, isActive = true, roleIds });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(password, json, StringComparison.Ordinal);
    }

    private static async Task<CategoryBody[]> GetAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/catalog/categories", TestContext.Current.CancellationToken);
        return await ReadAsync(response);
    }

    private static async Task<CategoryBody[]> PostCategoriesAsync(HttpClient client, string name, string kind)
    {
        var response = await AuthClient.PostAsync(client, "/api/catalog/categories", new { name, kind });
        return await ReadAsync(response);
    }

    private static async Task<CategoryBody[]> AddFieldAsync(
        HttpClient client,
        CategoryBody category,
        string label,
        string fieldType,
        string? unit,
        bool isRequired,
        decimal? defaultNumber = null,
        decimal? defaultWidth = null,
        decimal? defaultHeight = null,
        bool? defaultBoolean = null,
        object[]? choices = null)
    {
        var response = await AuthClient.PostAsync(client, $"/api/catalog/categories/{category.Id}/fields", FieldPayload(category, label, fieldType, unit, isRequired, defaultNumber: defaultNumber, defaultWidth: defaultWidth, defaultHeight: defaultHeight, defaultBoolean: defaultBoolean, choices: choices));
        return await ReadAsync(response);
    }

    private static object FieldPayload(
        CategoryBody category,
        string label,
        string fieldType,
        string? unit,
        bool isRequired,
        bool newVersion = false,
        decimal? defaultNumber = null,
        decimal? defaultWidth = null,
        decimal? defaultHeight = null,
        bool? defaultBoolean = null,
        object[]? choices = null) => new
        {
            expectedVersion = category.Version,
            label,
            fieldType,
            unit,
            isRequired,
            newVersion,
            defaultNumber,
            defaultWidth,
            defaultHeight,
            defaultBoolean,
            choices = choices ?? [],
        };

    private static async Task<CategoryBody[]> SendAsync(HttpClient client, HttpMethod method, string path, object body)
    {
        var response = await AuthClient.SendAsync(client, method, path, body);
        return await ReadAsync(response);
    }

    private static async Task<CategoryBody[]> ReadAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        var body = await response.Content.ReadFromJsonAsync<CategoryBody[]>(TestContext.Current.CancellationToken);
        return body!;
    }

    private sealed record PermissionBody(Guid Id, string Code);

    private sealed record RoleBody(Guid Id, string Name);

    private sealed record CategoryBody(Guid Id, string Name, string Kind, int SortOrder, int Version, DateTimeOffset? ArchivedAt, FieldBody[] Fields);

    private sealed record FieldBody(
        Guid Id,
        string Label,
        int SortOrder,
        bool IsRequired,
        DateTimeOffset? ArchivedAt,
        decimal? DefaultNumber,
        decimal? DefaultWidth,
        decimal? DefaultHeight,
        Guid? DefaultChoiceId,
        VersionBody[] Versions);

    private sealed record VersionBody(Guid Id, int Sequence, string FieldType, string? Unit, bool IsCurrent, ChoiceBody[] Choices, ValueBody[] Values);

    private sealed record ChoiceBody(Guid Id, string Label, int SortOrder, DateTimeOffset? ArchivedAt);

    private sealed record ValueBody(Guid Id, decimal? Number, string? Text, Guid? ChoiceId);
}
