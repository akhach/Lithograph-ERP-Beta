using System.Net;
using System.Net.Http.Json;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class PurchasingPriceTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";

    [Fact]
    public async Task Quotations_KeepHistory_DistinguishBases_AndRejectInvalidAmounts()
    {
        await fixture.ResetAsync();
        using var anonymous = fixture.Factory.CreateClient();
        await AuthClient.AssertErrorAsync(await anonymous.GetAsync("/api/purchasing/quotations?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");

        using var director = await DirectorClientAsync();
        var supplier = await CreateCompanyAsync(director, "Offset Partner", supplier: true, active: true);
        var other = await CreateCompanyAsync(director, "Print supplier B", supplier: true, active: true);
        var inactive = await CreateCompanyAsync(director, "Closed mill", supplier: true, active: false);
        var clientOnly = await CreateCompanyAsync(director, "Client only", supplier: false, active: true);
        var paper = await CreateCategoryAsync(director, "Paper", "material");
        var item = await CreateItemAsync(director, "Offset paper", paper.Id);

        var excess = await PostQuotationAsync(director, supplier.Id, item.Id, "1.1234567", "USD", "unknown", "5000", "2026-10-01", "2026-10-01", "2026-10-31");
        var excessError = await AuthClient.AssertErrorAsync(excess, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        Assert.Equal("Enter a positive amount with at most 6 decimal places, up to 999,999,999,999.999999. Extra decimal places are not rounded.", excessError.Errors!["amount"][0]);
        await AuthClient.AssertErrorAsync(await PostQuotationAsync(director, supplier.Id, item.Id, "0", "AMD", "included", null, "2026-10-01", null, null), HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        await AuthClient.AssertErrorAsync(await PostQuotationAsync(director, supplier.Id, item.Id, "-2", "AMD", "excluded", null, "2026-10-01", null, null), HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        var currency = await AuthClient.AssertErrorAsync(await PostQuotationAsync(director, supplier.Id, item.Id, "10", "amd", "included", null, "2026-10-01", null, null), HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        Assert.Equal("currency", currency.Errors!.Keys.Single());
        var tax = await AuthClient.AssertErrorAsync(await PostQuotationAsync(director, supplier.Id, item.Id, "10", "AMD", "", null, "2026-10-01", null, null), HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        Assert.Equal("taxTreatment", tax.Errors!.Keys.Single());
        var dates = await AuthClient.AssertErrorAsync(await PostQuotationAsync(director, supplier.Id, item.Id, "10", "AMD", "included", null, "2026-10-06", "2026-10-08", "2026-10-01"), HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        Assert.Equal("validTo", dates.Errors!.Keys.Single());
        var purchase = await AuthClient.AssertErrorAsync(await PostQuotationAsync(director, supplier.Id, item.Id, "10", "AMD", "included", null, "2026-10-01", null, null, source: "purchase"), HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        Assert.Contains("purchase", purchase.Errors!["source"][0], StringComparison.OrdinalIgnoreCase);
        await AuthClient.AssertErrorAsync(await PostQuotationAsync(director, inactive.Id, item.Id, "10", "AMD", "included", null, "2026-10-01", null, null), HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        await AuthClient.AssertErrorAsync(await PostQuotationAsync(director, clientOnly.Id, item.Id, "10", "AMD", "included", null, "2026-10-01", null, null), HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        Assert.Equal(0, (await ListQuotationsAsync(director, "pageSize=50")).Total);

        var sheet = await CreateQuotationAsync(director, supplier.Id, item.Id, "1.123456", "USD", "unknown", null, "2026-10-01", "2026-10-01", null);
        Assert.Equal("1.123456", sheet.Current.Amount);
        Assert.Equal("USD", sheet.Current.Currency);
        Assert.Equal("unknown", sheet.Current.TaxTreatment);
        Assert.Equal("quotation", sheet.Current.Source);
        Assert.Null(sheet.Current.ValidTo);
        Assert.True(sheet.Current.IsCurrent);
        Assert.Equal("Offset Partner", sheet.SupplierName);
        Assert.Equal("Offset paper", sheet.ItemName);
        var sheetJson = await director.GetStringAsync($"/api/purchasing/quotations/{sheet.Id}", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("unitRate", sheetJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("amountAmd", sheetJson, StringComparison.OrdinalIgnoreCase);

        var five = await CreateQuotationAsync(director, supplier.Id, item.Id, "65000", "AMD", "included", "5000", "2026-10-01", "2026-10-01", "2026-10-01");
        var ten = await CreateQuotationAsync(director, other.Id, item.Id, "100000", "AMD", "excluded", "10000", "2026-10-06", "2026-09-01", "2026-12-31");
        var listed = await ListQuotationsAsync(director, "pageSize=50");
        Assert.Equal(3, listed.Total);
        Assert.Contains(listed.Items, row => row.Id == five.Id && row.QuotedBatchQuantity == "5000" && row.Amount == "65000" && row.Currency == "AMD");
        Assert.Contains(listed.Items, row => row.Id == ten.Id && row.QuotedBatchQuantity == "10000" && row.Amount == "100000" && row.Currency == "AMD");
        Assert.DoesNotContain(listed.Items, row => row.Amount == "13" || row.Amount == "10");

        var revised = await ReviseAsync(director, five.Id, five.Version, "70000", "AMD", "included", "5000");
        Assert.Equal(2, revised.Version);
        Assert.Equal(2, revised.Current.Sequence);
        Assert.Equal("70000", revised.Current.Amount);
        var history = await director.GetFromJsonAsync<VersionPage>($"/api/purchasing/quotations/{five.Id}/versions?pageSize=50", TestContext.Current.CancellationToken);
        Assert.Equal(2, history!.Total);
        Assert.Equal("70000", history.Items[0].Amount);
        Assert.True(history.Items[0].IsCurrent);
        Assert.Equal("65000", history.Items[1].Amount);
        Assert.False(history.Items[1].IsCurrent);
        var currentOnly = await ListQuotationsAsync(director, $"supplierId={supplier.Id}&pageSize=50");
        Assert.Equal(2, currentOnly.Total);
        Assert.Contains(currentOnly.Items, row => row.Id == five.Id && row.Sequence == 2 && row.Amount == "70000");
        Assert.DoesNotContain(currentOnly.Items, row => row.Amount == "65000");

        var stale = await PostRevisionAsync(director, five.Id, five.Version, "71000", "AMD", "included", "5000");
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT");
        Assert.Equal("70000", (await GetQuotationAsync(director, five.Id)).Current.Amount);

        var deactivated = await DeactivateAsync(director, supplier);
        var kept = await GetQuotationAsync(director, five.Id);
        Assert.Equal("Offset Partner", kept.SupplierName);
        Assert.False(kept.SupplierActive);
        await AuthClient.AssertErrorAsync(await PostQuotationAsync(director, deactivated.Id, item.Id, "10", "AMD", "included", null, "2026-10-01", null, null), HttpStatusCode.BadRequest, "VALIDATION_FAILED");

        var machine = await CreateRateAsync(director, "machine", "Heidelberg", "4.500000", "EUR", "per hour");
        Assert.Equal("machine", machine.Kind);
        Assert.Equal("4.500000", machine.Current.Amount);
        Assert.Equal("EUR", machine.Current.Currency);
        var rateJson = await director.GetStringAsync($"/api/purchasing/internal-rates/{machine.Id}", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("taxTreatment", rateJson, StringComparison.Ordinal);
        Assert.DoesNotContain("supplier", rateJson, StringComparison.OrdinalIgnoreCase);
        var revisedRate = await ReviseRateAsync(director, machine.Id, machine.Version, "Heidelberg", "5", "EUR", "per hour");
        Assert.Equal(2, revisedRate.Current.Sequence);
        var rateHistory = await director.GetFromJsonAsync<RateVersionPage>($"/api/purchasing/internal-rates/{machine.Id}/versions?pageSize=50", TestContext.Current.CancellationToken);
        Assert.Equal("4.500000", rateHistory!.Items.Single(version => !version.IsCurrent).Amount);
        var rates = await director.GetFromJsonAsync<RatePage>("/api/purchasing/internal-rates?pageSize=50", TestContext.Current.CancellationToken);
        Assert.Equal(1, rates!.Total);
        Assert.Equal("Heidelberg", rates.Items[0].Name);
        var quotationsAfterRate = await ListQuotationsAsync(director, "pageSize=50");
        Assert.Equal(3, quotationsAfterRate.Total);
        Assert.DoesNotContain(quotationsAfterRate.Items, row => row.PriceBasis == "per hour");
    }

    [Fact]
    public async Task Quotations_StoreFractionalQuantities_AndRejectExcessPrecision()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var supplier = await CreateCompanyAsync(director, "Fraction mill", supplier: true, active: true);
        var paper = await CreateCategoryAsync(director, "Board", "material");
        var item = await CreateItemAsync(director, "Board sheet", paper.Id);

        foreach (var text in new[] { "0.0000001", "2.5000000", "0", "-1", "1e3", "1,000", "999999999999.000001" })
        {
            var rejected = await AuthClient.AssertErrorAsync(
                await PostQuotationAsync(director, supplier.Id, item.Id, "10", "AMD", "unknown", text, "2026-10-01", null, null),
                HttpStatusCode.BadRequest,
                "VALIDATION_FAILED");
            Assert.Equal("quotedBatchQuantity", rejected.Errors!.Keys.Single());
            Assert.Equal(PurchasingRules.QuantityMessage, rejected.Errors["quotedBatchQuantity"][0]);
        }

        var reversed = await AuthClient.AssertErrorAsync(
            await PostQuotationAsync(director, supplier.Id, item.Id, "10", "AMD", "unknown", null, "2026-10-01", null, null, quantityFrom: "2.5", quantityTo: "0.5"),
            HttpStatusCode.BadRequest,
            "VALIDATION_FAILED");
        Assert.Equal("quantityTo", reversed.Errors!.Keys.Single());
        Assert.Equal(0, (await ListQuotationsAsync(director, "pageSize=50")).Total);

        var twoAndAHalf = await CreateQuotationAsync(director, supplier.Id, item.Id, "10", "AMD", "included", "2.5", "2026-10-01", null, null);
        var millionth = await CreateQuotationAsync(director, supplier.Id, item.Id, "10", "AMD", "included", "0.000001", "2026-10-01", null, null);
        var maximum = await CreateQuotationAsync(director, supplier.Id, item.Id, "10", "AMD", "included", "999999999999", "2026-10-01", null, null);
        var half = await CreateQuotationAsync(director, supplier.Id, item.Id, "10", "AMD", "included", "0.5", "2026-10-01", null, null);
        var whole = await CreateQuotationAsync(director, supplier.Id, item.Id, "10", "AMD", "included", "5000", "2026-10-01", null, null);
        var range = await CreateQuotationAsync(director, supplier.Id, item.Id, "10", "AMD", "included", null, "2026-10-01", null, null, quantityFrom: "0.5", quantityTo: "2.5");
        Assert.Equal("2.5", twoAndAHalf.Current.QuotedBatchQuantity);
        Assert.Equal("0.000001", millionth.Current.QuotedBatchQuantity);
        Assert.Equal("999999999999", maximum.Current.QuotedBatchQuantity);
        Assert.Equal("0.5", half.Current.QuotedBatchQuantity);
        Assert.Equal("5000", whole.Current.QuotedBatchQuantity);
        Assert.Equal("0.5", range.Current.QuantityFrom);
        Assert.Equal("2.5", range.Current.QuantityTo);
        Assert.Equal("2.5", (await GetQuotationAsync(director, twoAndAHalf.Id)).Current.QuotedBatchQuantity);
        Assert.Equal("5000", (await GetQuotationAsync(director, whole.Id)).Current.QuotedBatchQuantity);

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var before = await db.SupplierQuotationVersions.CountAsync(version => version.QuotationId == whole.Id, TestContext.Current.CancellationToken);
        var excessScale = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO purchasing.supplier_quotation_versions
                (id, quotation_id, sequence, source_kind, price_basis, quoted_batch_quantity, amount, currency, tax_treatment, quoted_on, recorded_at)
            VALUES
                ({Guid.CreateVersion7()}, {whole.Id}, 2, {"quotation"}, {"per sheet"}, 2.5000000, 10, {"AMD"}, {"unknown"}, {new DateOnly(2026, 10, 12)}, {DateTimeOffset.UtcNow})
            """,
            TestContext.Current.CancellationToken));
        Assert.Equal(PostgresErrorCodes.CheckViolation, excessScale.SqlState);
        Assert.Equal("purchasing_supplier_quotation_versions_batch_ck", excessScale.ConstraintName);
        Assert.Equal(before, await db.SupplierQuotationVersions.CountAsync(version => version.QuotationId == whole.Id, TestContext.Current.CancellationToken));
        Assert.Equal("5000", (await GetQuotationAsync(director, whole.Id)).Current.QuotedBatchQuantity);
    }

    [Fact]
    public async Task QuotationsAndSuppliers_SearchPastTheFirstPage_AndEnforcePermission()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        Guid lastSupplier = Guid.Empty;
        Guid lastQuotation = Guid.Empty;
        for (var index = 1; index <= 51; index++)
        {
            var supplier = await CreateCompanyAsync(director, $"Mill {index:000}", supplier: true, active: true);
            var quotation = await CreateQuotationAsync(director, supplier.Id, null, "10", "AMD", "unknown", null, "2026-10-01", null, null, specifications: $"Roll {index:000}");
            lastSupplier = supplier.Id;
            lastQuotation = quotation.Id;
        }

        var second = await ListQuotationsAsync(director, "page=2&pageSize=50");
        Assert.Equal(51, second.Total);
        Assert.Contains(second.Items, row => row.Id == lastQuotation);
        var found = await ListQuotationsAsync(director, "search=Roll%20051&pageSize=50");
        Assert.Equal(1, found.Total);
        Assert.Equal(lastQuotation, found.Items[0].Id);
        var suppliers = await director.GetFromJsonAsync<OptionPage>("/api/purchasing/supplier-options?page=2&pageSize=50", TestContext.Current.CancellationToken);
        Assert.True(suppliers!.Total > 50);
        Assert.Contains(suppliers.Items, option => option.Id == lastSupplier);
        var supplierSearch = await director.GetFromJsonAsync<OptionPage>("/api/purchasing/supplier-options?search=Mill%20051&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Equal(1, supplierSearch!.Total);
        var badPage = await director.GetAsync("/api/purchasing/quotations?pageSize=20", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(badPage, HttpStatusCode.BadRequest, "VALIDATION_FAILED");

        var viewId = await PermissionIdAsync(director, PermissionCatalog.ViewSupplierPricesCode);
        var manageId = await PermissionIdAsync(director, PermissionCatalog.ManageSupplierPricesCode);
        var partnersId = await PermissionIdAsync(director, PermissionCatalog.ViewPartnersCode);
        var catalogId = await PermissionIdAsync(director, PermissionCatalog.ViewParametersCode);
        var readerRole = await CreateRoleAsync(director, "Price reader", [viewId]);
        await CreateUserAsync(director, "prices", ClerkPassword, [readerRole]);
        using var reader = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(reader, "/api/auth/login", new { username = "prices", password = ClerkPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/purchasing/quotations?pageSize=50", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync($"/api/purchasing/quotations/{lastQuotation}", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync($"/api/purchasing/quotations/{lastQuotation}/versions?pageSize=50", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/purchasing/internal-rates?pageSize=50", TestContext.Current.CancellationToken)).StatusCode);
        var unknownSupplier = await reader.GetAsync($"/api/purchasing/quotations?supplierId={Guid.NewGuid()}&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, unknownSupplier.StatusCode);
        Assert.Equal(0, (await unknownSupplier.Content.ReadFromJsonAsync<QuotationPage>(TestContext.Current.CancellationToken))!.Total);
        await AuthClient.AssertErrorAsync(await PostQuotationAsync(reader, lastSupplier, null, "12", "GBP", "excluded", null, "2026-10-02", null, null, specifications: "Reader quote"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AuthClient.AssertErrorAsync(await PostRevisionAsync(reader, lastQuotation, 1, "12", "GBP", "excluded", null), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AuthClient.AssertErrorAsync(await PostRateAsync(reader, "labor", "Reader rate", "3", "EUR", "per hour"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AuthClient.AssertErrorAsync(await PostRateRevisionAsync(reader, Guid.NewGuid(), 1, "Reader rate", "3", "EUR", "per hour"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AuthClient.AssertErrorAsync(await reader.GetAsync("/api/purchasing/supplier-options?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AuthClient.AssertErrorAsync(await reader.GetAsync("/api/purchasing/item-options?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, "FORBIDDEN");
        var readerQuotation = await reader.GetStringAsync($"/api/purchasing/quotations/{lastQuotation}", TestContext.Current.CancellationToken);
        Assert.Contains("\"supplierName\"", readerQuotation, StringComparison.Ordinal);
        Assert.Contains("\"supplierActive\"", readerQuotation, StringComparison.Ordinal);
        Assert.DoesNotContain("phone", readerQuotation, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("email", readerQuotation, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("stage", readerQuotation, StringComparison.OrdinalIgnoreCase);

        var managerRole = await CreateRoleAsync(director, "Price editor", [manageId]);
        await CreateUserAsync(director, "editor", ClerkPassword, [managerRole]);
        using var editor = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(editor, "/api/auth/login", new { username = "editor", password = ClerkPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await editor.GetAsync("/api/purchasing/quotations?pageSize=50", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await editor.GetAsync("/api/purchasing/internal-rates?pageSize=50", TestContext.Current.CancellationToken)).StatusCode);
        var edited = await CreateQuotationAsync(editor, lastSupplier, null, "12", "GBP", "excluded", null, "2026-10-02", null, null, specifications: "Editor quote");
        Assert.Equal("12", edited.Current.Amount);
        var revisedByEditor = await ReviseAsync(editor, edited.Id, edited.Version, "13", "GBP", "excluded", null);
        Assert.Equal("13", revisedByEditor.Current.Amount);
        var editorRate = await CreateRateAsync(editor, "labor", "Editor rate", "3.250000", "EUR", "per hour");
        var revisedEditorRate = await ReviseRateAsync(editor, editorRate.Id, editorRate.Version, "Editor rate", "3.5", "EUR", "per hour");
        Assert.Equal("3.5", revisedEditorRate.Current.Amount);
        await AuthClient.AssertErrorAsync(await editor.GetAsync("/api/purchasing/supplier-options?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AuthClient.AssertErrorAsync(await editor.GetAsync("/api/purchasing/item-options?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, "FORBIDDEN");

        var paper = await CreateCategoryAsync(director, "Directory paper", "material");
        await CreateItemAsync(director, "Directory sheet", paper.Id);
        var directoryRole = await CreateRoleAsync(director, "Price directory", [viewId, partnersId, catalogId]);
        await CreateUserAsync(director, "directory", ClerkPassword, [directoryRole]);
        using var directory = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(directory, "/api/auth/login", new { username = "directory", password = ClerkPassword })).StatusCode);
        var supplierOptions = await directory.GetStringAsync("/api/purchasing/supplier-options?pageSize=50", TestContext.Current.CancellationToken);
        Assert.Contains("\"name\"", supplierOptions, StringComparison.Ordinal);
        Assert.DoesNotContain("phone", supplierOptions, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("email", supplierOptions, StringComparison.OrdinalIgnoreCase);
        var itemOptions = await directory.GetStringAsync("/api/purchasing/item-options?pageSize=50", TestContext.Current.CancellationToken);
        Assert.Contains("\"name\"", itemOptions, StringComparison.Ordinal);
        Assert.DoesNotContain("values", itemOptions, StringComparison.OrdinalIgnoreCase);
        await AuthClient.AssertErrorAsync(await PostQuotationAsync(directory, lastSupplier, null, "12", "GBP", "excluded", null, "2026-10-02", null, null, specifications: "Directory quote"), HttpStatusCode.Forbidden, "FORBIDDEN");

        var none = await CreateRoleAsync(director, "No prices", []);
        await CreateUserAsync(director, "outsider", ClerkPassword, [none]);
        using var outsider = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(outsider, "/api/auth/login", new { username = "outsider", password = ClerkPassword })).StatusCode);
        await AuthClient.AssertErrorAsync(await outsider.GetAsync("/api/purchasing/quotations?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AuthClient.AssertErrorAsync(await PostQuotationAsync(outsider, lastSupplier, null, "12", "GBP", "excluded", null, "2026-10-02", null, null, specifications: "Hidden"), HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    private async Task<HttpClient> DirectorClientAsync()
    {
        var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.NoContent, (await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password })).StatusCode);
        return client;
    }

    private static Task<HttpResponseMessage> PostQuotationAsync(
        HttpClient client,
        Guid supplierId,
        Guid? itemId,
        string amount,
        string currency,
        string taxTreatment,
        string? batch,
        string quotedOn,
        string? validFrom,
        string? validTo,
        string source = "quotation",
        string? specifications = "Offset sheets",
        string basis = "per sheet",
        string? quantityFrom = null,
        string? quantityTo = null) =>
        AuthClient.PostAsync(client, "/api/purchasing/quotations", new
        {
            supplierId,
            itemId,
            specifications,
            source,
            priceBasis = basis,
            quotedBatchQuantity = batch,
            quantityFrom,
            quantityTo,
            amount,
            currency,
            taxTreatment,
            quotedOn,
            validFrom,
            validTo,
        });

    private static async Task<QuotationDetail> CreateQuotationAsync(
        HttpClient client,
        Guid supplierId,
        Guid? itemId,
        string amount,
        string currency,
        string taxTreatment,
        string? batch,
        string quotedOn,
        string? validFrom,
        string? validTo,
        string? specifications = "Offset sheets",
        string? quantityFrom = null,
        string? quantityTo = null)
    {
        var response = await PostQuotationAsync(client, supplierId, itemId, amount, currency, taxTreatment, batch, quotedOn, validFrom, validTo, specifications: specifications, quantityFrom: quantityFrom, quantityTo: quantityTo);
        return await ReadQuotationAsync(response);
    }

    private static Task<HttpResponseMessage> PostRevisionAsync(HttpClient client, Guid id, int expectedVersion, string amount, string currency, string tax, string? batch) =>
        AuthClient.PostAsync(client, $"/api/purchasing/quotations/{id}/revisions", new
        {
            expectedVersion,
            specifications = "Offset sheets",
            source = "quotation",
            priceBasis = "per sheet",
            quotedBatchQuantity = batch,
            amount,
            currency,
            taxTreatment = tax,
            quotedOn = "2026-10-12",
        });

    private static async Task<QuotationDetail> ReviseAsync(HttpClient client, Guid id, int expectedVersion, string amount, string currency, string tax, string? batch)
    {
        var response = await PostRevisionAsync(client, id, expectedVersion, amount, currency, tax, batch);
        return await ReadQuotationAsync(response);
    }

    private static async Task<QuotationDetail> GetQuotationAsync(HttpClient client, Guid id)
    {
        var response = await client.GetAsync($"/api/purchasing/quotations/{id}", TestContext.Current.CancellationToken);
        return await ReadQuotationAsync(response);
    }

    private static async Task<QuotationPage> ListQuotationsAsync(HttpClient client, string query)
    {
        var response = await client.GetAsync($"/api/purchasing/quotations?{query}", TestContext.Current.CancellationToken);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<QuotationPage>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<QuotationDetail> ReadQuotationAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<QuotationDetail>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PostRateAsync(HttpClient client, string kind, string name, string amount, string currency, string basis) =>
        AuthClient.PostAsync(client, "/api/purchasing/internal-rates", new
        {
            kind,
            name,
            priceBasis = basis,
            amount,
            currency,
            recordedOn = "2026-10-01",
        });

    private static async Task<RateDetail> CreateRateAsync(HttpClient client, string kind, string name, string amount, string currency, string basis)
    {
        var response = await PostRateAsync(client, kind, name, amount, currency, basis);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<RateDetail>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PostRateRevisionAsync(HttpClient client, Guid id, int expectedVersion, string name, string amount, string currency, string basis) =>
        AuthClient.PostAsync(client, $"/api/purchasing/internal-rates/{id}/revisions", new
        {
            expectedVersion,
            name,
            priceBasis = basis,
            amount,
            currency,
            recordedOn = "2026-10-12",
        });

    private static async Task<RateDetail> ReviseRateAsync(HttpClient client, Guid id, int expectedVersion, string name, string amount, string currency, string basis)
    {
        var response = await PostRateRevisionAsync(client, id, expectedVersion, name, amount, currency, basis);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<RateDetail>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<CompanyBody> CreateCompanyAsync(HttpClient client, string name, bool supplier, bool active)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/companies",
            new { name, phone = (string?)null, email = (string?)null, isClient = !supplier, isSupplier = supplier, stage = "established", isActive = active },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return (await response.Content.ReadFromJsonAsync<CompanyBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<CompanyBody> DeactivateAsync(HttpClient client, CompanyBody company)
    {
        var response = await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/partners/companies/{company.Id}", new
        {
            name = company.Name,
            phone = (string?)null,
            email = (string?)null,
            isClient = company.IsClient,
            isSupplier = company.IsSupplier,
            stage = "established",
            isActive = false,
            version = company.Version,
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<CompanyBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<CategoryBody> CreateCategoryAsync(HttpClient client, string name, string kind)
    {
        var response = await AuthClient.PostAsync(client, "/api/catalog/categories", new { name, kind });
        var categories = await response.Content.ReadFromJsonAsync<CategoryBody[]>(TestContext.Current.CancellationToken);
        return categories!.Single(category => category.Name == name);
    }

    private static async Task<ItemBody> CreateItemAsync(HttpClient client, string name, Guid categoryId)
    {
        var response = await AuthClient.PostAsync(client, "/api/catalog/items", new { name, categoryId, values = Array.Empty<object>() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<ItemBody>(TestContext.Current.CancellationToken))!;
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
    }

    private sealed record CompanyBody(Guid Id, string Name, bool IsClient, bool IsSupplier, bool IsActive, int Version);

    private sealed record CategoryBody(Guid Id, string Name, int Version);

    private sealed record ItemBody(Guid Id, string Name);

    private sealed record PermissionBody(Guid Id, string Code);

    private sealed record RoleBody(Guid Id);

    private sealed record QuotationVersion(
        Guid Id,
        int Sequence,
        bool IsCurrent,
        string Amount,
        string Currency,
        string TaxTreatment,
        string Source,
        string? QuotedBatchQuantity,
        string? QuantityFrom,
        string? QuantityTo,
        string PriceBasis,
        DateOnly? ValidFrom,
        DateOnly? ValidTo);

    private sealed record QuotationDetail(
        Guid Id,
        int Version,
        string SupplierName,
        bool SupplierActive,
        string? ItemName,
        QuotationVersion Current);

    private sealed record QuotationSummary(Guid Id, int Sequence, string Amount, string Currency, string? QuotedBatchQuantity, string PriceBasis);

    private sealed record QuotationPage(QuotationSummary[] Items, int Total);

    private sealed record VersionPage(QuotationVersion[] Items, int Total);

    private sealed record RateVersion(int Sequence, bool IsCurrent, string Amount, string Currency);

    private sealed record RateDetail(Guid Id, int Version, string Kind, RateVersion Current);

    private sealed record RateVersionPage(RateVersion[] Items, int Total);

    private sealed record RatePage(RateSummary[] Items, int Total);

    private sealed record RateSummary(Guid Id, string Name, string PriceBasis);

    private sealed record OptionPage(OptionItem[] Items, int Total);

    private sealed record OptionItem(Guid Id, string Name);
}
