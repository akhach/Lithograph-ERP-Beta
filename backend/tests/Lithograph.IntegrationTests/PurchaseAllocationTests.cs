using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class PurchaseAllocationTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";

    [Fact]
    public async Task Allocation_CapsActualCost_KeepsHistory_AndCountsAProjectOnce()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "Allocation mill");
        var orderType = await CreateOrderTypeAsync(director, "Allocation type");
        var project = await CreateProjectAsync(director, company.Id, "Parent job");
        var childOne = await CreateChildAsync(director, project.Id, orderType.Id, "Child banner one");
        var childTwo = await CreateChildAsync(director, project.Id, orderType.Id, "Child banner two");
        var finished = await CreateChildAsync(director, project.Id, orderType.Id, "Finished child");
        var pricedOrder = await CreateOrderAsync(director, company.Id, orderType.Id, "Priced piece");
        var cancelled = await CreateProjectAsync(director, company.Id, "Closed job");
        var priced = await GetOrderAsync(director, pricedOrder.Id);
        await AgreeAsync(director, priced.Id, priced.Version, 88001m);
        var beforeFinish = await GetOrderAsync(director, finished.Id);
        var finishedOrder = await FinishOrderAsync(director, beforeFinish.Id, beforeFinish.Version);
        var beforeCancel = await GetProjectAsync(director, cancelled.Id);
        var cancelledProject = await CancelProjectAsync(director, beforeCancel.Id, beforeCancel.Version);
        Assert.Equal(DerivedWorkStatus.Finished, finishedOrder.DerivedStatus);
        Assert.Equal(DerivedWorkStatus.Cancelled, cancelledProject.DerivedStatus);

        var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
        var view = permissions.Single(permission => permission.Code == PermissionCatalog.ViewActualCostCode).Id;
        var record = permissions.Single(permission => permission.Code == PermissionCatalog.RecordPurchasesCode).Id;
        var allocate = permissions.Single(permission => permission.Code == PermissionCatalog.AllocatePurchaseCostsCode).Id;
        var viewWork = permissions.Single(permission => permission.Code == PermissionCatalog.ViewWorkCode).Id;
        await CreateUserAsync(director, "viewer", [await CreateRoleAsync(director, "Cost viewer", [view])]);
        await CreateUserAsync(director, "recorder", [await CreateRoleAsync(director, "Purchase recorder", [record])]);
        await CreateUserAsync(director, "allocator", [await CreateRoleAsync(director, "Allocator", [allocate])]);
        await CreateUserAsync(director, "allocator-work", [await CreateRoleAsync(director, "Allocator with work", [allocate, viewWork, view])]);
        using var viewer = await SignedInAsync("viewer");
        using var recorder = await SignedInAsync("recorder");
        using var allocator = await SignedInAsync("allocator");
        using var worker = await SignedInAsync("allocator-work");

        var small = await CreatePurchaseAsync(director, company.Id, ("40", "line-40"), ("60", "line-60"));
        var large = await CreatePurchaseAsync(director, company.Id, ("280000", "boards"));
        Assert.Equal(small.ActualCost, small.UnallocatedAmount);
        Assert.Equal("0", small.AllocatedAmount);
        var obligations = await CountAsync("finance.obligations");
        var prices = await CountAsync("work.agreed_price_versions");
        var obligationAmount = small.Payable.Amount;
        var supplierTotal = small.SupplierTotal;
        var actualCost = small.ActualCost;

        await AuthClient.AssertErrorAsync(await PostAsync(recorder, small.Id, 0, Guid.NewGuid(), Overhead("30")), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(await PostAsync(viewer, small.Id, 0, Guid.NewGuid(), Overhead("30")), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var hiddenSearch = await allocator.GetAsync("/api/purchasing/purchases/allocation-targets?kind=order&page=1&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Contains("view work", (await AuthClient.AssertErrorAsync(hiddenSearch, HttpStatusCode.Forbidden, ErrorCodes.Forbidden)).Message, StringComparison.Ordinal);
        Assert.Equal(0, await CountAsync("purchasing.cost_allocation_revisions"));

        var partial = await SaveAsync(director, small.Id, 0, Overhead("30"));
        Assert.Equal("30", partial.AllocatedAmount);
        Assert.Equal("70", partial.UnallocatedAmount);
        Assert.Equal(1, partial.AllocationSequence);
        var overheadId = partial.Allocations.Single().Id;
        var full = await SaveAsync(
            director,
            small.Id,
            1,
            Overhead("30", overheadId),
            Target(AllocationTargets.Order, finishedOrder.Id, null, "70", purchaseLineId: small.Lines[0].Id));
        Assert.Equal("0", full.UnallocatedAmount);
        Assert.Equal("100", full.AllocatedAmount);
        var orderAllocation = full.Allocations.Single(row => row.TargetKind == AllocationTargets.Order);
        Assert.Equal(small.Lines[0].Id, orderAllocation.PurchaseLineId);
        Assert.Equal(70m, decimal.Parse(orderAllocation.Amount, System.Globalization.CultureInfo.InvariantCulture));
        var stillFinished = await GetOrderAsync(director, finishedOrder.Id);
        Assert.Equal(finishedOrder.Version, stillFinished.Version);
        Assert.Equal(DerivedWorkStatus.Finished, stillFinished.DerivedStatus);

        var over = await PostAsync(
            director,
            small.Id,
            full.AllocationSequence,
            Guid.NewGuid(),
            Overhead("30", overheadId),
            Target(AllocationTargets.Order, finishedOrder.Id, null, "71", orderAllocation.Id, small.Lines[0].Id));
        Assert.Contains("actual cost", (await AuthClient.AssertErrorAsync(over, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["lines"][0], StringComparison.Ordinal);
        var stale = await PostAsync(director, small.Id, 0, Guid.NewGuid(), Overhead("30", overheadId));
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        Assert.Equal(2, await CountAsync("purchasing.cost_allocation_revisions"));

        var reduced = await SaveAsync(
            director,
            small.Id,
            2,
            Overhead("30", overheadId),
            Target(AllocationTargets.Order, finishedOrder.Id, null, "10", orderAllocation.Id, small.Lines[0].Id));
        Assert.Equal("40", reduced.AllocatedAmount);
        Assert.Equal("60", reduced.UnallocatedAmount);
        var removed = await SaveAsync(director, small.Id, reduced.AllocationSequence, Overhead("30", overheadId));
        Assert.Equal("30", removed.AllocatedAmount);
        Assert.Equal("70", removed.UnallocatedAmount);
        Assert.DoesNotContain(removed.Allocations, row => row.Id == orderAllocation.Id);
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var history = await db.CostAllocationVersions.Where(version => version.AllocationId == orderAllocation.Id).ToListAsync(TestContext.Current.CancellationToken);
            Assert.Equal(3, history.Count);
            Assert.Contains(history, version => version.Removed && version.Amount == 10m);
            Assert.Contains(history, version => !version.Removed && version.Amount == 70m);
            var purchase = await db.Purchases.SingleAsync(row => row.Id == small.Id, TestContext.Current.CancellationToken);
            Assert.Equal(100m, purchase.SupplierTotal);
            Assert.Equal(100m, purchase.ActualCost);
            Assert.Equal(PurchaseRules.Unconfirmed, purchase.TaxState);
            Assert.Null(purchase.RecoverableAmount);
        }

        var both = await PostAsync(director, small.Id, removed.AllocationSequence, Guid.NewGuid(), Target(AllocationTargets.Order, childOne.Id, project.Id, "1"));
        Assert.Contains("one target", (await AuthClient.AssertErrorAsync(both, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!.Values.Single()[0], StringComparison.Ordinal);
        var foreign = await PostAsync(
            director,
            small.Id,
            removed.AllocationSequence,
            Guid.NewGuid(),
            Overhead("30", overheadId),
            Target(AllocationTargets.Order, childOne.Id, null, "10", purchaseLineId: large.Lines[0].Id));
        Assert.Contains("this purchase", (await AuthClient.AssertErrorAsync(foreign, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["lines"][0], StringComparison.Ordinal);

        var counted = await SaveAsync(
            director,
            large.Id,
            0,
            Target(AllocationTargets.Order, childOne.Id, null, "140000"),
            Target(AllocationTargets.Order, childTwo.Id, null, "100000"),
            Target(AllocationTargets.Project, null, project.Id, "20000"),
            Overhead("10000"),
            Target(AllocationTargets.Project, null, cancelledProject.Id, "5000"));
        Assert.Equal("275000", counted.AllocatedAmount);
        Assert.Equal("5000", counted.UnallocatedAmount);
        Assert.Equal("280000", counted.ActualCost);
        Assert.Equal("280000", counted.SupplierTotal);
        Assert.Equal(counted.SupplierTotal, counted.Payable.Amount);
        var stillCancelled = await GetProjectAsync(director, cancelledProject.Id);
        Assert.Equal(cancelledProject.Version, stillCancelled.Version);
        Assert.Equal(DerivedWorkStatus.Cancelled, stillCancelled.DerivedStatus);

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var costs = scope.ServiceProvider.GetRequiredService<ICostAllocations>();
            Assert.Equal(260000m, await costs.ProjectAllocatedCostAsync(project.Id, TestContext.Current.CancellationToken));
            Assert.Equal(140000m, await costs.OrderAllocatedCostAsync(childOne.Id, TestContext.Current.CancellationToken));
            Assert.Equal(100000m, await costs.OrderAllocatedCostAsync(childTwo.Id, TestContext.Current.CancellationToken));
            Assert.Equal(5000m, await costs.ProjectAllocatedCostAsync(cancelledProject.Id, TestContext.Current.CancellationToken));
            Assert.Equal(0m, await costs.OrderAllocatedCostAsync(finishedOrder.Id, TestContext.Current.CancellationToken));
        }

        var hidden = await viewer.GetStringAsync($"/api/purchasing/purchases/{large.Id}", TestContext.Current.CancellationToken);
        Assert.Contains("\"allocatedAmount\":\"275000\"", hidden, StringComparison.Ordinal);
        Assert.DoesNotContain("Child banner one", hidden, StringComparison.Ordinal);
        Assert.DoesNotContain(childOne.ReferenceNumber, hidden, StringComparison.Ordinal);
        Assert.DoesNotContain("88001", hidden, StringComparison.Ordinal);
        var visible = await director.GetStringAsync($"/api/purchasing/purchases/allocation-targets?kind=order&search=Child%20banner%20one&page=1&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Contains("Child banner one", visible, StringComparison.Ordinal);
        Assert.Contains(childOne.ReferenceNumber, visible, StringComparison.Ordinal);
        Assert.DoesNotContain("88001", visible, StringComparison.Ordinal);
        Assert.DoesNotContain("agreed", visible, StringComparison.OrdinalIgnoreCase);
        var pricedSearch = await director.GetStringAsync("/api/purchasing/purchases/allocation-targets?kind=order&search=Priced%20piece&page=1&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Contains("Priced piece", pricedSearch, StringComparison.Ordinal);
        Assert.DoesNotContain("88001", pricedSearch, StringComparison.Ordinal);

        var listed = (await director.GetFromJsonAsync<PurchasePage>("/api/purchasing/purchases?page=1&pageSize=50", TestContext.Current.CancellationToken))!;
        Assert.Equal("5000", listed.Items.Single(row => row.Id == large.Id).UnallocatedAmount);
        Assert.Equal("70", listed.Items.Single(row => row.Id == small.Id).UnallocatedAmount);
        var reread = (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{small.Id}", TestContext.Current.CancellationToken))!;
        Assert.Equal(obligations, await CountAsync("finance.obligations"));
        Assert.Equal(prices, await CountAsync("work.agreed_price_versions"));
        Assert.Equal(supplierTotal, reread.SupplierTotal);
        Assert.Equal(actualCost, reread.ActualCost);
        Assert.Equal(obligationAmount, reread.Payable.Amount);
        Assert.Null(reread.RecoverableAmount);
        Assert.True(await MissingMoneyTablesAsync());
        var workerSearch = await worker.GetAsync("/api/purchasing/purchases/allocation-targets?kind=project&search=Parent%20job&page=1&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, workerSearch.StatusCode);
    }

    [Fact]
    public async Task Allocation_RecoversRetriesAndRejectsAChangedPayload()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var second = await SignedInAsync("director");
        var company = await CreateCompanyAsync(director, "Recovery mill");
        var purchase = await CreatePurchaseAsync(director, company.Id, ("20", "paper"));
        var failedKey = Guid.NewGuid();
        fixture.Factory.AllocationFault.AfterAllocation = 1;
        var failed = await PostAsync(director, purchase.Id, 0, failedKey, Overhead("20"));
        await AuthClient.AssertErrorAsync(failed, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        fixture.Factory.AllocationFault.Clear();
        Assert.Equal(0, await CountAsync("purchasing.cost_allocation_revisions"));
        Assert.Equal(0, await CountAsync("purchasing.cost_allocations"));

        var saved = await SaveAsync(director, purchase.Id, 0, failedKey, Overhead("20"));
        var replay = await SaveAsync(director, purchase.Id, 0, failedKey, Overhead("20"));
        Assert.Equal(saved.Id, replay.Id);
        Assert.Equal("20", replay.AllocatedAmount);
        Assert.Equal(1, await CountAsync("purchasing.cost_allocation_revisions"));
        var changed = await PostAsync(director, purchase.Id, 0, failedKey, Overhead("15"));
        await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        Assert.Equal(1, await CountAsync("purchasing.cost_allocation_revisions"));
        Assert.Equal("20", (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))!.AllocatedAmount);

        var recovered = await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/allocation-recoveries/{failedKey}", TestContext.Current.CancellationToken);
        Assert.Equal(saved.Id, recovered!.Id);
        Assert.Equal("20", recovered.AllocatedAmount);
        var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
        var view = permissions.Single(permission => permission.Code == PermissionCatalog.ViewActualCostCode).Id;
        await CreateUserAsync(director, "viewer", [await CreateRoleAsync(director, "Cost viewer", [view])]);
        using var viewer = await SignedInAsync("viewer");
        await AuthClient.AssertErrorAsync(await viewer.GetAsync($"/api/purchasing/purchases/allocation-recoveries/{failedKey}", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var idempotency = await db.IdempotencyRecords.SingleAsync(
                row => row.CommandType == PurchaseRules.AllocateCommand && row.IdempotencyKey == failedKey,
                TestContext.Current.CancellationToken);
            Assert.Equal("financial", idempotency.CommandClass);
            Assert.Null(idempotency.ExpiresAt);
            Assert.Equal(PurchaseRules.AllocationResource, idempotency.ResourceType);
        }

        var race = await CreatePurchaseAsync(director, company.Id, ("40", "race"));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Factory.AllocationFault.ArmLock(entered, release.Task);
        var firstKey = Guid.NewGuid();
        var secondKey = Guid.NewGuid();
        try
        {
            var first = PostAsync(director, race.Id, 0, firstKey, Overhead("40"));
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            var waiting = PostAsync(second, race.Id, 0, secondKey, Overhead("40"));
            release.TrySetResult();
            var committed = await ReadAsync(await first);
            var conflict = await waiting;
            Assert.Equal("40", committed.AllocatedAmount);
            await AuthClient.AssertErrorAsync(conflict, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.AllocationFault.Clear();
        }

        Assert.Equal("40", (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{race.Id}", TestContext.Current.CancellationToken))!.AllocatedAmount);
        Assert.Equal(2, await CountAsync("purchasing.cost_allocation_revisions"));
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var costs = scope.ServiceProvider.GetRequiredService<ICostAllocations>();
            Assert.Equal(0m, await costs.ProjectAllocatedCostAsync(Guid.NewGuid(), TestContext.Current.CancellationToken));
        }

        var overlapPurchase = await CreatePurchaseAsync(director, company.Id, ("10", "overlap"));
        var overlapKey = Guid.NewGuid();
        var overlapEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var overlapRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Factory.AllocationFault.ArmLock(overlapEntered, overlapRelease.Task);
        try
        {
            var first = PostAsync(director, overlapPurchase.Id, 0, overlapKey, Overhead("10"));
            await overlapEntered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            var waiting = await PostAsync(second, overlapPurchase.Id, 0, overlapKey, Overhead("10"));
            await AuthClient.AssertErrorAsync(waiting, HttpStatusCode.Conflict, ErrorCodes.IdempotencyInProgress);
            overlapRelease.TrySetResult();
            var committed = await ReadAsync(await first);
            Assert.Equal(committed.Id, (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/allocation-recoveries/{overlapKey}", TestContext.Current.CancellationToken))!.Id);
        }
        finally
        {
            overlapRelease.TrySetResult();
            fixture.Factory.AllocationFault.Clear();
        }

        Assert.Equal(3, await CountAsync("purchasing.cost_allocation_revisions"));
        Assert.Equal("20", (await director.GetFromJsonAsync<PurchaseDetail>($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))!.SupplierTotal);
        Assert.Equal(3, await CountAsync("finance.obligations"));
    }

    [Fact]
    public async Task Allocation_ReadDoesNotPairOldRowsWithANewerSequence()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var second = await SignedInAsync("director");
        var company = await CreateCompanyAsync(director, "Read mill");
        var purchase = await CreatePurchaseAsync(director, company.Id, ("100", "paper"));
        var first = await SaveAsync(director, purchase.Id, 0, Overhead("30"));
        var allocationId = first.Allocations.Single().Id;
        Assert.Equal(1, first.AllocationSequence);

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Factory.AllocationReadFault.ArmLock(entered, release.Task);
        try
        {
            var reading = director.GetAsync($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            var newerKey = Guid.NewGuid();
            var newer = await SaveAsync(second, purchase.Id, 1, newerKey, Overhead("50", allocationId));
            Assert.Equal(2, newer.AllocationSequence);
            Assert.Equal("50", newer.AllocatedAmount);
            release.TrySetResult();
            var paused = await ReadAsync(await reading);
            Assert.Equal("100", paused.ActualCost);
            Assert.Equal(paused.AllocatedAmount, paused.Allocations.Single().Amount);
            var remainder = decimal.Parse(paused.ActualCost, System.Globalization.CultureInfo.InvariantCulture)
                - decimal.Parse(paused.AllocatedAmount, System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(remainder.ToString(System.Globalization.CultureInfo.InvariantCulture), paused.UnallocatedAmount);
            if (paused.AllocationSequence == 1)
            {
                Assert.Equal("30", paused.AllocatedAmount);
            }
            else
            {
                Assert.Equal(2, paused.AllocationSequence);
                Assert.Equal("50", paused.AllocatedAmount);
            }

            var stale = await PostAsync(director, purchase.Id, 1, Guid.NewGuid(), Overhead("30", allocationId));
            await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
            var recovered = (await second.GetFromJsonAsync<PurchaseDetail>(
                $"/api/purchasing/purchases/allocation-recoveries/{newerKey}",
                TestContext.Current.CancellationToken))!;
            Assert.Equal(2, recovered.AllocationSequence);
            Assert.Equal("50", recovered.AllocatedAmount);
            Assert.Equal("50", recovered.UnallocatedAmount);
            Assert.Equal("50", recovered.Allocations.Single().Amount);
            Assert.Equal("100", recovered.Payable.Amount);
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.AllocationReadFault.Clear();
        }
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
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username, password })).StatusCode);
        return client;
    }

    private static async Task<PurchaseDetail> SaveAsync(HttpClient client, Guid purchaseId, int sequence, params object[] lines) =>
        await SaveAsync(client, purchaseId, sequence, Guid.NewGuid(), lines);

    private static async Task<PurchaseDetail> SaveAsync(HttpClient client, Guid purchaseId, int sequence, Guid key, params object[] lines) =>
        await ReadAsync(await PostAsync(client, purchaseId, sequence, key, lines));

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid purchaseId, int sequence, Guid key, params object[] lines) =>
        AuthClient.PostAsync(client, $"/api/purchasing/purchases/{purchaseId}/allocations", new { expectedSequence = sequence, idempotencyKey = key, lines });

    private static async Task<PurchaseDetail> ReadAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<PurchaseDetail>(TestContext.Current.CancellationToken))!;
    }

    private static object Overhead(string amount, Guid? allocationId = null) =>
        Target(AllocationTargets.Overhead, null, null, amount, allocationId);

    private static object Target(string kind, Guid? orderId, Guid? projectId, string amount, Guid? allocationId = null, Guid? purchaseLineId = null) =>
        new { allocationId, targetKind = kind, orderId, projectId, purchaseLineId, amount };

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

    private static async Task<OrderTypeRow> CreateOrderTypeAsync(HttpClient client, string name)
    {
        var response = await AuthClient.PostAsync(client, "/api/work/order-types", new { name, isActive = true });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderTypeRow>(TestContext.Current.CancellationToken))!;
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
        return (await response.Content.ReadFromJsonAsync<WorkRow>(TestContext.Current.CancellationToken))!;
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
        return (await response.Content.ReadFromJsonAsync<WorkRow>(TestContext.Current.CancellationToken))!;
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
        return (await response.Content.ReadFromJsonAsync<WorkRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<WorkRow> GetOrderAsync(HttpClient client, Guid orderId) =>
        (await client.GetFromJsonAsync<WorkRow>($"/api/work/orders/{orderId}", TestContext.Current.CancellationToken))!;

    private static async Task<WorkRow> GetProjectAsync(HttpClient client, Guid projectId) =>
        (await client.GetFromJsonAsync<WorkRow>($"/api/work/projects/{projectId}", TestContext.Current.CancellationToken))!;

    private static async Task AgreeAsync(HttpClient client, Guid orderId, int version, decimal amount)
    {
        var response = await AuthClient.PostAsync(
            client,
            $"/api/work/orders/{orderId}/agreed-price",
            new { expectedSequence = 0, expectedOrderVersion = version, amount, currency = AgreedPriceRules.Amd, taxTreatment = AgreedPriceRules.IncludesTax, reason = (string?)null },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
    }

    private static async Task<WorkRow> FinishOrderAsync(HttpClient client, Guid orderId, int version)
    {
        var response = await AuthClient.PostAsync(client, $"/api/work/orders/{orderId}/finish", new { reason = "Done", version });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<WorkRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<WorkRow> CancelProjectAsync(HttpClient client, Guid projectId, int version)
    {
        var response = await AuthClient.PostAsync(client, $"/api/work/projects/{projectId}/cancel", new { reason = "Stop", version });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<WorkRow>(TestContext.Current.CancellationToken))!;
    }

    private async Task<bool> MissingMoneyTablesAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT to_regclass('finance.payments') IS NULL
               AND to_regclass('finance.movements') IS NULL
               AND to_regclass('warehouse.movements') IS NULL
               AND to_regclass('warehouse.stock_movements') IS NULL
            """;
        return Convert.ToBoolean(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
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

    private sealed record OrderTypeRow(Guid Id);

    private sealed record WorkRow(Guid Id, string ReferenceNumber, string Title, int Version, string DerivedStatus);

    private sealed record PurchasePage(PurchaseListItem[] Items);

    private sealed record PurchaseListItem(Guid Id, string UnallocatedAmount);

    private sealed record PurchaseDetail(
        Guid Id,
        string SupplierTotal,
        string TaxState,
        string? RecoverableAmount,
        string ActualCost,
        string UnallocatedAmount,
        string AllocatedAmount,
        int AllocationSequence,
        AllocationRow[] Allocations,
        PurchaseLine[] Lines,
        PurchasePayable Payable);

    private sealed record AllocationRow(Guid Id, string TargetKind, Guid? OrderId, Guid? PurchaseLineId, string Amount);

    private sealed record PurchaseLine(Guid Id, string LineTotal);

    private sealed record PurchasePayable(Guid ObligationId, string Amount);
}
