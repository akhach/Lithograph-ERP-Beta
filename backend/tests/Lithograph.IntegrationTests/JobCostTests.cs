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

    [Fact]
    public async Task EstimatedCost_ReadsTheDesignatedSavedOutput()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var agreed = await CountAsync("work.agreed_price_versions");
        var obligations = await CountAsync("finance.obligations");
        var purchases = await CountAsync("purchasing.purchases");
        var allocations = await CountAsync("purchasing.cost_allocations");

        var inputBody = await AuthClient.PostAsync(director, "/api/calculation/templates", new
        {
            name = "Input total",
            elements = new object[]
            {
                new { key = "width", label = "Width", role = "input", kind = "number", inputDecimalPlaces = 0, sortOrder = 0, forEstimatedTotal = true },
            },
        });
        var inputJson = await inputBody.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, inputBody.StatusCode);
        Assert.Contains(TemplateIntegrity.EstimatedTotalMessage, inputJson, StringComparison.Ordinal);

        var multipleBody = await AuthClient.PostAsync(director, "/api/calculation/templates", new
        {
            name = "Two totals",
            elements = new object[]
            {
                new { key = "one", label = "One", role = "calculated", kind = "number", formula = "1", sortOrder = 0, forEstimatedTotal = true },
                new { key = "two", label = "Two", role = "calculated", kind = "number", formula = "2", sortOrder = 1, forEstimatedTotal = true },
            },
        });
        var multipleJson = await multipleBody.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, multipleBody.StatusCode);
        Assert.Contains(TemplateIntegrity.MultipleEstimatedTotalMessage, multipleJson, StringComparison.Ordinal);

        var poster = await CreateOrderTypeAsync(director, "Poster");
        var card = await CreateOrderTypeAsync(director, "Card");
        var created = await CreateDesignAsync(director, "Designated sheet", false);
        var first = await PublishDesignAsync(director, created.Id, created.Token!.Value);
        Assert.Equal("3.0", first.EngineVersion);
        Assert.All(first.Elements, element => Assert.False(element.ForEstimatedTotal));
        await LinkAsync(director, poster, first.Id);
        var company = await CreateCompanyAsync(director, "Designated client");
        var project = await CreateProjectAsync(director, company.Id, "Designated parent");
        var order = await CreateChildAsync(director, project.Id, poster.Id, "Designated poster");
        var widthId = first.Elements.Single(element => element.Key == "width").FieldId!;
        var foreignId = first.Elements.Single(element => element.Key == "foreign").FieldId!;
        await SaveCalculationAsync(director, order.Id, order.Version, first.VersionId, widthId);
        var before = await OutputTextsAsync(order.Id, 1);
        var undesignatedJson = await director.GetStringAsync(OrderEstimatePath(order.Id), TestContext.Current.CancellationToken);
        Assert.Equal(JobEstimateStates.Undesignated, Read<EstimateResponse>(undesignatedJson).Status);
        AssertNoEstimateAmount(undesignatedJson);
        Assert.DoesNotContain("12.125", undesignatedJson, StringComparison.Ordinal);

        var designated = await DesignateAsync(director, first.Id, foreignId, "quote");
        Assert.Equal("3.0", designated.EngineVersion);
        Assert.Equal(foreignId, designated.Elements.Single(element => element.ForEstimatedTotal).FieldId);
        Assert.Equal("quote", designated.Elements.Single(element => element.FieldId == foreignId).Key);
        var historical = await GetDesignAsync(director, first.Id, first.VersionId);
        Assert.Equal("retired", historical.Status);
        Assert.All(historical.Elements, element => Assert.False(element.ForEstimatedTotal));
        Assert.Equal("foreign", historical.Elements.Single(element => element.FieldId == foreignId).Key);
        Assert.Equal(before, await OutputTextsAsync(order.Id, 1));
        var stillUndesignated = await director.GetStringAsync(OrderEstimatePath(order.Id), TestContext.Current.CancellationToken);
        Assert.Equal(JobEstimateStates.Undesignated, Read<EstimateResponse>(stillUndesignated).Status);
        AssertNoEstimateAmount(stillUndesignated);

        await SaveCalculationAsync(director, order.Id, order.Version, designated.VersionId, widthId, 1);
        var savedJson = await director.GetStringAsync(OrderEstimatePath(order.Id), TestContext.Current.CancellationToken);
        var saved = Read<EstimateResponse>(savedJson);
        Assert.Equal(JobEstimateStates.Saved, saved.Status);
        Assert.Equal(2, saved.ResultSequence);
        Assert.Equal("Poster", saved.OrderTypeName);
        Assert.Equal("12.125", saved.Amount);
        Assert.Equal("USD", saved.Unit);
        AssertEstimateProperties(savedJson, amount: true);
        Assert.DoesNotContain(foreignId, savedJson, StringComparison.Ordinal);
        Assert.DoesNotContain(widthId, savedJson, StringComparison.Ordinal);
        Assert.DoesNotContain("width * 2", savedJson, StringComparison.Ordinal);
        Assert.DoesNotContain("14", savedJson, StringComparison.Ordinal);
        Assert.DoesNotContain("formula", savedJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("supplier", savedJson, StringComparison.OrdinalIgnoreCase);

        using var calculator = await UserClientAsync(
            director,
            "designated-calculator",
            PermissionCatalog.UseCalculator.Code,
            PermissionCatalog.ViewWorkCode,
            PermissionCatalog.ViewSellingPrice.Code,
            PermissionCatalog.ViewSupplierPricesCode);
        using var estimated = await UserClientAsync(director, "designated-estimated", PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewEstimatedCostCode);
        using var actual = await UserClientAsync(director, "designated-actual", PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewActualCostCode);
        var denied = await ReadDeniedAsync(calculator, OrderEstimatePath(order.Id), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.DoesNotContain("12.125", denied, StringComparison.Ordinal);
        var visible = await estimated.GetStringAsync(OrderEstimatePath(order.Id), TestContext.Current.CancellationToken);
        Assert.Equal("12.125", Read<EstimateResponse>(visible).Amount);
        Assert.DoesNotContain(foreignId, visible, StringComparison.Ordinal);
        Assert.DoesNotContain("width * 2", visible, StringComparison.Ordinal);
        var actualDenied = await ReadDeniedAsync(actual, OrderEstimatePath(order.Id), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.DoesNotContain("12.125", actualDenied, StringComparison.Ordinal);

        var zeroId = designated.Elements.Single(element => element.Key == "nothing").FieldId!;
        var zeroVersion = await DesignateAsync(director, first.Id, zeroId, null);
        await SaveCalculationAsync(director, order.Id, order.Version, zeroVersion.VersionId, widthId, 2);
        var zeroJson = await director.GetStringAsync(OrderEstimatePath(order.Id), TestContext.Current.CancellationToken);
        var zero = Read<EstimateResponse>(zeroJson);
        Assert.Equal(JobEstimateStates.Saved, zero.Status);
        Assert.Equal("0", zero.Amount);
        Assert.Equal(3, zero.ResultSequence);
        Assert.Null(zero.Unit);

        var brokenId = zeroVersion.Elements.Single(element => element.Key == "broken").FieldId!;
        var brokenVersion = await DesignateAsync(director, first.Id, brokenId, null);
        await SaveCalculationAsync(director, order.Id, order.Version, brokenVersion.VersionId, widthId, 3);
        var errorJson = await director.GetStringAsync(OrderEstimatePath(order.Id), TestContext.Current.CancellationToken);
        var error = Read<EstimateResponse>(errorJson);
        Assert.Equal(JobEstimateStates.Unavailable, error.Status);
        Assert.Equal(4, error.ResultSequence);
        Assert.Null(error.Amount);
        Assert.DoesNotContain("\"amount\"", errorJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Division", errorJson, StringComparison.Ordinal);
        Assert.DoesNotContain("1 / 0", errorJson, StringComparison.Ordinal);
        Assert.DoesNotContain("\"0\"", errorJson, StringComparison.Ordinal);

        var localId = brokenVersion.Elements.Single(element => element.Key == "local").FieldId!;
        var missingVersion = await DesignateAsync(director, first.Id, localId, null);
        await SaveCalculationAsync(director, order.Id, order.Version, missingVersion.VersionId, widthId, 4, includeWidth: false);
        var missingOutputJson = await director.GetStringAsync(OrderEstimatePath(order.Id), TestContext.Current.CancellationToken);
        Assert.Equal(JobEstimateStates.Unavailable, Read<EstimateResponse>(missingOutputJson).Status);
        Assert.DoesNotContain("\"amount\"", missingOutputJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(localId, missingOutputJson, StringComparison.Ordinal);

        var stored = await GetOrderAsync(director, order.Id);
        await UpdateTypeAsync(director, stored, card.Id);
        var previousJson = await director.GetStringAsync(OrderEstimatePath(order.Id), TestContext.Current.CancellationToken);
        var previous = Read<EstimateResponse>(previousJson);
        Assert.Equal(JobEstimateStates.PreviousOrderType, previous.Status);
        Assert.Equal(5, previous.ResultSequence);
        Assert.Equal("Poster", previous.OrderTypeName);
        Assert.Null(previous.Amount);
        Assert.DoesNotContain("12.125", previousJson, StringComparison.Ordinal);
        Assert.DoesNotContain("\"amount\"", previousJson, StringComparison.OrdinalIgnoreCase);

        var projectJson = await director.GetStringAsync(ProjectEstimatePath(project.Id), TestContext.Current.CancellationToken);
        Assert.Equal(JobEstimateStates.NotDerived, Read<ProjectEstimate>(projectJson).Status);
        Assert.DoesNotContain("12.125", projectJson, StringComparison.Ordinal);
        var projectCost = Read<ProjectCost>(await director.GetStringAsync(ProjectPath(project.Id), TestContext.Current.CancellationToken));
        Assert.Equal("0", projectCost.Total);
        var orderCost = Read<OrderCost>(await director.GetStringAsync(OrderPath(order.Id), TestContext.Current.CancellationToken));
        Assert.Equal("0", orderCost.Total);
        Assert.Equal(agreed, await CountAsync("work.agreed_price_versions"));
        Assert.Equal(obligations, await CountAsync("finance.obligations"));
        Assert.Equal(purchases, await CountAsync("purchasing.purchases"));
        Assert.Equal(allocations, await CountAsync("purchasing.cost_allocations"));
    }

    [Fact]
    public async Task EstimatedCost_ReadDoesNotMixANewerCalculation()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var second = await DirectorSessionAsync();
        var poster = await CreateOrderTypeAsync(director, "Poster");
        var card = await CreateOrderTypeAsync(director, "Card");
        var created = await CreateDesignAsync(director, "Concurrent sheet", true);
        var published = await PublishDesignAsync(director, created.Id, created.Token!.Value);
        await LinkAsync(director, poster, published.Id);
        await LinkAsync(director, card, published.Id);
        var company = await CreateCompanyAsync(director, "Concurrent client");
        var order = await CreateOrderAsync(director, company.Id, poster.Id, "Concurrent poster");
        var widthId = published.Elements.Single(element => element.Key == "width").FieldId!;
        var totalId = published.Elements.Single(element => element.ForEstimatedTotal).FieldId!;
        await SaveCalculationAsync(director, order.Id, order.Version, published.VersionId, widthId, width: "7");

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Factory.EstimateReadFault.ArmLock(entered, release.Task);
        try
        {
            var reading = director.GetAsync(OrderEstimatePath(order.Id), TestContext.Current.CancellationToken);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            var stored = await GetOrderAsync(second, order.Id);
            var changed = await UpdateTypeAsync(second, stored, card.Id);
            await SaveCalculationAsync(second, order.Id, changed.Version, published.VersionId, widthId, 1, "3");
            release.TrySetResult();
            var pausedResponse = await reading;
            var pausedJson = await pausedResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.True(pausedResponse.StatusCode == HttpStatusCode.OK, pausedJson);
            var paused = Read<EstimateResponse>(pausedJson);
            Assert.Equal(JobEstimateStates.Saved, paused.Status);
            Assert.Equal(1, paused.ResultSequence);
            Assert.Equal("Poster", paused.OrderTypeName);
            Assert.Equal("14", paused.Amount);
            Assert.Null(paused.Unit);
            Assert.DoesNotContain(totalId, pausedJson, StringComparison.Ordinal);
            Assert.DoesNotContain("\"6\"", pausedJson, StringComparison.Ordinal);
            Assert.DoesNotContain("Card", pausedJson, StringComparison.Ordinal);

            var laterJson = await director.GetStringAsync(OrderEstimatePath(order.Id), TestContext.Current.CancellationToken);
            var later = Read<EstimateResponse>(laterJson);
            Assert.Equal(JobEstimateStates.Saved, later.Status);
            Assert.Equal(2, later.ResultSequence);
            Assert.Equal("Card", later.OrderTypeName);
            Assert.Equal("6", later.Amount);
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.EstimateReadFault.Clear();
        }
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

    private async Task<HttpClient> DirectorSessionAsync()
    {
        var client = fixture.Factory.CreateClient();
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

    private static async Task<string> SaveCalculationAsync(
        HttpClient client,
        Guid orderId,
        int version,
        Guid templateVersionId,
        string widthId,
        int expectedSequence = 0,
        string width = "7",
        bool includeWidth = true)
    {
        object inputs = includeWidth
            ? new[] { new { fieldId = widthId, value = width } }
            : Array.Empty<object>();
        var response = await AuthClient.PostAsync(
            client,
            $"/api/calculation/orders/{orderId}/results",
            new
            {
                expectedSequence,
                expectedOrderVersion = version,
                templateVersionId,
                inputs,
                selections = Array.Empty<object>(),
            },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return json;
    }

    private static async Task<DesignDocument> CreateDesignAsync(HttpClient client, string name, bool designateLocal)
    {
        var response = await AuthClient.PostAsync(client, "/api/calculation/templates", new
        {
            name,
            elements = new object[]
            {
                new { key = "width", label = "Width", role = "input", kind = "number", inputDecimalPlaces = 0, sortOrder = 0 },
                new { key = "local", label = "Estimated cost", role = "calculated", kind = "number", formula = "width * 2", sensitivityClass = "estimated_cost", sortOrder = 1, forEstimatedTotal = designateLocal },
                new { key = "usd", label = "USD constant", role = "constant", kind = "number", unit = "USD", constantValue = "12.125", sortOrder = 2 },
                new { key = "foreign", label = "Foreign estimate", role = "calculated", kind = "number", unit = "USD", formula = "usd", sortOrder = 3 },
                new { key = "nothing", label = "Zero", role = "calculated", kind = "number", formula = "0", sortOrder = 4 },
                new { key = "broken", label = "Broken", role = "calculated", kind = "number", formula = "1 / 0", sortOrder = 5 },
            },
        });
        return await ReadDesignAsync(response);
    }

    private static async Task<DesignDocument> DesignateAsync(HttpClient client, Guid templateId, string fieldId, string? key)
    {
        var revised = await ReadDesignAsync(await AuthClient.PostAsync(client, $"/api/calculation/templates/{templateId}/revisions", new { }));
        foreach (var element in revised.Elements)
        {
            element.ForEstimatedTotal = element.FieldId == fieldId;
            if (key is not null && element.FieldId == fieldId)
            {
                element.Key = key;
            }
        }

        var saved = await PutDesignAsync(client, templateId, revised.Name, revised.Token, revised.Elements);
        return await PublishDesignAsync(client, templateId, saved.Token!.Value);
    }

    private static async Task<DesignDocument> PublishDesignAsync(HttpClient client, Guid templateId, int token) =>
        await ReadDesignAsync(await AuthClient.PostAsync(client, $"/api/calculation/templates/{templateId}/publish", new { token }));

    private static async Task<DesignDocument> GetDesignAsync(HttpClient client, Guid templateId, Guid versionId) =>
        (await client.GetFromJsonAsync<DesignDocument>($"/api/calculation/templates/{templateId}/versions/{versionId}", TestContext.Current.CancellationToken))!;

    private static async Task<DesignDocument> PutDesignAsync(HttpClient client, Guid templateId, string? name, int? token, DesignElement[] elements) =>
        await ReadDesignAsync(await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/calculation/templates/{templateId}/draft", new { name, token, elements }));

    private static async Task<DesignDocument> ReadDesignAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return Read<DesignDocument>(json);
    }

    private async Task<string[]> OutputTextsAsync(Guid orderId, int sequence)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var resultId = await db.CalculationResults.AsNoTracking()
            .Where(row => row.OrderId == orderId && row.Sequence == sequence)
            .Select(row => row.Id)
            .SingleAsync(TestContext.Current.CancellationToken);
        return await db.CalculationResultOutputs.AsNoTracking()
            .Where(row => row.ResultId == resultId)
            .OrderBy(row => row.FieldId)
            .Select(row => row.FieldId + "=" + row.State + ":" + row.ValueText)
            .ToArrayAsync(TestContext.Current.CancellationToken);
    }

    private static void AssertEstimateProperties(string json, bool amount)
    {
        using var document = JsonDocument.Parse(json);
        var names = document.RootElement.EnumerateObject().Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        var expected = amount
            ? new[] { "amount", "orderTypeName", "resultSequence", "status", "unit" }
            : new[] { "orderTypeName", "resultSequence", "status" };
        Assert.Equal(expected, names);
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

    private sealed record EstimateResponse(string Status, int? ResultSequence, string? OrderTypeName, string? Amount = null, string? Unit = null);

    private sealed class DesignDocument
    {
        public Guid Id { get; set; }

        public string? Name { get; set; }

        public Guid VersionId { get; set; }

        public int? Token { get; set; }

        public string? EngineVersion { get; set; }

        public string? Status { get; set; }

        public DesignElement[] Elements { get; set; } = [];
    }

    private sealed class DesignElement
    {
        public string? FieldId { get; set; }

        public string? Key { get; set; }

        public string? Label { get; set; }

        public string? Role { get; set; }

        public string? Kind { get; set; }

        public string? Unit { get; set; }

        public string? Formula { get; set; }

        public int? InputDecimalPlaces { get; set; }

        public string? ConstantValue { get; set; }

        public string? DefaultValue { get; set; }

        public string? PinnedValue { get; set; }

        public string? SensitivityClass { get; set; }

        public string? RoundingMode { get; set; }

        public int? RoundingDigits { get; set; }

        public bool ForCustomerPrice { get; set; }

        public bool ForEstimatedTotal { get; set; }

        public Guid? CatalogFieldId { get; set; }

        public Guid? CatalogVersionId { get; set; }

        public bool BindingReviewed { get; set; }

        public string? RateSourceKind { get; set; }

        public string? RateBasis { get; set; }

        public string? ParentFieldId { get; set; }

        public int SortOrder { get; set; }
    }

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
