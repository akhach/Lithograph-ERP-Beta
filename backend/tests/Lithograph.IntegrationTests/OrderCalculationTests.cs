using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class OrderCalculationTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";

    [Fact]
    public async Task Permissions_SeparateVisibility_AndEvaluationWritesNothing()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var world = await PublishCalculatorAsync(director);
        var orderType = await CreateOrderTypeAsync(director, "Brochure");
        await LinkAsync(director, orderType, world.Id);
        var missing = await director.GetAsync($"/api/calculation/order-types/{orderType.Id}/calculator", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(missing, HttpStatusCode.NotFound, ErrorCodes.NotFound);

        var published = await PublishAsync(director, await ReleaseAsync(director, world, "price"));
        var company = await CreateCompanyAsync(director, "North client", supplier: false);
        var order = await CreateOrderAsync(director, company.Id, orderType.Id, "Kept title");
        var priced = await AgreeAsync(director, order.Id, order.Version, 150_000m);
        var ordersBefore = await CountAsync(db => db.WorkOrders.CountAsync(TestContext.Current.CancellationToken));
        var versionsBefore = await CountAsync(db => db.CalculatorTemplateVersions.CountAsync(TestContext.Current.CancellationToken));
        var pricesBefore = await CountAsync(db => db.AgreedPriceVersions.CountAsync(version => version.OrderId == order.Id, TestContext.Current.CancellationToken));
        var obligationsBefore = await CountAsync(db => db.Obligations.CountAsync(item => item.OwnerId == order.Id, TestContext.Current.CancellationToken));
        var adjustmentsBefore = await CountAsync(db => db.ObligationAdjustments.CountAsync(TestContext.Current.CancellationToken));

        using var anonymous = fixture.Factory.CreateClient();
        using var outsider = await UserClientAsync(director, "outsider", "Test-Outsider-1");
        using var designer = await UserClientAsync(director, "designer", "Test-Designer-1", PermissionCatalog.DesignTemplatesCode);
        using var pricesOnly = await UserClientAsync(director, "prices", "Test-Prices-1", PermissionCatalog.ViewSupplierPricesCode);
        using var worker = await UserClientAsync(director, "worker", "Test-Worker-1", PermissionCatalog.ViewWorkCode);
        using var clerk = await UserClientAsync(director, "clerk", "Test-Clerk-1", PermissionCatalog.UseCalculator.Code);
        using var seller = await UserClientAsync(director, "seller", "Test-Seller-1", PermissionCatalog.UseCalculator.Code, PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewSellingPrice.Code);
        using var buyer = await UserClientAsync(director, "buyer", "Test-Buyer-1", PermissionCatalog.UseCalculator.Code, PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewSupplierPricesCode);
        using var costs = await UserClientAsync(director, "costs", "Test-Costs-1", PermissionCatalog.UseCalculator.Code, PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewEstimatedCost.Code);

        foreach (var path in Paths(order.Id, orderType.Id))
        {
            await AuthClient.AssertErrorAsync(await anonymous.GetAsync(path, TestContext.Current.CancellationToken), HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
            await AuthClient.AssertErrorAsync(await outsider.GetAsync(path, TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await designer.GetAsync(path, TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await pricesOnly.GetAsync(path, TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await worker.GetAsync(path, TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        }

        await AuthClient.AssertErrorAsync(await clerk.GetAsync($"/api/calculation/orders/{order.Id}/calculator", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var clerkType = await ReadCalculatorAsync(clerk, $"/api/calculation/order-types/{orderType.Id}/calculator");
        Assert.Null(clerkType.OrderId);
        Assert.Equal(orderType.Id, clerkType.OrderTypeId);
        Assert.Equal(published.VersionId, clerkType.TemplateVersionId);
        Assert.Equal("3.0", clerkType.EngineVersion);
        Assert.Equal(new[] { "height", "ratio", "width" }, clerkType.Fields.Select(field => field.Key!).Order().ToArray());
        var clerkJson = await clerk.GetStringAsync($"/api/calculation/order-types/{orderType.Id}/calculator", TestContext.Current.CancellationToken);
        AssertNoRestrictedValues(clerkJson);
        Assert.DoesNotContain("Sheet rate", clerkJson, StringComparison.Ordinal);

        var sellerOrder = await ReadCalculatorAsync(seller, $"/api/calculation/orders/{order.Id}/calculator");
        Assert.Equal(order.Id, sellerOrder.OrderId);
        Assert.Contains(sellerOrder.Fields, field => field.Key == "price" && field.Role == "calculated");
        Assert.DoesNotContain(sellerOrder.Fields, field => field.Key is "sheet" or "batch" or "labor" or "ink");
        var sellerJson = await seller.GetStringAsync($"/api/calculation/orders/{order.Id}/calculator", TestContext.Current.CancellationToken);
        AssertNoRestrictedValues(sellerJson);
        Assert.DoesNotContain("Sheet rate", sellerJson, StringComparison.Ordinal);
        Assert.DoesNotContain("width * sheet", sellerJson, StringComparison.Ordinal);

        var buyerType = await ReadCalculatorAsync(buyer, $"/api/calculation/order-types/{orderType.Id}/calculator");
        Assert.Contains(buyerType.Fields, field => field.Key == "sheet" && field.RateSourceKind == "supplier_quotation" && field.RateBasis == "unit");
        Assert.Contains(buyerType.Fields, field => field.Key == "batch" && field.RateBasis == "batch");
        Assert.Contains(buyerType.Fields, field => field.Key == "labor" && field.RateSourceKind == "internal_rate");
        Assert.DoesNotContain(buyerType.Fields, field => field.Key is "price" or "ink");
        var buyerJson = await buyer.GetStringAsync($"/api/calculation/order-types/{orderType.Id}/calculator", TestContext.Current.CancellationToken);
        AssertNoRestrictedValues(buyerJson);

        var costType = await ReadCalculatorAsync(costs, $"/api/calculation/order-types/{orderType.Id}/calculator");
        Assert.Contains(costType.Fields, field => field.Key == "ink" && field.Role == "constant");
        Assert.DoesNotContain(costType.Fields, field => field.Key is "sheet" or "price");

        var sellerDraft = await ReadEvaluationAsync(seller, $"/api/calculation/orders/{order.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = new[] { new { fieldId = world.WidthId, value = "2" } },
        });
        var sellerPrice = sellerDraft.Fields.Single(field => field.Key == "price");
        Assert.Equal("awaiting_price", sellerPrice.State);
        Assert.Equal("AWAITING_PRICE_SELECTION", sellerPrice.Code);
        Assert.Equal("Awaiting price selection.", sellerPrice.Message);
        Assert.Null(sellerPrice.Value);
        Assert.Null(sellerPrice.Rate);
        Assert.DoesNotContain(sellerDraft.Fields, field => field.Key is "sheet" or "ink");
        var sellerBody = await PostStringAsync(seller, $"/api/calculation/orders/{order.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = new[] { new { fieldId = world.WidthId, value = "2" } },
            selections = new[]
            {
                new { fieldId = world.SheetId, sourceKind = "supplier_quotation", versionId = Guid.NewGuid(), quantityUnitConfirmed = true, costBasisConfirmed = true, amount = "1" },
            },
        });
        Assert.Equal(HttpStatusCode.Forbidden, sellerBody.StatusCode);
        var sellerDenied = await sellerBody.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("424242.125", sellerDenied, StringComparison.Ordinal);
        Assert.DoesNotContain("Sheet rate", sellerDenied, StringComparison.Ordinal);
        Assert.DoesNotContain("8.125", sellerDenied, StringComparison.Ordinal);

        var forgedInput = await PostStringAsync(seller, $"/api/calculation/orders/{order.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = new[] { new { fieldId = world.InkId, value = "999999" } },
        });
        Assert.Equal(HttpStatusCode.Forbidden, forgedInput.StatusCode);
        Assert.DoesNotContain("999999", await forgedInput.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);

        var clerkDraft = await ReadEvaluationAsync(clerk, $"/api/calculation/order-types/{orderType.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = new[] { new { fieldId = world.WidthId, value = "8" } },
        });
        Assert.Null(clerkDraft.OrderId);
        Assert.True(clerkDraft.OrderCalculation);
        var height = clerkDraft.Fields.Single(field => field.Key == "height");
        Assert.Equal("4", height.Value);
        Assert.Equal("default", height.Provenance);
        Assert.Equal("2", clerkDraft.Fields.Single(field => field.Key == "ratio").Value);
        var clerkBody = await PostStringAsync(clerk, $"/api/calculation/order-types/{orderType.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = new[] { new { fieldId = world.WidthId, value = "8" } },
        });
        var clerkText = await clerkBody.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        AssertNoRestrictedValues(clerkText);

        var divided = await ReadEvaluationAsync(clerk, $"/api/calculation/order-types/{orderType.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = new[]
            {
                new { fieldId = world.WidthId, value = "2" },
                new { fieldId = world.HeightId, value = "0" },
            },
        });
        var zero = divided.Fields.Single(field => field.Key == "ratio");
        Assert.Equal("error", zero.State);
        Assert.Equal("DIVISION_BY_ZERO", zero.Code);
        Assert.Equal("Division by zero.", zero.Message);
        Assert.Null(zero.Value);

        var absent = await ReadEvaluationAsync(clerk, $"/api/calculation/order-types/{orderType.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = new[] { new { fieldId = world.HeightId, value = "1" } },
        });
        var missingWidth = absent.Fields.Single(field => field.Key == "ratio");
        Assert.Equal("missing", missingWidth.State);
        Assert.Equal("A required input has no value.", missingWidth.Message);
        Assert.Null(missingWidth.Value);

        var costDraft = await ReadEvaluationAsync(costs, $"/api/calculation/order-types/{orderType.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = Array.Empty<object>(),
        });
        var ink = costDraft.Fields.Single(field => field.Key == "ink");
        Assert.Equal("8.125", ink.Value);
        Assert.Equal("constant", ink.Provenance);
        Assert.DoesNotContain(costDraft.Fields, field => field.Key is "sheet" or "price");

        await AuthClient.AssertErrorAsync(await clerk.GetAsync("/api/calculation/rate-options/quotations?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(await clerk.GetAsync("/api/calculation/rate-options/internal-rates?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(await clerk.GetAsync("/api/calculation/rate-options/purchase-prices?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(await pricesOnly.GetAsync("/api/calculation/rate-options/quotations?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

        Assert.Equal(ordersBefore, await CountAsync(db => db.WorkOrders.CountAsync(TestContext.Current.CancellationToken)));
        Assert.Equal(versionsBefore, await CountAsync(db => db.CalculatorTemplateVersions.CountAsync(TestContext.Current.CancellationToken)));
        Assert.Equal(pricesBefore, await CountAsync(db => db.AgreedPriceVersions.CountAsync(version => version.OrderId == order.Id, TestContext.Current.CancellationToken)));
        Assert.Equal(obligationsBefore, await CountAsync(db => db.Obligations.CountAsync(item => item.OwnerId == order.Id, TestContext.Current.CancellationToken)));
        Assert.Equal(adjustmentsBefore, await CountAsync(db => db.ObligationAdjustments.CountAsync(TestContext.Current.CancellationToken)));
        Assert.Equal(priced.Version, (await GetOrderAsync(director, order.Id)).Version);
        Assert.Equal(150_000m, (await GetOrderAsync(director, order.Id)).AgreedPrice!.Amount);
    }

    [Fact]
    public async Task ManualSelection_UsesTheExactVersion_AndRejectsAMismatch()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var world = await PublishCalculatorAsync(director);
        var published = await PublishAsync(director, await ReleaseAsync(director, world, "price"));
        var orderType = await CreateOrderTypeAsync(director, "Poster");
        await LinkAsync(director, orderType, world.Id);
        var client = await CreateCompanyAsync(director, "South client", supplier: false);
        var order = await CreateOrderAsync(director, client.Id, orderType.Id, "Poster");
        var supplier = await CreateCompanyAsync(director, "Mill", supplier: true);
        var paper = await CreateCategoryAsync(director, "Paper", "material");
        var item = await CreateItemAsync(director, "Offset paper", paper.Id);
        var sheet = await CreateQuotationAsync(director, supplier.Id, item.Id, "10.125", "AMD", "included", null, "per sheet", "10", "100", "2026-10-01", "2026-10-31");
        var revised = await ReviseQuotationAsync(director, sheet.Id, sheet.Version, "2", "AMD", "included", null, "per sheet");
        var batch = await CreateQuotationAsync(director, supplier.Id, item.Id, "5000", "AMD", "unknown", "1000", "per thousand", "1", "5", "2026-10-01", null);
        var foreign = await CreateQuotationAsync(director, supplier.Id, item.Id, "3", "USD", "excluded", null, "per sheet", null, null, null, null);
        var labor = await CreateRateAsync(director, "labor", "Press labor", "4.5", "AMD", "per hour");
        var laborRevised = await ReviseRateAsync(director, labor.Id, labor.Version, "Press labor", "8", "AMD", "per hour");
        var history = await director.GetFromJsonAsync<VersionPage>($"/api/purchasing/quotations/{sheet.Id}/versions?pageSize=50", TestContext.Current.CancellationToken);
        var original = history!.Items.Single(version => version.Sequence == 1);
        var laborHistory = await director.GetFromJsonAsync<RateVersionPage>($"/api/purchasing/internal-rates/{labor.Id}/versions?pageSize=50", TestContext.Current.CancellationToken);
        var originalLabor = laborHistory!.Items.Single(version => version.Sequence == 1);

        using var buyer = await UserClientAsync(director, "buyer", "Test-Buyer-1", PermissionCatalog.UseCalculator.Code, PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewSupplierPricesCode, PermissionCatalog.ViewSellingPrice.Code);
        var quotations = await buyer.GetFromJsonAsync<QuotationPage>("/api/calculation/rate-options/quotations?pageSize=50", TestContext.Current.CancellationToken);
        var rates = await buyer.GetFromJsonAsync<RatePage>("/api/calculation/rate-options/internal-rates?pageSize=50", TestContext.Current.CancellationToken);
        Assert.Equal(4, quotations!.Total);
        Assert.Equal(
            quotations.Items.OrderBy(item => item.QuotationId).ThenBy(item => item.Sequence).Select(item => item.VersionId).ToArray(),
            quotations.Items.Select(item => item.VersionId).ToArray());
        var sheetRows = quotations.Items.Where(item => item.QuotationId == sheet.Id).ToArray();
        Assert.Equal("10.125", sheetRows.Single(item => item.Sequence == 1).Amount);
        Assert.Equal("2", sheetRows.Single(item => item.Sequence == 2).Amount);
        Assert.True(sheetRows.Single(item => item.Sequence == 1).AmountDecimal > sheetRows.Single(item => item.Sequence == 2).AmountDecimal);
        Assert.Equal("included", sheetRows[0].TaxTreatment);
        Assert.Equal("2026-10-01", sheetRows.Single(item => item.Sequence == 1).ValidFrom);
        Assert.Equal("2026-10-31", sheetRows.Single(item => item.Sequence == 1).ValidTo);
        Assert.Equal("10", sheetRows.Single(item => item.Sequence == 1).QuantityFrom);
        Assert.Equal("100", sheetRows.Single(item => item.Sequence == 1).QuantityTo);
        Assert.Null(quotations.Items.Single(item => item.VersionId == batch.Current.Id).ValidTo);
        var quotationJson = await buyer.GetStringAsync("/api/calculation/rate-options/quotations?pageSize=50", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("\"valid\":", quotationJson, StringComparison.Ordinal);
        Assert.DoesNotContain("isValid", quotationJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Press labor", quotationJson, StringComparison.Ordinal);
        Assert.Equal("labor", rates!.Items.Single(item => item.VersionId == originalLabor.Id).Kind);
        Assert.Equal("4.5", rates.Items.Single(item => item.VersionId == originalLabor.Id).Amount);
        Assert.DoesNotContain("5000", await buyer.GetStringAsync("/api/calculation/rate-options/internal-rates?pageSize=50", TestContext.Current.CancellationToken), StringComparison.Ordinal);
        await AuthClient.AssertErrorAsync(await buyer.GetAsync("/api/calculation/rate-options/quotations?pageSize=25", TestContext.Current.CancellationToken), HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        var selected = await ReadEvaluationAsync(buyer, $"/api/calculation/orders/{order.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = new[] { new { fieldId = world.WidthId, value = "2" }, new { fieldId = world.HeightId, value = "1" } },
            selections = new object[]
            {
                new { fieldId = world.SheetId, sourceKind = "supplier_quotation", versionId = original.Id, quantityUnitConfirmed = true, costBasisConfirmed = true, amount = "1" },
                new { fieldId = world.BatchId, sourceKind = "supplier_quotation", versionId = batch.Current.Id, quantityUnitConfirmed = true, costBasisConfirmed = true },
                new { fieldId = world.LaborId, sourceKind = "internal_rate", versionId = originalLabor.Id, quantityUnitConfirmed = true, costBasisConfirmed = true },
            },
        });
        var price = selected.Fields.Single(field => field.Key == "price");
        Assert.Equal("value", price.State);
        Assert.Equal(20.250m, decimal.Parse(price.Value!, CultureInfo.InvariantCulture));
        Assert.Equal("20.250", price.Value);
        Assert.DoesNotContain("e", price.Value, StringComparison.OrdinalIgnoreCase);
        var sheetState = selected.Fields.Single(field => field.Key == "sheet");
        Assert.Equal("rate", sheetState.Provenance);
        Assert.Equal(original.Id, sheetState.Rate!.VersionId);
        Assert.Equal(1, sheetState.Rate.Sequence);
        Assert.Equal("10.125", sheetState.Rate.Amount);
        Assert.Equal("AMD", sheetState.Rate.Currency);
        Assert.Equal("per sheet", sheetState.Rate.PriceBasis);
        Assert.Null(sheetState.Rate.QuotedBatchQuantity);
        Assert.Equal("included", sheetState.Rate.TaxTreatment);
        Assert.Equal("2026-10-01", sheetState.Rate.ValidFrom);
        Assert.Equal("2026-10-31", sheetState.Rate.ValidTo);
        Assert.True(sheetState.Rate.QuantityUnitConfirmed);
        Assert.True(sheetState.Rate.CostBasisConfirmed);
        var batchState = selected.Fields.Single(field => field.Key == "batch");
        Assert.Equal("5000", batchState.Value);
        Assert.Equal("5000", batchState.Rate!.Amount);
        Assert.Equal("1000", batchState.Rate.QuotedBatchQuantity);
        Assert.Equal("per thousand", batchState.Rate.PriceBasis);
        Assert.Equal("unknown", batchState.Rate.TaxTreatment);
        Assert.Null(batchState.Rate.ValidTo);
        Assert.NotEqual("5", batchState.Value);
        var laborState = selected.Fields.Single(field => field.Key == "labor");
        Assert.Equal("4.5", laborState.Value);
        Assert.Equal(originalLabor.Id, laborState.Rate!.VersionId);
        Assert.NotEqual(laborRevised.Current.Amount, laborState.Value);
        var selectedBody = await PostStringAsync(buyer, $"/api/calculation/orders/{order.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = new[] { new { fieldId = world.WidthId, value = "2" } },
            selections = new[] { new { fieldId = world.SheetId, sourceKind = "supplier_quotation", versionId = original.Id, quantityUnitConfirmed = true, costBasisConfirmed = true } },
        });
        Assert.DoesNotContain("424242.125", await selectedBody.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);

        await AssertSelectionError(buyer, order.Id, published.VersionId, world.SheetId, "supplier_quotation", original.Id, true, false, RateSelectionRules.ConfirmCostBasis, "10.125");
        await AssertSelectionError(buyer, order.Id, published.VersionId, world.SheetId, "supplier_quotation", original.Id, false, true, RateSelectionRules.ConfirmQuantity, "10.125");
        await AssertSelectionError(buyer, order.Id, published.VersionId, world.SheetId, "supplier_quotation", batch.Current.Id, true, true, RateSelectionRules.BatchAsUnit, "5000");
        await AssertSelectionError(buyer, order.Id, published.VersionId, world.BatchId, "supplier_quotation", original.Id, true, true, RateSelectionRules.NotABatch, "10.125");
        await AssertSelectionError(buyer, order.Id, published.VersionId, world.PressId, "internal_rate", originalLabor.Id, true, true, RateSelectionRules.NotABatch, "4.5");
        await AssertSelectionError(buyer, order.Id, published.VersionId, world.SheetId, "supplier_quotation", foreign.Current.Id, true, true, RateSelectionRules.CurrencyMismatch, "USD");
        await AssertSelectionError(buyer, order.Id, published.VersionId, world.SheetId, "internal_rate", original.Id, true, true, "Choose a rate from the source named on this field.", "10.125");
        await AssertSelectionError(buyer, order.Id, published.VersionId, world.SheetId, "supplier_quotation", originalLabor.Id, true, true, "Choose a rate version that matches this field.", "4.5");

        var ordersBefore = await CountAsync(db => db.WorkOrders.CountAsync(TestContext.Current.CancellationToken));
        var fresh = await ReadEvaluationAsync(buyer, $"/api/calculation/order-types/{orderType.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = new[] { new { fieldId = world.WidthId, value = "2" } },
            selections = new[] { new { fieldId = world.SheetId, sourceKind = "supplier_quotation", versionId = original.Id, quantityUnitConfirmed = true, costBasisConfirmed = true } },
        });
        Assert.Null(fresh.OrderId);
        Assert.Equal("20.250", fresh.Fields.Single(field => field.Key == "price").Value);
        Assert.Equal(ordersBefore, await CountAsync(db => db.WorkOrders.CountAsync(TestContext.Current.CancellationToken)));

        var revisedTemplate = await PublishAsync(director, await ReviseAsync(director, world.Id));
        var stale = await PostStringAsync(buyer, $"/api/calculation/orders/{order.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = new[] { new { fieldId = world.WidthId, value = "2" } },
        });
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        var current = await ReadEvaluationAsync(buyer, $"/api/calculation/order-types/{orderType.Id}/evaluations", new
        {
            templateVersionId = revisedTemplate.VersionId,
            inputs = new[] { new { fieldId = world.WidthId, value = "2" } },
            selections = new[] { new { fieldId = world.SheetId, sourceKind = "supplier_quotation", versionId = original.Id, quantityUnitConfirmed = true, costBasisConfirmed = true } },
        });
        Assert.Equal(revisedTemplate.VersionId, current.TemplateVersionId);
        Assert.Equal("20.250", current.Fields.Single(field => field.Key == "price").Value);
        Assert.NotEqual(revised.Current.Amount, current.Fields.Single(field => field.Key == "sheet").Rate!.Amount);

        await SetEngineAsync(revisedTemplate.VersionId, 2, 0);
        var refused = await PostStringAsync(buyer, $"/api/calculation/orders/{order.Id}/evaluations", new
        {
            templateVersionId = revisedTemplate.VersionId,
            inputs = new[] { new { fieldId = world.WidthId, value = "2" } },
            selections = new[] { new { fieldId = world.SheetId, sourceKind = "supplier_quotation", versionId = original.Id, quantityUnitConfirmed = true, costBasisConfirmed = true } },
        });
        var refusedBody = await AuthClient.AssertErrorAsync(refused, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var refusedText = refusedBody.Message + " " + string.Join(' ', refusedBody.Errors!.SelectMany(item => item.Value));
        Assert.Contains("engine 2.0", refusedText, StringComparison.Ordinal);
        Assert.DoesNotContain("20.250", refusedText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RateOptions_IdentifyTheSupplierAndItem_AndPageInTheDatabase()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var alpha = await CreateSupplierAsync(director, "Mill Alpha", "555-0101", "alpha@example.test", "established");
        var beta = await CreateSupplierAsync(director, "Mill Beta", null, null, "established");
        var filler = await CreateSupplierAsync(director, "Filler Mill", null, null, "established");
        var historySupplier = await CreateSupplierAsync(director, "History Mill", null, null, "established");
        var contact = await AuthClient.PostAsync(
            director,
            "/api/partners/contacts",
            new { name = "Nareh Supplier Contact", companyId = alpha.Id, isRepresentative = true, isClient = false, isSupplier = true, stage = "potential", isActive = true },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        Assert.Equal(HttpStatusCode.Created, contact.StatusCode);

        var category = await CreateTextCategoryAsync(director, "Paper");
        var field = category.Fields.Single();
        var coated = await CreateValuedItemAsync(director, "Coated board", category.Id, field.Id, field.Versions.Single().Id, "secret-gsm-4401");
        var newsprint = await CreateItemAsync(director, "Newsprint", category.Id);
        var left = await CreateQuotationAsync(director, alpha.Id, coated.Id, "12.500", "AMD", "included", null, "per sheet", "10", "100", "2026-10-01", "2026-10-31");
        var right = await CreateQuotationAsync(director, beta.Id, newsprint.Id, "12.500", "AMD", "included", null, "per sheet", "10", "100", "2026-10-01", "2026-10-31");
        var specified = await CreateQuotationAsync(director, filler.Id, null, "1", "AMD", "included", null, "plain-basis", null, null, null, null, "secret-spec-zz");
        var history = await CreateQuotationAsync(director, historySupplier.Id, null, "9", "AMD", "included", null, "per-sheet-history", null, null, null, null);
        await ReviseQuotationAsync(director, history.Id, history.Version, "4", "AMD", "included", null, "revised-sheet-history");
        for (var index = 0; index < 51; index++)
        {
            await CreateQuotationAsync(director, filler.Id, null, "1", "AMD", "included", null, $"marker-{index:00}", null, null, null, null);
        }

        var oldRate = await CreateRateAsync(director, "labor", "Press alpha", "4.500", "AMD", "press-alpha-basis");
        await ReviseRateAsync(director, oldRate.Id, oldRate.Version, "Press beta", "8", "AMD", "press-beta-basis");
        for (var index = 0; index < 51; index++)
        {
            await CreateRateAsync(director, "machine", $"rate-marker-{index:00}", "1", "AMD", $"hour-marker-{index:00}");
        }

        await DeactivateSupplierAsync(director, alpha, "555-0101", "alpha@example.test");
        using var anonymous = fixture.Factory.CreateClient();
        using var pricesOnly = await UserClientAsync(director, "prices", "Test-Prices-1", PermissionCatalog.ViewSupplierPricesCode);
        using var calculatorOnly = await UserClientAsync(director, "calculator", "Test-Calculator-1", PermissionCatalog.UseCalculator.Code);
        using var buyer = await UserClientAsync(director, "buyer", "Test-Buyer-1", PermissionCatalog.UseCalculator.Code, PermissionCatalog.ViewSupplierPricesCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/calculation/rate-options/quotations?search=marker-00", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/calculation/rate-options/internal-rates?search=rate-marker-00", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await AuthClient.PostAsync(anonymous, $"/api/calculation/order-types/{Guid.NewGuid()}/evaluations", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await pricesOnly.GetAsync("/api/calculation/rate-options/quotations?search=marker-00", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await calculatorOnly.GetAsync("/api/calculation/rate-options/quotations?search=Mill%20Alpha", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await calculatorOnly.GetAsync("/api/calculation/rate-options/internal-rates?search=Press%20alpha", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await pricesOnly.PostAsync($"/api/calculation/order-types/{Guid.NewGuid()}/evaluations", JsonContent.Create(new { }), TestContext.Current.CancellationToken)).StatusCode);
        await AssertServiceDeniesSupplierPricesAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await buyer.GetAsync("/api/purchasing/supplier-options?pageSize=50", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await buyer.GetAsync("/api/purchasing/item-options?pageSize=50", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await buyer.GetAsync("/api/partners/companies?pageSize=50", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await buyer.GetAsync("/api/catalog/items?pageSize=50", TestContext.Current.CancellationToken)).StatusCode);

        var similar = await ReadQuotationsAsync(buyer, "per sheet");
        Assert.Equal(2, similar.Total);
        Assert.Equal(2, similar.Items.Length);
        Assert.All(similar.Items, item =>
        {
            Assert.Equal(left.Current.Amount, item.Amount);
            Assert.Equal("12.500", item.Amount);
            Assert.Equal("per sheet", item.PriceBasis);
            Assert.Equal("included", item.TaxTreatment);
            Assert.Equal("AMD", item.Currency);
            Assert.True(item.IsCurrent);
        });
        var alphaOption = similar.Items.Single(item => item.QuotationId == left.Id);
        var betaOption = similar.Items.Single(item => item.QuotationId == right.Id);
        Assert.Equal(alpha.Id, alphaOption.SupplierId);
        Assert.Equal("Mill Alpha", alphaOption.SupplierName);
        Assert.False(alphaOption.SupplierActive);
        Assert.Equal(coated.Id, alphaOption.ItemId);
        Assert.Equal("Coated board", alphaOption.ItemName);
        Assert.Equal(beta.Id, betaOption.SupplierId);
        Assert.Equal("Mill Beta", betaOption.SupplierName);
        Assert.True(betaOption.SupplierActive);
        Assert.Equal(newsprint.Id, betaOption.ItemId);
        Assert.Equal("Newsprint", betaOption.ItemName);
        Assert.DoesNotContain("555-0101", similar.Json);
        Assert.DoesNotContain("alpha@example.test", similar.Json);
        Assert.DoesNotContain("secret-gsm-4401", similar.Json);
        Assert.DoesNotContain("Nareh Supplier Contact", similar.Json);
        Assert.DoesNotContain("potential", similar.Json);
        Assert.DoesNotContain("established", similar.Json);
        Assert.DoesNotContain("secret-spec-zz", similar.Json);

        var hiddenSpecification = await ReadQuotationsAsync(buyer, "secret-spec-zz");
        Assert.Equal(0, hiddenSpecification.Total);
        var plain = await ReadQuotationsAsync(buyer, "plain-basis");
        Assert.Equal(specified.Id, Assert.Single(plain.Items).QuotationId);
        Assert.Null(plain.Items[0].ItemId);
        Assert.Null(plain.Items[0].ItemName);
        Assert.DoesNotContain("secret-spec-zz", plain.Json);
        Assert.Equal(0, (await ReadQuotationsAsync(buyer, "555-0101")).Total);
        Assert.Equal(0, (await ReadQuotationsAsync(buyer, "Nareh Supplier Contact")).Total);

        var historyPage = await ReadQuotationsAsync(buyer, "History Mill");
        Assert.Equal(new[] { 1, 2 }, historyPage.Items.Select(item => item.Sequence));
        Assert.Equal(new[] { false, true }, historyPage.Items.Select(item => item.IsCurrent));
        var oldOnly = await ReadQuotationsAsync(buyer, "per-sheet-history");
        var oldVersion = Assert.Single(oldOnly.Items);
        Assert.Equal(1, oldVersion.Sequence);
        Assert.False(oldVersion.IsCurrent);
        Assert.Equal(historySupplier.Id, oldVersion.SupplierId);
        Assert.Equal("History Mill", oldVersion.SupplierName);
        Assert.True((await ReadQuotationsAsync(buyer, "revised-sheet-history")).Items.Single().IsCurrent);

        var first = await ReadQuotationsAsync(buyer, null);
        var firstAgain = await ReadQuotationsAsync(buyer, null);
        var second = await ReadQuotationsAsync(buyer, null, 2);
        Assert.True(first.Total > 50);
        Assert.Equal(first.Total, second.Total);
        Assert.Equal(first.Total, firstAgain.Total);
        Assert.Equal(50, first.Items.Length);
        Assert.Equal(first.Items.Select(item => item.VersionId), firstAgain.Items.Select(item => item.VersionId));
        Assert.Empty(first.Items.Select(item => item.VersionId).Intersect(second.Items.Select(item => item.VersionId)));
        var beyond = second.Items.First(item => item.PriceBasis.StartsWith("marker-", StringComparison.Ordinal));
        Assert.DoesNotContain(first.Items, item => item.VersionId == beyond.VersionId);
        string[] quotationSql;
        IdentifiedQuotationPage found;
        using (var capture = new CommandCapture())
        {
            found = await ReadQuotationsAsync(buyer, beyond.PriceBasis);
            quotationSql = [.. capture.Commands];
        }

        Assert.Equal(1, found.Total);
        Assert.Equal(beyond.VersionId, Assert.Single(found.Items).VersionId);
        Assert.Null(found.Items[0].ItemId);
        AssertBoundedQuotationSql(quotationSql);

        var markerPage = await ReadQuotationsAsync(buyer, "marker-");
        var markerNext = await ReadQuotationsAsync(buyer, "marker-", 2);
        var markerPageAgain = await ReadQuotationsAsync(buyer, "marker-");
        Assert.Equal(51, markerPage.Total);
        Assert.Equal(51, markerNext.Total);
        Assert.Equal(50, markerPage.Items.Length);
        Assert.Single(markerNext.Items);
        Assert.Equal(markerPage.Items.Select(item => item.VersionId), markerPageAgain.Items.Select(item => item.VersionId));
        Assert.Empty(markerPage.Items.Select(item => item.VersionId).Intersect(markerNext.Items.Select(item => item.VersionId)));

        var rateHistory = await ReadRatesAsync(buyer, "Press");
        Assert.Equal(new[] { 1, 2 }, rateHistory.Items.Select(item => item.Sequence));
        Assert.Equal(new[] { false, true }, rateHistory.Items.Select(item => item.IsCurrent));
        var oldRateOption = Assert.Single((await ReadRatesAsync(buyer, "Press alpha")).Items);
        Assert.False(oldRateOption.IsCurrent);
        Assert.Equal("Press alpha", oldRateOption.Name);
        Assert.Equal("4.500", oldRateOption.Amount);
        Assert.True((await ReadRatesAsync(buyer, "press-beta-basis")).Items.Single().IsCurrent);
        Assert.Equal(0, (await ReadRatesAsync(buyer, "secret-gsm-4401")).Total);

        var rateFirst = await ReadRatesAsync(buyer, null);
        var rateSecond = await ReadRatesAsync(buyer, null, 2);
        Assert.Equal(rateFirst.Total, rateSecond.Total);
        Assert.True(rateFirst.Total > 50);
        Assert.Empty(rateFirst.Items.Select(item => item.VersionId).Intersect(rateSecond.Items.Select(item => item.VersionId)));
        var rateBeyond = rateSecond.Items.First(item => item.Name.StartsWith("rate-marker-", StringComparison.Ordinal));
        string[] rateSql;
        NamedRatePage rateFound;
        using (var capture = new CommandCapture())
        {
            rateFound = await ReadRatesAsync(buyer, rateBeyond.Name);
            rateSql = [.. capture.Commands];
        }

        Assert.Equal(1, rateFound.Total);
        Assert.Equal(rateBeyond.VersionId, Assert.Single(rateFound.Items).VersionId);
        Assert.DoesNotContain(rateFirst.Items, item => item.VersionId == rateBeyond.VersionId);
        AssertBoundedRateSql(rateSql);
        var named = await ReadRatesAsync(buyer, "rate-marker-");
        var namedNext = await ReadRatesAsync(buyer, "rate-marker-", 2);
        Assert.Equal(51, named.Total);
        Assert.Equal(51, namedNext.Total);
        Assert.Empty(named.Items.Select(item => item.VersionId).Intersect(namedNext.Items.Select(item => item.VersionId)));
    }

    private async Task AssertSelectionError(
        HttpClient client,
        Guid orderId,
        Guid templateVersionId,
        string fieldId,
        string sourceKind,
        Guid versionId,
        bool quantityConfirmed,
        bool costConfirmed,
        string message,
        string absent)
    {
        var response = await PostStringAsync(client, $"/api/calculation/orders/{orderId}/evaluations", new
        {
            templateVersionId,
            inputs = Array.Empty<object>(),
            selections = new[]
            {
                new { fieldId, sourceKind, versionId, quantityUnitConfirmed = quantityConfirmed, costBasisConfirmed = costConfirmed },
            },
        });
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden, body);
        Assert.Contains(message, body, StringComparison.Ordinal);
        Assert.DoesNotContain(absent, body, StringComparison.Ordinal);
    }

    private static void AssertNoRestrictedValues(string json)
    {
        Assert.DoesNotContain("424242.125", json, StringComparison.Ordinal);
        Assert.DoesNotContain("8.125", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Ink cost", json, StringComparison.Ordinal);
        Assert.DoesNotContain("formula", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("pinnedValue", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("constantValue", json, StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> Paths(Guid orderId, Guid orderTypeId)
    {
        yield return $"/api/calculation/orders/{orderId}/calculator";
        yield return $"/api/calculation/order-types/{orderTypeId}/calculator";
        yield return "/api/calculation/rate-options/quotations?pageSize=50";
        yield return "/api/calculation/rate-options/internal-rates?pageSize=50";
        yield return "/api/calculation/rate-options/purchase-prices?pageSize=50";
    }

    private async Task<int> CountAsync(Func<LithographDbContext, Task<int>> count)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await count(db);
    }

    private async Task SetEngineAsync(Guid versionId, int major, int minor)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var disable = connection.CreateCommand();
        disable.CommandText = "ALTER TABLE calculation.template_versions DISABLE TRIGGER calculation_template_versions_seal";
        await disable.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        try
        {
            await using var update = connection.CreateCommand();
            update.CommandText = "UPDATE calculation.template_versions SET engine_major = @major, engine_minor = @minor WHERE id = @id";
            update.Parameters.AddWithValue("major", major);
            update.Parameters.AddWithValue("minor", minor);
            update.Parameters.AddWithValue("id", versionId);
            await update.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
        finally
        {
            await using var enable = connection.CreateCommand();
            enable.CommandText = "ALTER TABLE calculation.template_versions ENABLE TRIGGER calculation_template_versions_seal";
            await enable.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task PurchasePrice_CanBeSelectedManually_AndStaysInTheSavedResult()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var draft = await ReadDraftAsync(await AuthClient.PostAsync(director, "/api/calculation/templates", new
        {
            name = "Purchase sheet",
            elements = new object[]
            {
                new { key = "width", label = "Width", role = "input", kind = "number", inputDecimalPlaces = 8, sortOrder = 0 },
                new { key = "bought", label = "Bought rate", role = "rate_value", kind = "number", unit = "AMD", rateSourceKind = "purchase", rateBasis = "unit", sortOrder = 1 },
                new { key = "quoted", label = "Quoted rate", role = "rate_value", kind = "number", unit = "AMD", rateSourceKind = "supplier_quotation", rateBasis = "unit", sortOrder = 2 },
                new { key = "foreign", label = "Foreign rate", role = "rate_value", kind = "number", unit = "USD", rateSourceKind = "purchase", rateBasis = "unit", sortOrder = 3 },
                new { key = "bundle", label = "Bundle rate", role = "rate_value", kind = "number", unit = "AMD", rateSourceKind = "purchase", rateBasis = "batch", sortOrder = 4 },
                new { key = "price", label = "Selling price", role = "calculated", kind = "number", unit = "AMD", formula = "width * bought", sensitivityClass = "selling_price", sortOrder = 5 },
                new { key = "either", label = "Either price", role = "calculated", kind = "number", unit = "AMD", formula = "IF(width > 1, width * bought, quoted)", sensitivityClass = "selling_price", sortOrder = 6 },
            },
        }));
        var blocked = await AuthClient.PostAsync(director, $"/api/calculation/templates/{draft.Id}/publish", new { token = draft.Token });
        Assert.Contains("Director authorization", await blocked.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        var released = await ReleaseAsync(director, draft, "price");
        var published = await PublishAsync(director, await ReleaseAsync(director, released, "either"));
        Assert.Equal("3.0", (await director.GetFromJsonAsync<CalculatorBody>($"/api/calculation/templates/{draft.Id}", TestContext.Current.CancellationToken))!.EngineVersion);

        var orderType = await CreateOrderTypeAsync(director, "Purchase poster");
        await LinkAsync(director, orderType, draft.Id);
        var supplier = await CreateCompanyAsync(director, "Price mill", supplier: true);
        var purchase = await PostPurchaseAsync(director, supplier.Id);
        var unitLine = purchase.Lines[0];
        var batchLine = purchase.Lines[1];
        var unitPrice = await PostSupplierPriceAsync(director, purchase.Id, unitLine.Id, 0, "12.125", null);
        var batchPrice = await PostSupplierPriceAsync(director, purchase.Id, batchLine.Id, 0, "80", "4");
        var quotation = await CreateQuotationAsync(director, supplier.Id, null, "9", "AMD", "excluded", null, "per sheet", null, null, null, null, "Quoted paper");
        var customer = await CreateCompanyAsync(director, "Purchase client", supplier: false);
        var order = await CreateOrderAsync(director, customer.Id, orderType.Id, "Purchase order");
        var other = await CreateOrderAsync(director, customer.Id, orderType.Id, "Other order");
        using var chooser = await UserClientAsync(director, "chooser", "Test-Chooser-1", PermissionCatalog.UseCalculator.Code, PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewSupplierPricesCode, PermissionCatalog.ViewSellingPrice.Code);
        using var reader = await UserClientAsync(director, "reader", "Test-Reader-1", PermissionCatalog.UseCalculator.Code, PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewSupplierPricesCode, PermissionCatalog.ViewActualCostCode);
        using var seller = await UserClientAsync(director, "seller", "Test-Seller-1", PermissionCatalog.UseCalculator.Code, PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewSellingPrice.Code);
        using var anonymous = fixture.Factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/calculation/rate-options/purchase-prices?pageSize=50", TestContext.Current.CancellationToken)).StatusCode);
        var hidden = await chooser.GetStringAsync("/api/calculation/rate-options/purchase-prices?pageSize=50", TestContext.Current.CancellationToken);
        Assert.Contains("\"amount\":\"12.125\"", hidden, StringComparison.Ordinal);
        Assert.Contains("\"quantityUnit\":\"sheet\"", hidden, StringComparison.Ordinal);
        Assert.Contains("\"supplierName\":\"Price mill\"", hidden, StringComparison.Ordinal);
        Assert.DoesNotContain("\"purchaseId\"", hidden, StringComparison.Ordinal);
        Assert.DoesNotContain("\"purchasedOn\"", hidden, StringComparison.Ordinal);
        Assert.DoesNotContain("mill-secret-paper", hidden, StringComparison.Ordinal);
        Assert.DoesNotContain("2026-10-15", hidden, StringComparison.Ordinal);
        var missed = await chooser.GetFromJsonAsync<PurchaseOptionPage>($"/api/calculation/rate-options/purchase-prices?search={Uri.EscapeDataString("mill-secret-paper")}&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Empty(missed!.Items);
        var visible = await reader.GetStringAsync($"/api/calculation/rate-options/purchase-prices?search={Uri.EscapeDataString("mill-secret-paper")}&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Contains($"\"purchaseId\":\"{purchase.Id}\"", visible, StringComparison.Ordinal);
        Assert.Contains("\"purchasedOn\":\"2026-10-15\"", visible, StringComparison.Ordinal);
        Assert.Contains("mill-secret-paper", visible, StringComparison.Ordinal);
        Assert.DoesNotContain("\"validFrom\"", visible, StringComparison.Ordinal);
        var quotations = await chooser.GetStringAsync("/api/calculation/rate-options/quotations?pageSize=50", TestContext.Current.CancellationToken);
        Assert.Contains("\"amount\":\"9\"", quotations, StringComparison.Ordinal);
        Assert.DoesNotContain("12.125", quotations, StringComparison.Ordinal);
        Assert.Equal("9", quotation.Current.Amount);

        var boughtId = FieldId(published, "bought");
        var quotedId = FieldId(published, "quoted");
        var foreignId = FieldId(published, "foreign");
        var bundleId = FieldId(published, "bundle");
        var widthId = FieldId(published, "width");
        await AssertSelectionError(chooser, order.Id, published.VersionId, boughtId, "purchase", Guid.NewGuid(), true, true, "Choose a rate version that matches this field.", "12.125");
        await AssertSelectionError(chooser, order.Id, published.VersionId, boughtId, "purchase", unitPrice.Current.Id, false, true, RateSelectionRules.ConfirmQuantity, "12.125");
        await AssertSelectionError(chooser, order.Id, published.VersionId, boughtId, "purchase", unitPrice.Current.Id, true, false, RateSelectionRules.ConfirmCostBasis, "12.125");
        await AssertSelectionError(chooser, order.Id, published.VersionId, boughtId, "supplier_quotation", unitPrice.Current.Id, true, true, "Choose a rate from the source named on this field.", "12.125");
        await AssertSelectionError(chooser, order.Id, published.VersionId, boughtId, "purchase", batchPrice.Current.Id, true, true, RateSelectionRules.BatchAsUnit, "80");
        await AssertSelectionError(chooser, order.Id, published.VersionId, bundleId, "purchase", unitPrice.Current.Id, true, true, RateSelectionRules.NotABatch, "12.125");
        await AssertSelectionError(chooser, order.Id, published.VersionId, foreignId, "purchase", unitPrice.Current.Id, true, true, RateSelectionRules.CurrencyMismatch, "12.125");
        await AssertSelectionError(chooser, order.Id, published.VersionId, quotedId, "supplier_quotation", unitPrice.Current.Id, true, true, "Choose a rate version that matches this field.", "12.125");
        var forged = await ReadEvaluationAsync(chooser, $"/api/calculation/orders/{order.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = new[] { new { fieldId = widthId, value = "2" } },
            selections = new[] { new { fieldId = boughtId, sourceKind = "purchase", versionId = unitPrice.Current.Id, quantityUnitConfirmed = true, costBasisConfirmed = true, amount = "1" } },
        });
        Assert.Equal("24.250", forged.Fields.Single(field => field.Key == "price").Value);
        Assert.Equal("12.125", forged.Fields.Single(field => field.Key == "bought").Rate!.Amount);
        Assert.NotEqual("1", forged.Fields.Single(field => field.Key == "bought").Rate!.Amount);

        var obligations = await CountAsync(db => db.Obligations.CountAsync(TestContext.Current.CancellationToken));
        var agreed = await CountAsync(db => db.AgreedPriceVersions.CountAsync(version => version.OrderId == order.Id, TestContext.Current.CancellationToken));
        var saved = await AuthClient.PostAsync(
            chooser,
            $"/api/calculation/orders/{order.Id}/results",
            new
            {
                expectedSequence = 0,
                expectedOrderVersion = order.Version,
                templateVersionId = published.VersionId,
                inputs = new[] { new { fieldId = widthId, value = "2" } },
                selections = new[] { new { fieldId = boughtId, sourceKind = "purchase", versionId = unitPrice.Current.Id, quantityUnitConfirmed = true, costBasisConfirmed = true, amount = "1" } },
            },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var savedJson = await saved.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(saved.StatusCode == HttpStatusCode.OK, savedJson);
        Assert.Contains("\"value\":\"24.250\"", savedJson, StringComparison.Ordinal);
        Assert.Equal(obligations, await CountAsync(db => db.Obligations.CountAsync(TestContext.Current.CancellationToken)));
        Assert.Equal(agreed, await CountAsync(db => db.AgreedPriceVersions.CountAsync(version => version.OrderId == order.Id, TestContext.Current.CancellationToken)));
        Assert.Equal("32", (await director.GetFromJsonAsync<PostedPurchase>($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))!.Payable.Amount);

        var reused = await PostStringAsync(seller, $"/api/calculation/orders/{order.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = new[] { new { fieldId = widthId, value = "2" } },
        });
        var reusedJson = await reused.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(reused.StatusCode == HttpStatusCode.OK, reusedJson);
        Assert.Contains("\"value\":\"24.250\"", reusedJson, StringComparison.Ordinal);
        Assert.DoesNotContain("12.125", reusedJson, StringComparison.Ordinal);
        Assert.DoesNotContain(unitPrice.Current.Id.ToString(), reusedJson, StringComparison.Ordinal);
        Assert.DoesNotContain(purchase.Id.ToString(), reusedJson, StringComparison.Ordinal);
        Assert.DoesNotContain("Price mill", reusedJson, StringComparison.Ordinal);
        Assert.DoesNotContain("mill-secret-paper", reusedJson, StringComparison.Ordinal);
        var copied = await PostStringAsync(seller, $"/api/calculation/orders/{other.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = new[] { new { fieldId = widthId, value = "2" } },
            selections = new[] { new { fieldId = boughtId, sourceKind = "purchase", versionId = unitPrice.Current.Id, quantityUnitConfirmed = true, costBasisConfirmed = true } },
        });
        Assert.Equal(HttpStatusCode.Forbidden, copied.StatusCode);
        var otherResponse = await PostStringAsync(seller, $"/api/calculation/orders/{other.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = new[] { new { fieldId = widthId, value = "2" } },
        });
        var otherJson = await otherResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(otherResponse.StatusCode == HttpStatusCode.OK, otherJson);
        Assert.Contains("\"state\":\"awaiting_price\"", otherJson, StringComparison.Ordinal);
        Assert.DoesNotContain("12.125", otherJson, StringComparison.Ordinal);

        var revisedPrice = await PostSupplierPriceAsync(director, purchase.Id, unitLine.Id, 1, "9.5", null);
        Assert.Equal(2, revisedPrice.Version);
        var versions = await chooser.GetStringAsync("/api/calculation/rate-options/purchase-prices?pageSize=50", TestContext.Current.CancellationToken);
        Assert.Contains("\"sequence\":1", versions, StringComparison.Ordinal);
        Assert.Contains("\"amount\":\"12.125\"", versions, StringComparison.Ordinal);
        Assert.Contains("\"sequence\":2", versions, StringComparison.Ordinal);
        Assert.Contains("\"amount\":\"9.5\"", versions, StringComparison.Ordinal);
        Assert.DoesNotContain("\"purchasedOn\"", versions, StringComparison.Ordinal);
        Assert.DoesNotContain("\"validFrom\"", versions, StringComparison.Ordinal);
        var historical = await ReadEvaluationAsync(chooser, $"/api/calculation/orders/{order.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = new[] { new { fieldId = widthId, value = "2" } },
            selections = new[] { new { fieldId = boughtId, sourceKind = "purchase", versionId = unitPrice.Current.Id, quantityUnitConfirmed = true, costBasisConfirmed = true } },
        });
        Assert.Equal("12.125", historical.Fields.Single(field => field.Key == "bought").Rate!.Amount);
        Assert.Equal("24.250", historical.Fields.Single(field => field.Key == "price").Value);
        var current = await ReadEvaluationAsync(chooser, $"/api/calculation/orders/{order.Id}/evaluations", new
        {
            templateVersionId = published.VersionId,
            inputs = new[] { new { fieldId = widthId, value = "2" } },
            selections = new[] { new { fieldId = boughtId, sourceKind = "purchase", versionId = revisedPrice.Current.Id, quantityUnitConfirmed = true, costBasisConfirmed = true } },
        });
        Assert.Equal("9.5", current.Fields.Single(field => field.Key == "bought").Rate!.Amount);
        await CorrectPurchaseAsync(director, purchase.Id);
        var stored = await chooser.GetStringAsync($"/api/calculation/orders/{order.Id}/results/1", TestContext.Current.CancellationToken);
        Assert.Contains("\"value\":\"24.250\"", stored, StringComparison.Ordinal);
        Assert.Contains("\"amount\":\"12.125\"", stored, StringComparison.Ordinal);
        Assert.DoesNotContain("\"amount\":\"9.5\"", stored, StringComparison.Ordinal);
        Assert.Equal("40", (await director.GetFromJsonAsync<PostedPurchase>($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))!.Payable.Amount);
        var sellerStored = await seller.GetStringAsync($"/api/calculation/orders/{order.Id}/results/1", TestContext.Current.CancellationToken);
        Assert.Contains("\"value\":\"24.250\"", sellerStored, StringComparison.Ordinal);
        Assert.DoesNotContain("12.125", sellerStored, StringComparison.Ordinal);
        Assert.DoesNotContain("9.5", sellerStored, StringComparison.Ordinal);
        Assert.DoesNotContain(unitPrice.Current.Id.ToString(), sellerStored, StringComparison.Ordinal);

        var revision = await ReviseAsync(director, draft.Id);
        var document = await director.GetFromJsonAsync<TemplateDocument>($"/api/calculation/templates/{draft.Id}", TestContext.Current.CancellationToken);
        var quoted = document!.Elements.Single(element => element.Key == "quoted");
        quoted.RateSourceKind = "internal_rate";
        var changed = await ReadDraftAsync(await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/calculation/templates/{draft.Id}/draft", new { name = document.Name, token = revision.Token, elements = document.Elements }));
        var republish = await AuthClient.PostAsync(director, $"/api/calculation/templates/{draft.Id}/publish", new { token = changed.Token });
        Assert.Contains("Director authorization", await republish.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        var live = await ReadCalculatorAsync(chooser, $"/api/calculation/order-types/{orderType.Id}/calculator");
        Assert.Equal("3.0", live.EngineVersion);
        Assert.Equal("purchase", live.Fields.Single(field => field.Key == "bought").RateSourceKind);
        Assert.Equal("supplier_quotation", live.Fields.Single(field => field.Key == "quoted").RateSourceKind);
        Assert.Equal(3, live.EngineMajor);
        Assert.Equal(0, live.EngineMinor);
    }

    private static string FieldId(Draft template, string key) => template.Elements.Single(element => element.Key == key).FieldId!;

    private static async Task<PostedPurchase> PostPurchaseAsync(HttpClient client, Guid supplierId)
    {
        var response = await AuthClient.PostAsync(client, "/api/purchasing/purchases", new
        {
            supplierId,
            purchasedOn = "2026-10-15",
            taxState = "unconfirmed",
            recoverableAmount = (string?)null,
            idempotencyKey = Guid.NewGuid(),
            lines = new object[]
            {
                new { specifications = "mill-secret-paper", quantityUnit = "sheet", priceBasis = "per sheet", quantity = "1", unitPrice = "12.125", lineTotal = "12", confirmDiscrepancy = true, discrepancyReason = "The supplier line total is not the unit price." },
                new { specifications = "board", quantityUnit = "sheet", priceBasis = "per sheet", quantity = "1", unitPrice = "20", lineTotal = "20", confirmDiscrepancy = false, discrepancyReason = (string?)null },
            },
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<PostedPurchase>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<PostedPrice> PostSupplierPriceAsync(HttpClient client, Guid purchaseId, Guid lineId, int expectedVersion, string amount, string? batch)
    {
        var response = await AuthClient.PostAsync(client, "/api/purchasing/purchase-prices", new
        {
            purchaseId,
            purchaseLineId = lineId,
            expectedVersion,
            amount,
            currency = "AMD",
            priceBasis = "per sheet",
            quantityUnit = "sheet",
            quotedBatchQuantity = batch,
            quantityFrom = (string?)null,
            quantityTo = (string?)null,
            taxTreatment = "excluded",
            idempotencyKey = Guid.NewGuid(),
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<PostedPrice>(TestContext.Current.CancellationToken))!;
    }

    private static async Task CorrectPurchaseAsync(HttpClient client, Guid purchaseId)
    {
        var response = await AuthClient.PostAsync(client, $"/api/purchasing/purchases/{purchaseId}/corrections", new
        {
            supplierTotal = "40",
            taxState = "unconfirmed",
            recoverableAmount = (string?)null,
            reason = "The supplier sent a later total.",
            expectedSequence = 0,
            idempotencyKey = Guid.NewGuid(),
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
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

    private static async Task<Draft> PublishCalculatorAsync(HttpClient client)
    {
        var response = await AuthClient.PostAsync(client, "/api/calculation/templates", new
        {
            name = "Order sheet",
            elements = new object[]
            {
                new { key = "width", label = "Width", role = "input", kind = "number", inputDecimalPlaces = 8, sortOrder = 0 },
                new { key = "height", label = "Height", role = "input", kind = "number", inputDecimalPlaces = 8, defaultValue = "4", sortOrder = 1 },
                new { key = "ink", label = "Ink cost", role = "constant", kind = "number", unit = "AMD", constantValue = "8.125", sensitivityClass = "estimated_cost", sortOrder = 2 },
                new { key = "sheet", label = "Sheet rate", role = "rate_value", kind = "number", unit = "AMD", pinnedValue = "424242.125", rateSourceKind = "supplier_quotation", rateBasis = "unit", sortOrder = 3 },
                new { key = "batch", label = "Batch rate", role = "rate_value", kind = "number", unit = "AMD", rateSourceKind = "supplier_quotation", rateBasis = "batch", sortOrder = 4 },
                new { key = "labor", label = "Labor rate", role = "rate_value", kind = "number", unit = "AMD", rateSourceKind = "internal_rate", rateBasis = "unit", sortOrder = 5 },
                new { key = "press", label = "Press batch", role = "rate_value", kind = "number", unit = "AMD", rateSourceKind = "internal_rate", rateBasis = "batch", sortOrder = 8 },
                new { key = "price", label = "Selling price", role = "calculated", kind = "number", unit = "AMD", formula = "width * sheet", sensitivityClass = "selling_price", sortOrder = 6 },
                new { key = "ratio", label = "Ratio", role = "calculated", kind = "number", formula = "width / height", sortOrder = 7 },
            },
        });
        return await ReadDraftAsync(response);
    }

    private static async Task<Draft> ReleaseAsync(HttpClient client, Draft template, string key)
    {
        var fieldId = template.Elements.Single(element => element.Key == key).FieldId;
        return await ReadDraftAsync(await AuthClient.PostAsync(client, $"/api/calculation/templates/{template.Id}/releases", new { token = template.Token, fieldId }));
    }

    private static async Task<Draft> PublishAsync(HttpClient client, Draft template) =>
        await ReadDraftAsync(await AuthClient.PostAsync(client, $"/api/calculation/templates/{template.Id}/publish", new { token = template.Token }));

    private static async Task<Draft> ReviseAsync(HttpClient client, Guid templateId) =>
        await ReadDraftAsync(await AuthClient.PostAsync(client, $"/api/calculation/templates/{templateId}/revisions", new { }));

    private static async Task<Draft> ReadDraftAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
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
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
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

    private static async Task<OrderRow> GetOrderAsync(HttpClient client, Guid orderId) =>
        (await client.GetFromJsonAsync<OrderRow>($"/api/work/orders/{orderId}", TestContext.Current.CancellationToken))!;

    private static async Task<OrderRow> AgreeAsync(HttpClient client, Guid orderId, int expectedOrderVersion, decimal amount)
    {
        var response = await AuthClient.PostAsync(
            client,
            $"/api/work/orders/{orderId}/agreed-price",
            new { expectedSequence = 0, expectedOrderVersion, amount, currency = AgreedPriceRules.Amd, taxTreatment = AgreedPriceRules.IncludesTax, reason = (string?)null },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<OrderRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<CategoryRow> CreateCategoryAsync(HttpClient client, string name, string kind)
    {
        var response = await AuthClient.PostAsync(client, "/api/catalog/categories", new { name, kind });
        var categories = await response.Content.ReadFromJsonAsync<CategoryRow[]>(TestContext.Current.CancellationToken);
        return categories!.Single(category => category.Name == name);
    }

    private static async Task<ItemRow> CreateItemAsync(HttpClient client, string name, Guid categoryId)
    {
        var response = await AuthClient.PostAsync(client, "/api/catalog/items", new { name, categoryId, values = Array.Empty<object>() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<ItemRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<QuotationRow> CreateQuotationAsync(
        HttpClient client,
        Guid supplierId,
        Guid? itemId,
        string amount,
        string currency,
        string taxTreatment,
        string? batch,
        string basis,
        string? quantityFrom,
        string? quantityTo,
        string? validFrom,
        string? validTo,
        string? specifications = null)
    {
        var response = await AuthClient.PostAsync(client, "/api/purchasing/quotations", new
        {
            supplierId,
            itemId,
            specifications = specifications ?? "Offset sheets",
            source = "quotation",
            priceBasis = basis,
            quotedBatchQuantity = batch,
            quantityFrom,
            quantityTo,
            amount,
            currency,
            taxTreatment,
            quotedOn = "2026-10-01",
            validFrom,
            validTo,
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<QuotationRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<QuotationRow> ReviseQuotationAsync(HttpClient client, Guid id, int expectedVersion, string amount, string currency, string tax, string? batch, string basis)
    {
        var response = await AuthClient.PostAsync(client, $"/api/purchasing/quotations/{id}/revisions", new
        {
            expectedVersion,
            specifications = "Offset sheets",
            source = "quotation",
            priceBasis = basis,
            quotedBatchQuantity = batch,
            amount,
            currency,
            taxTreatment = tax,
            quotedOn = "2026-10-12",
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<QuotationRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<RateRow> CreateRateAsync(HttpClient client, string kind, string name, string amount, string currency, string basis)
    {
        var response = await AuthClient.PostAsync(client, "/api/purchasing/internal-rates", new
        {
            kind,
            name,
            priceBasis = basis,
            amount,
            currency,
            recordedOn = "2026-10-01",
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<RateRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<RateRow> ReviseRateAsync(HttpClient client, Guid id, int expectedVersion, string name, string amount, string currency, string basis)
    {
        var response = await AuthClient.PostAsync(client, $"/api/purchasing/internal-rates/{id}/revisions", new
        {
            expectedVersion,
            name,
            priceBasis = basis,
            amount,
            currency,
            recordedOn = "2026-10-12",
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<RateRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<CalculatorBody> ReadCalculatorAsync(HttpClient client, string path)
    {
        var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<CalculatorBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<EvaluationBody> ReadEvaluationAsync(HttpClient client, string path, object body)
    {
        var response = await PostStringAsync(client, path, body);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return JsonSerializer.Deserialize<EvaluationBody>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private static Task<HttpResponseMessage> PostStringAsync(HttpClient client, string path, object body) =>
        AuthClient.PostAsync(client, path, body);

    private sealed class Draft
    {
        public Guid Id { get; set; }

        public Guid VersionId { get; set; }

        public int? Token { get; set; }

        public Element[] Elements { get; set; } = [];

        public string WidthId => Elements.Single(element => element.Key == "width").FieldId!;

        public string HeightId => Elements.Single(element => element.Key == "height").FieldId!;

        public string InkId => Elements.Single(element => element.Key == "ink").FieldId!;

        public string SheetId => Elements.Single(element => element.Key == "sheet").FieldId!;

        public string BatchId => Elements.Single(element => element.Key == "batch").FieldId!;

        public string LaborId => Elements.Single(element => element.Key == "labor").FieldId!;

        public string PressId => Elements.Single(element => element.Key == "press").FieldId!;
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

    private sealed record ItemRow(Guid Id);

    private sealed record CategoryRow(Guid Id, string Name);

    private sealed class OrderRow
    {
        public Guid Id { get; set; }

        public int Version { get; set; }

        public PriceRow? AgreedPrice { get; set; }
    }

    private sealed class PriceRow
    {
        public decimal Amount { get; set; }
    }

    private sealed record QuotationVersion(Guid Id, int Sequence, string Amount);

    private sealed record QuotationRow(Guid Id, int Version, QuotationVersion Current);

    private sealed record VersionPage(QuotationVersion[] Items);

    private sealed record RateVersion(Guid Id, int Sequence, string Amount);

    private sealed record RateVersionPage(RateVersion[] Items);

    private sealed record RateCurrent(string Amount);

    private sealed record RateRow(Guid Id, int Version, RateCurrent Current);

    private sealed record CalculatorBody(Guid? OrderId, Guid OrderTypeId, Guid TemplateVersionId, string EngineVersion, RuntimeField[] Fields, int EngineMajor = 0, int EngineMinor = 0);

    private sealed class PurchaseOptionPage
    {
        public PurchaseOptionItem[] Items { get; set; } = [];
    }

    private sealed class PurchaseOptionItem
    {
        public Guid VersionId { get; set; }
    }

    private sealed class PostedPurchase
    {
        public Guid Id { get; set; }

        public PostedLine[] Lines { get; set; } = [];

        public PostedPayable Payable { get; set; } = new();
    }

    private sealed class PostedLine
    {
        public Guid Id { get; set; }
    }

    private sealed class PostedPayable
    {
        public string Amount { get; set; } = "";
    }

    private sealed class PostedPrice
    {
        public int Version { get; set; }

        public PostedPriceVersion Current { get; set; } = new();
    }

    private sealed class PostedPriceVersion
    {
        public Guid Id { get; set; }
    }

    private sealed class TemplateDocument
    {
        public string Name { get; set; } = "";

        public TemplateElementBody[] Elements { get; set; } = [];
    }

    private sealed class TemplateElementBody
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

        public Guid? CatalogFieldId { get; set; }

        public Guid? CatalogVersionId { get; set; }

        public bool BindingReviewed { get; set; }

        public string? RateSourceKind { get; set; }

        public string? RateBasis { get; set; }

        public string? ParentFieldId { get; set; }

        public int SortOrder { get; set; }
    }

    private sealed record RuntimeField(string? Key, string Role, string? RateSourceKind, string? RateBasis);

    private sealed record EvaluationBody(bool OrderCalculation, Guid? OrderId, Guid TemplateVersionId, RuntimeState[] Fields);

    private sealed record RuntimeState(string? Key, string State, string? Value, string? Code, string? Message, string? Provenance, RateFact? Rate);

    private sealed record RateFact(
        Guid VersionId,
        int Sequence,
        string Amount,
        string Currency,
        string PriceBasis,
        string? QuotedBatchQuantity,
        string? TaxTreatment,
        string? ValidFrom,
        string? ValidTo,
        bool QuantityUnitConfirmed,
        bool CostBasisConfirmed);

    private sealed class QuotationOption
    {
        public Guid QuotationId { get; set; }

        public Guid VersionId { get; set; }

        public int Sequence { get; set; }

        public string Amount { get; set; } = "";

        public string TaxTreatment { get; set; } = "";

        public string? QuantityFrom { get; set; }

        public string? QuantityTo { get; set; }

        public string? ValidFrom { get; set; }

        public string? ValidTo { get; set; }

        public decimal AmountDecimal => decimal.Parse(Amount, CultureInfo.InvariantCulture);
    }

    private sealed record QuotationPage(QuotationOption[] Items, int Total);

    private sealed record RateOption(Guid VersionId, int Sequence, string Kind, string Amount);

    private sealed record RatePage(RateOption[] Items, int Total);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private async Task AssertServiceDeniesSupplierPricesAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var calculation = scope.ServiceProvider.GetRequiredService<IOrderCalculation>();
        var calculatorOnly = new Caller(Guid.NewGuid(), "calculator", new HashSet<string> { PermissionCatalog.UseCalculator.Code });
        var pricesOnly = new Caller(Guid.NewGuid(), "prices", new HashSet<string> { PermissionCatalog.ViewSupplierPricesCode });
        var deniedQuotations = await Assert.ThrowsAsync<RequestException>(() => calculation.ListQuotationVersionsAsync(calculatorOnly, "marker", 1, 50, TestContext.Current.CancellationToken));
        var deniedRates = await Assert.ThrowsAsync<RequestException>(() => calculation.ListInternalRateVersionsAsync(pricesOnly, "Press", 1, 50, TestContext.Current.CancellationToken));
        var deniedPurchases = await Assert.ThrowsAsync<RequestException>(() => calculation.ListPurchasePriceVersionsAsync(calculatorOnly, "mill", 1, 50, TestContext.Current.CancellationToken));
        Assert.Equal(403, deniedQuotations.StatusCode);
        Assert.Equal(ErrorCodes.Forbidden, deniedQuotations.Code);
        Assert.Equal(403, deniedRates.StatusCode);
        Assert.Equal(ErrorCodes.Forbidden, deniedRates.Code);
        Assert.Equal(403, deniedPurchases.StatusCode);
        Assert.Equal(ErrorCodes.Forbidden, deniedPurchases.Code);
    }

    private static async Task<IdentifiedQuotationPage> ReadQuotationsAsync(HttpClient client, string? search, int page = 1)
    {
        var response = await client.GetAsync(RateQuery("quotations", search, page), TestContext.Current.CancellationToken);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        var body = JsonSerializer.Deserialize<IdentifiedQuotationPage>(json, JsonOptions)!;
        body.Json = json;
        return body;
    }

    private static async Task<NamedRatePage> ReadRatesAsync(HttpClient client, string? search, int page = 1)
    {
        var response = await client.GetAsync(RateQuery("internal-rates", search, page), TestContext.Current.CancellationToken);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return JsonSerializer.Deserialize<NamedRatePage>(json, JsonOptions)!;
    }

    private static string RateQuery(string path, string? search, int page) =>
        search is null
            ? $"/api/calculation/rate-options/{path}?page={page}&pageSize=50"
            : $"/api/calculation/rate-options/{path}?search={Uri.EscapeDataString(search)}&page={page}&pageSize=50";

    private static void AssertBoundedQuotationSql(IReadOnlyList<string> commands)
    {
        AssertBoundedVersionSql(commands, "supplier_quotation_versions");
        var itemCommands = commands.Where(command => command.Contains("catalog_items", StringComparison.OrdinalIgnoreCase)).ToArray();
        Assert.NotEmpty(itemCommands);
        Assert.All(itemCommands, command => Assert.True(IsBounded(command), command));
        Assert.DoesNotContain(commands, command => command.Contains("field_values", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(commands, command => command.Contains("contacts", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(commands, command => command.Contains("phone", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(commands, command => command.Contains("email", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(commands, command => command.Contains("stage", StringComparison.OrdinalIgnoreCase));
    }

    private static void AssertBoundedRateSql(IReadOnlyList<string> commands)
    {
        AssertBoundedVersionSql(commands, "internal_rate_versions");
        Assert.DoesNotContain(commands, command => command.Contains("catalog_items", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(commands, command => command.Contains("field_values", StringComparison.OrdinalIgnoreCase));
    }

    private static void AssertBoundedVersionSql(IReadOnlyList<string> commands, string versionTable)
    {
        var versionCommands = commands.Where(command => command.Contains(versionTable, StringComparison.OrdinalIgnoreCase)).ToArray();
        Assert.NotEmpty(versionCommands);
        Assert.All(versionCommands, command => Assert.True(IsBounded(command), command));
        Assert.Contains(versionCommands, command => command.Contains("count(", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(versionCommands, command =>
            command.Contains("ILIKE", StringComparison.OrdinalIgnoreCase)
            && (command.Contains("LIMIT", StringComparison.OrdinalIgnoreCase) || command.Contains("FETCH", StringComparison.OrdinalIgnoreCase)));
    }

    private static bool IsBounded(string command) =>
        command.Contains("LIMIT", StringComparison.OrdinalIgnoreCase)
        || command.Contains("FETCH", StringComparison.OrdinalIgnoreCase)
        || command.Contains("count(", StringComparison.OrdinalIgnoreCase);

    private static async Task<SupplierDetail> CreateSupplierAsync(HttpClient client, string name, string? phone, string? email, string stage)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/companies",
            new { name, phone, email, isClient = false, isSupplier = true, stage, isActive = true },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return JsonSerializer.Deserialize<SupplierDetail>(json, JsonOptions)!;
    }

    private static async Task DeactivateSupplierAsync(HttpClient client, SupplierDetail company, string? phone, string? email)
    {
        var response = await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/partners/companies/{company.Id}", new
        {
            name = company.Name,
            phone,
            email,
            isClient = false,
            isSupplier = true,
            stage = "established",
            isActive = false,
            version = company.Version,
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
    }

    private static async Task<CategoryDetail> CreateTextCategoryAsync(HttpClient client, string name)
    {
        var created = await AuthClient.PostAsync(client, "/api/catalog/categories", new { name, kind = "material" });
        var createdJson = await created.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(created.StatusCode == HttpStatusCode.OK, createdJson);
        var category = JsonSerializer.Deserialize<CategoryDetail[]>(createdJson, JsonOptions)!.Single(item => item.Name == name);
        var response = await AuthClient.PostAsync(client, $"/api/catalog/categories/{category.Id}/fields", new
        {
            expectedVersion = category.Version,
            label = "Weight",
            fieldType = "text",
            unit = (string?)null,
            isRequired = false,
            newVersion = false,
            defaultText = (string?)null,
            choices = Array.Empty<object>(),
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return JsonSerializer.Deserialize<CategoryDetail[]>(json, JsonOptions)!.Single(item => item.Id == category.Id);
    }

    private static async Task<ItemRow> CreateValuedItemAsync(HttpClient client, string name, Guid categoryId, Guid fieldId, Guid versionId, string text)
    {
        var response = await AuthClient.PostAsync(client, "/api/catalog/items", new
        {
            name,
            categoryId,
            values = new[] { new { fieldId, versionId, text } },
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return JsonSerializer.Deserialize<ItemRow>(json, JsonOptions)!;
    }

    private sealed class IdentifiedQuotationPage
    {
        public IdentifiedQuotation[] Items { get; set; } = [];

        public int Total { get; set; }

        public string Json { get; set; } = "";
    }

    private sealed class IdentifiedQuotation
    {
        public Guid QuotationId { get; set; }

        public Guid VersionId { get; set; }

        public int Sequence { get; set; }

        public bool IsCurrent { get; set; }

        public Guid SupplierId { get; set; }

        public string SupplierName { get; set; } = "";

        public bool SupplierActive { get; set; }

        public Guid? ItemId { get; set; }

        public string? ItemName { get; set; }

        public string Amount { get; set; } = "";

        public string Currency { get; set; } = "";

        public string PriceBasis { get; set; } = "";

        public string TaxTreatment { get; set; } = "";
    }

    private sealed class NamedRatePage
    {
        public NamedRate[] Items { get; set; } = [];

        public int Total { get; set; }
    }

    private sealed class NamedRate
    {
        public Guid RateId { get; set; }

        public Guid VersionId { get; set; }

        public int Sequence { get; set; }

        public bool IsCurrent { get; set; }

        public string Name { get; set; } = "";

        public string Amount { get; set; } = "";
    }

    private sealed record SupplierDetail(Guid Id, string Name, int Version);

    private sealed record CategoryDetail(Guid Id, string Name, int Version, FieldDetail[] Fields);

    private sealed record FieldDetail(Guid Id, FieldVersionDetail[] Versions);

    private sealed record FieldVersionDetail(Guid Id);

    private sealed class CommandCapture : IObserver<DiagnosticListener>, IDisposable
    {
        private readonly List<IDisposable> subscriptions = [];

        public CommandCapture()
        {
            subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(this));
        }

        public List<string> Commands { get; } = [];

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }

        public void OnNext(DiagnosticListener value)
        {
            if (value.Name == "Microsoft.EntityFrameworkCore")
            {
                subscriptions.Add(value.Subscribe(new CommandObserver(Commands)));
            }
        }

        public void Dispose()
        {
            foreach (var subscription in subscriptions)
            {
                subscription.Dispose();
            }
        }

        private sealed class CommandObserver(List<string> commands) : IObserver<KeyValuePair<string, object?>>
        {
            public void OnCompleted()
            {
            }

            public void OnError(Exception error)
            {
            }

            public void OnNext(KeyValuePair<string, object?> value)
            {
                if (value.Value is CommandExecutedEventData data)
                {
                    commands.Add(data.Command.CommandText);
                }
            }
        }
    }
}
