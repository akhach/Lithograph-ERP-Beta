using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Application.Modules.Calculation.Engine;
using Lithograph.Application.Modules.Catalog;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Calculation;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Lithograph.IntegrationTests.Infrastructure;
using Npgsql;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class CalculationTemplateTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string DesignerPassword = "Test-Designer-1";

    [Fact]
    public async Task Versions_StaySealed_ExceptForRetirement()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var created = await CreateAsync(director, "Poster", [Label("note", "Note")]);
        var published = await PublishAsync(director, created);
        Assert.Equal("published", published.Status);
        Assert.Equal(CalculationEngine.Version, published.EngineVersion);
        Assert.Equal("3.0", published.EngineVersion);
        Assert.Null(published.Token);

        var revised = await ReviseAsync(director, created.Id);
        Assert.Equal("draft", revised.Status);
        Assert.Equal(1, revised.Token);
        var secondDraft = await AuthClient.PostAsync(director, $"/api/calculation/templates/{created.Id}/revisions", new { });
        await AuthClient.AssertErrorAsync(secondDraft, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        var republished = await PublishAsync(director, revised);
        Assert.Equal(2, republished.Sequence);

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var retired = await db.CalculatorTemplateVersions.SingleAsync(
            version => version.TemplateId == created.Id && version.Sequence == 1,
            TestContext.Current.CancellationToken);
        Assert.Equal("retired", retired.Status);
        await AssertRejectedAsync(
            () => db.Database.ExecuteSqlRawAsync(
                "UPDATE calculation.template_elements SET label = 'Changed' WHERE version_id = {0}",
                published.VersionId),
            "sealed calculator version");
        await AssertRejectedAsync(
            () => db.Database.ExecuteSqlRawAsync(
                "UPDATE calculation.template_versions SET status = 'retired', retired_at = NOW(), token = token + 1 WHERE id = {0}",
                republished.VersionId),
            "sealed calculator version");
        await AssertRejectedAsync(
            () => db.Database.ExecuteSqlRawAsync("DELETE FROM calculation.template_versions WHERE id = {0}", republished.VersionId),
            "sealed calculator version");
        var retiredRows = await db.Database.ExecuteSqlRawAsync(
            "UPDATE calculation.template_versions SET status = 'retired', retired_at = NOW() WHERE id = {0} AND status = 'published'",
            republished.VersionId);
        Assert.Equal(1, retiredRows);
        await AssertRejectedAsync(
            () => db.Database.ExecuteSqlRawAsync(
                "UPDATE calculation.template_versions SET token = token + 1 WHERE id = {0}",
                republished.VersionId),
            "sealed calculator version");

        var unit = await CreateUnitAsync(director, "sheet", "Sheet");
        await AssertRejectedAsync(
            () => db.Database.ExecuteSqlRawAsync("DELETE FROM calculation.unit_codes WHERE id = {0}", unit.Id),
            "unit codes are retired, not deleted");
        var retiredUnit = await RetireUnitAsync(director, unit);
        Assert.True(retiredUnit.Retired);
        Assert.Equal("sheet", retiredUnit.Code);
    }

    [Fact]
    public async Task DraftEdits_AndPublication_RejectAStaleToken()
    {
        await fixture.ResetAsync();
        using var first = await DirectorClientAsync();
        using var second = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(second, "/api/auth/login", new { username = "director", password = Password })).StatusCode);
        var created = await CreateAsync(first, "Brochure", [Input("width", "Width")]);
        var stale = SaveAsync(second, created, [Input("width", "Width", fieldId: created.Elements![0].FieldId)]);
        var fresh = SaveAsync(first, created, [Input("span", "Span", fieldId: created.Elements[0].FieldId)]);
        var results = await Task.WhenAll(fresh, stale);
        Assert.Equal(1, results.Count(result => result.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, results.Count(result => result.StatusCode == HttpStatusCode.Conflict));

        var current = await GetAsync(first, created.Id);
        var publishFirst = PublishRawAsync(first, created.Id, current.Token!.Value);
        var publishSecond = PublishRawAsync(second, created.Id, current.Token.Value);
        var published = await Task.WhenAll(publishFirst, publishSecond);
        Assert.Equal(1, published.Count(result => result.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, published.Count(result => result.StatusCode == HttpStatusCode.Conflict));
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(1, await db.CalculatorTemplateVersions.CountAsync(
            version => version.TemplateId == created.Id && version.Status == "published",
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task FieldIds_StayStable_WhenAKeyChanges()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var created = await CreateAsync(director, "Area", [
            Input("width", "Width"),
            Calculated("area", "Area", "width * width"),
        ]);
        var width = created.Elements!.Single(element => element.Key == "width");
        var area = created.Elements!.Single(element => element.Key == "area");
        var canonical = area.Formula;
        Assert.Contains(width.FieldId!, canonical, StringComparison.Ordinal);
        Assert.DoesNotContain("width", canonical, StringComparison.Ordinal);

        var renamed = await SaveOkAsync(director, created, [
            Input("span", "Span", fieldId: width.FieldId),
            Calculated("area", "Area", "span * span", fieldId: area.FieldId),
        ]);
        var renamedArea = renamed.Elements!.Single(element => element.Key == "area");
        Assert.Equal(area.FieldId, renamedArea.FieldId);
        Assert.Equal(canonical, renamedArea.Formula);
    }

    [Fact]
    public async Task Publish_RejectsExchangeRates_AndAllowsOneCurrency()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var same = await CreateAsync(director, "Same currency", [
            Input("left_amount", "Left", unit: "AMD"),
            Input("right_amount", "Right", unit: "AMD"),
            Calculated("ratio", "Ratio", "left_amount / right_amount"),
        ]);
        var published = await PublishAsync(director, same);
        Assert.Equal("published", published.Status);
        Assert.Null(published.Elements!.Single(element => element.Key == "ratio").Unit);

        var crossed = await AuthClient.PostAsync(director, "/api/calculation/templates", new
        {
            name = "Cross currency",
            elements = new object[]
            {
                Input("amd_amount", "Dram", unit: "AMD"),
                Input("usd_amount", "Dollar", unit: "USD"),
                Calculated("mixed", "Mixed", "(amd_amount / usd_amount) * usd_amount", unit: "AMD"),
            },
        });
        var error = await AuthClient.AssertErrorAsync(crossed, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal("A calculation cannot convert one currency into another.", error.Errors!["template"][0]);
        var body = await crossed.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("amd_amount", body, StringComparison.Ordinal);
        Assert.DoesNotContain("usd_amount", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CustomerPrice_RequiresAnExplicitWholeAmdMode()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var missing = await CreateAsync(director, "Open price", [
            Input("pages", "Pages"),
            Constant("rate", "Rate", "2", "selling_price", "AMD"),
            Calculated("price", "Price", "pages * rate", unit: "AMD", forCustomerPrice: true),
        ]);
        var unpublished = await PublishRawAsync(director, missing.Id, missing.Token!.Value);
        var error = await AuthClient.AssertErrorAsync(unpublished, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal("Choose a rounding mode for the customer-price output.", error.Errors!["price"][0]);

        var ready = await SaveOkAsync(director, missing, [
            Input("pages", "Pages", fieldId: missing.Elements!.Single(element => element.Key == "pages").FieldId),
            Constant("rate", "Rate", "2", "selling_price", "AMD", fieldId: missing.Elements!.Single(element => element.Key == "rate").FieldId),
            Calculated("price", "Price", "pages * rate", unit: "AMD", forCustomerPrice: true, roundingMode: "away_from_zero", roundingDigits: 0, fieldId: missing.Elements!.Single(element => element.Key == "price").FieldId),
        ]);
        Assert.Equal("published", (await PublishAsync(director, ready)).Status);
    }

    [Fact]
    public async Task TableColumns_CountTowardTheElementLimit()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var allowed = await CreateAsync(director, "Grid", Layout(199));
        Assert.Equal(200, allowed.Elements!.Length);
        Assert.Equal("published", (await PublishAsync(director, allowed)).Status);

        var rejected = await AuthClient.PostAsync(director, "/api/calculation/templates", new { name = "Too wide", elements = Layout(200) });
        var error = await AuthClient.AssertErrorAsync(rejected, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal("A template can contain at most 200 elements, including layout elements and table columns.", error.Errors!["elements"][0]);
    }

    [Fact]
    public async Task Release_RequiresBothBranches_AndDropsWhenThatConfigurationChanges()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var created = await CreateAsync(director, "Selling", SellingElements());
        var blocked = await PublishRawAsync(director, created.Id, created.Token!.Value);
        var blockedError = await AuthClient.AssertErrorAsync(blocked, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal("A released output needs a current Director authorization.", blockedError.Errors!["price"][0]);
        Assert.DoesNotContain("975", await blocked.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);

        var priceId = created.Elements!.Single(element => element.Key == "price").FieldId;
        var released = await ReadAsync(await AuthClient.PostAsync(director, $"/api/calculation/templates/{created.Id}/releases", new { token = created.Token, fieldId = priceId }));
        Assert.True(released.Elements!.Single(element => element.Key == "price").ReleaseCurrent);
        Assert.Equal("published", (await PublishAsync(director, released)).Status);

        var revised = await ReviseAsync(director, created.Id);
        var relabeled = await SaveOkAsync(director, revised, SellingElements(revised, flagLabel: "Include rate"));
        Assert.True(relabeled.Elements!.Single(element => element.Key == "price").ReleaseCurrent);
        Assert.Equal("published", (await PublishAsync(director, relabeled)).Status);

        var changed = await ReviseAsync(director, created.Id);
        var repriced = await SaveOkAsync(director, changed, SellingElements(changed, cost: "975.5"));
        Assert.False(repriced.Elements!.Single(element => element.Key == "price").ReleaseCurrent);
        var stale = await PublishRawAsync(director, repriced.Id, repriced.Token!.Value);
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var renewed = await ReadAsync(await AuthClient.PostAsync(director, $"/api/calculation/templates/{created.Id}/releases", new { token = repriced.Token, fieldId = priceId }));
        Assert.Equal("published", (await PublishAsync(director, renewed)).Status);
    }

    [Fact]
    public async Task RestrictedValues_StayHidden_AndSurviveAnUnrelatedEdit()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var created = await CreateAsync(director, "Hidden", [
            Input("note", "Note"),
            Constant("secret_rate", "Secret supplier rate", "97531.8642", "supplier_price", "AMD"),
        ]);
        var designer = await UserClientAsync(director, "designer", DesignerPassword, PermissionCatalog.DesignTemplatesCode);
        var hidden = await GetAsync(designer, created.Id);
        var hiddenJson = await designer.GetStringAsync($"/api/calculation/templates/{created.Id}", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("97531.8642", hiddenJson, StringComparison.Ordinal);
        Assert.True(hidden.Elements!.Single(element => element.Key == "secret_rate").ValueRestricted);
        Assert.Null(hidden.Elements!.Single(element => element.Key == "secret_rate").ConstantValue);

        var noteId = created.Elements!.Single(element => element.Key == "note").FieldId;
        var saved = await SaveOkAsync(designer, hidden, [Input("note", "Renamed", fieldId: noteId)]);
        Assert.Equal("Renamed", saved.Elements!.Single(element => element.Key == "note").Label);
        var preserved = await GetAsync(director, created.Id);
        Assert.Equal("97531.8642", preserved.Elements!.Single(element => element.Key == "secret_rate").ConstantValue);

        var tamper = await SaveAsync(designer, saved, [
            Input("note", "Renamed", fieldId: noteId),
            Constant("secret_rate", "Secret supplier rate", "1", "supplier_price", "AMD", fieldId: created.Elements!.Single(element => element.Key == "secret_rate").FieldId),
        ]);
        var forbidden = await AuthClient.AssertErrorAsync(tamper, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.DoesNotContain("97531.8642", forbidden.Message, StringComparison.Ordinal);
        Assert.Equal("97531.8642", (await GetAsync(director, created.Id)).Elements!.Single(element => element.Key == "secret_rate").ConstantValue);

        var broken = await SaveAsync(designer, saved, [
            Input("note", "Renamed", fieldId: noteId),
            Calculated("secret_total", "Secret total", "+++", sensitivity: "supplier_price", fieldId: "not-used"),
        ]);
        await AuthClient.AssertErrorAsync(broken, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task CompileErrors_OmitARestrictedKey()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var created = await CreateAsync(director, "Diagnostics", [
            Input("note", "Note"),
            Calculated("secret_total", "Secret total", "1", sensitivity: "supplier_price"),
        ]);
        var designer = await UserClientAsync(director, "reader", DesignerPassword, PermissionCatalog.DesignTemplatesCode);
        var current = await GetAsync(designer, created.Id);
        var noteId = current.Elements!.Single(element => element.Key == "note").FieldId;
        var secretId = current.Elements!.Single(element => element.Key == "secret_total").FieldId;
        var broken = await SaveAsync(designer, current, [
            Input("note", "Note", fieldId: noteId),
            Calculated("secret_total", "Secret total", "+++", sensitivity: "supplier_price", fieldId: secretId),
        ]);
        var body = await broken.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, broken.StatusCode);
        Assert.DoesNotContain("secret_total", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Secret total", body, StringComparison.Ordinal);
        Assert.Contains("The calculation is unavailable.", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CatalogPins_AndUnits_KeepHistory_AndRejectNewArchivedUse()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        await CreateUnitAsync(director, "sheet", "Sheet");
        var category = await CreateCategoryAsync(director, "Paper", "material");
        category = (await AddFieldAsync(director, category, "Weight", "number", "ream")).Single(item => item.Id == category.Id);
        var field = category.Fields.Single();
        var valued = await AuthClient.PostAsync(director, $"/api/catalog/fields/{field.Id}/values", new { number = 4m });
        var valuedJson = await valued.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(valued.StatusCode == HttpStatusCode.OK, valuedJson);
        category = (await valued.Content.ReadFromJsonAsync<CategorySnap[]>(TestContext.Current.CancellationToken))!.Single(item => item.Id == category.Id);
        var firstVersion = category.Fields.Single().Versions.Single(version => version.IsCurrent);
        var bound = await CreateAsync(director, "Bound", [
            Catalog("weight", "Weight", field.Id, firstVersion.Id, "sheet"),
        ]);
        var published = await PublishAsync(director, bound);
        Assert.Equal(firstVersion.Id, published.Elements!.Single().CatalogVersionId);

        category = (await UpdateFieldAsync(director, category, field.Id, "Weight", "number", "box")).Single(item => item.Id == category.Id);
        var nextVersion = category.Fields.Single().Versions.Single(version => version.IsCurrent);
        Assert.NotEqual(firstVersion.Id, nextVersion.Id);
        var revised = await ReviseAsync(director, bound.Id);
        Assert.True(revised.Elements!.Single().BindingNeedsReview);
        var blocked = await PublishRawAsync(director, revised.Id, revised.Token!.Value);
        await AuthClient.AssertErrorAsync(blocked, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var reviewed = await SaveOkAsync(director, revised, [
            Catalog("weight", "Weight", field.Id, nextVersion.Id, "sheet", elementId: revised.Elements!.Single().FieldId, bindingReviewed: true),
        ]);
        var republished = await PublishAsync(director, reviewed);
        Assert.Equal(nextVersion.Id, republished.Elements!.Single().CatalogVersionId);
        var historical = await GetVersionAsync(director, bound.Id, published.VersionId);
        Assert.Equal(firstVersion.Id, historical.Elements!.Single().CatalogVersionId);

        await AuthClient.PostAsync(director, $"/api/catalog/categories/{category.Id}/fields/{field.Id}/remove", new { expectedVersion = category.Version });
        var archived = await AuthClient.PostAsync(director, "/api/calculation/templates", new
        {
            name = "Archived bind",
            elements = new object[] { Catalog("weight", "Weight", field.Id, nextVersion.Id, "sheet") },
        });
        await AuthClient.AssertErrorAsync(archived, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        var kept = await ReviseAsync(director, bound.Id);
        Assert.Equal("published", (await PublishAsync(director, kept)).Status);

        var retired = await RetireUnitAsync(director, await ReadUnitAsync(director, "sheet"));
        var reused = await ReviseAsync(director, bound.Id);
        Assert.Equal("published", (await PublishAsync(director, reused)).Status);
        var fresh = await AuthClient.PostAsync(director, "/api/calculation/templates", new
        {
            name = "Retired unit",
            elements = new object[] { Input("count", "Count", unit: retired.Code) },
        });
        await AuthClient.AssertErrorAsync(fresh, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task PinnedCatalogVersion_KeepsItsDefinition_AndRequiresANewRelease()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var category = await CreateCategoryAsync(director, "Pinned paper", "material");
        category = (await AddFieldAsync(director, category, "Weight", "number", "ream")).Single(item => item.Id == category.Id);
        category = (await AddFieldAsync(director, category, "Width", "number", "mm")).Single(item => item.Id == category.Id);
        var weight = category.Fields.Single(field => field.Label == "Weight");
        var width = category.Fields.Single(field => field.Label == "Width");
        var first = weight.Versions.Single();
        var created = await CreateAsync(director, "Pinned", PinnedElements(weight.Id, first.Id));
        var released = await ReleaseAsync(director, created, "price");
        var published = await PublishAsync(director, released);
        Assert.Equal(first.Id, published.Elements!.Single(element => element.Key == "weight").CatalogVersionId);
        Assert.True(published.Elements!.Single(element => element.Key == "price").ReleaseCurrent);

        var labeled = await PutFieldAsync(director, category, weight.Id, "Sheet weight", "number", "ream", isRequired: true, newVersion: false);
        category = (await ReadCategoriesAsync(labeled)).Single(item => item.Id == category.Id);
        weight = category.Fields.Single(field => field.Id == weight.Id);
        Assert.Equal("Sheet weight", weight.Label);
        Assert.True(weight.IsRequired);
        Assert.Equal(first.Id, weight.Versions.Single().Id);
        Assert.Equal("number", weight.Versions.Single().FieldType);
        Assert.Equal("ream", weight.Versions.Single().Unit);

        var reordered = await AuthClient.SendAsync(
            director,
            HttpMethod.Put,
            $"/api/catalog/categories/{category.Id}/fields/order",
            new { expectedVersion = category.Version, fieldIds = new[] { width.Id, weight.Id } });
        category = (await ReadCategoriesAsync(reordered)).Single(item => item.Id == category.Id);
        Assert.Equal(first.Id, category.Fields.Single(field => field.Id == weight.Id).Versions.Single().Id);

        var relabeled = await ReviseAsync(director, created.Id);
        Assert.False(relabeled.Elements!.Single(element => element.Key == "weight").BindingNeedsReview);
        Assert.True(relabeled.Elements!.Single(element => element.Key == "price").ReleaseCurrent);
        var kept = await PublishAsync(director, relabeled);
        Assert.Equal(first.Id, kept.Elements!.Single(element => element.Key == "weight").CatalogVersionId);

        var widthChanged = await PutFieldAsync(director, category, width.Id, "Width", "number", "cm", isRequired: false, newVersion: false);
        category = (await ReadCategoriesAsync(widthChanged)).Single(item => item.Id == category.Id);
        var widthVersion = category.Fields.Single(field => field.Id == width.Id).Versions.Single();
        Assert.Equal("cm", widthVersion.Unit);
        Assert.Equal(width.Versions.Single().Id, widthVersion.Id);

        var rejectedUnit = await PutFieldAsync(director, category, weight.Id, "Sheet weight", "number", "box", isRequired: true, newVersion: false);
        var unitBody = await rejectedUnit.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, rejectedUnit.StatusCode);
        Assert.Contains(CatalogValidation.PinnedVersionMessage, unitBody, StringComparison.Ordinal);

        var rejectedType = await PutFieldAsync(director, category, weight.Id, "Sheet weight", "text", null, isRequired: true, newVersion: false);
        var typeBody = await rejectedType.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, rejectedType.StatusCode);
        Assert.Contains(CatalogValidation.PinnedVersionMessage, typeBody, StringComparison.Ordinal);

        category = (await ListCategoriesAsync(director)).Single(item => item.Id == category.Id);
        var stored = category.Fields.Single(field => field.Id == weight.Id).Versions.Single();
        Assert.Equal(first.Id, stored.Id);
        Assert.Equal("number", stored.FieldType);
        Assert.Equal("ream", stored.Unit);

        var versioned = await PutFieldAsync(director, category, weight.Id, "Sheet weight", "number", "box", isRequired: true, newVersion: true);
        category = (await ReadCategoriesAsync(versioned)).Single(item => item.Id == category.Id);
        weight = category.Fields.Single(field => field.Id == weight.Id);
        var historicalVersion = weight.Versions.Single(version => version.Id == first.Id);
        var next = weight.Versions.Single(version => version.IsCurrent);
        Assert.False(historicalVersion.IsCurrent);
        Assert.Equal("number", historicalVersion.FieldType);
        Assert.Equal("ream", historicalVersion.Unit);
        Assert.Equal("box", next.Unit);
        Assert.NotEqual(first.Id, next.Id);

        var revised = await ReviseAsync(director, created.Id);
        Assert.True(revised.Elements!.Single(element => element.Key == "weight").BindingNeedsReview);
        Assert.True(revised.Elements!.Single(element => element.Key == "price").ReleaseCurrent);
        Assert.Equal(first.Id, revised.Elements!.Single(element => element.Key == "weight").CatalogVersionId);
        var blocked = await PublishRawAsync(director, revised.Id, revised.Token!.Value);
        var blockedBody = await blocked.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
        Assert.Contains("The catalog binding needs review before publication.", blockedBody, StringComparison.Ordinal);

        var rebound = await SaveOkAsync(director, revised, PinnedElements(weight.Id, next.Id, revised, reviewed: true));
        Assert.False(rebound.Elements!.Single(element => element.Key == "weight").BindingNeedsReview);
        Assert.False(rebound.Elements!.Single(element => element.Key == "price").ReleaseCurrent);
        var stale = await PublishRawAsync(director, rebound.Id, rebound.Token!.Value);
        var staleBody = await stale.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, stale.StatusCode);
        Assert.Contains("A released output needs a current Director authorization.", staleBody, StringComparison.Ordinal);

        var renewed = await ReleaseAsync(director, rebound, "price");
        var republished = await PublishAsync(director, renewed);
        Assert.Equal(next.Id, republished.Elements!.Single(element => element.Key == "weight").CatalogVersionId);
        Assert.True(republished.Elements!.Single(element => element.Key == "price").ReleaseCurrent);
        var historicalTemplate = await GetVersionAsync(director, created.Id, kept.VersionId);
        Assert.Equal("retired", historicalTemplate.Status);
        Assert.Equal(first.Id, historicalTemplate.Elements!.Single(element => element.Key == "weight").CatalogVersionId);

        var removed = await AuthClient.PostAsync(director, $"/api/catalog/categories/{category.Id}/fields/{weight.Id}/remove", new { expectedVersion = category.Version });
        category = (await ReadCategoriesAsync(removed)).Single(item => item.Id == category.Id);
        weight = category.Fields.Single(field => field.Id == weight.Id);
        Assert.NotNull(weight.ArchivedAt);
        historicalVersion = weight.Versions.Single(version => version.Id == first.Id);
        Assert.Equal("number", historicalVersion.FieldType);
        Assert.Equal("ream", historicalVersion.Unit);
    }

    [Fact]
    public async Task PinnedCatalogVersion_SurvivesConcurrentCatalogWrites()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var category = await CreateCategoryAsync(director, "Concurrent paper", "material");
        category = (await AddFieldAsync(director, category, "Weight", "number", "ream")).Single(item => item.Id == category.Id);
        var field = category.Fields.Single();
        var first = field.Versions.Single();
        var created = await CreateAsync(director, "Concurrent pin", PinnedElements(field.Id, first.Id));
        var released = await ReleaseAsync(director, created, "price");
        var published = await PublishAsync(director, released);

        var mutations = Enumerable.Range(0, 4)
            .Select(_ => PutFieldAsync(director, category, field.Id, "Weight", "number", "box", false, false))
            .ToArray();
        var republish = RepublishAsync();
        var results = await Task.WhenAll(mutations);
        var again = await republish;
        Assert.All(results, response => Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode));
        foreach (var response in results)
        {
            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Contains(CatalogValidation.PinnedVersionMessage, body, StringComparison.Ordinal);
        }

        Assert.Equal("published", again.Status);
        Assert.Equal(first.Id, again.Elements!.Single(element => element.Key == "weight").CatalogVersionId);
        Assert.True(again.Elements!.Single(element => element.Key == "price").ReleaseCurrent);
        var stored = (await ListCategoriesAsync(director)).Single(item => item.Id == category.Id).Fields.Single().Versions.Single();
        Assert.Equal(first.Id, stored.Id);
        Assert.Equal("number", stored.FieldType);
        Assert.Equal("ream", stored.Unit);
        var historical = await GetVersionAsync(director, created.Id, published.VersionId);
        Assert.Equal(first.Id, historical.Elements!.Single(element => element.Key == "weight").CatalogVersionId);

        async Task<TemplateSnap> RepublishAsync()
        {
            var revised = await ReviseAsync(director, created.Id);
            return await PublishAsync(director, revised);
        }
    }

    [Fact]
    public async Task CatalogMutation_CannotRewriteAVersionAsItIsPublished()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var category = await CreateCategoryAsync(director, "Race paper", "material");
        category = (await AddFieldAsync(director, category, "Weight", "number", "ream")).Single(item => item.Id == category.Id);
        var field = category.Fields.Single();
        var first = field.Versions.Single();

        var publish = PublishDuringMutationAsync();
        var mutations = Enumerable.Range(0, 4)
            .Select(_ => PutFieldAsync(director, category, field.Id, "Weight", "number", "box", false, false))
            .ToArray();
        await Task.WhenAll(mutations);
        var detail = await publish;

        Assert.Equal(first.Id, detail.Elements!.Single(element => element.Key == "weight").CatalogVersionId);
        var stored = (await ListCategoriesAsync(director)).Single(item => item.Id == category.Id).Fields.Single(item => item.Id == field.Id).Versions.Single(version => version.Id == first.Id);
        Assert.Equal("number", stored.FieldType);
        if (detail.Status == "published")
        {
            Assert.True(detail.Elements!.Single(element => element.Key == "price").ReleaseCurrent);
        }
        else
        {
            Assert.Equal("draft", detail.Status);
            Assert.False(detail.Elements!.Single(element => element.Key == "price").ReleaseCurrent);
            Assert.Equal("box", stored.Unit);
        }

        var currentCategory = (await ListCategoriesAsync(director)).Single(item => item.Id == category.Id);
        var later = await PutFieldAsync(director, currentCategory, field.Id, "Weight", "number", "roll", false, false);
        Assert.Equal(HttpStatusCode.BadRequest, later.StatusCode);
        var after = (await ListCategoriesAsync(director)).Single(item => item.Id == category.Id).Fields.Single(item => item.Id == field.Id).Versions.Single(version => version.Id == first.Id);
        Assert.Equal(stored.Unit, after.Unit);
        Assert.Equal(stored.FieldType, after.FieldType);

        async Task<TemplateSnap> PublishDuringMutationAsync()
        {
            var created = await CreateAsync(director, "Race", PinnedElements(field.Id, first.Id));
            var released = await ReleaseAsync(director, created, "price");
            var response = await PublishRawAsync(director, released.Id, released.Token!.Value);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                return await ReadAsync(response);
            }

            return await GetAsync(director, created.Id);
        }
    }

    [Fact]
    public async Task DecimalValues_RoundTripWithoutExponentNotation()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        const string tiny = "0.00000001";
        const string negative = "-0.00000001";
        const string small = "0.000001";
        const string large = "12345678901234567890.12345678";
        var created = await CreateAsync(director, "Decimals", [
            Constant("tiny", "Tiny", tiny, unit: "AMD"),
            Input("signed", "Signed", unit: "AMD", places: 8, defaultValue: negative),
            Rate("pinned", "Pinned", small),
            Constant("large", "Large", large, unit: "AMD"),
        ]);

        AssertExact(created, "tiny", tiny);
        AssertExact(created, "signed", negative, defaultValue: true);
        AssertExact(created, "pinned", small, pinned: true);
        AssertExact(created, "large", large);

        var saved = await SaveOkAsync(director, created, DecimalElements(created, tiny, negative, small, large));
        AssertExact(saved, "tiny", tiny);
        AssertExact(saved, "signed", negative, defaultValue: true);
        AssertExact(saved, "pinned", small, pinned: true);
        AssertExact(saved, "large", large);
    }

    [Fact]
    public async Task OmittedRateClass_StillHidesTheValue_AndRequiresRelease()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        const string pinned = "424242.125";
        var created = await CreateAsync(director, "Open rate", [
            Rate("rate", "Supplier rate", pinned, sensitivity: null),
            Calculated("price", "Price", "rate", unit: "AMD", forCustomerPrice: true, roundingMode: "midpoint_away_from_zero", roundingDigits: 0),
        ]);
        var publishedWithoutRelease = await PublishRawAsync(director, created.Id, created.Token!.Value);
        var blocked = await publishedWithoutRelease.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, publishedWithoutRelease.StatusCode);
        Assert.Contains("A released output needs a current Director authorization.", blocked, StringComparison.Ordinal);

        var designer = await UserClientAsync(director, "rate-designer", DesignerPassword, PermissionCatalog.DesignTemplatesCode);
        var hiddenJson = await designer.GetStringAsync($"/api/calculation/templates/{created.Id}", TestContext.Current.CancellationToken);
        var hidden = await GetAsync(designer, created.Id);
        Assert.DoesNotContain(pinned, hiddenJson, StringComparison.Ordinal);
        Assert.True(hidden.Elements!.Single(element => element.Key == "rate").ValueRestricted);
        Assert.Null(hidden.Elements!.Single(element => element.Key == "rate").PinnedValue);

        var rateId = created.Elements!.Single(element => element.Key == "rate").FieldId;
        var priceId = created.Elements!.Single(element => element.Key == "price").FieldId;
        var relabeled = await SaveOkAsync(designer, hidden, [
            Rate("rate", "Renamed rate", null, sensitivity: null, fieldId: rateId),
            Calculated("price", "Price", "rate", fieldId: priceId, unit: "AMD", forCustomerPrice: true, roundingMode: "midpoint_away_from_zero", roundingDigits: 0),
        ]);
        Assert.Equal("Renamed rate", relabeled.Elements!.Single(element => element.Key == "rate").Label);
        var preserved = await GetAsync(director, created.Id);
        Assert.Equal(pinned, preserved.Elements!.Single(element => element.Key == "rate").PinnedValue);

        var weakened = await SaveOkAsync(director, preserved, [
            Rate("rate", "Renamed rate", pinned, sensitivity: "selling_price", fieldId: rateId, source: "internal_rate"),
            Calculated("price", "Price", "rate", fieldId: priceId, unit: "AMD", forCustomerPrice: true, roundingMode: "midpoint_away_from_zero", roundingDigits: 0),
        ]);
        var stillHidden = await designer.GetStringAsync($"/api/calculation/templates/{created.Id}", TestContext.Current.CancellationToken);
        Assert.DoesNotContain(pinned, stillHidden, StringComparison.Ordinal);
        var stillBlocked = await PublishRawAsync(director, weakened.Id, weakened.Token!.Value);
        var stillBlockedBody = await stillBlocked.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, stillBlocked.StatusCode);
        Assert.Contains("A released output needs a current Director authorization.", stillBlockedBody, StringComparison.Ordinal);

        var cleared = await SaveAsync(designer, await GetAsync(designer, created.Id), [
            Rate("rate", "Renamed rate", null, sensitivity: null, fieldId: rateId),
            Calculated("price", "Price", "rate", fieldId: priceId, unit: "AMD", forCustomerPrice: true, roundingMode: "midpoint_away_from_zero", roundingDigits: 0),
        ]);
        await AuthClient.AssertErrorAsync(cleared, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.Equal(pinned, (await GetAsync(director, created.Id)).Elements!.Single(element => element.Key == "rate").PinnedValue);
    }

    [Fact]
    public async Task FirstPublication_WaitsForUnitRetirement()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var unit = await CreateUnitAsync(director, "quire", "Quire");
        var draft = await CreateAsync(director, "First use", [Input("count", "Count", unit: unit.Code)]);
        var releaseLock = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var lockHeld = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var token = TestContext.Current.CancellationToken;
        var holder = Task.Run(async () =>
        {
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var runner = scope.ServiceProvider.GetRequiredService<ICommandRunner>();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            await runner.RunAsync(async (context, cancellationToken) =>
            {
                await context.AcquireAsync(CalculationAdvisoryLocks.Units, cancellationToken);
                lockHeld.TrySetResult();
                await releaseLock.Task.WaitAsync(cancellationToken);
                var row = await db.UnitCodes.SingleAsync(item => item.Id == unit.Id, cancellationToken);
                row.RetiredAt = DateTimeOffset.UtcNow;
                row.Version += 1;
                row.UpdatedAt = DateTimeOffset.UtcNow;
                await context.FlushAsync(ModuleNames.Calculation, cancellationToken);
            }, token);
        }, token);

        try
        {
            await lockHeld.Task.WaitAsync(token);
            var publishTask = PublishRawAsync(director, draft.Id, draft.Token!.Value);
            var sawWaiter = false;
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (!publishTask.IsCompleted && DateTime.UtcNow < deadline)
            {
                if (await AdvisoryWaitersAsync(CalculationAdvisoryLocks.Units.Key1, CalculationAdvisoryLocks.Units.Key2) > 0)
                {
                    sawWaiter = true;
                    break;
                }

                await Task.Delay(25, token);
            }

            if (!sawWaiter)
            {
                var early = publishTask.IsCompleted ? await publishTask : null;
                Assert.Fail(early is null
                    ? "Publication did not wait for the unit lock."
                    : $"Publication finished with {(int)early.StatusCode} while unit retirement held the lock.");
            }

            releaseLock.TrySetResult();
            var response = await publishTask;
            var body = await response.Content.ReadAsStringAsync(token);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("Choose a unit code from the unit list.", body, StringComparison.Ordinal);
        }
        finally
        {
            releaseLock.TrySetResult();
            await holder;
        }
    }

    [Fact]
    public async Task FirstPublication_CommitsBeforeAWaitingRetirement()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var unit = await CreateUnitAsync(director, "signature", "Signature");
        var draft = await CreateAsync(director, "Published first", [Input("count", "Count", unit: unit.Code)]);
        var token = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync(token);
        await using var rowLock = await connection.BeginTransactionAsync(token);
        await using (var hold = connection.CreateCommand())
        {
            hold.Transaction = rowLock;
            hold.CommandText = "SELECT id FROM calculation.template_versions WHERE id = @id FOR UPDATE";
            hold.Parameters.AddWithValue("id", draft.VersionId);
            var locked = await hold.ExecuteScalarAsync(token);
            Assert.Equal(draft.VersionId, (Guid)locked!);
        }

        var publishTask = PublishRawAsync(director, draft.Id, draft.Token!.Value);
        Task<HttpResponseMessage>? retireTask = null;
        var committed = false;
        try
        {
            var publishHoldsUnitLock = false;
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (!publishTask.IsCompleted && DateTime.UtcNow < deadline)
            {
                if (await UngrantedLockCountAsync() > 0
                    && await AdvisoryCountAsync(CalculationAdvisoryLocks.Units.Key1, CalculationAdvisoryLocks.Units.Key2, granted: true) > 0)
                {
                    publishHoldsUnitLock = true;
                    break;
                }

                await Task.Delay(25, token);
            }

            Assert.True(publishHoldsUnitLock, publishTask.IsCompleted
                ? $"Publication finished with {(int)(await publishTask).StatusCode} before retirement could wait."
                : "Publication did not hold the unit lock.");

            retireTask = AuthClient.PostAsync(director, $"/api/calculation/units/{unit.Id}/retire", new { version = unit.Version });
            var retireWaits = false;
            deadline = DateTime.UtcNow.AddSeconds(15);
            while (!retireTask.IsCompleted && DateTime.UtcNow < deadline)
            {
                if (await AdvisoryWaitersAsync(CalculationAdvisoryLocks.Units.Key1, CalculationAdvisoryLocks.Units.Key2) > 0)
                {
                    retireWaits = true;
                    break;
                }

                await Task.Delay(25, token);
            }

            Assert.True(retireWaits, "Unit retirement did not wait for the publication lock.");
            await rowLock.CommitAsync(token);
            committed = true;
            var published = await ReadAsync(await publishTask);
            Assert.Equal("published", published.Status);
            Assert.Equal(unit.Code, published.Elements!.Single().Unit);
            var retiredResponse = await retireTask;
            var retired = await retiredResponse.Content.ReadFromJsonAsync<UnitSnap>(token);
            Assert.Equal(HttpStatusCode.OK, retiredResponse.StatusCode);
            Assert.True(retired!.Retired);

            var revised = await ReviseAsync(director, draft.Id);
            var republished = await PublishAsync(director, revised);
            Assert.Equal("published", republished.Status);
            Assert.Equal(unit.Code, republished.Elements!.Single().Unit);
            var fresh = await AuthClient.PostAsync(director, "/api/calculation/templates", new
            {
                name = "Later use",
                elements = new object[] { Input("count", "Count", unit: unit.Code) },
            });
            var body = await fresh.Content.ReadAsStringAsync(token);
            Assert.Equal(HttpStatusCode.BadRequest, fresh.StatusCode);
            Assert.Contains("Choose a unit code from the unit list.", body, StringComparison.Ordinal);
        }
        finally
        {
            if (!committed)
            {
                var cleanup = TestContext.Current.CancellationToken;
                await rowLock.RollbackAsync(cleanup);
                try
                {
                    await publishTask.WaitAsync(TimeSpan.FromSeconds(15), cleanup);
                    if (retireTask is not null)
                    {
                        await retireTask.WaitAsync(TimeSpan.FromSeconds(15), cleanup);
                    }
                }
                catch (Exception)
                {
                    // The original assertion remains the failure.
                }
            }
        }
    }

    [Fact]
    public async Task PublishedUnit_StaysUsableAfterRetirement()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var unit = await CreateUnitAsync(director, "bundle", "Bundle");
        var created = await CreateAsync(director, "Historical unit", [Input("count", "Count", unit: unit.Code)]);
        var published = await PublishAsync(director, created);
        Assert.Equal(unit.Code, published.Elements!.Single().Unit);

        var retired = await RetireUnitAsync(director, unit);
        Assert.True(retired.Retired);
        var revised = await ReviseAsync(director, created.Id);
        var republished = await PublishAsync(director, revised);
        Assert.Equal("published", republished.Status);
        Assert.Equal(unit.Code, republished.Elements!.Single().Unit);

        var fresh = await AuthClient.PostAsync(director, "/api/calculation/templates", new
        {
            name = "New use",
            elements = new object[] { Input("count", "Count", unit: unit.Code) },
        });
        var body = await fresh.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, fresh.StatusCode);
        Assert.Contains("Choose a unit code from the unit list.", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EngineMajorChange_RequiresRenewedRelease()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var created = await CreateAsync(director, "Engine release", SellingElements());
        var priceId = created.Elements!.Single(element => element.Key == "price").FieldId;
        var released = await ReleaseAsync(director, created, "price");
        var published = await PublishAsync(director, released);
        var revised = await ReviseAsync(director, created.Id);
        string originalHash;
        DateTimeOffset originalAuthorizedAt;
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var historical = await db.ReleaseAuthorizations.AsNoTracking().SingleAsync(
                item => item.VersionId == published.VersionId && item.FieldId == priceId,
                TestContext.Current.CancellationToken);
            originalHash = historical.ConfigurationHash;
            originalAuthorizedAt = historical.AuthorizedAt;
            var runner = scope.ServiceProvider.GetRequiredService<ICommandRunner>();
            await runner.RunAsync(async (context, cancellationToken) =>
            {
                var draftRelease = await db.ReleaseAuthorizations.SingleAsync(
                    item => item.VersionId == revised.VersionId && item.FieldId == priceId,
                    cancellationToken);
                var elements = await db.TemplateElements.Where(item => item.VersionId == revised.VersionId).ToListAsync(cancellationToken);
                var fields = elements.ToDictionary(item => item.FieldId, ToCheck, StringComparer.Ordinal);
                draftRelease.ConfigurationHash = TemplateIntegrity.Fingerprint(priceId!, fields, engineMajor: EngineVersion.Major + 1);
                await context.FlushAsync(ModuleNames.Calculation, cancellationToken);
            }, TestContext.Current.CancellationToken);
        }

        var blocked = await PublishRawAsync(director, revised.Id, revised.Token!.Value);
        var blockedBody = await blocked.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
        Assert.Contains("A released output needs a current Director authorization.", blockedBody, StringComparison.Ordinal);

        var renewed = await ReleaseAsync(director, revised, "price");
        Assert.True(renewed.Elements!.Single(element => element.Key == "price").ReleaseCurrent);
        Assert.Equal("published", (await PublishAsync(director, renewed)).Status);

        await using var check = fixture.Factory.Services.CreateAsyncScope();
        var history = check.ServiceProvider.GetRequiredService<LithographDbContext>();
        var preserved = await history.ReleaseAuthorizations.AsNoTracking().SingleAsync(
            item => item.VersionId == published.VersionId && item.FieldId == priceId,
            TestContext.Current.CancellationToken);
        Assert.Equal(originalHash, preserved.ConfigurationHash);
        Assert.Equal(originalAuthorizedAt, preserved.AuthorizedAt);
        Assert.Equal(CalculationRules.Retired, (await GetVersionAsync(director, created.Id, published.VersionId)).Status);
    }

    [Fact]
    public async Task DraftCheckAndTest_DoNotWrite_AndHideRestrictedResults()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var created = await CreateAsync(director, "Test sheet", [
            Input("width", "Width", places: 8),
            Input("height", "Height", places: 8),
            Constant("tiny", "Tiny", "0.00000001"),
            Calculated("area", "Area", "width * height"),
            Calculated("scaled", "Scaled", "tiny * width"),
            Rate("rate", "Supplier rate", "424242.125", sensitivity: null),
            Input("count", "Count"),
            Calculated("price", "Price", "rate * count", unit: "AMD", forCustomerPrice: true, roundingMode: "midpoint_away_from_zero", roundingDigits: 0),
        ]);
        var elements = created.Elements ?? throw new InvalidOperationException("The draft has no elements.");
        var widthId = elements.Single(element => element.Key == "width").FieldId;
        var heightId = elements.Single(element => element.Key == "height").FieldId;
        var rateId = elements.Single(element => element.Key == "rate").FieldId;
        var countId = elements.Single(element => element.Key == "count").FieldId;
        var priceId = elements.Single(element => element.Key == "price").FieldId;
        var areaId = elements.Single(element => element.Key == "area").FieldId;
        var scaledId = elements.Single(element => element.Key == "scaled").FieldId;

        var checkedDraft = await AuthClient.PostAsync(director, $"/api/calculation/templates/{created.Id}/checks", new
        {
            name = "Test sheet",
            token = created.Token,
            elements = new object[]
            {
                Input("width", "Width", fieldId: widthId, places: 8),
                Input("height", "Height", fieldId: heightId, places: 8),
                Calculated("area", "Area", "width +", fieldId: areaId),
            },
        });
        await AuthClient.AssertErrorAsync(checkedDraft, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var unchanged = await GetAsync(director, created.Id);
        Assert.Equal(created.Token, unchanged.Token);
        Assert.Equal("width * height", FormulaKeys(unchanged, "area"));

        var check = await AuthClient.PostAsync(director, $"/api/calculation/templates/{created.Id}/checks", new
        {
            name = "Renamed only in the check",
            token = created.Token,
            elements = ElementsOf(unchanged),
        });
        Assert.Equal(HttpStatusCode.NoContent, check.StatusCode);
        Assert.Equal("Test sheet", (await GetAsync(director, created.Id)).Name);

        var stale = await AuthClient.PostAsync(director, $"/api/calculation/templates/{created.Id}/test", new
        {
            token = created.Token + 1,
            inputs = new[] { new { fieldId = widthId, value = "2" } },
        });
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);

        var tested = await ReadTestAsync(await AuthClient.PostAsync(director, $"/api/calculation/templates/{created.Id}/test", new
        {
            token = created.Token,
            inputs = new[]
            {
                new { fieldId = widthId, value = "1" },
                new { fieldId = heightId, value = "7" },
                new { fieldId = countId, value = "2" },
            },
        }));
        Assert.True(tested.TestCalculation);
        Assert.Equal(CalculationEngine.Version, tested.EngineVersion);
        Assert.Equal(created.Token, tested.Token);
        var testedFields = tested.Fields ?? throw new InvalidOperationException("The test returned no fields.");
        Assert.Equal("7", testedFields.Single(field => field.FieldId == areaId).Value);
        var scaled = testedFields.Single(field => field.FieldId == scaledId).Value ?? "";
        Assert.Equal("0.00000001", scaled);
        Assert.DoesNotContain("e", scaled, StringComparison.OrdinalIgnoreCase);
        var price = testedFields.Single(field => field.FieldId == priceId);
        Assert.Equal("value", price.State);
        Assert.Equal(created.Token, (await GetAsync(director, created.Id)).Token);

        var missing = await ReadTestAsync(await AuthClient.PostAsync(director, $"/api/calculation/templates/{created.Id}/test", new
        {
            token = created.Token,
            inputs = new[] { new { fieldId = heightId, value = "3.5" } },
        }));
        var missingArea = missing.Fields!.Single(field => field.FieldId == areaId);
        Assert.Equal("missing", missingArea.State);
        Assert.Null(missingArea.Value);
        Assert.Equal("A required input has no value.", missingArea.Message);

        var divided = await SaveOkAsync(director, created, ReplaceFormula(created, "area", "width / height"));
        var failed = await ReadTestAsync(await AuthClient.PostAsync(director, $"/api/calculation/templates/{created.Id}/test", new
        {
            token = divided.Token,
            inputs = new[]
            {
                new { fieldId = widthId, value = "2" },
                new { fieldId = heightId, value = "0" },
            },
        }));
        var error = failed.Fields!.Single(field => field.FieldId == areaId);
        Assert.Equal("error", error.State);
        Assert.Equal("DIVISION_BY_ZERO", error.Code);
        Assert.Null(error.Value);

        var designer = await UserClientAsync(director, "test-designer", DesignerPassword, PermissionCatalog.DesignTemplatesCode);
        var hiddenJson = await designer.GetStringAsync($"/api/calculation/templates/{created.Id}", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("424242.125", hiddenJson, StringComparison.Ordinal);
        var hiddenTest = await AuthClient.PostAsync(designer, $"/api/calculation/templates/{created.Id}/test", new
        {
            token = divided.Token,
            inputs = new[] { new { fieldId = countId, value = "2" } },
        });
        var hiddenBody = await hiddenTest.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, hiddenTest.StatusCode);
        Assert.DoesNotContain("424242.125", hiddenBody, StringComparison.Ordinal);
        Assert.DoesNotContain("848484", hiddenBody, StringComparison.Ordinal);
        var replaced = await AuthClient.PostAsync(designer, $"/api/calculation/templates/{created.Id}/test", new
        {
            token = divided.Token,
            inputs = new[] { new { fieldId = rateId, value = "1" } },
        });
        await AuthClient.AssertErrorAsync(replaced, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var calculated = await AuthClient.PostAsync(designer, $"/api/calculation/templates/{created.Id}/test", new
        {
            token = divided.Token,
            inputs = new[] { new { fieldId = priceId, value = "1" } },
        });
        await AuthClient.AssertErrorAsync(calculated, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal("424242.125", (await GetAsync(director, created.Id)).Elements!.Single(element => element.Key == "rate").PinnedValue);

        var released = await ReleaseAsync(director, divided, "price");
        var seller = await UserClientAsync(
            director,
            "test-seller",
            DesignerPassword,
            PermissionCatalog.DesignTemplatesCode,
            PermissionCatalog.ViewSellingPrice.Code);
        var seen = await ReadTestAsync(await AuthClient.PostAsync(seller, $"/api/calculation/templates/{created.Id}/test", new
        {
            token = released.Token,
            inputs = new[] { new { fieldId = countId, value = "2" } },
        }));
        var seenFields = seen.Fields ?? throw new InvalidOperationException("The test returned no fields.");
        Assert.Equal("848484", seenFields.Single(field => field.FieldId == priceId).Value);
        Assert.DoesNotContain(seenFields, field => field.FieldId == rateId);
        var seenJson = await AuthClient.PostAsync(seller, $"/api/calculation/templates/{created.Id}/test", new
        {
            token = released.Token,
            inputs = new[] { new { fieldId = countId, value = "2" } },
        });
        Assert.DoesNotContain("424242.125", await seenJson.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(released.Token, (await GetAsync(director, created.Id)).Token);
    }

    [Fact]
    public async Task InputOnlyTest_ReturnsTheSample_AndDoubleWidthReturnsMillimetres()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        await CreateUnitAsync(director, "mm", "Millimetre");
        var inputOnly = await CreateAsync(director, "Width only", [
            Input("width", "Width", unit: "mm", places: 0),
        ]);
        var widthId = inputOnly.Elements!.Single(element => element.Key == "width").FieldId!;
        var echoed = await ReadTestAsync(await AuthClient.PostAsync(director, $"/api/calculation/templates/{inputOnly.Id}/test", new
        {
            token = inputOnly.Token,
            inputs = new[] { new { fieldId = widthId, value = "100" } },
        }));
        Assert.True(echoed.TestCalculation);
        var width = Assert.Single(echoed.Fields!);
        Assert.Equal(widthId, width.FieldId);
        Assert.Equal("width", width.Key);
        Assert.Equal("Width", width.Label);
        Assert.Equal("input", width.Role);
        Assert.Equal("value", width.State);
        Assert.Equal("100", width.Value);
        Assert.Equal("mm", width.Unit);
        Assert.Equal(inputOnly.Token, (await GetAsync(director, inputOnly.Id)).Token);

        var doubled = await SaveOkAsync(director, inputOnly, [
            Input("width", "Width", fieldId: widthId, unit: "mm", places: 0),
            Calculated("span", "Span", "width * 2", unit: "mm"),
            Rate("rate", "Supplier rate", "424242.125"),
        ]);
        var spanId = doubled.Elements!.Single(element => element.Key == "span").FieldId!;
        var rateId = doubled.Elements!.Single(element => element.Key == "rate").FieldId!;
        var calculated = await ReadTestAsync(await AuthClient.PostAsync(director, $"/api/calculation/templates/{doubled.Id}/test", new
        {
            token = doubled.Token,
            inputs = new[] { new { fieldId = widthId, value = "100" } },
        }));
        var calculatedFields = calculated.Fields ?? throw new InvalidOperationException("The test returned no fields.");
        Assert.Equal("100", calculatedFields.Single(field => field.FieldId == widthId).Value);
        Assert.Equal("mm", calculatedFields.Single(field => field.FieldId == widthId).Unit);
        var span = calculatedFields.Single(field => field.FieldId == spanId);
        Assert.Equal("value", span.State);
        Assert.Equal("200", span.Value);
        Assert.Equal("mm", span.Unit);
        Assert.Equal("424242.125", calculatedFields.Single(field => field.FieldId == rateId).Value);
        Assert.Equal(doubled.Token, (await GetAsync(director, doubled.Id)).Token);

        var designer = await UserClientAsync(director, "width-designer", DesignerPassword, PermissionCatalog.DesignTemplatesCode);
        var hiddenResponse = await AuthClient.PostAsync(designer, $"/api/calculation/templates/{doubled.Id}/test", new
        {
            token = doubled.Token,
            inputs = new[] { new { fieldId = widthId, value = "100" } },
        });
        var hiddenBody = await hiddenResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, hiddenResponse.StatusCode);
        Assert.DoesNotContain("424242.125", hiddenBody, StringComparison.Ordinal);
        var hidden = ReadTestBody(hiddenBody);
        Assert.DoesNotContain(hidden.Fields!, field => field.FieldId == rateId);
        Assert.Equal("200", hidden.Fields!.Single(field => field.FieldId == spanId).Value);
        Assert.Equal("mm", hidden.Fields!.Single(field => field.FieldId == spanId).Unit);
        Assert.Equal("100", hidden.Fields!.Single(field => field.FieldId == widthId).Value);
        Assert.Equal(doubled.Token, (await GetAsync(director, doubled.Id)).Token);
    }

    [Fact]
    public async Task SealedVersion_KeepsTheEngineMajorItWasPublishedWith()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var created = await CreateAsync(director, "Historical engine", [Label("note", "Note")]);
        var published = await PublishAsync(director, created);
        Assert.Equal("3.0", published.EngineVersion);

        await using (var connection = new NpgsqlConnection(fixture.ConnectionString))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var disable = connection.CreateCommand();
            disable.CommandText = "ALTER TABLE calculation.template_versions DISABLE TRIGGER calculation_template_versions_seal";
            await disable.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            try
            {
                await using var update = connection.CreateCommand();
                update.CommandText = "UPDATE calculation.template_versions SET engine_major = 2, engine_minor = 0 WHERE id = @id";
                update.Parameters.AddWithValue("id", published.VersionId);
                await update.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            }
            finally
            {
                await using var enable = connection.CreateCommand();
                enable.CommandText = "ALTER TABLE calculation.template_versions ENABLE TRIGGER calculation_template_versions_seal";
                await enable.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            }
        }

        var historical = await GetVersionAsync(director, created.Id, published.VersionId);
        Assert.Equal("2.0", historical.EngineVersion);
        var revised = await ReviseAsync(director, created.Id);
        Assert.Equal("2.0", revised.EngineVersion);
        var saved = await SaveOkAsync(director, revised, ElementsOf(revised));
        Assert.Equal("3.0", saved.EngineVersion);
        Assert.Equal("2.0", (await GetVersionAsync(director, created.Id, published.VersionId)).EngineVersion);

        var republished = await PublishAsync(director, saved);
        Assert.Equal("3.0", republished.EngineVersion);
        var retired = await GetVersionAsync(director, created.Id, published.VersionId);
        Assert.Equal("retired", retired.Status);
        Assert.Equal("2.0", retired.EngineVersion);
    }

    [Fact]
    public async Task NewTablesAndColumns_SaveTogether_AndKeepTheirParents()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var created = await CreateAsync(director, "Tables", [
            new { localId = "local-sizes", label = "Sizes", role = "table", sortOrder = 0 },
            new { localId = "local-width", label = "Width", role = "table_column", parentFieldId = "local-sizes", sortOrder = 1 },
            new { localId = "local-costs", label = "Costs", role = "table", sortOrder = 2 },
            new { localId = "local-amount", label = "Amount", role = "table_column", parentFieldId = "local-costs", sortOrder = 3 },
        ]);
        var sizesId = created.Elements!.Single(element => element.Label == "Sizes").FieldId;
        var costsId = created.Elements!.Single(element => element.Label == "Costs").FieldId;
        var width = created.Elements!.Single(element => element.Label == "Width");
        var amount = created.Elements!.Single(element => element.Label == "Amount");
        Assert.Equal(sizesId, width.ParentFieldId);
        Assert.Equal(costsId, amount.ParentFieldId);
        Assert.NotEqual(sizesId, costsId);
        Assert.StartsWith("f", sizesId, StringComparison.Ordinal);

        var withHeight = await SaveOkAsync(director, created, [
            new { fieldId = sizesId, localId = sizesId, label = "Sizes", role = "table", sortOrder = 0 },
            new { fieldId = width.FieldId, localId = width.FieldId, label = "Width", role = "table_column", parentFieldId = sizesId, sortOrder = 1 },
            new { fieldId = costsId, localId = costsId, label = "Costs", role = "table", sortOrder = 2 },
            new { fieldId = amount.FieldId, localId = amount.FieldId, label = "Amount", role = "table_column", parentFieldId = costsId, sortOrder = 3 },
            new { localId = "local-height", label = "Height", role = "table_column", parentFieldId = sizesId, sortOrder = 4 },
        ]);
        Assert.Equal(sizesId, withHeight.Elements!.Single(element => element.Label == "Width").ParentFieldId);
        Assert.Equal(costsId, withHeight.Elements!.Single(element => element.Label == "Amount").ParentFieldId);
        Assert.Equal(sizesId, withHeight.Elements!.Single(element => element.Label == "Height").ParentFieldId);

        var missing = await SaveAsync(director, withHeight, [
            new { fieldId = sizesId, label = "Sizes", role = "table", sortOrder = 0 },
            new { fieldId = width.FieldId, label = "Width", role = "table_column", parentFieldId = "local-missing", sortOrder = 1 },
        ]);
        var missingBody = await missing.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Contains("Choose a table for this column.", missingBody, StringComparison.Ordinal);
        var unchanged = await GetAsync(director, created.Id);
        Assert.Equal(withHeight.Token, unchanged.Token);
        Assert.Equal(sizesId, unchanged.Elements!.Single(element => element.Label == "Width").ParentFieldId);

        var removed = await SaveAsync(director, unchanged, [
            new { fieldId = costsId, label = "Costs", role = "table", sortOrder = 0 },
            new { fieldId = amount.FieldId, label = "Amount", role = "table_column", parentFieldId = costsId, sortOrder = 1 },
            new { fieldId = width.FieldId, label = "Width", role = "table_column", parentFieldId = sizesId, sortOrder = 2 },
        ]);
        var removedBody = await removed.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, removed.StatusCode);
        Assert.Contains("Choose a table for this column.", removedBody, StringComparison.Ordinal);
        var kept = await GetAsync(director, created.Id);
        Assert.Contains(kept.Elements!, element => element.FieldId == sizesId);
        Assert.Equal(sizesId, kept.Elements!.Single(element => element.Label == "Width").ParentFieldId);
        Assert.Equal(costsId, kept.Elements!.Single(element => element.Label == "Amount").ParentFieldId);
    }

    [Fact]
    public async Task OrderTypeLink_DoesNotChangeTheOrder()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var template = await CreateAsync(director, "Linked", [Label("note", "Note")]);
        var orderType = await CreateOrderTypeAsync(director, "Brochure");
        var company = await CreateCompanyAsync(director, "North client");
        var order = await CreateOrderAsync(director, company.Id, orderType.Id, "Kept title");
        var linked = await ReadOrderTypeAsync(await AuthClient.SendAsync(
            director,
            HttpMethod.Put,
            $"/api/work/order-types/{orderType.Id}/calculator-template",
            new { version = orderType.Version, templateId = template.Id }));
        Assert.Equal(template.Id, linked.CalculatorTemplateId);
        var after = await GetOrderAsync(director, order.Id);
        Assert.Equal(order.Version, after.Version);
        Assert.Equal(order.Title, after.Title);
        Assert.Equal(order.OrderTypeId, after.OrderTypeId);

        var rejected = await AuthClient.SendAsync(
            director,
            HttpMethod.Put,
            $"/api/work/order-types/{orderType.Id}",
            new { name = "Brochure", isActive = true, version = linked.Version, calculatorTemplateId = template.Id });
        await AuthClient.AssertErrorAsync(rejected, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task Permissions_KeepDesignPublishReleaseAndUseDistinct()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var permissions = await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken);
        Assert.Contains(permissions!, permission => permission.Code == PermissionCatalog.DesignTemplatesCode);
        Assert.Contains(permissions!, permission => permission.Code == PermissionCatalog.PublishTemplatesCode);
        var outsider = await UserClientAsync(director, "outsider", DesignerPassword);
        await AuthClient.AssertErrorAsync(await outsider.GetAsync("/api/calculation/templates", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var calculator = await UserClientAsync(director, "calculator", "Test-Calculator-1", PermissionCatalog.UseCalculator.Code);
        await AuthClient.AssertErrorAsync(await calculator.GetAsync("/api/calculation/templates", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

        var designer = await UserClientAsync(director, "maker", DesignerPassword, PermissionCatalog.DesignTemplatesCode);
        var draft = await CreateAsync(designer, "Draft only", [Label("note", "Note")]);
        await AuthClient.AssertErrorAsync(await PublishRawAsync(designer, draft.Id, draft.Token!.Value), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(
            await AuthClient.PostAsync(designer, $"/api/calculation/templates/{draft.Id}/releases", new { token = draft.Token, fieldId = draft.Elements![0].FieldId }),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(
            await AuthClient.PostAsync(designer, "/api/calculation/units", new { code = "piece", label = "Piece" }),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        Assert.Equal(HttpStatusCode.OK, (await designer.GetAsync("/api/calculation/units", TestContext.Current.CancellationToken)).StatusCode);
    }

    private async Task<HttpClient> DirectorClientAsync()
    {
        var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.NoContent, (await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password })).StatusCode);
        return client;
    }

    private async Task<HttpClient> UserClientAsync(HttpClient director, string username, string password, params string[] permissionCodes)
    {
        var permissions = await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken);
        var ids = permissionCodes.Select(code => permissions!.Single(permission => permission.Code == code).Id).ToArray();
        var role = await AuthClient.PostAsync(director, "/api/access/roles", new { name = username + " role", permissionIds = ids });
        Assert.Equal(HttpStatusCode.Created, role.StatusCode);
        var roleId = (await role.Content.ReadFromJsonAsync<RoleRow>(TestContext.Current.CancellationToken))!.Id;
        var user = await AuthClient.PostAsync(director, "/api/access/users", new { username, password, isActive = true, roleIds = new[] { roleId } });
        Assert.Equal(HttpStatusCode.Created, user.StatusCode);
        var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username, password })).StatusCode);
        return client;
    }

    private static async Task<TemplateSnap> CreateAsync(HttpClient client, string name, object[] elements)
    {
        var response = await AuthClient.PostAsync(client, "/api/calculation/templates", new { name, elements });
        return await ReadAsync(response);
    }

    private static Task<HttpResponseMessage> SaveAsync(HttpClient client, TemplateSnap template, object[] elements) =>
        AuthClient.SendAsync(client, HttpMethod.Put, $"/api/calculation/templates/{template.Id}/draft", new { name = template.Name, token = template.Token, elements });

    private static async Task<TemplateSnap> SaveOkAsync(HttpClient client, TemplateSnap template, object[] elements) =>
        await ReadAsync(await SaveAsync(client, template, elements));

    private static Task<HttpResponseMessage> PublishRawAsync(HttpClient client, Guid templateId, int token) =>
        AuthClient.PostAsync(client, $"/api/calculation/templates/{templateId}/publish", new { token });

    private static async Task<TemplateSnap> PublishAsync(HttpClient client, TemplateSnap template) =>
        await ReadAsync(await PublishRawAsync(client, template.Id, template.Token!.Value));

    private static async Task<TemplateSnap> ReviseAsync(HttpClient client, Guid templateId) =>
        await ReadAsync(await AuthClient.PostAsync(client, $"/api/calculation/templates/{templateId}/revisions", new { }));

    private static async Task<TemplateSnap> GetAsync(HttpClient client, Guid templateId) =>
        (await client.GetFromJsonAsync<TemplateSnap>($"/api/calculation/templates/{templateId}", TestContext.Current.CancellationToken))!;

    private static async Task<TemplateSnap> GetVersionAsync(HttpClient client, Guid templateId, Guid versionId) =>
        (await client.GetFromJsonAsync<TemplateSnap>($"/api/calculation/templates/{templateId}/versions/{versionId}", TestContext.Current.CancellationToken))!;

    private static async Task<TemplateSnap> ReadAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<TemplateSnap>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<UnitSnap> CreateUnitAsync(HttpClient client, string code, string label)
    {
        var response = await AuthClient.PostAsync(client, "/api/calculation/units", new { code, label });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<UnitSnap>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<UnitSnap> RetireUnitAsync(HttpClient client, UnitSnap unit)
    {
        var response = await AuthClient.PostAsync(client, $"/api/calculation/units/{unit.Id}/retire", new { version = unit.Version });
        return (await response.Content.ReadFromJsonAsync<UnitSnap>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<UnitSnap> ReadUnitAsync(HttpClient client, string code)
    {
        var units = await client.GetFromJsonAsync<UnitSnap[]>("/api/calculation/units", TestContext.Current.CancellationToken);
        return units!.Single(unit => unit.Code == code);
    }

    private static object[] Layout(int columns)
    {
        var elements = new List<object> { new { key = "grid", label = "Grid", role = "table", sortOrder = 0 } };
        for (var index = 0; index < columns; index++)
        {
            elements.Add(new { label = "C" + index.ToString(System.Globalization.CultureInfo.InvariantCulture), role = "table_column", parentKey = "grid", sortOrder = index + 1 });
        }

        return elements.ToArray();
    }

    private static object Label(string key, string label) => new { key, label, role = "label", sortOrder = 0 };

    private static object Input(string key, string label, string? fieldId = null, string? unit = null, int places = 0, string? defaultValue = null) =>
        new { fieldId, key, label, role = "input", kind = "number", unit, inputDecimalPlaces = places, defaultValue, sortOrder = 0 };

    private static object Constant(string key, string label, string value, string? sensitivity = null, string? unit = null, string? fieldId = null) =>
        new { fieldId, key, label, role = "constant", kind = "number", unit, constantValue = value, sensitivityClass = sensitivity, sortOrder = 1 };

    private static object Rate(string key, string label, string? pinned, string? sensitivity = "supplier_price", string? fieldId = null, string source = "supplier_quotation") =>
        new
        {
            fieldId,
            key,
            label,
            role = "rate_value",
            kind = "number",
            unit = "AMD",
            pinnedValue = pinned,
            sensitivityClass = sensitivity,
            rateSourceKind = source,
            rateBasis = "unit",
            sortOrder = 1,
        };

    private static object[] DecimalElements(TemplateSnap current, string tiny, string negative, string small, string large)
    {
        string? Id(string key) => current.Elements!.Single(element => element.Key == key).FieldId;
        return
        [
            Constant("tiny", "Tiny", tiny, unit: "AMD", fieldId: Id("tiny")),
            Input("signed", "Signed", fieldId: Id("signed"), unit: "AMD", places: 8, defaultValue: negative),
            Rate("pinned", "Pinned", small, fieldId: Id("pinned")),
            Constant("large", "Large", large, unit: "AMD", fieldId: Id("large")),
        ];
    }

    private static void AssertExact(TemplateSnap template, string key, string expected, bool defaultValue = false, bool pinned = false)
    {
        var element = template.Elements!.Single(item => item.Key == key);
        var actual = pinned ? element.PinnedValue : defaultValue ? element.DefaultValue : element.ConstantValue;
        Assert.Equal(expected, actual);
        Assert.DoesNotContain("e", actual ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    private Task<int> AdvisoryWaitersAsync(int key1, int key2) =>
        AdvisoryCountAsync(key1, key2, granted: false);

    private async Task<int> AdvisoryCountAsync(int key1, int key2, bool granted)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*)
            FROM pg_locks
            WHERE locktype = 'advisory' AND classid = @key1 AND objid = @key2 AND granted = @granted
            """;
        command.Parameters.AddWithValue("key1", key1);
        command.Parameters.AddWithValue("key2", key2);
        command.Parameters.AddWithValue("granted", granted);
        var count = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        return Convert.ToInt32(count, System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<int> UngrantedLockCountAsync()
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM pg_locks WHERE NOT granted";
        var count = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        return Convert.ToInt32(count, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static TemplateCheckField ToCheck(TemplateElement element) =>
        new(
            element.FieldId,
            element.Key,
            element.Role,
            element.Kind,
            element.Unit,
            element.Formula,
            element.SensitivityClass,
            element.ConstantNumber,
            element.ConstantBoolean,
            element.DefaultNumber,
            element.DefaultBoolean,
            element.PinnedNumber,
            element.InputDecimalPlaces,
            element.RoundingMode,
            element.RoundingDigits,
            element.ForCustomerPrice,
            element.CatalogFieldId,
            element.CatalogVersionId,
            element.BindingReviewed,
            element.RateSourceKind,
            element.RateBasis);

    private static object Calculated(
        string key,
        string label,
        string formula,
        string? fieldId = null,
        string? unit = null,
        bool forCustomerPrice = false,
        string? roundingMode = null,
        int? roundingDigits = null,
        string? sensitivity = null) =>
        new
        {
            fieldId,
            key,
            label,
            role = "calculated",
            kind = "number",
            unit,
            formula,
            forCustomerPrice,
            roundingMode,
            roundingDigits,
            sensitivityClass = sensitivity,
            sortOrder = 2,
        };

    private static object Catalog(string key, string label, Guid fieldId, Guid versionId, string unit, string? elementId = null, bool bindingReviewed = false, string? sensitivity = null) =>
        new
        {
            fieldId = elementId,
            key,
            label,
            role = "catalog_value",
            kind = "number",
            unit,
            catalogFieldId = fieldId,
            catalogVersionId = versionId,
            bindingReviewed,
            sensitivityClass = sensitivity,
            sortOrder = 0,
        };

    private static object[] PinnedElements(Guid catalogFieldId, Guid catalogVersionId, TemplateSnap? current = null, bool reviewed = false)
    {
        string? Id(string key) => current?.Elements?.Single(element => element.Key == key).FieldId;
        return
        [
            Catalog("weight", "Weight", catalogFieldId, catalogVersionId, "AMD", elementId: Id("weight"), bindingReviewed: reviewed, sensitivity: "supplier_price"),
            Calculated("price", "Price", "weight", unit: "AMD", forCustomerPrice: true, roundingMode: "midpoint_away_from_zero", roundingDigits: 0, fieldId: Id("price")),
        ];
    }

    private static async Task<TemplateSnap> ReleaseAsync(HttpClient client, TemplateSnap template, string key)
    {
        var fieldId = template.Elements!.Single(element => element.Key == key).FieldId;
        return await ReadAsync(await AuthClient.PostAsync(client, $"/api/calculation/templates/{template.Id}/releases", new { token = template.Token, fieldId }));
    }

    private static Task<HttpResponseMessage> PutFieldAsync(
        HttpClient client,
        CategorySnap category,
        Guid fieldId,
        string label,
        string fieldType,
        string? unit,
        bool isRequired,
        bool newVersion) =>
        AuthClient.SendAsync(client, HttpMethod.Put, $"/api/catalog/categories/{category.Id}/fields/{fieldId}", new
        {
            expectedVersion = category.Version,
            label,
            fieldType,
            unit,
            isRequired,
            newVersion,
        });

    private static async Task<CategorySnap[]> ReadCategoriesAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<CategorySnap[]>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<CategorySnap[]> ListCategoriesAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/catalog/categories", TestContext.Current.CancellationToken);
        return await ReadCategoriesAsync(response);
    }

    private static string FormulaKeys(TemplateSnap template, string key)
    {
        var formulaElements = template.Elements ?? throw new InvalidOperationException("The draft has no elements.");
        var formula = formulaElements.Single(element => element.Key == key).Formula ?? "";
        foreach (var element in formulaElements)
        {
            if (element.Key is not null)
            {
                formula = formula.Replace("{" + element.FieldId + "}", element.Key, StringComparison.Ordinal);
            }
        }

        return formula;
    }

    private static object[] ElementsOf(TemplateSnap template) => ReplaceFormula(template, "", "");

    private static object[] ReplaceFormula(TemplateSnap template, string key, string formula) =>
        template.Elements!.Select(element => (object)new
        {
            fieldId = element.FieldId,
            key = element.Key,
            label = element.Label,
            role = element.Role,
            kind = element.Kind,
            unit = element.Unit,
            formula = element.Key == key ? formula : element.Formula,
            inputDecimalPlaces = element.InputDecimalPlaces,
            constantValue = element.ConstantValue,
            defaultValue = element.DefaultValue,
            pinnedValue = element.PinnedValue,
            sensitivityClass = element.SensitivityClass,
            roundingMode = element.RoundingMode,
            roundingDigits = element.RoundingDigits,
            forCustomerPrice = element.ForCustomerPrice,
            catalogFieldId = element.CatalogFieldId,
            catalogVersionId = element.CatalogVersionId,
            bindingReviewed = element.BindingReviewed,
            rateSourceKind = element.RateSourceKind,
            rateBasis = element.RateBasis,
            parentFieldId = element.ParentFieldId,
            sortOrder = element.SortOrder,
        }).ToArray();

    private static async Task<TestSnap> ReadTestAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return ReadTestBody(json);
    }

    private static TestSnap ReadTestBody(string json) =>
        System.Text.Json.JsonSerializer.Deserialize<TestSnap>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;

    private static object[] SellingElements(TemplateSnap? current = null, string? cost = "975", string flagLabel = "Use rate")
    {
        string? Id(string key) => current?.Elements?.Single(element => element.Key == key).FieldId;
        return
        [
            new { fieldId = Id("use_rate"), key = "use_rate", label = flagLabel, role = "input", kind = "boolean", sortOrder = 0 },
            new { fieldId = Id("rate"), key = "rate", label = "Rate", role = "rate_value", kind = "number", unit = "AMD", sensitivityClass = "supplier_price", rateSourceKind = "supplier_quotation", rateBasis = "unit", sortOrder = 1 },
            new { fieldId = Id("cost"), key = "cost", label = "Cost", role = "constant", kind = "number", unit = "AMD", constantValue = cost, sensitivityClass = "estimated_cost", sortOrder = 2 },
            Calculated("price", "Price", "IF(use_rate, rate, cost)", unit: "AMD", forCustomerPrice: true, roundingMode: "midpoint_away_from_zero", roundingDigits: 0, fieldId: Id("price")),
        ];
    }

    private static async Task AssertRejectedAsync(Func<Task> action, string message)
    {
        try
        {
            await action();
        }
        catch (Exception exception)
        {
            var current = exception;
            while (current is not null)
            {
                if (current is PostgresException postgres && postgres.MessageText.Contains(message, StringComparison.Ordinal))
                {
                    return;
                }

                current = current.InnerException;
            }

            throw;
        }

        Assert.Fail("The database accepted a sealed change.");
    }

    private static async Task<CategorySnap> CreateCategoryAsync(HttpClient client, string name, string kind)
    {
        var response = await AuthClient.PostAsync(client, "/api/catalog/categories", new { name, kind });
        var categories = await response.Content.ReadFromJsonAsync<CategorySnap[]>(TestContext.Current.CancellationToken);
        return categories!.Single(category => category.Name == name);
    }

    private static async Task<CategorySnap[]> AddFieldAsync(HttpClient client, CategorySnap category, string label, string fieldType, string unit)
    {
        var response = await AuthClient.PostAsync(client, $"/api/catalog/categories/{category.Id}/fields", new
        {
            expectedVersion = category.Version,
            label,
            fieldType,
            unit,
            isRequired = false,
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<CategorySnap[]>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<CategorySnap[]> UpdateFieldAsync(HttpClient client, CategorySnap category, Guid fieldId, string label, string fieldType, string unit)
    {
        var response = await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/catalog/categories/{category.Id}/fields/{fieldId}", new
        {
            expectedVersion = category.Version,
            label,
            fieldType,
            unit,
            isRequired = false,
            newVersion = true,
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<CategorySnap[]>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<OrderTypeSnap> CreateOrderTypeAsync(HttpClient client, string name)
    {
        var response = await AuthClient.PostAsync(client, "/api/work/order-types", new { name, isActive = true });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderTypeSnap>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<OrderTypeSnap> ReadOrderTypeAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<OrderTypeSnap>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<CompanySnap> CreateCompanyAsync(HttpClient client, string name)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/companies",
            new { name, phone = (string?)null, email = (string?)null, isClient = true, isSupplier = false, stage = "established", isActive = true },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CompanySnap>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<OrderSnap> CreateOrderAsync(HttpClient client, Guid companyId, Guid orderTypeId, string title)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/work/orders",
            new { kind = "standalone", customerKind = "company", customerId = companyId, orderTypeId, title, quantity = 1, workState = "needs_clarification" },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return (await response.Content.ReadFromJsonAsync<OrderSnap>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<OrderSnap> GetOrderAsync(HttpClient client, Guid orderId) =>
        (await client.GetFromJsonAsync<OrderSnap>($"/api/work/orders/{orderId}", TestContext.Current.CancellationToken))!;

    private sealed class TemplateSnap
    {
        public Guid Id { get; set; }

        public string? Name { get; set; }

        public Guid VersionId { get; set; }

        public int Sequence { get; set; }

        public string? Status { get; set; }

        public int? Token { get; set; }

        public string? EngineVersion { get; set; }

        public ElementSnap[]? Elements { get; set; }
    }

    private sealed class TestSnap
    {
        public bool TestCalculation { get; set; }

        public int Token { get; set; }

        public string? EngineVersion { get; set; }

        public TestFieldSnap[]? Fields { get; set; }
    }

    private sealed class TestFieldSnap
    {
        public string? FieldId { get; set; }

        public string? Key { get; set; }

        public string? Label { get; set; }

        public string? Role { get; set; }

        public string? State { get; set; }

        public string? Value { get; set; }

        public string? Unit { get; set; }

        public string? Code { get; set; }

        public string? Message { get; set; }
    }

    private sealed class ElementSnap
    {
        public string? FieldId { get; set; }

        public string? Key { get; set; }

        public string? Label { get; set; }

        public string? Role { get; set; }

        public string? Kind { get; set; }

        public string? Formula { get; set; }

        public string? Unit { get; set; }

        public int? InputDecimalPlaces { get; set; }

        public string? SensitivityClass { get; set; }

        public string? RoundingMode { get; set; }

        public int? RoundingDigits { get; set; }

        public bool ForCustomerPrice { get; set; }

        public Guid? CatalogFieldId { get; set; }

        public bool BindingReviewed { get; set; }

        public string? RateSourceKind { get; set; }

        public string? RateBasis { get; set; }

        public string? ParentFieldId { get; set; }

        public int SortOrder { get; set; }

        public string? ConstantValue { get; set; }

        public string? DefaultValue { get; set; }

        public string? PinnedValue { get; set; }

        public bool ValueRestricted { get; set; }

        public bool ReleaseCurrent { get; set; }

        public bool BindingNeedsReview { get; set; }

        public Guid? CatalogVersionId { get; set; }
    }

    private sealed record UnitSnap(Guid Id, string Code, string Label, bool Retired, int Version);

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record RoleRow(Guid Id);

    private sealed record CategorySnap(Guid Id, string Name, int Version, FieldSnap[] Fields);

    private sealed record FieldSnap(Guid Id, string Label, bool IsRequired, DateTimeOffset? ArchivedAt, VersionSnap[] Versions);

    private sealed record VersionSnap(Guid Id, string FieldType, string? Unit, bool IsCurrent);

    private sealed class OrderTypeSnap
    {
        public Guid Id { get; set; }

        public int Version { get; set; }

        public Guid? CalculatorTemplateId { get; set; }
    }

    private sealed record CompanySnap(Guid Id);

    private sealed class OrderSnap
    {
        public Guid Id { get; set; }

        public Guid OrderTypeId { get; set; }

        public string? Title { get; set; }

        public int Version { get; set; }
    }
}
