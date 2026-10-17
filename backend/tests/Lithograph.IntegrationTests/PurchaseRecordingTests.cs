using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class PurchaseRecordingTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";

    [Fact]
    public async Task Recording_PreservesAmounts_RestrictsConfirmation_AndCreatesOnePayable()
    {
        await fixture.ResetAsync();
        var movementsBefore = await CountAsync("finance.movements");
        using var anonymous = fixture.Factory.CreateClient();
        await AuthClient.AssertErrorAsync(await anonymous.GetAsync("/api/purchasing/purchases?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);

        using var director = await DirectorClientAsync();
        var supplier = await CreateCompanyAsync(director, "Board mill", supplier: true, active: true);
        var inactive = await CreateCompanyAsync(director, "Closed mill", supplier: true, active: false);
        var clientOnly = await CreateCompanyAsync(director, "Client only", supplier: false, active: true);

        var missingUnit = await PostAsync(director, supplier.Id, PurchaseRules.Unconfirmed, null, Guid.NewGuid(), Line("2", "60000", "120000", quantityUnit: null));
        Assert.Equal("lines[0].quantityUnit", (await AuthClient.AssertErrorAsync(missingUnit, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!.Keys.Single());
        var missingBasis = await PostAsync(director, supplier.Id, PurchaseRules.Unconfirmed, null, Guid.NewGuid(), Line("2", "60000", "120000", priceBasis: " "));
        Assert.Equal("lines[0].priceBasis", (await AuthClient.AssertErrorAsync(missingBasis, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!.Keys.Single());
        var excess = await PostAsync(director, supplier.Id, PurchaseRules.Unconfirmed, null, Guid.NewGuid(), Line("1.1234567", "1", "1"));
        Assert.Equal("lines[0].quantity", (await AuthClient.AssertErrorAsync(excess, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!.Keys.Single());
        var fraction = await PostAsync(director, supplier.Id, PurchaseRules.Unconfirmed, null, Guid.NewGuid(), Line("2", "10.5", "21.0"));
        Assert.Equal("lines[0].lineTotal", (await AuthClient.AssertErrorAsync(fraction, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!.Keys.Single());
        var silent = await PostAsync(director, supplier.Id, PurchaseRules.Unconfirmed, null, Guid.NewGuid(), Line("2.5", "10.5", "26"));
        Assert.Contains("not rounded", (await AuthClient.AssertErrorAsync(silent, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["lines[0].lineTotal"][0], StringComparison.Ordinal);
        var missingReason = await PostAsync(director, supplier.Id, PurchaseRules.Unconfirmed, null, Guid.NewGuid(), Line("2.5", "10.5", "26", confirm: true));
        Assert.Equal("lines[0].discrepancyReason", (await AuthClient.AssertErrorAsync(missingReason, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!.Keys.Single());
        await AuthClient.AssertErrorAsync(await PostAsync(director, supplier.Id, PurchaseRules.Unconfirmed, "0", Guid.NewGuid(), Line("2", "60000", "120000")), HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        await AuthClient.AssertErrorAsync(await PostAsync(director, supplier.Id, PurchaseRules.Confirmed, "20.4", Guid.NewGuid(), Line("2", "60000", "120000")), HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        await AuthClient.AssertErrorAsync(await PostAsync(director, supplier.Id, PurchaseRules.Confirmed, "120001", Guid.NewGuid(), Line("2", "60000", "120000")), HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        await AuthClient.AssertErrorAsync(await PostAsync(director, inactive.Id, PurchaseRules.Unconfirmed, null, Guid.NewGuid(), Line("2", "60000", "120000")), HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        await AuthClient.AssertErrorAsync(await PostAsync(director, clientOnly.Id, PurchaseRules.Unconfirmed, null, Guid.NewGuid(), Line("2", "60000", "120000")), HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal(0, await CountAsync("purchasing.purchases"));
        Assert.Equal(0, await CountAsync("finance.obligations"));

        var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
        var view = permissions.Single(permission => permission.Code == PermissionCatalog.ViewActualCostCode).Id;
        var record = permissions.Single(permission => permission.Code == PermissionCatalog.RecordPurchasesCode).Id;
        var allocate = permissions.Single(permission => permission.Code == PermissionCatalog.AllocatePurchaseCostsCode).Id;
        var prices = permissions.Single(permission => permission.Code == PermissionCatalog.ViewSupplierPricesCode).Id;
        var viewerRole = await CreateRoleAsync(director, "Cost viewer", [view]);
        var recorderRole = await CreateRoleAsync(director, "Purchase recorder", [record]);
        var allocatorRole = await CreateRoleAsync(director, "Allocator", [allocate]);
        var priceRole = await CreateRoleAsync(director, "Price viewer", [prices]);
        await CreateUserAsync(director, "viewer", [viewerRole]);
        await CreateUserAsync(director, "recorder", [recorderRole]);
        await CreateUserAsync(director, "allocator", [allocatorRole]);
        await CreateUserAsync(director, "prices", [priceRole]);

        using var viewer = await SignedInAsync("viewer");
        using var recorder = await SignedInAsync("recorder");
        using var allocator = await SignedInAsync("allocator");
        using var priceViewer = await SignedInAsync("prices");
        await AuthClient.AssertErrorAsync(await priceViewer.GetAsync("/api/purchasing/purchases?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(await allocator.GetAsync("/api/purchasing/purchases?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(await PostAsync(allocator, supplier.Id, PurchaseRules.Unconfirmed, null, Guid.NewGuid(), Line("2", "60000", "120000")), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var forged = await PostAsync(recorder, supplier.Id, PurchaseRules.Confirmed, "0", Guid.NewGuid(), Line("2", "60000", "120000"));
        var forgedError = await AuthClient.AssertErrorAsync(forged, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.Contains("Director", forgedError.Message, StringComparison.Ordinal);
        Assert.Equal(0, await CountAsync("purchasing.purchases"));

        var unknown = await CreateAsync(recorder, supplier.Id, PurchaseRules.Unconfirmed, null, Guid.NewGuid(), new { actualCost = "1", payableAmount = "1" }, Line("2.5", "10.50", "26", confirm: true, reason: "Supplier invoice says 26."), Line("1.123456", "1.000001", "1", confirm: true, reason: "The reference is not a whole dram."), Line("2", "60000.000000", "120000", specifications: "Exact boards"));
        Assert.Equal("unconfirmed", unknown.TaxState);
        Assert.Null(unknown.RecoverableAmount);
        Assert.Equal("120027", unknown.SupplierTotal);
        Assert.Equal("120027", unknown.ActualCost);
        Assert.Equal("120027", unknown.UnallocatedAmount);
        Assert.Equal("120027", unknown.Payable.Amount);
        Assert.Equal("AMD", unknown.Payable.Currency);
        Assert.Equal(3, unknown.Lines.Length);
        Assert.Equal("2.5", unknown.Lines[0].Quantity);
        Assert.Equal("sheet", unknown.Lines[0].QuantityUnit);
        Assert.Equal("per sheet", unknown.Lines[0].PriceBasis);
        Assert.Equal("10.50", unknown.Lines[0].UnitPrice);
        Assert.Equal("26.25", unknown.Lines[0].ReferenceAmount);
        Assert.Equal("26", unknown.Lines[0].LineTotal);
        Assert.Equal("1.123456", unknown.Lines[1].Quantity);
        Assert.Equal("1.000001", unknown.Lines[1].UnitPrice);
        Assert.Equal("1.123457123456", unknown.Lines[1].ReferenceAmount);
        Assert.Equal("60000.000000", unknown.Lines[2].UnitPrice);
        Assert.Equal("120000", unknown.Lines[2].ReferenceAmount);
        var unknownJson = await recorder.GetStringAsync($"/api/purchasing/purchases/{unknown.Id}", TestContext.Current.CancellationToken);
        Assert.Contains("\"recoverableAmount\":null", unknownJson, StringComparison.Ordinal);
        Assert.DoesNotContain("paidNow", unknownJson, StringComparison.OrdinalIgnoreCase);

        var confirmedZero = await CreateAsync(director, supplier.Id, PurchaseRules.Confirmed, "0", Guid.NewGuid(), null, Line("2", "60000", "120000"));
        Assert.Equal("confirmed", confirmedZero.TaxState);
        Assert.Equal("0", confirmedZero.RecoverableAmount);
        Assert.Equal("120000", confirmedZero.ActualCost);
        Assert.Equal("120000", confirmedZero.Payable.Amount);
        var positive = await CreateAsync(director, supplier.Id, PurchaseRules.Confirmed, "20000", Guid.NewGuid(), null, Line("2", "60000", "120000"));
        Assert.Equal("20000", positive.RecoverableAmount);
        Assert.Equal("100000", positive.ActualCost);
        Assert.Equal("120000", positive.SupplierTotal);
        Assert.Equal("120000", positive.Payable.Amount);

        var listed = await viewer.GetFromJsonAsync<PurchasePage>($"/api/purchasing/purchases?pageSize=50&search={Uri.EscapeDataString("Board")}", TestContext.Current.CancellationToken);
        Assert.Equal(3, listed!.Total);
        Assert.Contains(listed.Items, item => item.Id == unknown.Id && item.TaxState == "unconfirmed" && item.RecoverableAmount is null && item.ActualCost == "120027");
        Assert.Contains(listed.Items, item => item.Id == confirmedZero.Id && item.RecoverableAmount == "0" && item.TaxState == "confirmed");
        await AuthClient.AssertErrorAsync(await PostAsync(viewer, supplier.Id, PurchaseRules.Unconfirmed, null, Guid.NewGuid(), Line("2", "60000", "120000")), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var stored = await db.PurchaseLines.SingleAsync(line => line.PurchaseId == unknown.Id && line.SortOrder == 1, TestContext.Current.CancellationToken);
        Assert.Equal(2.5m, stored.Quantity);
        Assert.Equal(10.50m, stored.UnitPrice);
        Assert.Equal("26.25", stored.ReferenceAmount);
        Assert.Equal("sheet", stored.QuantityUnit);
        Assert.Equal("per sheet", stored.PriceBasis);
        Assert.Equal(26m, stored.LineTotal);
        var payable = await db.Obligations.SingleAsync(row => row.OwnerId == positive.Id, TestContext.Current.CancellationToken);
        Assert.Equal(FinanceRules.SupplierPayable, payable.Kind);
        Assert.Equal("AMD", payable.Currency);
        var adjustments = await db.ObligationAdjustments.Where(row => row.ObligationId == payable.Id).ToListAsync(TestContext.Current.CancellationToken);
        var adjustment = Assert.Single(adjustments);
        Assert.Equal(120000m, adjustment.Delta);
        Assert.Equal(FinanceRules.OpeningPayableReason, adjustment.Reason);
        Assert.Null(adjustment.PriceVersionId);
        Assert.Equal(3, await db.Obligations.CountAsync(row => row.Kind == FinanceRules.SupplierPayable, TestContext.Current.CancellationToken));
        Assert.Equal(0, await db.Obligations.CountAsync(row => row.Kind == FinanceRules.CustomerReceivable, TestContext.Current.CancellationToken));
        Assert.Equal(movementsBefore, await CountAsync("finance.movements"));
        Assert.True(await AbsentPurchaseTablesAsync(db));
        await using (var connection = new NpgsqlConnection(fixture.ConnectionString))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var disable = connection.CreateCommand();
            disable.CommandText = "ALTER TABLE purchasing.purchase_lines DISABLE TRIGGER purchasing_purchase_lines_seal";
            await disable.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            try
            {
                await using var update = connection.CreateCommand();
                update.CommandText = "UPDATE purchasing.purchase_lines SET quantity_unit = NULL, price_basis = NULL WHERE purchase_id = @id";
                update.Parameters.AddWithValue("id", unknown.Id);
                await update.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            }
            finally
            {
                await using var enable = connection.CreateCommand();
                enable.CommandText = "ALTER TABLE purchasing.purchase_lines ENABLE TRIGGER purchasing_purchase_lines_seal";
                await enable.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            }
        }
        var historical = await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{unknown.Id}", TestContext.Current.CancellationToken);
        Assert.All(historical!.Lines, line => Assert.Null(line.QuantityUnit));
        Assert.All(historical.Lines, line => Assert.Null(line.PriceBasis));
        Assert.Equal("26.25", historical.Lines[0].ReferenceAmount);

        const string quantity = "999999999999";
        const string unitPrice = "999999999999.999999";
        var precise = await CreateAsync(director, supplier.Id, PurchaseRules.Unconfirmed, null, Guid.NewGuid(), null, Line(quantity, unitPrice, "1", confirm: true, reason: "The supplier total is whole AMD."));
        Assert.Equal("999999999998999999000000.000001", precise.Lines[0].ReferenceAmount);
        Assert.Equal("sheet", precise.Lines[0].QuantityUnit);
        await using (var preciseScope = fixture.Factory.Services.CreateAsyncScope())
        {
            var preciseDb = preciseScope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var storedReference = await preciseDb.PurchaseLines.SingleAsync(
                line => line.PurchaseId == precise.Id,
                TestContext.Current.CancellationToken);
            Assert.Equal(precise.Lines[0].ReferenceAmount, storedReference.ReferenceAmount);
            Assert.Equal(999999999999m, storedReference.Quantity);
            Assert.Equal(999999999999.999999m, storedReference.UnitPrice);
        }
        Assert.Equal(4, await CountAsync("purchasing.purchases"));
        Assert.Equal(4, await CountAsync("finance.obligations"));
        Assert.Equal(movementsBefore, await CountAsync("finance.movements"));
        Assert.True(await AbsentPurchaseTablesAsync());
    }

    [Fact]
    public async Task Recording_RollsBack_Replays_AndRecoversTheSamePurchase()
    {
        await fixture.ResetAsync();
        var movementsBefore = await CountAsync("finance.movements");
        using var director = await DirectorClientAsync();
        using var second = await SignedInAsync("director");
        var supplier = await CreateCompanyAsync(director, "Board mill", supplier: true, active: true);
        var failedKey = Guid.NewGuid();
        fixture.Factory.PurchaseFault.AfterPurchase = 1;
        var purchaseFault = await PostAsync(director, supplier.Id, PurchaseRules.Unconfirmed, null, failedKey, Line("2", "60000", "120000"));
        await AuthClient.AssertErrorAsync(purchaseFault, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        fixture.Factory.PurchaseFault.Clear();
        fixture.Factory.PurchaseFault.AfterPayable = 1;
        var payableFault = await PostAsync(director, supplier.Id, PurchaseRules.Unconfirmed, null, failedKey, Line("2", "60000", "120000"));
        await AuthClient.AssertErrorAsync(payableFault, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        fixture.Factory.PurchaseFault.Clear();
        Assert.Equal(0, await CountAsync("purchasing.purchases"));
        Assert.Equal(0, await CountAsync("finance.obligations"));

        var saved = await CreateAsync(director, supplier.Id, PurchaseRules.Unconfirmed, null, failedKey, null, Line("2", "60000", "120000"));
        var replay = await CreateAsync(director, supplier.Id, PurchaseRules.Unconfirmed, null, failedKey, null, Line("2", "60000", "120000"));
        Assert.Equal(saved.Id, replay.Id);
        Assert.Equal(saved.Payable.ObligationId, replay.Payable.ObligationId);
        var changed = await PostAsync(director, supplier.Id, PurchaseRules.Confirmed, "0", failedKey, Line("2", "60000", "120000"));
        await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        var changedBasis = await PostAsync(director, supplier.Id, PurchaseRules.Unconfirmed, null, failedKey, Line("2", "60000", "120000", priceBasis: "per 1000 sheets"));
        await AuthClient.AssertErrorAsync(changedBasis, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        Assert.Equal(1, await CountAsync("purchasing.purchases"));
        Assert.Equal(1, await CountAsync("finance.obligation_adjustments"));

        var recovered = await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/recoveries/{failedKey}", TestContext.Current.CancellationToken);
        Assert.Equal(saved.Id, recovered!.Id);
        Assert.Equal(1, await CountAsync("finance.obligations"));
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var idempotency = await db.IdempotencyRecords.SingleAsync(
                row => row.CommandType == PurchaseRules.RecordCommand && row.IdempotencyKey == failedKey,
                TestContext.Current.CancellationToken);
            Assert.Equal("financial", idempotency.CommandClass);
            Assert.Null(idempotency.ExpiresAt);
            Assert.Equal(saved.Id, idempotency.ResourceId);
        }

        var raceKey = Guid.NewGuid();
        var (entered, release) = ArmHold();
        try
        {
            var first = PostAsync(director, supplier.Id, PurchaseRules.Unconfirmed, null, raceKey, Line("3", "10", "30"));
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            var waiting = await PostAsync(second, supplier.Id, PurchaseRules.Unconfirmed, null, raceKey, Line("3", "10", "30"));
            await AuthClient.AssertErrorAsync(waiting, HttpStatusCode.Conflict, ErrorCodes.IdempotencyInProgress);
            release.TrySetResult();
            var committed = await ReadAsync(await first);
            Assert.Equal(committed.Id, (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/recoveries/{raceKey}", TestContext.Current.CancellationToken))!.Id);
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.PurchaseFault.Clear();
        }

        Assert.Equal(2, await CountAsync("purchasing.purchases"));
        Assert.Equal(2, await CountAsync("finance.obligations"));

        var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
        var record = permissions.Single(permission => permission.Code == PermissionCatalog.RecordPurchasesCode).Id;
        var roles = (await director.GetFromJsonAsync<RoleRow[]>("/api/access/roles", TestContext.Current.CancellationToken))!;
        var directorRole = roles.Single(role => role.IsSystem).Id;
        await CreateUserAsync(director, "buyer", [directorRole]);
        using var buyer = await SignedInAsync("buyer");
        var buyerKey = Guid.NewGuid();
        var confirmed = await CreateAsync(buyer, supplier.Id, PurchaseRules.Confirmed, "10", buyerKey, null, Line("4", "10", "40"));
        Guid buyerId;
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            buyerId = await db.Users.Where(user => user.Username == "buyer").Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
        }

        var recorderRole = await CreateRoleAsync(director, "Recorder only", [record]);
        var demote = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/users/{buyerId}", new { username = "buyer", isActive = true, roleIds = new[] { recorderRole } });
        Assert.Equal(HttpStatusCode.OK, demote.StatusCode);
        var replayDenied = await PostAsync(buyer, supplier.Id, PurchaseRules.Confirmed, "10", buyerKey, Line("4", "10", "40"));
        Assert.Contains("Director", (await AuthClient.AssertErrorAsync(replayDenied, HttpStatusCode.Forbidden, ErrorCodes.Forbidden)).Message, StringComparison.Ordinal);
        await AuthClient.AssertErrorAsync(await buyer.GetAsync($"/api/purchasing/purchases/recoveries/{buyerKey}", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var stillThere = await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{confirmed.Id}", TestContext.Current.CancellationToken);
        Assert.Equal("10", stillThere!.RecoverableAmount);
        Assert.Equal("30", stillThere.ActualCost);
        Assert.Equal("40", stillThere.Payable.Amount);
        Assert.Equal(3, await CountAsync("purchasing.purchases"));
        Assert.Equal(3, await CountAsync("finance.obligation_adjustments"));
        Assert.Equal(movementsBefore, await CountAsync("finance.movements"));
        Assert.True(await AbsentPurchaseTablesAsync());
    }

    private (TaskCompletionSource Entered, TaskCompletionSource Release) ArmHold()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Factory.PurchaseFault.ArmLock(entered, release.Task);
        return (entered, release);
    }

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
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username, password = username == "director" ? Password : ClerkPassword })).StatusCode);
        return client;
    }

    private static async Task<PurchaseDetail> CreateAsync(HttpClient client, Guid supplierId, string taxState, string? recoverable, Guid key, object? extra, params object[] lines)
    {
        var response = extra is null
            ? await PostAsync(client, supplierId, taxState, recoverable, key, lines)
            : await PostWithExtraAsync(client, supplierId, taxState, recoverable, key, extra, lines);
        return await ReadAsync(response);
    }

    private static async Task<PurchaseDetail> ReadAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<PurchaseDetail>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid supplierId, string taxState, string? recoverable, Guid key, params object[] lines) =>
        SendAsync(client, supplierId, taxState, recoverable, key, lines, null);

    private static Task<HttpResponseMessage> PostWithExtraAsync(HttpClient client, Guid supplierId, string taxState, string? recoverable, Guid key, object extra, params object[] lines) =>
        SendAsync(client, supplierId, taxState, recoverable, key, lines, extra);

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, Guid supplierId, string taxState, string? recoverable, Guid key, object[] lines, object? extra)
    {
        var body = new Dictionary<string, object?>
        {
            ["supplierId"] = supplierId,
            ["purchasedOn"] = "2026-10-15",
            ["taxState"] = taxState,
            ["recoverableAmount"] = recoverable,
            ["idempotencyKey"] = key,
            ["lines"] = lines,
        };
        if (extra is not null)
        {
            foreach (var property in extra.GetType().GetProperties())
            {
                body[property.Name] = property.GetValue(extra);
            }
        }

        return AuthClient.PostAsync(client, "/api/purchasing/purchases", body);
    }

    private static object Line(
        string quantity,
        string unitPrice,
        string lineTotal,
        bool confirm = false,
        string? reason = null,
        string? specifications = "Boards",
        string? quantityUnit = "sheet",
        string? priceBasis = "per sheet") =>
        new { specifications, quantityUnit, priceBasis, quantity, unitPrice, lineTotal, confirmDiscrepancy = confirm, discrepancyReason = reason };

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

    private static async Task<Guid> CreateRoleAsync(HttpClient client, string name, Guid[] permissionIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/roles", new { name, permissionIds });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return (await response.Content.ReadFromJsonAsync<RoleBody>(TestContext.Current.CancellationToken))!.Id;
    }

    private static async Task CreateUserAsync(HttpClient client, string username, Guid[] roleIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/users", new { username, password = ClerkPassword, isActive = true, roleIds });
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

    private async Task<bool> AbsentPurchaseTablesAsync(LithographDbContext? db = null)
    {
        if (db is not null)
        {
            return await QueryAbsentPurchaseTablesAsync(db);
        }

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        return await QueryAbsentPurchaseTablesAsync(scope.ServiceProvider.GetRequiredService<LithographDbContext>());
    }

    private static async Task<bool> QueryAbsentPurchaseTablesAsync(LithographDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT to_regclass('finance.payments') IS NULL
               AND to_regclass('warehouse.movements') IS NULL
               AND to_regclass('warehouse.stock_movements') IS NULL
            """;
        return Convert.ToBoolean(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record RoleRow(Guid Id, bool IsSystem);

    private sealed record RoleBody(Guid Id);

    private sealed record CompanyBody(Guid Id);

    private sealed record PurchasePage(PurchaseItem[] Items, int Total);

    private sealed record PurchaseItem(Guid Id, string TaxState, string? RecoverableAmount, string ActualCost);

    private sealed record PurchaseDetail(
        Guid Id,
        string SupplierTotal,
        string TaxState,
        string? RecoverableAmount,
        string ActualCost,
        string UnallocatedAmount,
        PurchaseLine[] Lines,
        PurchasePayable Payable);

    private sealed record PurchaseLine(string Quantity, string UnitPrice, string ReferenceAmount, string LineTotal, string? QuantityUnit, string? PriceBasis);

    private sealed record PurchasePayable(Guid ObligationId, string Amount, string Currency);
}
