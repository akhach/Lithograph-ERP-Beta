using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class PurchaseSupplierPriceTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";

    private const string ClerkPassword = "Test-Clerk-1";

    [Fact]
    public async Task PurchasePrice_KeepsTheSubmittedAmountAndLeavesThePurchaseUntouched()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "Price mill");
        var quotation = await CreateQuotationAsync(director, company.Id);
        var disguised = await AuthClient.PostAsync(director, "/api/purchasing/quotations", QuotationBody(company.Id, "purchase", "9"));
        Assert.Contains("not available yet", (await AuthClient.AssertErrorAsync(disguised, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["source"][0], StringComparison.Ordinal);

        var purchase = await CreatePurchaseAsync(director, company.Id);
        var line = purchase.Lines.Single();
        Assert.Equal("1.234567", line.UnitPrice);
        Assert.Equal("3", line.LineTotal);
        await SaveAllocationAsync(director, purchase.Id);

        var fraction = await PostPriceAsync(director, purchase.Id, line.Id, 0, Guid.NewGuid(), "1.2345678", "AMD", "unknown", null);
        Assert.Contains("6 decimal", (await AuthClient.AssertErrorAsync(fraction, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["amount"][0], StringComparison.Ordinal);
        Assert.DoesNotContain("whole AMD", (await fraction.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)), StringComparison.Ordinal);
        var otherCurrency = await PostPriceAsync(director, purchase.Id, line.Id, 0, Guid.NewGuid(), "100000.5", "USD", "unknown", "4");
        Assert.Contains(PurchasePriceRules.CurrencyMessage, (await AuthClient.AssertErrorAsync(otherCurrency, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["currency"][0], StringComparison.Ordinal);

        var saved = await SavePriceAsync(director, purchase.Id, line.Id, 0, "100000.5", "unknown", "4", "10", "20");
        Assert.Equal(purchase.Id, saved.PurchaseId);
        Assert.Equal(line.Id, saved.PurchaseLineId);
        Assert.Equal(PurchasePriceRules.Source, saved.Current.SourceKind);
        Assert.Equal("100000.5", saved.Current.Amount);
        Assert.Equal("AMD", saved.Current.Currency);
        Assert.Equal("per sheet", saved.Current.PriceBasis);
        Assert.Equal("sheet", saved.Current.QuantityUnit);
        Assert.Equal("4", saved.Current.QuotedBatchQuantity);
        Assert.Equal("10", saved.Current.QuantityFrom);
        Assert.Equal("20", saved.Current.QuantityTo);
        Assert.Equal(PurchasingRules.Unknown, saved.Current.TaxTreatment);
        Assert.Equal(line.Quantity, saved.Current.SourceQuantity);
        Assert.Equal(line.QuantityUnit, saved.Current.SourceQuantityUnit);
        Assert.Equal(line.PriceBasis, saved.Current.SourcePriceBasis);
        Assert.Equal(line.UnitPrice, saved.Current.SourceUnitPrice);
        Assert.Equal(line.LineTotal, saved.Current.SourceLineTotal);
        Assert.NotEqual(saved.Current.Amount, saved.Current.SourceUnitPrice);
        Assert.NotEqual("25000.125", saved.Current.Amount);
        Assert.False(saved.Current.PurchaseHadCorrection);
        Assert.Equal(new DateOnly(2026, 10, 15), saved.Current.PurchasedOn);

        var listed = (await director.GetFromJsonAsync<PricePage>("/api/purchasing/purchase-prices?pageSize=50", TestContext.Current.CancellationToken))!;
        Assert.Equal(PurchasePriceRules.Source, listed.Items.Single().SourceKind);
        Assert.Equal("100000.5", listed.Items.Single().Amount);
        var quotations = await director.GetStringAsync("/api/purchasing/quotations?pageSize=50", TestContext.Current.CancellationToken);
        Assert.Contains("\"source\":\"quotation\"", quotations, StringComparison.Ordinal);
        Assert.DoesNotContain("100000.5", quotations, StringComparison.Ordinal);
        var rateOptions = await director.GetStringAsync("/api/calculation/rate-options/quotations?pageSize=50", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("100000.5", rateOptions, StringComparison.Ordinal);
        Assert.Contains("\"amount\":\"9\"", rateOptions, StringComparison.Ordinal);
        var internalOptions = await director.GetStringAsync("/api/calculation/rate-options/internal-rates?pageSize=50", TestContext.Current.CancellationToken);
        Assert.Contains("\"total\":0", internalOptions, StringComparison.Ordinal);

        var afterSave = (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))!;
        Assert.Equal("3", afterSave.SupplierTotal);
        Assert.Equal(PurchaseRules.Unconfirmed, afterSave.TaxState);
        Assert.Null(afterSave.RecoverableAmount);
        Assert.Equal("3", afterSave.ActualCost);
        Assert.Equal("1", afterSave.AllocatedAmount);
        Assert.Equal("3", afterSave.Payable.Amount);
        Assert.Equal("1.234567", afterSave.Lines.Single().UnitPrice);
        Assert.Equal("3", afterSave.Lines.Single().LineTotal);
        Assert.Equal(1, await CountAsync("purchasing.purchase_supplier_price_versions"));
        Assert.Equal(1, await CountAsync("purchasing.purchases"));
        Assert.Equal(1, await CountAsync("purchasing.purchase_lines"));
        Assert.Equal(0, await CountAsync("purchasing.purchase_corrections"));
        Assert.Equal(1, await CountAsync("finance.obligations"));
        Assert.Equal(1, await CountAsync("finance.obligation_adjustments"));
        Assert.Equal(1, await CountAsync("purchasing.cost_allocation_revisions"));
        Assert.Equal(1, await CountAsync("purchasing.supplier_quotation_versions"));
        Assert.Equal(0, await CountAsync("calculation.results"));
        Assert.Equal(0, await CountAsync("work.agreed_price_versions"));
        var quotationAfter = (await director.GetFromJsonAsync<QuotationDetail>($"/api/purchasing/quotations/{quotation.Id}", TestContext.Current.CancellationToken))!;
        Assert.Equal(1, quotationAfter.Version);
        Assert.Equal("quotation", quotationAfter.Current.Source);
        Assert.Equal("9", quotationAfter.Current.Amount);

        var corrected = await CorrectAsync(director, purchase.Id, 0, "5", PurchaseRules.Confirmed, "1", "Confirm tax without rewriting the supplier price.");
        Assert.Equal("5", corrected.SupplierTotal);
        Assert.Equal("1", corrected.RecoverableAmount);
        Assert.Equal("4", corrected.ActualCost);
        Assert.Equal("5", corrected.Payable.Amount);
        Assert.Equal("1", corrected.AllocatedAmount);
        Assert.Equal("1.234567", corrected.Lines.Single().UnitPrice);
        var unchangedPrice = (await director.GetFromJsonAsync<PriceDetail>($"/api/purchasing/purchase-prices/{saved.Id}", TestContext.Current.CancellationToken))!;
        Assert.Equal(1, unchangedPrice.Version);
        Assert.Equal("100000.5", unchangedPrice.Current.Amount);
        Assert.Equal(PurchasingRules.Unknown, unchangedPrice.Current.TaxTreatment);
        Assert.False(unchangedPrice.Current.PurchaseHadCorrection);
        Assert.Equal("1.234567", unchangedPrice.Current.SourceUnitPrice);

        var revised = await SavePriceAsync(director, purchase.Id, line.Id, 1, "8.25", PurchasingRules.Excluded, null, null, null, savedKey: null);
        Assert.Equal(saved.Id, revised.Id);
        Assert.Equal(2, revised.Version);
        Assert.Equal("8.25", revised.Current.Amount);
        Assert.Equal(PurchasingRules.Excluded, revised.Current.TaxTreatment);
        Assert.True(revised.Current.PurchaseHadCorrection);
        Assert.Equal("1.234567", revised.Current.SourceUnitPrice);
        Assert.Equal("3", revised.Current.SourceLineTotal);
        var history = (await director.GetFromJsonAsync<PriceVersionPage>($"/api/purchasing/purchase-prices/{saved.Id}/versions?pageSize=50", TestContext.Current.CancellationToken))!;
        Assert.Equal(2, history.Total);
        Assert.Contains(history.Items, item => item.Sequence == 1 && !item.IsCurrent && item.Amount == "100000.5" && item.SourceKind == PurchasePriceRules.Source && !item.PurchaseHadCorrection);
        Assert.Contains(history.Items, item => item.Sequence == 2 && item.IsCurrent && item.Amount == "8.25");
        var afterRevision = (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))!;
        Assert.Equal("5", afterRevision.SupplierTotal);
        Assert.Equal("5", afterRevision.Payable.Amount);
        Assert.Equal("1", afterRevision.AllocatedAmount);
        Assert.Equal(2, await CountAsync("finance.obligation_adjustments"));
        Assert.Equal(2, await CountAsync("purchasing.purchase_supplier_price_versions"));
        Assert.Equal(1, await CountAsync("purchasing.supplier_quotation_versions"));
        Assert.Equal(0, await CountAsync("calculation.results"));
    }

    [Fact]
    public async Task PurchasePrice_ReplaysTheOriginalKeyAndRejectsAChangedPayload()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var second = await SignedInAsync("director");
        var company = await CreateCompanyAsync(director, "Retry mill");
        var purchase = await CreatePurchaseAsync(director, company.Id, "1", "100", "100", false, null);
        var lineId = purchase.Lines.Single().Id;
        var key = Guid.NewGuid();
        fixture.Factory.PurchasePriceFault.AfterPrice = 1;
        var failed = await PostPriceAsync(director, purchase.Id, lineId, 0, key, "12.5", "AMD", PurchasingRules.Included, null);
        await AuthClient.AssertErrorAsync(failed, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        fixture.Factory.PurchasePriceFault.Clear();
        Assert.Equal(0, await CountAsync("purchasing.purchase_supplier_prices"));
        Assert.Equal("100", (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))!.SupplierTotal);

        var saved = await SavePriceAsync(director, purchase.Id, lineId, 0, "12.5", PurchasingRules.Included, null, null, null, key);
        var replay = await SavePriceAsync(director, purchase.Id, lineId, 0, "12.5", PurchasingRules.Included, null, null, null, key);
        Assert.Equal(saved.Id, replay.Id);
        Assert.Equal("12.5", replay.Current.Amount);
        Assert.Equal(1, await CountAsync("purchasing.purchase_supplier_price_versions"));
        var changed = await PostPriceAsync(director, purchase.Id, lineId, 0, key, "13.5", "AMD", PurchasingRules.Included, null);
        await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        Assert.Equal("12.5", (await director.GetFromJsonAsync<PriceDetail>($"/api/purchasing/purchase-prices/{saved.Id}", TestContext.Current.CancellationToken))!.Current.Amount);

        var recovered = (await director.GetFromJsonAsync<PriceDetail>($"/api/purchasing/purchase-prices/recoveries/{key}", TestContext.Current.CancellationToken))!;
        Assert.Equal(saved.Id, recovered.Id);
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var idempotency = await db.IdempotencyRecords.SingleAsync(
                row => row.CommandType == PurchasePriceRules.SaveCommand && row.IdempotencyKey == key,
                TestContext.Current.CancellationToken);
            Assert.Equal("financial", idempotency.CommandClass);
            Assert.Null(idempotency.ExpiresAt);
            Assert.Equal(PurchasePriceRules.Resource, idempotency.ResourceType);
            var version = await db.PurchaseSupplierPriceVersions.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Equal(12.5m, version.Amount);
            Assert.Equal(key, version.IdempotencyKey);
        }

        var missing = await director.GetAsync($"/api/purchasing/purchase-prices/recoveries/{Guid.NewGuid()}", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(missing, HttpStatusCode.NotFound, ErrorCodes.NotFound);

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Factory.PurchasePriceFault.ArmLock(entered, release.Task);
        var overlapKey = Guid.NewGuid();
        try
        {
            var first = PostPriceAsync(director, purchase.Id, lineId, 1, overlapKey, "15.5", "AMD", PurchasingRules.Excluded, null);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            var waiting = await PostPriceAsync(second, purchase.Id, lineId, 1, overlapKey, "15.5", "AMD", PurchasingRules.Excluded, null);
            await AuthClient.AssertErrorAsync(waiting, HttpStatusCode.Conflict, ErrorCodes.IdempotencyInProgress);
            release.TrySetResult();
            var committed = await ReadPriceAsync(first);
            Assert.Equal(committed.Id, (await director.GetFromJsonAsync<PriceDetail>($"/api/purchasing/purchase-prices/recoveries/{overlapKey}", TestContext.Current.CancellationToken))!.Id);
            Assert.Equal("12.5", (await director.GetFromJsonAsync<PriceVersionPage>($"/api/purchasing/purchase-prices/{saved.Id}/versions?pageSize=50", TestContext.Current.CancellationToken))!.Items.Single(item => item.Sequence == 1).Amount);
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.PurchasePriceFault.Clear();
        }

        var stale = await PostPriceAsync(second, purchase.Id, lineId, 1, Guid.NewGuid(), "16", "AMD", PurchasingRules.Excluded, null);
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        Assert.Equal(2, await CountAsync("purchasing.purchase_supplier_price_versions"));
        Assert.Equal("100", (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))!.Payable.Amount);
    }

    [Fact]
    public async Task PurchasePrice_RequiresSupplierPriceManagementAndPurchaseAccess()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "Permission mill");
        var purchase = await CreatePurchaseAsync(director, company.Id, "1", "100", "100", false, null);
        var lineId = purchase.Lines.Single().Id;
        var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
        Guid IdOf(string code) => permissions.Single(permission => permission.Code == code).Id;
        var record = IdOf(PermissionCatalog.RecordPurchasesCode);
        var allocate = IdOf(PermissionCatalog.AllocatePurchaseCostsCode);
        var viewCost = IdOf(PermissionCatalog.ViewActualCostCode);
        var manage = IdOf(PermissionCatalog.ManageSupplierPricesCode);
        var viewPrices = IdOf(PermissionCatalog.ViewSupplierPricesCode);

        await CreateUserAsync(director, "recorder", await CreateRoleAsync(director, "Recorder only", [record]));
        await CreateUserAsync(director, "allocator", await CreateRoleAsync(director, "Allocator only", [allocate]));
        await CreateUserAsync(director, "costviewer", await CreateRoleAsync(director, "Cost viewer", [viewCost]));
        await CreateUserAsync(director, "pricemanager", await CreateRoleAsync(director, "Price manager", [manage]));
        await CreateUserAsync(director, "priceviewer", await CreateRoleAsync(director, "Price viewer", [viewPrices]));
        await CreateUserAsync(director, "buyer", await CreateRoleAsync(director, "Buyer", [record, manage]));
        await CreateUserAsync(director, "bothcosts", await CreateRoleAsync(director, "Record and allocate", [record, allocate]));

        using var recorder = await SignedInAsync("recorder");
        using var allocator = await SignedInAsync("allocator");
        using var costViewer = await SignedInAsync("costviewer");
        using var manager = await SignedInAsync("pricemanager");
        using var priceViewer = await SignedInAsync("priceviewer");
        using var buyer = await SignedInAsync("buyer");
        using var both = await SignedInAsync("bothcosts");

        foreach (var client in new[] { recorder, allocator, costViewer, manager, priceViewer, both })
        {
            var denied = await PostPriceAsync(client, purchase.Id, lineId, 0, Guid.NewGuid(), "12.5", "AMD", PurchasingRules.Included, null);
            Assert.Contains("supplier-price management", (await AuthClient.AssertErrorAsync(denied, HttpStatusCode.Forbidden, ErrorCodes.Forbidden)).Message, StringComparison.Ordinal);
        }

        var saved = await SavePriceAsync(buyer, purchase.Id, lineId, 0, "12.5", PurchasingRules.Included, null, null, null);
        Assert.Equal(PurchasePriceRules.Source, saved.Current.SourceKind);
        var visible = (await priceViewer.GetFromJsonAsync<PriceDetail>($"/api/purchasing/purchase-prices/{saved.Id}", TestContext.Current.CancellationToken))!;
        Assert.Equal("12.5", visible.Current.Amount);
        Assert.Equal(PurchasePriceRules.Source, visible.Current.SourceKind);
        Assert.NotEqual(purchase.Id, visible.PurchaseId);
        await AuthClient.AssertErrorAsync(await priceViewer.GetAsync($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(await buyer.GetAsync($"/api/purchasing/purchase-prices/by-line/{Guid.NewGuid()}", TestContext.Current.CancellationToken), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        Assert.Equal(0, await CountAsync("purchasing.supplier_quotation_versions"));
        Assert.Equal("100", (await buyer.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))!.Payable.Amount);
    }

    [Fact]
    public async Task PurchasePrice_OmitsPurchaseFactsUnlessTheCallerCanReadThePurchase()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "Hidden mill");
        var purchase = await CreatePurchaseAsync(director, company.Id, "2", "77.654321", "155", true, "The supplier line total is not the unit price.", "mill-secret-paper");
        var lineId = purchase.Lines.Single().Id;
        var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
        Guid IdOf(string code) => permissions.Single(permission => permission.Code == code).Id;
        var viewPrices = IdOf(PermissionCatalog.ViewSupplierPricesCode);
        var viewCost = IdOf(PermissionCatalog.ViewActualCostCode);
        var record = IdOf(PermissionCatalog.RecordPurchasesCode);
        var manage = IdOf(PermissionCatalog.ManageSupplierPricesCode);

        await CreateUserAsync(director, "viewer", await CreateRoleAsync(director, "Prices only", [viewPrices]));
        await CreateUserAsync(director, "costonly", await CreateRoleAsync(director, "Costs only", [viewCost]));
        await CreateUserAsync(director, "combined", await CreateRoleAsync(director, "Prices and costs", [viewPrices, viewCost]));
        await CreateUserAsync(director, "saver", await CreateRoleAsync(director, "Prices and recording", [manage, record]));

        var key = Guid.NewGuid();
        var saved = await SavePriceAsync(director, purchase.Id, lineId, 0, "12.5", PurchasingRules.Excluded, "4", "1", "2");
        using var viewer = await SignedInAsync("viewer");
        using var costOnly = await SignedInAsync("costonly");
        using var combined = await SignedInAsync("combined");
        using var saver = await SignedInAsync("saver");
        using var anonymous = fixture.Factory.CreateClient();

        await AuthClient.AssertErrorAsync(await anonymous.GetAsync("/api/purchasing/purchase-prices?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        await AuthClient.AssertErrorAsync(await costOnly.GetAsync("/api/purchasing/purchase-prices?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(await viewer.GetAsync($"/api/purchasing/purchase-prices/recoveries/{key}", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

        var hiddenList = await viewer.GetStringAsync($"/api/purchasing/purchase-prices?search={Uri.EscapeDataString("Hidden mill")}&pageSize=50", TestContext.Current.CancellationToken);
        var hiddenDetail = await viewer.GetStringAsync($"/api/purchasing/purchase-prices/{saved.Id}", TestContext.Current.CancellationToken);
        var hiddenHistory = await viewer.GetStringAsync($"/api/purchasing/purchase-prices/{saved.Id}/versions?pageSize=50", TestContext.Current.CancellationToken);
        foreach (var body in new[] { hiddenList, hiddenDetail })
        {
            AssertVisiblePrice(body);
            Assert.Contains("\"supplierName\":\"Hidden mill\"", body, StringComparison.Ordinal);
        }

        foreach (var body in new[] { hiddenList, hiddenDetail, hiddenHistory })
        {
            AssertVisiblePrice(body);
            AssertRestrictedFactsAbsent(body);
            Assert.DoesNotContain("mill-secret-paper", body, StringComparison.Ordinal);
            Assert.DoesNotContain("77.654321", body, StringComparison.Ordinal);
            Assert.DoesNotContain("2026-10-15", body, StringComparison.Ordinal);
            AssertPurchaseDigitsStayInsideTimestampsAndIds(body);
        }

        var missed = await viewer.GetFromJsonAsync<PricePage>($"/api/purchasing/purchase-prices?search={Uri.EscapeDataString("mill-secret-paper")}&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Empty(missed!.Items);
        var foundBySupplier = await viewer.GetFromJsonAsync<PricePage>($"/api/purchasing/purchase-prices?search={Uri.EscapeDataString("Hidden mill")}&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Equal(saved.Id, foundBySupplier!.Items.Single().Id);

        var openDetail = await combined.GetStringAsync($"/api/purchasing/purchase-prices/{saved.Id}", TestContext.Current.CancellationToken);
        var openHistory = await combined.GetStringAsync($"/api/purchasing/purchase-prices/{saved.Id}/versions?pageSize=50", TestContext.Current.CancellationToken);
        var openList = await combined.GetStringAsync($"/api/purchasing/purchase-prices?search={Uri.EscapeDataString("mill-secret-paper")}&pageSize=50", TestContext.Current.CancellationToken);
        AssertVisiblePrice(openDetail);
        AssertPurchaseFacts(openDetail, purchase.Id, lineId);
        AssertVisiblePrice(openHistory);
        Assert.Contains("\"purchasedOn\":\"2026-10-15\"", openHistory, StringComparison.Ordinal);
        Assert.Contains("\"sourceSpecifications\":\"mill-secret-paper\"", openHistory, StringComparison.Ordinal);
        Assert.Contains("\"sourceUnitPrice\":\"77.654321\"", openHistory, StringComparison.Ordinal);
        Assert.Contains("\"sourceLineTotal\":\"155\"", openHistory, StringComparison.Ordinal);
        Assert.Contains("\"sourceQuantity\":\"2\"", openHistory, StringComparison.Ordinal);
        Assert.Contains("\"purchaseHadCorrection\"", openHistory, StringComparison.Ordinal);

        AssertVisiblePrice(openList);
        Assert.Contains($"\"purchaseId\":\"{purchase.Id}\"", openList, StringComparison.Ordinal);
        Assert.Contains($"\"purchaseLineId\":\"{lineId}\"", openList, StringComparison.Ordinal);
        Assert.Contains("\"purchasedOn\":\"2026-10-15\"", openList, StringComparison.Ordinal);
        Assert.Contains("\"sourceSpecifications\":\"mill-secret-paper\"", openList, StringComparison.Ordinal);
        Assert.Contains("\"purchaseHadCorrection\"", openList, StringComparison.Ordinal);

        var deniedSave = await PostPriceAsync(combined, purchase.Id, lineId, 1, Guid.NewGuid(), "9", "AMD", PurchasingRules.Included, null);
        Assert.Contains("supplier-price management", (await AuthClient.AssertErrorAsync(deniedSave, HttpStatusCode.Forbidden, ErrorCodes.Forbidden)).Message, StringComparison.Ordinal);

        var revisedKey = Guid.NewGuid();
        var revised = await SavePriceAsync(saver, purchase.Id, lineId, 1, "9.5", PurchasingRules.Included, null, null, null, revisedKey);
        Assert.Equal(saved.Id, revised.Id);
        Assert.Equal(purchase.Id, revised.PurchaseId);
        Assert.Equal("9.5", revised.Current.Amount);
        var recovered = await saver.GetStringAsync($"/api/purchasing/purchase-prices/recoveries/{revisedKey}", TestContext.Current.CancellationToken);
        AssertVisiblePrice(recovered);
        AssertPurchaseFacts(recovered, purchase.Id, lineId);
        Assert.Contains("\"amount\":\"9.5\"", recovered, StringComparison.Ordinal);

        var replay = await SavePriceAsync(saver, purchase.Id, lineId, 1, "9.5", PurchasingRules.Included, null, null, null, revisedKey);
        Assert.Equal(2, replay.Version);
        Assert.Equal("9.5", replay.Current.Amount);
        var stored = await director.GetStringAsync($"/api/purchasing/purchase-prices/{saved.Id}", TestContext.Current.CancellationToken);
        AssertPurchaseFacts(stored, purchase.Id, lineId);
        Assert.Equal("155", (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))!.Payable.Amount);
    }

    private static void AssertVisiblePrice(string body)
    {
        Assert.Contains("\"sourceKind\":\"purchase\"", body, StringComparison.Ordinal);
        Assert.Contains("\"currency\":\"AMD\"", body, StringComparison.Ordinal);
        Assert.Contains("\"priceBasis\":\"per sheet\"", body, StringComparison.Ordinal);
        Assert.Contains("\"quantityUnit\":\"sheet\"", body, StringComparison.Ordinal);
        Assert.Contains("\"amount\":", body, StringComparison.Ordinal);
    }

    private static void AssertPurchaseFacts(string body, Guid purchaseId, Guid lineId)
    {
        Assert.Contains($"\"purchaseId\":\"{purchaseId}\"", body, StringComparison.Ordinal);
        Assert.Contains($"\"purchaseLineId\":\"{lineId}\"", body, StringComparison.Ordinal);
        Assert.Contains("\"purchasedOn\":\"2026-10-15\"", body, StringComparison.Ordinal);
        Assert.Contains("\"sourceSpecifications\":\"mill-secret-paper\"", body, StringComparison.Ordinal);
        Assert.Contains("\"sourceUnitPrice\":\"77.654321\"", body, StringComparison.Ordinal);
        Assert.Contains("\"sourceLineTotal\":\"155\"", body, StringComparison.Ordinal);
        Assert.Contains("\"purchaseHadCorrection\"", body, StringComparison.Ordinal);
    }

    private static readonly string[] RestrictedPurchaseProperties =
    [
        "purchaseId",
        "purchaseLineId",
        "purchasedOn",
        "sourceLineSortOrder",
        "sourceQuantity",
        "sourceQuantityUnit",
        "sourcePriceBasis",
        "sourceUnitPrice",
        "sourceLineTotal",
        "sourceSpecifications",
        "purchaseHadCorrection",
    ];

    private static void AssertRestrictedFactsAbsent(string body)
    {
        foreach (var name in RestrictedPurchaseProperties)
        {
            Assert.DoesNotContain($"\"{name}\"", body, StringComparison.Ordinal);
        }
    }

    private static void AssertPurchaseDigitsStayInsideTimestampsAndIds(string body)
    {
        using var document = JsonDocument.Parse(body);
        AssertPurchaseDigitsStayInsideTimestampsAndIds(document.RootElement);
    }

    private static void AssertPurchaseDigitsStayInsideTimestampsAndIds(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    Assert.DoesNotContain(property.Name, RestrictedPurchaseProperties, StringComparer.Ordinal);
                    AssertPurchaseDigitsStayInsideTimestampsAndIds(property.Value);
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    AssertPurchaseDigitsStayInsideTimestampsAndIds(item);
                }

                break;
            case JsonValueKind.String:
                var text = element.GetString() ?? string.Empty;
                if (!IsPermittedTimestampOrId(text))
                {
                    Assert.DoesNotContain("155", text, StringComparison.Ordinal);
                }

                break;
            case JsonValueKind.Number:
                Assert.DoesNotContain("155", element.GetRawText(), StringComparison.Ordinal);
                break;
        }
    }

    private static bool IsPermittedTimestampOrId(string text) =>
        Guid.TryParseExact(text, "D", out _)
        || (text.Contains('T', StringComparison.Ordinal)
            && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _));

    private async Task<HttpClient> DirectorClientAsync()
    {
        var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.NoContent, (await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password })).StatusCode);
        return client;
    }

    private async Task<HttpClient> SignedInAsync(string username)
    {
        var client = fixture.Factory.CreateClient();
        var password = username == "director" ? Password : ClerkPassword;
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username, password })).StatusCode);
        return client;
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
        return (await response.Content.ReadFromJsonAsync<CompanyRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<QuotationDetail> CreateQuotationAsync(HttpClient client, Guid supplierId)
    {
        var response = await AuthClient.PostAsync(client, "/api/purchasing/quotations", QuotationBody(supplierId, "quotation", "9"));
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<QuotationDetail>(TestContext.Current.CancellationToken))!;
    }

    private static object QuotationBody(Guid supplierId, string source, string amount) => new
    {
        supplierId,
        itemId = (Guid?)null,
        specifications = "Quoted paper",
        source,
        priceBasis = "per sheet",
        quotedBatchQuantity = (string?)null,
        quantityFrom = (string?)null,
        quantityTo = (string?)null,
        amount,
        currency = "AMD",
        taxTreatment = "unknown",
        quotedOn = "2026-10-15",
        validFrom = (string?)null,
        validTo = (string?)null,
    };

    private static async Task<PurchaseDetail> CreatePurchaseAsync(
        HttpClient client,
        Guid supplierId,
        string quantity = "2.5",
        string unitPrice = "1.234567",
        string lineTotal = "3",
        bool confirm = true,
        string? reason = "The supplier line total is not the unit price.",
        string specifications = "paper")
    {
        var response = await AuthClient.PostAsync(client, "/api/purchasing/purchases", new
        {
            supplierId,
            purchasedOn = "2026-10-15",
            taxState = PurchaseRules.Unconfirmed,
            recoverableAmount = (string?)null,
            idempotencyKey = Guid.NewGuid(),
            lines = new[]
            {
                new
                {
                    specifications,
                    quantityUnit = "sheet",
                    priceBasis = "per sheet",
                    quantity,
                    unitPrice,
                    lineTotal,
                    confirmDiscrepancy = confirm,
                    discrepancyReason = reason,
                },
            },
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<PurchaseDetail>(TestContext.Current.CancellationToken))!;
    }

    private static async Task SaveAllocationAsync(HttpClient client, Guid purchaseId)
    {
        var response = await AuthClient.PostAsync(client, $"/api/purchasing/purchases/{purchaseId}/allocations", new
        {
            expectedSequence = 0,
            idempotencyKey = Guid.NewGuid(),
            lines = new[]
            {
                new { allocationId = (Guid?)null, targetKind = AllocationTargets.Overhead, orderId = (Guid?)null, projectId = (Guid?)null, purchaseLineId = (Guid?)null, amount = "1" },
            },
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
    }

    private static async Task<PurchaseDetail> CorrectAsync(
        HttpClient client,
        Guid purchaseId,
        int sequence,
        string supplierTotal,
        string taxState,
        string? recoverable,
        string reason)
    {
        var response = await AuthClient.PostAsync(client, $"/api/purchasing/purchases/{purchaseId}/corrections", new
        {
            supplierTotal,
            taxState,
            recoverableAmount = recoverable,
            reason,
            expectedSequence = sequence,
            idempotencyKey = Guid.NewGuid(),
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<PurchaseDetail>(TestContext.Current.CancellationToken))!;
    }

    private static Task<PriceDetail> SavePriceAsync(
        HttpClient client,
        Guid purchaseId,
        Guid lineId,
        int expectedVersion,
        string amount,
        string tax,
        string? batch,
        string? quantityFrom,
        string? quantityTo,
        Guid? savedKey = null) =>
        ReadPriceAsync(PostPriceAsync(client, purchaseId, lineId, expectedVersion, savedKey ?? Guid.NewGuid(), amount, "AMD", tax, batch, quantityFrom, quantityTo));

    private static Task<HttpResponseMessage> PostPriceAsync(
        HttpClient client,
        Guid purchaseId,
        Guid lineId,
        int expectedVersion,
        Guid key,
        string amount,
        string currency,
        string tax,
        string? batch,
        string? quantityFrom = null,
        string? quantityTo = null) =>
        AuthClient.PostAsync(client, "/api/purchasing/purchase-prices", new
        {
            purchaseId,
            purchaseLineId = lineId,
            expectedVersion,
            amount,
            currency,
            priceBasis = "per sheet",
            quantityUnit = "sheet",
            quotedBatchQuantity = batch,
            quantityFrom,
            quantityTo,
            taxTreatment = tax,
            idempotencyKey = key,
        });

    private static async Task<PriceDetail> ReadPriceAsync(Task<HttpResponseMessage> responseTask)
    {
        var response = await responseTask;
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<PriceDetail>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<Guid> CreateRoleAsync(HttpClient client, string name, Guid[] permissionIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/roles", new { name, permissionIds });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return (await response.Content.ReadFromJsonAsync<RoleBody>(TestContext.Current.CancellationToken))!.Id;
    }

    private static async Task CreateUserAsync(HttpClient client, string username, Guid roleId)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/users", new { username, password = ClerkPassword, isActive = true, roleIds = new[] { roleId } });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        Assert.DoesNotContain(ClerkPassword, json, StringComparison.Ordinal);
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

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record RoleBody(Guid Id);

    private sealed record CompanyRow(Guid Id);

    private sealed record PurchaseDetail(
        Guid Id,
        string SupplierTotal,
        string TaxState,
        string? RecoverableAmount,
        string ActualCost,
        string AllocatedAmount,
        PurchasePayable Payable,
        PurchaseLineRow[] Lines);

    private sealed record PurchasePayable(string Amount);

    private sealed record PurchaseLineRow(Guid Id, string Quantity, string? QuantityUnit, string? PriceBasis, string UnitPrice, string LineTotal);

    private sealed record QuotationDetail(Guid Id, int Version, QuotationVersion Current);

    private sealed record QuotationVersion(string Source, string Amount);

    private sealed record PricePage(PriceSummary[] Items);

    private sealed record PriceSummary(Guid Id, string Amount, string SourceKind);

    private sealed record PriceDetail(Guid Id, int Version, Guid PurchaseId, Guid PurchaseLineId, PriceVersion Current);

    private sealed record PriceVersion(
        Guid Id,
        int Sequence,
        bool IsCurrent,
        string SourceKind,
        string Amount,
        string Currency,
        string PriceBasis,
        string QuantityUnit,
        string? QuotedBatchQuantity,
        string? QuantityFrom,
        string? QuantityTo,
        string TaxTreatment,
        string SourceQuantity,
        string? SourceQuantityUnit,
        string? SourcePriceBasis,
        string SourceUnitPrice,
        string SourceLineTotal,
        bool PurchaseHadCorrection,
        DateOnly PurchasedOn);

    private sealed record PriceVersionPage(PriceVersion[] Items, int Total);
}
