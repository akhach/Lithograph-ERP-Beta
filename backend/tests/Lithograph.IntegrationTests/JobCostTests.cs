using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class JobCostTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";

    [Fact]
    public async Task ActualCost_CountsAllocationsOnce_AndIgnoresPaymentAndPurchaseTotals()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "Cost mill");
        var orderType = await CreateOrderTypeAsync(director, "Cost type");
        var project = await CreateProjectAsync(director, company.Id, "Parent job");
        var childOne = await CreateChildAsync(director, project.Id, orderType.Id, "Child banner one");
        var childTwo = await CreateChildAsync(director, project.Id, orderType.Id, "Child banner two");
        var untouched = await CreateChildAsync(director, project.Id, orderType.Id, "Child without cost");
        var correctionOrder = await CreateOrderAsync(director, company.Id, orderType.Id, "Correction piece");

        var counted = await CreatePurchaseAsync(director, company.Id, ("290000", "boards"));
        var saved = await SaveAsync(
            director,
            counted.Id,
            0,
            Target(AllocationTargets.Order, childOne.Id, null, "140000"),
            Target(AllocationTargets.Order, childTwo.Id, null, "100000"),
            Target(AllocationTargets.Project, null, project.Id, "20000"),
            Target(AllocationTargets.Overhead, null, null, "30000"));
        var loose = await CreatePurchaseAsync(director, company.Id, ("50000", "spare"));
        Assert.Equal("0", loose.AllocatedAmount);
        Assert.Equal("290000", saved.ActualCost);
        Assert.Equal("290000", saved.Payable.Amount);

        var projectResponse = await director.GetAsync(ProjectPath(project.Id), TestContext.Current.CancellationToken);
        var projectJson = await projectResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(projectResponse.StatusCode == HttpStatusCode.OK, projectJson);
        var projectCost = Read<ProjectCost>(projectJson);
        Assert.Equal("260000", projectCost.Total);
        Assert.Equal("20000", projectCost.DirectTotal);
        Assert.Equal("240000", projectCost.ChildTotal);
        Assert.Equal("AMD", projectCost.Currency);
        Assert.Equal(3, projectCost.TotalCount);
        Assert.Equal(["20000", "140000", "100000"], projectCost.Lines.Select(line => line.Amount).ToArray());
        Assert.Contains(projectCost.Lines, line => line.Scope == "direct" && line.Amount == "20000");
        Assert.Contains(projectCost.Lines, line => line.Scope == "child" && line.OrderId == childOne.Id && line.Amount == "140000");
        Assert.DoesNotContain("30000", projectJson, StringComparison.Ordinal);
        Assert.DoesNotContain("290000", projectJson, StringComparison.Ordinal);
        Assert.DoesNotContain("50000", projectJson, StringComparison.Ordinal);
        Assert.DoesNotContain("payable", projectJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(loose.Id.ToString(), projectJson, StringComparison.Ordinal);

        var first = Read<OrderCost>(await director.GetStringAsync(OrderPath(childOne.Id), TestContext.Current.CancellationToken));
        var second = Read<OrderCost>(await director.GetStringAsync(OrderPath(childTwo.Id), TestContext.Current.CancellationToken));
        var empty = Read<OrderCost>(await director.GetStringAsync(OrderPath(untouched.Id), TestContext.Current.CancellationToken));
        Assert.Equal("140000", first.Total);
        Assert.Equal("100000", second.Total);
        Assert.Equal("0", empty.Total);
        Assert.Empty(empty.Lines);
        Assert.Single(first.Lines);
        Assert.DoesNotContain(first.Lines, line => line.Amount != "140000");

        var nextPage = Read<ProjectCost>(await director.GetStringAsync(ProjectPath(project.Id, 2), TestContext.Current.CancellationToken));
        Assert.Equal("260000", nextPage.Total);
        Assert.Equal("240000", nextPage.ChildTotal);
        Assert.Equal("20000", nextPage.DirectTotal);
        Assert.Empty(nextPage.Lines);

        var childAllocation = saved.Allocations.Single(row => row.OrderId == childOne.Id);
        var otherChild = saved.Allocations.Single(row => row.OrderId == childTwo.Id);
        var direct = saved.Allocations.Single(row => row.TargetKind == AllocationTargets.Project && row.ProjectId == project.Id);
        var overhead = saved.Allocations.Single(row => row.TargetKind == AllocationTargets.Overhead);
        var reduced = await SaveAsync(
            director,
            counted.Id,
            saved.AllocationSequence,
            Target(AllocationTargets.Order, childOne.Id, null, "40000", childAllocation.Id),
            Target(AllocationTargets.Order, childTwo.Id, null, "100000", otherChild.Id),
            Target(AllocationTargets.Project, null, project.Id, "20000", direct.Id),
            Target(AllocationTargets.Overhead, null, null, "30000", overhead.Id));
        var reducedProject = Read<ProjectCost>(await director.GetStringAsync(ProjectPath(project.Id), TestContext.Current.CancellationToken));
        Assert.Equal("160000", reducedProject.Total);
        Assert.Equal("140000", reducedProject.ChildTotal);
        Assert.Equal("20000", reducedProject.DirectTotal);
        Assert.Equal("40000", Read<OrderCost>(await director.GetStringAsync(OrderPath(childOne.Id), TestContext.Current.CancellationToken)).Total);

        var removed = await SaveAsync(
            director,
            counted.Id,
            reduced.AllocationSequence,
            Target(AllocationTargets.Order, childOne.Id, null, "40000", childAllocation.Id),
            Target(AllocationTargets.Order, childTwo.Id, null, "100000", otherChild.Id),
            Target(AllocationTargets.Overhead, null, null, "30000", overhead.Id));
        var removedProject = Read<ProjectCost>(await director.GetStringAsync(ProjectPath(project.Id), TestContext.Current.CancellationToken));
        Assert.Equal("140000", removedProject.Total);
        Assert.Equal("0", removedProject.DirectTotal);
        Assert.Equal("140000", removedProject.ChildTotal);
        Assert.DoesNotContain(removedProject.Lines, line => line.Scope == "direct");

        var correctionPurchase = await CreatePurchaseAsync(director, company.Id, ("100", "tax paper"));
        var allocatedCorrection = await SaveAsync(
            director,
            correctionPurchase.Id,
            0,
            Target(AllocationTargets.Order, correctionOrder.Id, null, "40"),
            Target(AllocationTargets.Overhead, null, null, "10"));
        var confirmed = await CorrectAsync(director, correctionPurchase.Id, 0, "100", PurchaseRules.Confirmed, "10", "Confirm recoverable tax of 10.");
        Assert.Equal("90", confirmed.ActualCost);
        Assert.Equal("100", confirmed.Payable.Amount);
        Assert.Equal("50", confirmed.AllocatedAmount);
        var correctionCostJson = await director.GetStringAsync(OrderPath(correctionOrder.Id), TestContext.Current.CancellationToken);
        var correctionCost = Read<OrderCost>(correctionCostJson);
        Assert.Equal("40", correctionCost.Total);
        Assert.Equal("40", Assert.Single(correctionCost.Lines).Amount);
        Assert.DoesNotContain("payable", correctionCostJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"90\"", correctionCostJson, StringComparison.Ordinal);
        Assert.DoesNotContain("\"100\"", correctionCostJson, StringComparison.Ordinal);

        var below = await PostCorrectionAsync(director, correctionPurchase.Id, confirmed.CorrectionSequence, "30", PurchaseRules.Unconfirmed, null, "Try to ignore the allocation.");
        Assert.Contains("Reduce the allocations", (await AuthClient.AssertErrorAsync(below, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["supplierTotal"][0], StringComparison.Ordinal);
        Assert.Equal("40", Read<OrderCost>(await director.GetStringAsync(OrderPath(correctionOrder.Id), TestContext.Current.CancellationToken)).Total);

        using var anonymous = fixture.Factory.CreateClient();
        using var seller = await UserClientAsync(director, "seller", PermissionCatalog.UseCalculator.Code, PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewSellingPrice.Code);
        using var buyer = await UserClientAsync(director, "buyer", PermissionCatalog.UseCalculator.Code, PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewSupplierPricesCode);
        using var recorder = await UserClientAsync(director, "recorder", PermissionCatalog.RecordPurchasesCode);
        using var estimated = await UserClientAsync(director, "estimated", PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewEstimatedCostCode);
        using var actual = await UserClientAsync(director, "actual", PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewActualCostCode);
        foreach (var path in new[] { OrderPath(childOne.Id), ProjectPath(project.Id) })
        {
            var anonymousBody = await ReadDeniedAsync(anonymous, path, HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
            Assert.DoesNotContain("140000", anonymousBody, StringComparison.Ordinal);
            foreach (var client in new[] { seller, buyer, recorder, estimated })
            {
                var raw = await ReadDeniedAsync(client, path, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
                Assert.DoesNotContain("140000", raw, StringComparison.Ordinal);
                Assert.DoesNotContain("260000", raw, StringComparison.Ordinal);
                Assert.DoesNotContain("purchaseId", raw, StringComparison.Ordinal);
            }
        }

        var visible = await actual.GetStringAsync(ProjectPath(project.Id), TestContext.Current.CancellationToken);
        Assert.Contains("\"total\":\"140000\"", visible, StringComparison.Ordinal);
        Assert.Contains(counted.Id.ToString(), visible, StringComparison.Ordinal);

        var revisions = await CountAsync("purchasing.cost_allocation_revisions");
        var beforeCreate = Read<ProjectCost>(await director.GetStringAsync(ProjectPath(project.Id), TestContext.Current.CancellationToken));
        var extra = await CreatePurchaseAsync(recorder, company.Id, ("50000", "unallocated spare"));
        Assert.Equal("0", extra.AllocatedAmount);
        Assert.Equal(revisions, await CountAsync("purchasing.cost_allocation_revisions"));
        var afterCreate = Read<ProjectCost>(await director.GetStringAsync(ProjectPath(project.Id), TestContext.Current.CancellationToken));
        Assert.Equal(beforeCreate.Total, afterCreate.Total);
        Assert.Equal(beforeCreate.DirectTotal, afterCreate.DirectTotal);
        Assert.Equal(beforeCreate.ChildTotal, afterCreate.ChildTotal);
        Assert.DoesNotContain(extra.Id, afterCreate.Lines.Select(line => line.PurchaseId));

        await SetCurrencyAsync(counted.Id, "USD");
        try
        {
            var mixedBody = await ReadDeniedAsync(director, ProjectPath(project.Id), HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains("another currency", mixedBody, StringComparison.Ordinal);
            Assert.DoesNotContain("140000", mixedBody, StringComparison.Ordinal);
            Assert.DoesNotContain("160000", mixedBody, StringComparison.Ordinal);
            var mixedOrder = await ReadDeniedAsync(director, OrderPath(childOne.Id), HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains("another currency", mixedOrder, StringComparison.Ordinal);
        }
        finally
        {
            await SetCurrencyAsync(counted.Id, PurchaseRules.Currency);
        }
    }

    [Fact]
    public async Task EstimatedCost_StaysUndesignated_AndDoesNotInventAnAmount()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var template = await PublishAsync(director, await CreateTemplateAsync(director));
        var poster = await CreateOrderTypeAsync(director, "Poster");
        var card = await CreateOrderTypeAsync(director, "Card");
        await LinkAsync(director, poster, template.Id);
        var company = await CreateCompanyAsync(director, "Estimate client");
        var project = await CreateProjectAsync(director, company.Id, "Estimate parent");
        var order = await CreateChildAsync(director, project.Id, poster.Id, "Saved poster");
        var missing = await CreateOrderAsync(director, company.Id, poster.Id, "No calculation");
        var widthId = template.Elements.Single(element => element.Key == "width").FieldId;

        var saved = await SaveCalculationAsync(director, order.Id, order.Version, template.VersionId, widthId!);
        Assert.Contains("\"value\":\"14", saved, StringComparison.Ordinal);
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var units = await db.TemplateElements.AsNoTracking()
                .Where(element => element.VersionId == template.VersionId)
                .Select(element => element.Unit)
                .ToListAsync(TestContext.Current.CancellationToken);
            Assert.Contains("USD", units);
            var values = await db.CalculationResultOutputs.AsNoTracking()
                .Select(output => output.ValueText)
                .ToListAsync(TestContext.Current.CancellationToken);
            Assert.Contains(values, value => value is not null && value.StartsWith("14", StringComparison.Ordinal));
        }
        var current = Read<EstimateResponse>(await director.GetStringAsync(OrderEstimatePath(order.Id), TestContext.Current.CancellationToken));
        var currentJson = await director.GetStringAsync(OrderEstimatePath(order.Id), TestContext.Current.CancellationToken);
        Assert.Equal(JobEstimateStates.Undesignated, current.Status);
        Assert.Equal(1, current.ResultSequence);
        Assert.Equal("Poster", current.OrderTypeName);
        AssertNoEstimateAmount(currentJson);

        var missingJson = await director.GetStringAsync(OrderEstimatePath(missing.Id), TestContext.Current.CancellationToken);
        Assert.Equal(JobEstimateStates.Missing, Read<EstimateResponse>(missingJson).Status);
        AssertNoEstimateAmount(missingJson);
        Assert.DoesNotContain("\"0\"", missingJson, StringComparison.Ordinal);

        var stored = await GetOrderAsync(director, order.Id);
        var changed = await UpdateTypeAsync(director, stored, card.Id);
        Assert.Equal(card.Id, changed.OrderTypeId);
        var previousJson = await director.GetStringAsync(OrderEstimatePath(order.Id), TestContext.Current.CancellationToken);
        var previous = Read<EstimateResponse>(previousJson);
        Assert.Equal(JobEstimateStates.PreviousOrderType, previous.Status);
        Assert.Equal(1, previous.ResultSequence);
        Assert.Equal("Poster", previous.OrderTypeName);
        AssertNoEstimateAmount(previousJson);

        var projectJson = await director.GetStringAsync(ProjectEstimatePath(project.Id), TestContext.Current.CancellationToken);
        Assert.Equal(JobEstimateStates.NotDerived, Read<ProjectEstimate>(projectJson).Status);
        AssertNoEstimateAmount(projectJson);
        Assert.DoesNotContain("14", projectJson, StringComparison.Ordinal);
        Assert.DoesNotContain("Poster", projectJson, StringComparison.Ordinal);

        using var anonymous = fixture.Factory.CreateClient();
        using var calculator = await UserClientAsync(
            director,
            "calculator",
            PermissionCatalog.UseCalculator.Code,
            PermissionCatalog.ViewWorkCode,
            PermissionCatalog.ViewSellingPrice.Code,
            PermissionCatalog.ViewSupplierPricesCode);
        using var estimated = await UserClientAsync(director, "estimated", PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewEstimatedCostCode);
        using var actual = await UserClientAsync(director, "actual", PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewActualCostCode);

        var anonymousEstimate = await ReadDeniedAsync(anonymous, OrderEstimatePath(order.Id), HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        AssertNoEstimateAmount(anonymousEstimate);
        var deniedBody = await ReadDeniedAsync(calculator, OrderEstimatePath(order.Id), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        AssertNoEstimateAmount(deniedBody);
        Assert.DoesNotContain("Poster", deniedBody, StringComparison.Ordinal);

        var estimatedJson = await estimated.GetStringAsync(OrderEstimatePath(order.Id), TestContext.Current.CancellationToken);
        Assert.Equal(JobEstimateStates.PreviousOrderType, Read<EstimateResponse>(estimatedJson).Status);
        AssertNoEstimateAmount(estimatedJson);
        var estimatedProject = await estimated.GetStringAsync(ProjectEstimatePath(project.Id), TestContext.Current.CancellationToken);
        Assert.Equal(JobEstimateStates.NotDerived, Read<ProjectEstimate>(estimatedProject).Status);
        var estimatedActualBody = await ReadDeniedAsync(estimated, OrderPath(order.Id), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.DoesNotContain("total", estimatedActualBody, StringComparison.OrdinalIgnoreCase);

        var actualEstimateBody = await ReadDeniedAsync(actual, OrderEstimatePath(order.Id), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        AssertNoEstimateAmount(actualEstimateBody);
        var actualCost = await actual.GetStringAsync(OrderPath(order.Id), TestContext.Current.CancellationToken);
        Assert.Contains("\"total\":\"0\"", actualCost, StringComparison.Ordinal);
        Assert.DoesNotContain("14", actualCost, StringComparison.Ordinal);
        Assert.DoesNotContain("USD", actualCost, StringComparison.Ordinal);
    }

    private static async Task<string> ReadDeniedAsync(HttpClient client, string path, HttpStatusCode status, string code)
    {
        var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == status, body);
        var error = JsonSerializer.Deserialize<ErrorBody>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(error);
        Assert.Equal(code, error.Code);
        return body;
    }

    private static void AssertNoEstimateAmount(string json)
    {
        Assert.DoesNotContain("\"amount\"", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("14", json, StringComparison.Ordinal);
        Assert.DoesNotContain("7", json, StringComparison.Ordinal);
        Assert.DoesNotContain("USD", json, StringComparison.Ordinal);
        Assert.DoesNotContain("AMD", json, StringComparison.Ordinal);
    }

    private async Task SetCurrencyAsync(Guid purchaseId, string currency)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        await db.Database.ExecuteSqlRawAsync(
            """
            ALTER TABLE purchasing.purchases DROP CONSTRAINT IF EXISTS purchasing_purchases_currency_ck;
            ALTER TABLE purchasing.purchases DISABLE TRIGGER purchasing_purchases_seal;
            """);
        try
        {
            var updated = await db.Purchases.Where(purchase => purchase.Id == purchaseId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(purchase => purchase.Currency, currency), TestContext.Current.CancellationToken);
            Assert.Equal(1, updated);
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE purchasing.purchases ENABLE TRIGGER purchasing_purchases_seal");
            var foreign = await db.Purchases.AsNoTracking().AnyAsync(purchase => purchase.Currency != PurchaseRules.Currency, TestContext.Current.CancellationToken);
            if (!foreign)
            {
                await db.Database.ExecuteSqlRawAsync(
                    """
                    ALTER TABLE purchasing.purchases DROP CONSTRAINT IF EXISTS purchasing_purchases_currency_ck;
                    ALTER TABLE purchasing.purchases ADD CONSTRAINT purchasing_purchases_currency_ck CHECK (currency = 'AMD');
                    """);
            }
        }
    }

    private async Task<int> CountAsync(string table)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table}";
        return Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<HttpClient> DirectorClientAsync()
    {
        var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.NoContent, (await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password })).StatusCode);
        return client;
    }

    private async Task<HttpClient> UserClientAsync(HttpClient director, string username, params string[] permissionCodes)
    {
        var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
        var ids = permissionCodes.Select(code => permissions.Single(permission => permission.Code == code).Id).ToArray();
        var role = await AuthClient.PostAsync(director, "/api/access/roles", new { name = username + " role", permissionIds = ids });
        Assert.Equal(HttpStatusCode.Created, role.StatusCode);
        var roleId = (await role.Content.ReadFromJsonAsync<RoleRow>(TestContext.Current.CancellationToken))!.Id;
        var user = await AuthClient.PostAsync(director, "/api/access/users", new { username, password = ClerkPassword, isActive = true, roleIds = new[] { roleId } });
        Assert.Equal(HttpStatusCode.Created, user.StatusCode);
        var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username, password = ClerkPassword })).StatusCode);
        return client;
    }

    private static string OrderPath(Guid orderId) => $"/api/purchasing/orders/{orderId}/actual-cost?page=1&pageSize=50";

    private static string ProjectPath(Guid projectId, int page = 1) => $"/api/purchasing/projects/{projectId}/actual-cost?page={page}&pageSize=50";

    private static string OrderEstimatePath(Guid orderId) => $"/api/calculation/orders/{orderId}/estimated-cost";

    private static string ProjectEstimatePath(Guid projectId) => $"/api/calculation/projects/{projectId}/estimated-cost";

    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    private static async Task<PurchaseDetail> SaveAsync(HttpClient client, Guid purchaseId, int sequence, params object[] lines)
    {
        var response = await AuthClient.PostAsync(client, $"/api/purchasing/purchases/{purchaseId}/allocations", new
        {
            expectedSequence = sequence,
            idempotencyKey = Guid.NewGuid(),
            lines,
        });
        return await ReadPurchaseAsync(response);
    }

    private static object Target(string kind, Guid? orderId, Guid? projectId, string amount, Guid? allocationId = null) =>
        new { allocationId, targetKind = kind, orderId, projectId, purchaseLineId = (Guid?)null, amount };

    private static async Task<PurchaseDetail> CorrectAsync(
        HttpClient client,
        Guid purchaseId,
        int sequence,
        string supplierTotal,
        string taxState,
        string? recoverable,
        string reason) =>
        await ReadPurchaseAsync(await PostCorrectionAsync(client, purchaseId, sequence, supplierTotal, taxState, recoverable, reason));

    private static Task<HttpResponseMessage> PostCorrectionAsync(
        HttpClient client,
        Guid purchaseId,
        int sequence,
        string supplierTotal,
        string taxState,
        string? recoverable,
        string reason) =>
        AuthClient.PostAsync(client, $"/api/purchasing/purchases/{purchaseId}/corrections", new
        {
            supplierTotal,
            taxState,
            recoverableAmount = recoverable,
            reason,
            expectedSequence = sequence,
            idempotencyKey = Guid.NewGuid(),
        });

    private static async Task<PurchaseDetail> ReadPurchaseAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return Read<PurchaseDetail>(json);
    }

    private static async Task<PurchaseDetail> CreatePurchaseAsync(HttpClient client, Guid supplierId, params (string Total, string Specifications)[] lines)
    {
        var response = await AuthClient.PostAsync(client, "/api/purchasing/purchases", new
        {
            supplierId,
            purchasedOn = "2026-10-15",
            taxState = PurchaseRules.Unconfirmed,
            recoverableAmount = (string?)null,
            idempotencyKey = Guid.NewGuid(),
            lines = lines.Select(line => new
            {
                specifications = line.Specifications,
                quantityUnit = "sheet",
                priceBasis = "per sheet",
                quantity = "1",
                unitPrice = line.Total,
                lineTotal = line.Total,
                confirmDiscrepancy = false,
                discrepancyReason = (string?)null,
            }).ToArray(),
        });
        return await ReadPurchaseAsync(response);
    }

    private static async Task<string> CreateTemplateAsync(HttpClient client)
    {
        var response = await AuthClient.PostAsync(client, "/api/calculation/templates", new
        {
            name = "Estimate sheet",
            elements = new object[]
            {
                new { key = "width", label = "Width", role = "input", kind = "number", inputDecimalPlaces = 0, sortOrder = 0 },
                new { key = "local", label = "Estimated cost", role = "calculated", kind = "number", formula = "width * 2", sensitivityClass = "estimated_cost", sortOrder = 1 },
                new { key = "foreign", label = "Foreign estimate", role = "constant", kind = "number", unit = "USD", constantValue = "3", sensitivityClass = "estimated_cost", sortOrder = 2 },
            },
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return json;
    }

    private static async Task<TemplateDraft> PublishAsync(HttpClient client, string createdJson)
    {
        var created = Read<TemplateDraft>(createdJson);
        var response = await AuthClient.PostAsync(client, $"/api/calculation/templates/{created.Id}/publish", new { token = created.Token });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return Read<TemplateDraft>(json);
    }

    private static async Task<string> SaveCalculationAsync(HttpClient client, Guid orderId, int version, Guid templateVersionId, string widthId)
    {
        var response = await AuthClient.PostAsync(
            client,
            $"/api/calculation/orders/{orderId}/results",
            new
            {
                expectedSequence = 0,
                expectedOrderVersion = version,
                templateVersionId,
                inputs = new[] { new { fieldId = widthId, value = "7" } },
                selections = Array.Empty<object>(),
            },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return json;
    }

    private static async Task LinkAsync(HttpClient client, OrderTypeRow orderType, Guid templateId)
    {
        var response = await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/work/order-types/{orderType.Id}/calculator-template", new { version = orderType.Version, templateId });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
    }

    private static async Task<CompanyRow> CreateCompanyAsync(HttpClient client, string name)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/companies",
            new { name, phone = (string?)null, email = (string?)null, isClient = true, isSupplier = true, stage = "established", isActive = true },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return Read<CompanyRow>(json);
    }

    private static async Task<OrderTypeRow> CreateOrderTypeAsync(HttpClient client, string name)
    {
        var response = await AuthClient.PostAsync(client, "/api/work/order-types", new { name, isActive = true });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return Read<OrderTypeRow>(json);
    }

    private static async Task<WorkRow> CreateOrderAsync(HttpClient client, Guid companyId, Guid orderTypeId, string title)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/work/orders",
            new { kind = "standalone", customerKind = "company", customerId = companyId, orderTypeId, title, quantity = 1, workState = "needs_clarification" },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return Read<WorkRow>(json);
    }

    private static async Task<WorkRow> CreateChildAsync(HttpClient client, Guid projectId, Guid orderTypeId, string title)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/work/orders",
            new { kind = "project", projectId, orderTypeId, title, quantity = 1, workState = "needs_clarification" },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return Read<WorkRow>(json);
    }

    private static async Task<WorkRow> CreateProjectAsync(HttpClient client, Guid companyId, string title)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/work/projects",
            new { customerKind = "company", customerId = companyId, title },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return Read<WorkRow>(json);
    }

    private static async Task<OrderDocument> GetOrderAsync(HttpClient client, Guid orderId)
    {
        var json = await client.GetStringAsync($"/api/work/orders/{orderId}", TestContext.Current.CancellationToken);
        return Read<OrderDocument>(json);
    }

    private static async Task<OrderDocument> UpdateTypeAsync(HttpClient client, OrderDocument order, Guid orderTypeId)
    {
        var response = await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/work/orders/{order.Id}", new
        {
            kind = order.Kind,
            projectId = order.ProjectId,
            customerKind = order.Customer.Kind,
            customerId = order.Customer.Id,
            orderTypeId,
            title = order.Title,
            quantity = order.Quantity,
            workState = order.WorkState,
            version = order.Version,
            team = Array.Empty<object>(),
            folders = Array.Empty<object>(),
            images = Array.Empty<object>(),
            checklist = Array.Empty<object>(),
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return Read<OrderDocument>(json);
    }

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record RoleRow(Guid Id);

    private sealed record CompanyRow(Guid Id);

    private sealed record OrderTypeRow(Guid Id, int Version);

    private sealed record WorkRow(Guid Id, int Version, string ReferenceNumber);

    private sealed record TemplateElement(string? FieldId, string? Key);

    private sealed record TemplateDraft(Guid Id, Guid VersionId, int? Token, TemplateElement[] Elements);

    private sealed record EstimateResponse(string Status, int? ResultSequence, string? OrderTypeName);

    private sealed record ProjectEstimate(string Status);

    private sealed record OrderCost(string Currency, string Total, int TotalCount, CostLine[] Lines);

    private sealed record ProjectCost(string Currency, string DirectTotal, string ChildTotal, string Total, int TotalCount, CostLine[] Lines);

    private sealed record CostLine(Guid AllocationId, Guid PurchaseId, string Amount, string Scope, Guid? OrderId);

    private sealed record PurchaseDetail(
        Guid Id,
        string ActualCost,
        string AllocatedAmount,
        int AllocationSequence,
        int CorrectionSequence,
        AllocationRow[] Allocations,
        PurchasePayable Payable);

    private sealed record AllocationRow(Guid Id, string TargetKind, Guid? OrderId, Guid? ProjectId, string Amount);

    private sealed record PurchasePayable(string Amount);

    private sealed record CustomerDocument(string Kind, Guid Id);

    private sealed record OrderDocument(Guid Id, string Kind, Guid? ProjectId, Guid OrderTypeId, string Title, int Quantity, string WorkState, int Version, CustomerDocument Customer);
}
