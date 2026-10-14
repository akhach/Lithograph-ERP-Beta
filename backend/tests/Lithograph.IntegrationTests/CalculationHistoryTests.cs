using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Calculation;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class CalculationHistoryTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";

    [Fact]
    public async Task Save_StoresTheExactResult_AndRetriesDoNotCreateAnotherSequence()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var world = await PublishAsync(director);
        var orderType = await CreateOrderTypeAsync(director, "Brochure");
        await LinkAsync(director, orderType, world.Template.Id);
        var before = await CountsAsync();
        var preview = await EvaluateTypeAsync(director, orderType.Id, world, "2");
        Assert.Equal(before, await CountsAsync());
        Assert.Equal("missing", preview.PriceState);

        var company = await CreateCompanyAsync(director, "North client", supplier: false);
        var supplier = await CreateCompanyAsync(director, "Paper mill", supplier: true);
        var quotation = await CreateQuotationAsync(director, supplier.Id, "10.125");
        var order = await CreateOrderAsync(director, company.Id, orderType.Id, "Poster");
        Assert.Equal(before.Results, (await CountsAsync()).Results);

        var key = Guid.NewGuid();
        var saved = await SaveAsync(director, order.Id, world, quotation.Current.Id, order.Version, 0, "2", key);
        Assert.Equal(1, saved.Sequence);
        Assert.True(saved.IsCurrent);
        Assert.Equal("3.0", saved.EngineVersion);
        Assert.Equal(world.Published.VersionId, saved.TemplateVersionId);
        Assert.False(saved.PreviousType);
        var repeated = await EvaluateOrderAsync(director, order.Id, world, "2", quotation.Current.Id);
        Assert.Equal(repeated.PriceValue, saved.PriceValue);
        Assert.NotEqual(preview.PriceValue, saved.PriceValue);

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var result = await db.CalculationResults.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Equal(order.Id, result.OrderId);
            Assert.Equal(1, result.Sequence);
            Assert.Equal(orderType.Id, result.OrderTypeId);
            Assert.Equal("Brochure", result.OrderTypeName);
            Assert.Equal(world.Published.VersionId, result.TemplateVersionId);
            Assert.Equal(3, result.EngineMajor);
            Assert.Equal(0, result.EngineMinor);
            Assert.Equal(key, result.IdempotencyKey);
            var inputs = await db.CalculationResultInputs.OrderBy(input => input.SortOrder).ToListAsync(TestContext.Current.CancellationToken);
            Assert.Equal(["entered", "rate"], inputs.Select(input => input.Provenance).ToArray());
            Assert.Equal("2", inputs[0].ValueText);
            Assert.Equal(world.InputId, inputs[0].FieldId);
            Assert.Null(inputs[0].RateVersionId);
            Assert.Equal(world.SheetId, inputs[1].FieldId);
            Assert.Equal(quotation.Current.Id, inputs[1].RateVersionId);
            var rate = await db.CalculationResultRates.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Equal(10.125m, rate.Amount);
            Assert.Equal("AMD", rate.Currency);
            Assert.Equal("per sheet", rate.PriceBasis);
            Assert.Equal("included", rate.TaxTreatment);
            Assert.True(rate.QuantityUnitConfirmed);
            Assert.True(rate.CostBasisConfirmed);
            Assert.Equal(supplier.Id, rate.SupplierId);
            Assert.Equal("Paper mill", rate.SupplierName);
            Assert.Equal(quotation.Current.Id, rate.QuotationVersionId);
            Assert.Null(rate.ReusedFromResultId);
            var price = await db.CalculationResultOutputs.SingleAsync(output => output.FieldId == world.PriceId, TestContext.Current.CancellationToken);
            Assert.Equal(saved.PriceValue, price.ValueText);
            Assert.True(price.Released);
            var orders = await db.AgreedPriceVersions.CountAsync(TestContext.Current.CancellationToken);
            var obligations = await db.Obligations.CountAsync(TestContext.Current.CancellationToken);
            Assert.Equal(0, orders);
            Assert.Equal(0, obligations);
        }

        var replay = await SaveAsync(director, order.Id, world, quotation.Current.Id, order.Version, 0, "2", key);
        Assert.Equal(saved.Sequence, replay.Sequence);
        Assert.Equal(saved.PriceValue, replay.PriceValue);
        Assert.Equal(1, (await CountsAsync()).Results);

        var changed = await PostSaveAsync(director, order.Id, world, quotation.Current.Id, order.Version, 0, "3", key);
        await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        Assert.Equal(1, (await CountsAsync()).Results);

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var sealedWrite = await Record.ExceptionAsync(() => db.Database.ExecuteSqlRawAsync("UPDATE calculation.results SET engine_minor = engine_minor", TestContext.Current.CancellationToken));
            Assert.Contains("sealed calculation result", sealedWrite?.ToString(), StringComparison.Ordinal);
            var sealedDelete = await Record.ExceptionAsync(() => db.Database.ExecuteSqlRawAsync("DELETE FROM calculation.result_inputs", TestContext.Current.CancellationToken));
            Assert.Contains("sealed calculation result", sealedDelete?.ToString(), StringComparison.Ordinal);
        }

        fixture.Factory.CalculationFault.ThrowAfterFlush = true;
        try
        {
            var failed = await PostSaveAsync(director, order.Id, world, quotation.Current.Id, order.Version, 1, "2", Guid.NewGuid());
            Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        }
        finally
        {
            fixture.Factory.CalculationFault.Clear();
        }

        Assert.Equal(1, (await CountsAsync()).Results);
        var recovered = await SaveAsync(director, order.Id, world, quotation.Current.Id, order.Version, 1, "2", Guid.NewGuid());
        Assert.Equal(2, recovered.Sequence);
    }

    [Fact]
    public async Task RevisionAndTypeChange_LeaveTheSavedResultAndAgreedPrice()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var first = await PublishAsync(director);
        var second = await PublishAsync(director, "Copies", "copies");
        var brochure = await CreateOrderTypeAsync(director, "Brochure");
        var poster = await CreateOrderTypeAsync(director, "Poster");
        await LinkAsync(director, brochure, first.Template.Id);
        await LinkAsync(director, poster, second.Template.Id);
        var company = await CreateCompanyAsync(director, "North client", supplier: false);
        var supplier = await CreateCompanyAsync(director, "Paper mill", supplier: true);
        var quotation = await CreateQuotationAsync(director, supplier.Id, "10.125");
        var order = await CreateOrderAsync(director, company.Id, brochure.Id, "Poster");
        var saved = await SaveAsync(director, order.Id, first, quotation.Current.Id, order.Version, 0, "2", Guid.NewGuid());
        var priced = await AgreeAsync(director, order.Id, order.Version, 150_000m);
        var obligations = await CountObligationsAsync(order.Id);

        await ReviseQuotationAsync(director, quotation.Id, quotation.Version, "99");
        var afterRevision = await ReadAsync(director, order.Id, saved.Sequence);
        Assert.Equal(saved.PriceValue, afterRevision.PriceValue);
        Assert.Equal(first.Published.VersionId, afterRevision.TemplateVersionId);
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var rate = await db.CalculationResultRates.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Equal(10.125m, rate.Amount);
            Assert.Equal(quotation.Current.Id, rate.QuotationVersionId);
        }

        var changed = await UpdateTypeAsync(director, order.Id, company.Id, poster.Id, priced.Version);
        var history = await director.GetFromJsonAsync<HistoryPage>($"/api/calculation/orders/{order.Id}/results?page=1&pageSize=50", TestContext.Current.CancellationToken);
        var earlier = history!.Items.Single();
        Assert.True(earlier.PreviousType);
        Assert.Equal("Brochure", earlier.OrderTypeName);
        Assert.Equal(brochure.Id, earlier.OrderTypeId);
        Assert.Equal(first.Published.VersionId, earlier.TemplateVersionId);
        var reloaded = await GetOrderAsync(director, order.Id);
        Assert.Equal(150_000m, reloaded.AgreedPrice!.Amount);
        Assert.Equal(obligations, await CountObligationsAsync(order.Id));
        Assert.Equal(poster.Id, changed.OrderTypeId);

        var next = await SavePlainAsync(director, order.Id, second, changed.Version, 1, Guid.NewGuid());
        Assert.Equal(2, next.Sequence);
        Assert.False(next.PreviousType);
        var still = await ReadAsync(director, order.Id, 1);
        Assert.Equal(saved.PriceValue, still.PriceValue);
        Assert.True(still.PreviousType);
        Assert.Equal("Brochure", still.OrderTypeName);
    }

    [Fact]
    public async Task PermissionsReuseConflicts_AndProjectEstimatesStaySeparate()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var world = await PublishAsync(director);
        var orderType = await CreateOrderTypeAsync(director, "Brochure");
        await LinkAsync(director, orderType, world.Template.Id);
        var company = await CreateCompanyAsync(director, "North client", supplier: false);
        var supplier = await CreateCompanyAsync(director, "Hidden Press", supplier: true);
        var quotation = await CreateQuotationAsync(director, supplier.Id, "10.125");
        var order = await CreateOrderAsync(director, company.Id, orderType.Id, "Poster");
        var other = await CreateOrderAsync(director, company.Id, orderType.Id, "Insert");
        using var seller = await UserClientAsync(director, "seller", "Test-Seller-1", PermissionCatalog.UseCalculator.Code, PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewSellingPrice.Code);
        using var buyer = await UserClientAsync(director, "buyer", "Test-Buyer-1", PermissionCatalog.UseCalculator.Code, PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewSupplierPricesCode, PermissionCatalog.ViewSellingPrice.Code);

        var saved = await SaveAsync(buyer, order.Id, world, quotation.Current.Id, order.Version, 0, "2", Guid.NewGuid());
        var hidden = await seller.GetStringAsync($"/api/calculation/orders/{order.Id}/results/{saved.Sequence}", TestContext.Current.CancellationToken);
        Assert.Contains(saved.PriceValue!, hidden, StringComparison.Ordinal);
        Assert.DoesNotContain("10.125", hidden, StringComparison.Ordinal);
        Assert.DoesNotContain("Hidden Press", hidden, StringComparison.Ordinal);
        Assert.DoesNotContain(quotation.Current.Id.ToString(), hidden, StringComparison.Ordinal);
        Assert.DoesNotContain(world.SheetId, hidden, StringComparison.Ordinal);

        var reusedPreview = await EvaluateOrderAsync(seller, order.Id, world, "2", null);
        Assert.Equal(saved.PriceValue, reusedPreview.PriceValue);
        var forged = await PostSaveAsync(seller, order.Id, world, quotation.Current.Id, order.Version, 1, "2", Guid.NewGuid(), includeSelection: true);
        await AuthClient.AssertErrorAsync(forged, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var transplanted = await PostSaveAsync(seller, other.Id, world, quotation.Current.Id, other.Version, 0, "2", Guid.NewGuid(), includeSelection: true);
        await AuthClient.AssertErrorAsync(transplanted, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

        var reused = await SavePlainAsync(seller, order.Id, world, order.Version, 1, Guid.NewGuid(), "2");
        Assert.Equal(2, reused.Sequence);
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var first = await db.CalculationResults.SingleAsync(result => result.Sequence == 1 && result.OrderId == order.Id, TestContext.Current.CancellationToken);
            var rate = await db.CalculationResultRates.SingleAsync(item => item.ResultId != first.Id && item.FieldId == world.SheetId, TestContext.Current.CancellationToken);
            Assert.Equal(first.Id, rate.ReusedFromResultId);
            Assert.Equal(10.125m, rate.Amount);
        }

        var withoutRate = await SavePlainAsync(seller, other.Id, world, other.Version, 0, Guid.NewGuid(), "2");
        Assert.NotEqual(saved.PriceValue, withoutRate.PriceValue);
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var otherIds = db.CalculationResults.Where(result => result.OrderId == other.Id).Select(result => result.Id);
            Assert.Equal(0, await db.CalculationResultRates.CountAsync(rate => otherIds.Contains(rate.ResultId), TestContext.Current.CancellationToken));
        }
        var stale = await PostSaveAsync(buyer, other.Id, world, quotation.Current.Id, other.Version, 0, "2", Guid.NewGuid());
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);

        using var left = await DirectorClientAsync();
        using var right = await DirectorClientAsync();
        var raceOrder = await CreateOrderAsync(director, company.Id, orderType.Id, "Race");
        var leftTask = PostSaveAsync(left, raceOrder.Id, world, quotation.Current.Id, raceOrder.Version, 0, "2", Guid.NewGuid());
        var rightTask = PostSaveAsync(right, raceOrder.Id, world, quotation.Current.Id, raceOrder.Version, 0, "2", Guid.NewGuid());
        var race = await Task.WhenAll(leftTask, rightTask);
        Assert.Equal(1, race.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, race.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            Assert.Equal(1, await db.CalculationResults.CountAsync(result => result.OrderId == raceOrder.Id, TestContext.Current.CancellationToken));
        }

        var project = await CreateProjectAsync(director, company.Id, "Spring catalog");
        var agreed = await AgreeProjectAsync(director, project.Id, project.Version, 120_000m);
        var child = await CreateChildAsync(director, project.Id, orderType.Id, "Cover");
        var estimate = await SaveAsync(director, child.Id, world, quotation.Current.Id, child.Version, 0, "2", Guid.NewGuid());
        Assert.Equal(saved.PriceValue, estimate.PriceValue);
        var projectAfter = await GetProjectAsync(director, project.Id);
        Assert.Equal(120_000m, projectAfter.AgreedPrice!.Amount);
        Assert.Equal(agreed.Receivable!.Amount, projectAfter.Receivable!.Amount);
        Assert.Equal(0, await CountObligationsAsync(child.Id));
        var childJson = await director.GetStringAsync($"/api/work/orders/{child.Id}", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("agreedPrice", childJson, StringComparison.Ordinal);
    }

    private async Task<HttpClient> DirectorClientAsync()
    {
        var client = fixture.Factory.CreateClient();
        var setup = await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password });
        if (setup.StatusCode == HttpStatusCode.NoContent)
        {
            Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password })).StatusCode);
        }
        else
        {
            Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password })).StatusCode);
        }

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

    private static async Task<World> PublishAsync(HttpClient client, string label = "Width", string key = "width")
    {
        var created = await ReadDraftAsync(await AuthClient.PostAsync(client, "/api/calculation/templates", new
        {
            name = label + " calculator",
            elements = new object[]
            {
                new { key, label, role = "input", kind = "number", inputDecimalPlaces = 8, sortOrder = 0 },
                new { key = "sheet", label = "Sheet rate", role = "rate_value", kind = "number", unit = "AMD", rateSourceKind = "supplier_quotation", rateBasis = "unit", sortOrder = 1 },
                new { key = "price", label = "Selling price", role = "calculated", kind = "number", unit = "AMD", formula = key + " * sheet", sensitivityClass = "selling_price", sortOrder = 2 },
            },
        }));
        var priceId = created.Elements.Single(element => element.Key == "price").FieldId;
        var released = await ReadDraftAsync(await AuthClient.PostAsync(client, $"/api/calculation/templates/{created.Id}/releases", new { token = created.Token, fieldId = priceId }));
        var published = await ReadDraftAsync(await AuthClient.PostAsync(client, $"/api/calculation/templates/{created.Id}/publish", new { token = released.Token }));
        return new World(created, published, key);
    }

    private static async Task<Draft> ReadDraftAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created, json);
        return (await response.Content.ReadFromJsonAsync<Draft>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<OrderTypeRow> CreateOrderTypeAsync(HttpClient client, string name)
    {
        var response = await AuthClient.PostAsync(client, "/api/work/order-types", new { name, isActive = true });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderTypeRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task LinkAsync(HttpClient client, OrderTypeRow orderType, Guid templateId)
    {
        var response = await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/work/order-types/{orderType.Id}/calculator-template", new { version = orderType.Version, templateId });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<CompanyRow> CreateCompanyAsync(HttpClient client, string name, bool supplier)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/companies",
            new { name, phone = (string?)null, email = (string?)null, isClient = !supplier, isSupplier = supplier, stage = "established", isActive = true },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CompanyRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<QuotationRow> CreateQuotationAsync(HttpClient client, Guid supplierId, string amount)
    {
        var response = await AuthClient.PostAsync(client, "/api/purchasing/quotations", new
        {
            supplierId,
            itemId = (Guid?)null,
            specifications = "Offset sheets",
            source = "quotation",
            priceBasis = "per sheet",
            amount,
            currency = "AMD",
            taxTreatment = "included",
            quotedOn = "2026-10-01",
            validFrom = "2026-10-01",
            validTo = "2026-10-31",
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<QuotationRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task ReviseQuotationAsync(HttpClient client, Guid id, int expectedVersion, string amount)
    {
        var response = await AuthClient.PostAsync(client, $"/api/purchasing/quotations/{id}/revisions", new
        {
            expectedVersion,
            specifications = "Offset sheets",
            source = "quotation",
            priceBasis = "per sheet",
            amount,
            currency = "AMD",
            taxTreatment = "included",
            quotedOn = "2026-10-12",
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<OrderRow> CreateOrderAsync(HttpClient client, Guid companyId, Guid orderTypeId, string title)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/work/orders",
            new { kind = "standalone", customerKind = "company", customerId = companyId, orderTypeId, title, quantity = 1, workState = "needs_clarification" },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return (await response.Content.ReadFromJsonAsync<OrderRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<OrderRow> CreateChildAsync(HttpClient client, Guid projectId, Guid orderTypeId, string title)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/work/orders",
            new { kind = "project", projectId, orderTypeId, title, quantity = 1, workState = "needs_clarification" },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return (await response.Content.ReadFromJsonAsync<OrderRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<ProjectRow> CreateProjectAsync(HttpClient client, Guid companyId, string title)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/work/projects",
            new { customerKind = "company", customerId = companyId, title },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProjectRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<PricedProject> AgreeProjectAsync(HttpClient client, Guid projectId, int version, decimal amount)
    {
        var response = await AuthClient.PostAsync(
            client,
            $"/api/work/projects/{projectId}/agreed-price",
            new { expectedSequence = 0, expectedProjectVersion = version, amount, currency = AgreedPriceRules.Amd, taxTreatment = AgreedPriceRules.IncludesTax, reason = (string?)null },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<PricedProject>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<PricedProject> GetProjectAsync(HttpClient client, Guid projectId) =>
        (await client.GetFromJsonAsync<PricedProject>($"/api/work/projects/{projectId}", TestContext.Current.CancellationToken))!;

    private static async Task<OrderRow> GetOrderAsync(HttpClient client, Guid orderId) =>
        (await client.GetFromJsonAsync<OrderRow>($"/api/work/orders/{orderId}", TestContext.Current.CancellationToken))!;

    private static async Task<OrderRow> AgreeAsync(HttpClient client, Guid orderId, int version, decimal amount)
    {
        var response = await AuthClient.PostAsync(
            client,
            $"/api/work/orders/{orderId}/agreed-price",
            new { expectedSequence = 0, expectedOrderVersion = version, amount, currency = AgreedPriceRules.Amd, taxTreatment = AgreedPriceRules.IncludesTax, reason = (string?)null },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<OrderRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<OrderRow> UpdateTypeAsync(HttpClient client, Guid orderId, Guid companyId, Guid orderTypeId, int version)
    {
        var response = await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/work/orders/{orderId}", new
        {
            kind = "standalone",
            customerKind = "company",
            customerId = companyId,
            orderTypeId,
            title = "Poster",
            quantity = 1,
            workState = "needs_clarification",
            version,
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<OrderRow>(TestContext.Current.CancellationToken))!;
    }

    private async Task<Counts> CountsAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return new Counts(
            await db.WorkOrders.CountAsync(TestContext.Current.CancellationToken),
            await db.CalculationResults.CountAsync(TestContext.Current.CancellationToken));
    }

    private async Task<int> CountObligationsAsync(Guid ownerId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Obligations.CountAsync(item => item.OwnerId == ownerId, TestContext.Current.CancellationToken);
    }

    private static async Task<ResultView> EvaluateTypeAsync(HttpClient client, Guid orderTypeId, World world, string width)
    {
        var response = await AuthClient.PostAsync(client, $"/api/calculation/order-types/{orderTypeId}/evaluations", Body(world, width, null));
        return await ReadResultAsync(response, world);
    }

    private static async Task<ResultView> EvaluateOrderAsync(HttpClient client, Guid orderId, World world, string width, Guid? versionId)
    {
        var response = await AuthClient.PostAsync(client, $"/api/calculation/orders/{orderId}/evaluations", Body(world, width, versionId));
        return await ReadResultAsync(response, world);
    }

    private static async Task<ResultView> SaveAsync(HttpClient client, Guid orderId, World world, Guid versionId, int orderVersion, int sequence, string width, Guid key) =>
        await ReadResultAsync(await PostSaveAsync(client, orderId, world, versionId, orderVersion, sequence, width, key), world);

    private static async Task<ResultView> SavePlainAsync(HttpClient client, Guid orderId, World world, int orderVersion, int sequence, Guid key, string? width = null) =>
        await ReadResultAsync(await PostSaveAsync(client, orderId, world, Guid.Empty, orderVersion, sequence, width, key, includeSelection: false), world);

    private static Task<HttpResponseMessage> PostSaveAsync(
        HttpClient client,
        Guid orderId,
        World world,
        Guid versionId,
        int orderVersion,
        int sequence,
        string? width,
        Guid key,
        bool includeSelection = true) =>
        AuthClient.PostAsync(
            client,
            $"/api/calculation/orders/{orderId}/results",
            new
            {
                expectedSequence = sequence,
                expectedOrderVersion = orderVersion,
                templateVersionId = world.Published.VersionId,
                inputs = width is null ? Array.Empty<object>() : new object[] { new { fieldId = world.InputId, value = width } },
                selections = includeSelection
                    ? new object[] { new { fieldId = world.SheetId, sourceKind = "supplier_quotation", versionId, quantityUnitConfirmed = true, costBasisConfirmed = true } }
                    : Array.Empty<object>(),
            },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = key.ToString() });

    private static object Body(World world, string width, Guid? versionId) => new
    {
        templateVersionId = world.Published.VersionId,
        inputs = new[] { new { fieldId = world.InputId, value = width } },
        selections = versionId is Guid selected && selected != Guid.Empty
            ? new object[] { new { fieldId = world.SheetId, sourceKind = "supplier_quotation", versionId = selected, quantityUnitConfirmed = true, costBasisConfirmed = true } }
            : Array.Empty<object>(),
    };

    private static async Task<ResultView> ReadResultAsync(HttpResponseMessage response, World world)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        var body = (await response.Content.ReadFromJsonAsync<ResultBody>(TestContext.Current.CancellationToken))!;
        return ResultView.From(body, world);
    }

    private static async Task<ResultView> ReadAsync(HttpClient client, Guid orderId, int sequence)
    {
        var response = await client.GetAsync($"/api/calculation/orders/{orderId}/results/{sequence}", TestContext.Current.CancellationToken);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return ResultView.From((await response.Content.ReadFromJsonAsync<ResultBody>(TestContext.Current.CancellationToken))!, world: null);
    }

    private sealed record World(Draft Template, Draft Published, string InputKey)
    {
        public string InputId => Published.Elements.Single(element => element.Key == InputKey).FieldId!;

        public string SheetId => Published.Elements.Single(element => element.Key == "sheet").FieldId!;

        public string PriceId => Published.Elements.Single(element => element.Key == "price").FieldId!;
    }

    private sealed class Draft
    {
        public Guid Id { get; set; }

        public Guid VersionId { get; set; }

        public int? Token { get; set; }

        public Element[] Elements { get; set; } = [];
    }

    private sealed class Element
    {
        public string? FieldId { get; set; }

        public string? Key { get; set; }
    }

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record RoleRow(Guid Id);

    private sealed record OrderTypeRow(Guid Id, int Version);

    private sealed record CompanyRow(Guid Id);

    private sealed record QuotationVersion(Guid Id, string Amount);

    private sealed record QuotationRow(Guid Id, int Version, QuotationVersion Current);

    private sealed class OrderRow
    {
        public Guid Id { get; set; }

        public int Version { get; set; }

        public Guid OrderTypeId { get; set; }

        public PriceRow? AgreedPrice { get; set; }
    }

    private sealed class PriceRow
    {
        public decimal Amount { get; set; }
    }

    private sealed class ProjectRow
    {
        public Guid Id { get; set; }

        public int Version { get; set; }
    }

    private sealed class PricedProject
    {
        public Guid Id { get; set; }

        public int Version { get; set; }

        public PriceRow? AgreedPrice { get; set; }

        public ReceivableRow? Receivable { get; set; }
    }

    private sealed class ReceivableRow
    {
        public decimal Amount { get; set; }
    }

    private sealed record Counts(int Orders, int Results);

    private sealed class ResultBody
    {
        public int Sequence { get; set; }

        public bool IsCurrent { get; set; }

        public bool PreviousType { get; set; }

        public string OrderTypeName { get; set; } = "";

        public Guid TemplateVersionId { get; set; }

        public string EngineVersion { get; set; } = "";

        public StateItem[] Fields { get; set; } = [];
    }

    private sealed class StateItem
    {
        public string FieldId { get; set; } = "";

        public string? Key { get; set; }

        public string State { get; set; } = "";

        public string? Value { get; set; }
    }

    private sealed class HistoryPage
    {
        public HistoryItem[] Items { get; set; } = [];
    }

    private sealed class HistoryItem
    {
        public bool PreviousType { get; set; }

        public string OrderTypeName { get; set; } = "";

        public Guid OrderTypeId { get; set; }

        public Guid TemplateVersionId { get; set; }
    }

    private sealed record ResultView(int Sequence, bool IsCurrent, bool PreviousType, string OrderTypeName, Guid TemplateVersionId, string EngineVersion, string? PriceState, string? PriceValue)
    {
        public static ResultView From(ResultBody body, World? world) 
        {
            var price = body.Fields.SingleOrDefault(field => world is null ? field.Key == "price" : field.FieldId == world.PriceId);
            return new(body.Sequence, body.IsCurrent, body.PreviousType, body.OrderTypeName, body.TemplateVersionId, body.EngineVersion, price?.State, price?.Value);
        }
    }
}
