using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class PurchaseCorrectionTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";

    [Fact]
    public async Task Correction_KeepsTheOriginalAndAdjustsThePayableByTheSupplierDelta()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "Correction mill");
        var purchase = await CreatePurchaseAsync(director, company.Id);
        await SaveAllocationAsync(director, purchase.Id, 0, Overhead("40"));

        var increased = await CorrectAsync(director, purchase.Id, 0, "130", PurchaseRules.Unconfirmed, null, "Supplier added freight.");
        Assert.Equal("130", increased.SupplierTotal);
        Assert.Equal("130", increased.ActualCost);
        Assert.Equal("40", increased.AllocatedAmount);
        Assert.Equal("90", increased.UnallocatedAmount);
        Assert.Equal("130", increased.Payable.Amount);
        Assert.Equal(1, increased.CorrectionSequence);
        Assert.Equal("100", increased.OriginalSupplierTotal);
        Assert.Equal("100", increased.OriginalActualCost);
        Assert.Equal("100", increased.Lines.Single().LineTotal);
        Assert.Equal("30", increased.Corrections.Single().PayableDelta);
        Assert.Equal("100", increased.Corrections.Single().PreviousSupplierTotal);

        var decreased = await CorrectAsync(director, purchase.Id, 1, "110", PurchaseRules.Unconfirmed, null, "Supplier removed part of the freight.");
        Assert.Equal("110", decreased.SupplierTotal);
        Assert.Equal("-20", decreased.Corrections.Single(row => row.Sequence == 2).PayableDelta);
        Assert.Equal("110", decreased.Payable.Amount);
        Assert.Equal("70", decreased.UnallocatedAmount);

        var confirmed = await CorrectAsync(director, purchase.Id, 2, "110", PurchaseRules.Confirmed, "10", "Confirm recoverable tax of 10.");
        Assert.Equal(PurchaseRules.Confirmed, confirmed.TaxState);
        Assert.Equal("10", confirmed.RecoverableAmount);
        Assert.Equal("100", confirmed.ActualCost);
        Assert.Equal("60", confirmed.UnallocatedAmount);
        Assert.Equal("110", confirmed.Payable.Amount);
        Assert.Null(confirmed.Corrections.Single(row => row.Sequence == 3).PayableDelta);
        Assert.Equal("40", confirmed.AllocatedAmount);

        var zero = await CorrectAsync(director, purchase.Id, 3, "110", PurchaseRules.Confirmed, "0", "None of this tax is recoverable.");
        Assert.Equal("0", zero.RecoverableAmount);
        Assert.Equal("110", zero.ActualCost);
        Assert.Equal("70", zero.UnallocatedAmount);
        Assert.Equal("110", zero.Payable.Amount);
        Assert.Equal(4, zero.Corrections.Length);

        var below = await PostCorrectionAsync(director, purchase.Id, 4, Guid.NewGuid(), "30", PurchaseRules.Unconfirmed, null, "Try to ignore the allocations.");
        Assert.Contains("Reduce the allocations", (await AuthClient.AssertErrorAsync(below, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["supplierTotal"][0], StringComparison.Ordinal);
        var unchanged = (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))!;
        Assert.Equal("110", unchanged.SupplierTotal);
        Assert.Equal("0", unchanged.RecoverableAmount);
        Assert.Equal("40", unchanged.AllocatedAmount);
        Assert.Equal(1, unchanged.AllocationSequence);

        var listed = (await director.GetFromJsonAsync<PurchasePage>($"/api/purchasing/purchases", TestContext.Current.CancellationToken))!;
        var item = listed.Items.Single();
        Assert.Equal("110", item.SupplierTotal);
        Assert.Equal("110", item.ActualCost);
        Assert.Equal("70", item.UnallocatedAmount);

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var stored = await db.Purchases.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(100m, stored.SupplierTotal);
        Assert.Equal(PurchaseRules.Unconfirmed, stored.TaxState);
        Assert.Null(stored.RecoverableAmount);
        Assert.Equal(100m, stored.ActualCost);
        Assert.Equal(100m, await db.PurchaseLines.Select(line => line.LineTotal).SingleAsync(TestContext.Current.CancellationToken));
        Assert.Equal(4, await db.PurchaseCorrections.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.Obligations.CountAsync(row => row.Kind == "supplier_payable", TestContext.Current.CancellationToken));
        var linked = await db.ObligationAdjustments.Where(row => row.CorrectionId != null).OrderBy(row => row.Delta).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, linked.Count);
        Assert.Equal([-20m, 30m], linked.Select(row => row.Delta).ToArray());
        Assert.Equal(3, await db.ObligationAdjustments.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await db.SupplierQuotationVersions.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await db.CalculationResults.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.CostAllocationRevisions.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Correction_RollsBackRecoversAndRejectsAStaleOrUnauthorizedRetry()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var second = await SignedInAsync("director");
        var company = await CreateCompanyAsync(director, "Recovery mill");
        var purchase = await CreatePurchaseAsync(director, company.Id);
        var failedKey = Guid.NewGuid();
        fixture.Factory.CorrectionFault.AfterCorrection = 1;
        var failed = await PostCorrectionAsync(director, purchase.Id, 0, failedKey, "120", PurchaseRules.Unconfirmed, null, "First attempt.");
        await AuthClient.AssertErrorAsync(failed, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        fixture.Factory.CorrectionFault.Clear();
        Assert.Equal(0, await CountAsync("purchasing.purchase_corrections"));
        Assert.Equal(1, await CountAsync("finance.obligation_adjustments"));

        fixture.Factory.CorrectionFault.AfterPayable = 1;
        var payableFault = await PostCorrectionAsync(director, purchase.Id, 0, failedKey, "120", PurchaseRules.Unconfirmed, null, "First attempt.");
        await AuthClient.AssertErrorAsync(payableFault, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        fixture.Factory.CorrectionFault.Clear();
        Assert.Equal(0, await CountAsync("purchasing.purchase_corrections"));
        Assert.Equal(1, await CountAsync("finance.obligation_adjustments"));

        var saved = await CorrectAsync(director, purchase.Id, 0, "120", PurchaseRules.Unconfirmed, null, "First attempt.", failedKey);
        var replay = await CorrectAsync(director, purchase.Id, 0, "120", PurchaseRules.Unconfirmed, null, "First attempt.", failedKey);
        Assert.Equal(saved.Id, replay.Id);
        Assert.Equal("120", replay.Payable.Amount);
        Assert.Equal(1, await CountAsync("purchasing.purchase_corrections"));
        var changed = await PostCorrectionAsync(director, purchase.Id, 0, failedKey, "140", PurchaseRules.Unconfirmed, null, "First attempt.");
        await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        Assert.Equal("120", (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))!.SupplierTotal);

        var recovered = (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/correction-recoveries/{failedKey}", TestContext.Current.CancellationToken))!;
        Assert.Equal(saved.Id, recovered.Id);
        Assert.Equal("120", recovered.SupplierTotal);
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var idempotency = await db.IdempotencyRecords.SingleAsync(
                row => row.CommandType == PurchaseRules.CorrectCommand && row.IdempotencyKey == failedKey,
                TestContext.Current.CancellationToken);
            Assert.Equal("financial", idempotency.CommandClass);
            Assert.Null(idempotency.ExpiresAt);
            Assert.Equal(PurchaseRules.CorrectionResource, idempotency.ResourceType);
        }

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Factory.CorrectionFault.ArmLock(entered, release.Task);
        var overlapKey = Guid.NewGuid();
        try
        {
            var first = PostCorrectionAsync(director, purchase.Id, 1, overlapKey, "150", PurchaseRules.Unconfirmed, null, "Overlap.");
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            var waiting = await PostCorrectionAsync(second, purchase.Id, 1, overlapKey, "150", PurchaseRules.Unconfirmed, null, "Overlap.");
            await AuthClient.AssertErrorAsync(waiting, HttpStatusCode.Conflict, ErrorCodes.IdempotencyInProgress);
            release.TrySetResult();
            var committed = await ReadAsync(await first);
            Assert.Equal(committed.Id, (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/correction-recoveries/{overlapKey}", TestContext.Current.CancellationToken))!.Id);
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.CorrectionFault.Clear();
        }

        var stale = await PostCorrectionAsync(second, purchase.Id, 1, Guid.NewGuid(), "160", PurchaseRules.Unconfirmed, null, "Stale base.");
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        Assert.Equal("150", (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))!.SupplierTotal);

        var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
        var record = permissions.Single(permission => permission.Code == PermissionCatalog.RecordPurchasesCode).Id;
        var recorderRole = await CreateRoleAsync(director, "Recorder only", [record]);
        await CreateUserAsync(director, "recorder", [recorderRole]);
        using var recorder = await SignedInAsync("recorder");
        var denied = await PostCorrectionAsync(recorder, purchase.Id, 2, Guid.NewGuid(), "170", PurchaseRules.Unconfirmed, null, "Not a director.");
        Assert.Contains("Director", (await AuthClient.AssertErrorAsync(denied, HttpStatusCode.Forbidden, ErrorCodes.Forbidden)).Message, StringComparison.Ordinal);

        var roles = (await director.GetFromJsonAsync<RoleRow[]>("/api/access/roles", TestContext.Current.CancellationToken))!;
        var directorRole = roles.Single(role => role.IsSystem).Id;
        await CreateUserAsync(director, "buyer", [directorRole]);
        using var buyer = await SignedInAsync("buyer");
        var buyerKey = Guid.NewGuid();
        var buyerCorrection = await CorrectAsync(buyer, purchase.Id, 2, "180", PurchaseRules.Unconfirmed, null, "Buyer correction.", buyerKey);
        Guid buyerId;
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            buyerId = await db.Users.Where(user => user.Username == "buyer").Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
            Assert.Equal(buyerId, await db.PurchaseCorrections.Where(row => row.IdempotencyKey == buyerKey).Select(row => row.ActorUserId).SingleAsync(TestContext.Current.CancellationToken));
        }

        var demote = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/users/{buyerId}", new { username = "buyer", isActive = true, roleIds = new[] { recorderRole } });
        Assert.Equal(HttpStatusCode.OK, demote.StatusCode);
        var replayDenied = await PostCorrectionAsync(buyer, purchase.Id, 2, buyerKey, "180", PurchaseRules.Unconfirmed, null, "Buyer correction.");
        Assert.Contains("Director", (await AuthClient.AssertErrorAsync(replayDenied, HttpStatusCode.Forbidden, ErrorCodes.Forbidden)).Message, StringComparison.Ordinal);
        await AuthClient.AssertErrorAsync(await buyer.GetAsync($"/api/purchasing/purchases/correction-recoveries/{buyerKey}", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var stillThere = (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))!;
        Assert.Equal(buyerCorrection.SupplierTotal, stillThere.SupplierTotal);
        Assert.Equal("180", stillThere.Payable.Amount);

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var runner = scope.ServiceProvider.GetRequiredService<ICommandRunner>();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            await Assert.ThrowsAsync<ModuleWriteException>(() => runner.RunAsync(async (context, token) =>
            {
                var row = await db.Purchases.SingleAsync(token);
                row.SupplierTotal = 1;
                await context.FlushAsync(ModuleNames.Purchasing, token);
            }, TestContext.Current.CancellationToken));
        }

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var runner = scope.ServiceProvider.GetRequiredService<ICommandRunner>();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            await Assert.ThrowsAsync<ModuleWriteException>(() => runner.RunAsync(async (context, token) =>
            {
                var row = await db.PurchaseCorrections.OrderBy(correction => correction.Sequence).FirstAsync(token);
                row.Reason = "mutated";
                await context.FlushAsync(ModuleNames.Purchasing, token);
            }, TestContext.Current.CancellationToken));
        }

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var token = TestContext.Current.CancellationToken;
            var correctionUpdate = await Record.ExceptionAsync(() => db.Database.ExecuteSqlRawAsync("UPDATE purchasing.purchase_corrections SET reason = 'mutated'", token));
            var purchaseUpdate = await Record.ExceptionAsync(() => db.Database.ExecuteSqlRawAsync("UPDATE purchasing.purchases SET supplier_total = 1", token));
            var lineUpdate = await Record.ExceptionAsync(() => db.Database.ExecuteSqlRawAsync("UPDATE purchasing.purchase_lines SET line_total = 1", token));
            var adjustmentUpdate = await Record.ExceptionAsync(() => db.Database.ExecuteSqlRawAsync("UPDATE finance.obligation_adjustments SET delta = 1", token));
            Assert.Contains("cannot be changed", correctionUpdate!.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("cannot be changed", purchaseUpdate!.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("cannot be changed", lineUpdate!.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("cannot be changed", adjustmentUpdate!.Message, StringComparison.OrdinalIgnoreCase);
        }

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            Assert.Equal(100m, await db.Purchases.Select(row => row.SupplierTotal).SingleAsync(TestContext.Current.CancellationToken));
            Assert.Equal(100m, await db.PurchaseLines.Select(row => row.LineTotal).SingleAsync(TestContext.Current.CancellationToken));
            Assert.DoesNotContain("mutated", await db.PurchaseCorrections.Select(row => row.Reason).ToListAsync(TestContext.Current.CancellationToken));
            Assert.DoesNotContain(1m, await db.ObligationAdjustments.Select(row => row.Delta).ToListAsync(TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task Correction_StaysCoherentWithAConcurrentAllocationOrRead()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var second = await SignedInAsync("director");
        var company = await CreateCompanyAsync(director, "Race mill");
        var purchase = await CreatePurchaseAsync(director, company.Id);
        var allocation = await SaveAllocationAsync(director, purchase.Id, 0, Overhead("40"));
        var allocationId = allocation.Allocations.Single().Id;

        var allocationEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allocationRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Factory.AllocationFault.ArmLock(allocationEntered, allocationRelease.Task);
        try
        {
            var saving = PostAllocationAsync(second, purchase.Id, 1, Guid.NewGuid(), Overhead("80", allocationId));
            await allocationEntered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            var correcting = PostCorrectionAsync(director, purchase.Id, 0, Guid.NewGuid(), "50", PurchaseRules.Unconfirmed, null, "Too low for the allocation being saved.");
            allocationRelease.TrySetResult();
            var savedAllocation = await ReadAsync(await saving);
            var rejected = await correcting;
            Assert.Equal("80", savedAllocation.AllocatedAmount);
            Assert.Contains("Reduce the allocations", (await AuthClient.AssertErrorAsync(rejected, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["supplierTotal"][0], StringComparison.Ordinal);
        }
        finally
        {
            allocationRelease.TrySetResult();
            fixture.Factory.AllocationFault.Clear();
        }

        var afterAllocation = (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))!;
        Assert.Equal("100", afterAllocation.ActualCost);
        Assert.Equal("80", afterAllocation.AllocatedAmount);
        Assert.Equal("100", afterAllocation.Payable.Amount);

        var correctionEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var correctionRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Factory.CorrectionFault.ArmLock(correctionEntered, correctionRelease.Task);
        try
        {
            var correcting = PostCorrectionAsync(director, purchase.Id, 0, Guid.NewGuid(), "90", PurchaseRules.Unconfirmed, null, "Lower the supplier total.");
            await correctionEntered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            var saving = PostAllocationAsync(second, purchase.Id, afterAllocation.AllocationSequence, Guid.NewGuid(), Overhead("95", allocationId));
            correctionRelease.TrySetResult();
            var corrected = await ReadAsync(await correcting);
            var rejectedAllocation = await saving;
            Assert.Equal("90", corrected.SupplierTotal);
            Assert.Equal("90", corrected.Payable.Amount);
            Assert.Contains("actual cost", (await AuthClient.AssertErrorAsync(rejectedAllocation, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["lines"][0], StringComparison.Ordinal);
        }
        finally
        {
            correctionRelease.TrySetResult();
            fixture.Factory.CorrectionFault.Clear();
        }

        var kept = (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))!;
        Assert.Equal("80", kept.AllocatedAmount);
        Assert.Equal("90", kept.ActualCost);
        Assert.Equal("10", kept.UnallocatedAmount);

        var readEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var readRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Factory.AllocationReadFault.ArmLock(readEntered, readRelease.Task);
        try
        {
            var reading = director.GetAsync($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken);
            await readEntered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            var newer = await CorrectAsync(second, purchase.Id, kept.CorrectionSequence, "90", PurchaseRules.Confirmed, "5", "Confirm a small recoverable amount.");
            Assert.Equal(kept.CorrectionSequence + 1, newer.CorrectionSequence);
            Assert.Equal("90", newer.Payable.Amount);
            Assert.Equal("85", newer.ActualCost);
            readRelease.TrySetResult();
            var paused = await ReadAsync(await reading);
            Assert.Equal(kept.CorrectionSequence, paused.CorrectionSequence);
            Assert.Equal(kept.SupplierTotal, paused.SupplierTotal);
            Assert.Equal(kept.ActualCost, paused.ActualCost);
            Assert.Equal(kept.AllocatedAmount, paused.AllocatedAmount);
            Assert.Equal(kept.UnallocatedAmount, paused.UnallocatedAmount);
            Assert.Equal(kept.Payable.Amount, paused.Payable.Amount);
            Assert.Equal(kept.Corrections.Length, paused.Corrections.Length);
        }
        finally
        {
            readRelease.TrySetResult();
            fixture.Factory.AllocationReadFault.Clear();
        }

        var fresh = (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))!;
        Assert.Equal("90", fresh.SupplierTotal);
        Assert.Equal("85", fresh.ActualCost);
        Assert.Equal("90", fresh.Payable.Amount);
        Assert.Equal("80", fresh.AllocatedAmount);
        Assert.Equal(kept.CorrectionSequence + 1, fresh.CorrectionSequence);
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
        var password = username == "director" ? Password : ClerkPassword;
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username, password = password })).StatusCode);
        return client;
    }

    private static async Task<PurchaseDetail> CreatePurchaseAsync(HttpClient client, Guid supplierId)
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
                    specifications = "paper",
                    quantityUnit = "sheet",
                    priceBasis = "per sheet",
                    quantity = "1",
                    unitPrice = "100",
                    lineTotal = "100",
                    confirmDiscrepancy = false,
                    discrepancyReason = (string?)null,
                },
            },
        });
        return await ReadAsync(response);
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

    private static async Task<PurchaseDetail> SaveAllocationAsync(HttpClient client, Guid purchaseId, int sequence, object line) =>
        await ReadAsync(await PostAllocationAsync(client, purchaseId, sequence, Guid.NewGuid(), line));

    private static Task<HttpResponseMessage> PostAllocationAsync(HttpClient client, Guid purchaseId, int sequence, Guid key, object line) =>
        AuthClient.PostAsync(client, $"/api/purchasing/purchases/{purchaseId}/allocations", new { expectedSequence = sequence, idempotencyKey = key, lines = new[] { line } });

    private static object Overhead(string amount, Guid? allocationId = null) =>
        new { allocationId, targetKind = AllocationTargets.Overhead, orderId = (Guid?)null, projectId = (Guid?)null, purchaseLineId = (Guid?)null, amount };

    private static async Task<PurchaseDetail> CorrectAsync(
        HttpClient client,
        Guid purchaseId,
        int sequence,
        string supplierTotal,
        string taxState,
        string? recoverable,
        string reason,
        Guid? key = null) =>
        await ReadAsync(await PostCorrectionAsync(client, purchaseId, sequence, key ?? Guid.NewGuid(), supplierTotal, taxState, recoverable, reason));

    private static Task<HttpResponseMessage> PostCorrectionAsync(
        HttpClient client,
        Guid purchaseId,
        int sequence,
        Guid key,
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
            idempotencyKey = key,
        });

    private static async Task<PurchaseDetail> ReadAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<PurchaseDetail>(TestContext.Current.CancellationToken))!;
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

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record RoleRow(Guid Id, bool IsSystem);

    private sealed record RoleBody(Guid Id);

    private sealed record CompanyRow(Guid Id);

    private sealed record PurchasePage(PurchaseListItem[] Items);

    private sealed record PurchaseListItem(Guid Id, string SupplierTotal, string ActualCost, string UnallocatedAmount);

    private sealed record PurchaseDetail(
        Guid Id,
        string SupplierTotal,
        string TaxState,
        string? RecoverableAmount,
        string ActualCost,
        string UnallocatedAmount,
        string AllocatedAmount,
        int AllocationSequence,
        int CorrectionSequence,
        string OriginalSupplierTotal,
        string OriginalActualCost,
        PurchaseCorrectionRow[] Corrections,
        PurchaseLineRow[] Lines,
        PurchasePayable Payable,
        AllocationRow[] Allocations);

    private sealed record PurchaseCorrectionRow(int Sequence, string SupplierTotal, string PreviousSupplierTotal, string? PayableDelta, string ActualCost, string Reason);

    private sealed record PurchaseLineRow(string LineTotal);

    private sealed record PurchasePayable(string Amount);

    private sealed record AllocationRow(Guid Id, string Amount);
}
