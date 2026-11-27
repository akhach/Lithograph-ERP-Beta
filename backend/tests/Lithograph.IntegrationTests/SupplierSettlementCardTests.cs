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
public sealed class SupplierSettlementCardTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";
    private static readonly string[] SettlementProperties =
    [
        "advanceApplied",
        "allocatedToThisWork",
        "directPayments",
        "payable",
        "purchaseId",
        "purchasedOn",
        "remaining",
        "supplierName",
    ];

    [Fact]
    public async Task SharedPurchase_IsListedOnce_AndDoesNotAssignTheRemainder()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 27, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Paper mill");
            var orderType = await CreateOrderTypeAsync(director, "Card type");
            var project = await CreateProjectAsync(director, supplier.Id, "Shared job");
            var orderA = await CreateChildAsync(director, project.Id, orderType.Id, "Order A");
            var orderB = await CreateChildAsync(director, project.Id, orderType.Id, "Order B");
            var untouched = await CreateChildAsync(director, project.Id, orderType.Id, "No purchase");
            var outsideProject = await CreateProjectAsync(director, supplier.Id, "Other job");
            var outside = await CreateChildAsync(director, outsideProject.Id, orderType.Id, "Outside order");
            var taxOrder = await CreateOrderAsync(director, supplier.Id, orderType.Id, "Tax order");
            var account = await CreateAccountAsync(director, "Settlement cash drawer", "300000");

            var shared = await CreatePurchaseAsync(director, supplier.Id, "100000", "Shared boards");
            await SaveAsync(
                director,
                shared.Id,
                0,
                Target(AllocationTargets.Order, orderA.Id, null, "60000"),
                Target(AllocationTargets.Order, orderB.Id, null, "40000"));
            var split = await CreatePurchaseAsync(director, supplier.Id, "100000", "Split boards");
            await SaveAsync(
                director,
                split.Id,
                0,
                Target(AllocationTargets.Project, null, project.Id, "30000"),
                Target(AllocationTargets.Order, orderA.Id, null, "53000"),
                Target(AllocationTargets.Order, outside.Id, null, "17000"));
            var taxable = await CreatePurchaseAsync(director, supplier.Id, "100000", "Taxed boards");
            await SaveAsync(
                director,
                taxable.Id,
                0,
                Target(AllocationTargets.Order, taxOrder.Id, null, "60000"),
                Target(AllocationTargets.Overhead, null, null, "20000"));
            var confirmed = await CorrectAsync(director, taxable.Id, 0, "100000", PurchaseRules.Confirmed, "20000", "Confirm recoverable tax of 20000.");
            Assert.Equal("80000", confirmed.ActualCost);
            Assert.Equal("100000", confirmed.Payable.Amount);

            var advance = await RecordAdvanceAsync(director, supplier.Id, account.Id, "50000");
            await ApplyAsync(director, advance.Id, shared.Id, "20000");
            var payment = await PayAsync(director, shared.Id, account.Id, "50000");
            await PayAsync(director, taxable.Id, account.Id, "100000");

            var before = await CountsAsync();
            var projectBefore = await WorkAsync(director, $"/api/work/projects/{project.Id}");
            var orderBefore = await WorkAsync(director, $"/api/work/orders/{orderA.Id}");

            var projectJson = await director.GetStringAsync(ProjectPath(project.Id), TestContext.Current.CancellationToken);
            var projectCard = Read<Card>(projectJson);
            var sharedLine = Assert.Single(projectCard.Purchases, line => line.PurchaseId == shared.Id);
            Assert.Equal("100000", sharedLine.Payable);
            Assert.Equal("50000", sharedLine.DirectPayments);
            Assert.Equal("20000", sharedLine.AdvanceApplied);
            Assert.Equal("30000", sharedLine.Remaining);
            Assert.Equal("100000", sharedLine.AllocatedToThisWork);
            Assert.Equal(1, Count(projectJson, "30000"));
            var splitLine = Assert.Single(projectCard.Purchases, line => line.PurchaseId == split.Id);
            Assert.Equal("83000", splitLine.AllocatedToThisWork);
            Assert.Equal("100000", splitLine.Remaining);
            Assert.Equal(2, projectCard.Purchases.Length);
            Assert.DoesNotContain(outside.Id.ToString(), projectJson, StringComparison.Ordinal);
            Assert.DoesNotContain("17000", projectJson, StringComparison.Ordinal);
            Assert.DoesNotContain("60000", projectJson, StringComparison.Ordinal);
            Assert.DoesNotContain("40000", projectJson, StringComparison.Ordinal);
            Assert.DoesNotContain("Settlement cash drawer", projectJson, StringComparison.Ordinal);
            Assert.DoesNotContain("balance", projectJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("actualCost", projectJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("overhead", projectJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("unallocated", projectJson, StringComparison.OrdinalIgnoreCase);
            AssertProperties(projectJson, includeAllocated: true);

            var orderAJson = await director.GetStringAsync(OrderPath(orderA.Id), TestContext.Current.CancellationToken);
            var orderACard = Read<Card>(orderAJson);
            Assert.Equal(2, orderACard.Purchases.Length);
            var orderShared = Assert.Single(orderACard.Purchases, line => line.PurchaseId == shared.Id);
            Assert.Equal("60000", orderShared.AllocatedToThisWork);
            Assert.Equal("30000", orderShared.Remaining);
            Assert.DoesNotContain("18000", orderAJson, StringComparison.Ordinal);
            Assert.DoesNotContain("12000", orderAJson, StringComparison.Ordinal);
            var orderBJson = await director.GetStringAsync(OrderPath(orderB.Id), TestContext.Current.CancellationToken);
            var orderBLine = Assert.Single(Read<Card>(orderBJson).Purchases);
            Assert.Equal(shared.Id, orderBLine.PurchaseId);
            Assert.Equal("40000", orderBLine.AllocatedToThisWork);
            Assert.Equal("30000", orderBLine.Remaining);

            var emptyJson = await director.GetStringAsync(OrderPath(untouched.Id), TestContext.Current.CancellationToken);
            Assert.Empty(Read<Card>(emptyJson).Purchases);
            Assert.DoesNotContain("\"0\"", emptyJson, StringComparison.Ordinal);
            Assert.DoesNotContain("remaining", emptyJson, StringComparison.OrdinalIgnoreCase);

            var taxJson = await director.GetStringAsync(OrderPath(taxOrder.Id), TestContext.Current.CancellationToken);
            var taxLine = Assert.Single(Read<Card>(taxJson).Purchases);
            Assert.Equal("100000", taxLine.Payable);
            Assert.Equal("100000", taxLine.DirectPayments);
            Assert.Equal("0", taxLine.Remaining);
            Assert.Equal("60000", taxLine.AllocatedToThisWork);
            Assert.DoesNotContain("80000", taxJson, StringComparison.Ordinal);
            Assert.DoesNotContain("20000", taxJson, StringComparison.Ordinal);

            Assert.Equal(before, await CountsAsync());
            Assert.Equal(projectBefore, await WorkAsync(director, $"/api/work/projects/{project.Id}"));
            Assert.Equal(orderBefore, await WorkAsync(director, $"/api/work/orders/{orderA.Id}"));
            Assert.Equal("not_priced", projectBefore.SettlementState);
            Assert.Equal("not_applicable", orderBefore.SettlementState);

            using var recorder = await UserClientAsync(director, "recorder", PermissionCatalog.ViewWorkCode, PermissionCatalog.RecordPurchasesCode);
            var recorderJson = await recorder.GetStringAsync(OrderPath(orderA.Id), TestContext.Current.CancellationToken);
            var recorderLine = Assert.Single(Read<Card>(recorderJson).Purchases, line => line.PurchaseId == shared.Id);
            Assert.Equal("30000", recorderLine.Remaining);
            Assert.Null(recorderLine.AllocatedToThisWork);
            Assert.DoesNotContain("60000", recorderJson, StringComparison.Ordinal);
            Assert.DoesNotContain("allocatedToThisWork", recorderJson, StringComparison.Ordinal);
            AssertProperties(recorderJson, includeAllocated: false);

            using var workOnly = await UserClientAsync(director, "workonly", PermissionCatalog.ViewWorkCode);
            var denied = await workOnly.GetAsync(ProjectPath(project.Id), TestContext.Current.CancellationToken);
            var deniedBody = await denied.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            Assert.DoesNotContain(shared.Id.ToString(), deniedBody, StringComparison.Ordinal);
            Assert.DoesNotContain("30000", deniedBody, StringComparison.Ordinal);

            using var purchaseOnly = await UserClientAsync(director, "purchaseonly", PermissionCatalog.RecordPurchasesCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await purchaseOnly.GetAsync(OrderPath(orderA.Id), TestContext.Current.CancellationToken)).StatusCode);

            var voided = await VoidAsync(director, payment.Id);
            Assert.Equal(HttpStatusCode.OK, voided.StatusCode);
            var afterVoid = Assert.Single(Read<Card>(await director.GetStringAsync(ProjectPath(project.Id), TestContext.Current.CancellationToken)).Purchases, line => line.PurchaseId == shared.Id);
            Assert.Equal("0", afterVoid.DirectPayments);
            Assert.Equal("20000", afterVoid.AdvanceApplied);
            Assert.Equal("80000", afterVoid.Remaining);
            Assert.Equal("100000", afterVoid.AllocatedToThisWork);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task ReleaseAndRefund_ChangeOnlyTheFiguresTheCommandsAlreadyChange()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 27, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Release mill");
            var orderType = await CreateOrderTypeAsync(director, "Release type");
            var project = await CreateProjectAsync(director, supplier.Id, "Release job");
            var orderA = await CreateChildAsync(director, project.Id, orderType.Id, "Release A");
            var account = await CreateAccountAsync(director, "Release cash", "200000");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "100000", "Release boards");
            await SaveAsync(director, purchase.Id, 0, Target(AllocationTargets.Order, orderA.Id, null, "60000"));
            var advance = await RecordAdvanceAsync(director, supplier.Id, account.Id, "50000");
            var application = await ApplyAsync(director, advance.Id, purchase.Id, "20000");
            await PayAsync(director, purchase.Id, account.Id, "50000");

            var beforeRefund = Read<Card>(await director.GetStringAsync(OrderPath(orderA.Id), TestContext.Current.CancellationToken)).Purchases.Single();
            var refund = await PostAsync(director, "/api/finance/supplier-refunds", new
            {
                idempotencyKey = Guid.NewGuid(),
                advanceId = advance.Id,
                accountId = account.Id,
                amount = "15000",
                businessOn = "2026-11-20",
            });
            Assert.Equal(HttpStatusCode.OK, refund.StatusCode);
            var afterRefund = Read<Card>(await director.GetStringAsync(OrderPath(orderA.Id), TestContext.Current.CancellationToken)).Purchases.Single();
            Assert.Equal(beforeRefund, afterRefund);

            var released = await ReleaseAsync(director, application.Id, "10000");
            Assert.Equal(HttpStatusCode.OK, released.StatusCode);
            var afterRelease = Read<Card>(await director.GetStringAsync(OrderPath(orderA.Id), TestContext.Current.CancellationToken)).Purchases.Single();
            Assert.Equal("10000", afterRelease.AdvanceApplied);
            Assert.Equal("40000", afterRelease.Remaining);
            Assert.Equal("50000", afterRelease.DirectPayments);
            Assert.Equal("60000", afterRelease.AllocatedToThisWork);
            Assert.Equal("not_applicable", (await WorkAsync(director, $"/api/work/orders/{orderA.Id}")).SettlementState);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    private static void AssertProperties(string json, bool includeAllocated)
    {
        using var document = JsonDocument.Parse(json);
        foreach (var purchase in document.RootElement.GetProperty("purchases").EnumerateArray())
        {
            var names = purchase.EnumerateObject().Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
            var expected = includeAllocated
                ? SettlementProperties
                : SettlementProperties.Where(name => name != "allocatedToThisWork").ToArray();
            Assert.Equal(expected, names);
        }
    }

    private static int Count(string json, string value) =>
        json.Split(value, StringSplitOptions.None).Length - 1;

    private async Task<Counts> CountsAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return new Counts(
            await db.SupplierPayments.CountAsync(TestContext.Current.CancellationToken),
            await db.SupplierPaymentCorrections.CountAsync(TestContext.Current.CancellationToken),
            await db.SupplierAdvanceApplications.CountAsync(TestContext.Current.CancellationToken),
            await db.SupplierAdvanceReleases.CountAsync(TestContext.Current.CancellationToken),
            await db.SupplierRefunds.CountAsync(TestContext.Current.CancellationToken),
            await db.Movements.CountAsync(TestContext.Current.CancellationToken),
            await db.ObligationAdjustments.CountAsync(TestContext.Current.CancellationToken),
            await db.ReceiptAllocations.CountAsync(TestContext.Current.CancellationToken),
            await db.AgreedPriceVersions.CountAsync(TestContext.Current.CancellationToken),
            await db.CostAllocationRevisions.CountAsync(TestContext.Current.CancellationToken),
            await db.WorkOrders.CountAsync(TestContext.Current.CancellationToken),
            await db.IdempotencyRecords.CountAsync(TestContext.Current.CancellationToken));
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

    private static string OrderPath(Guid orderId) => $"/api/purchasing/orders/{orderId}/supplier-settlement";

    private static string ProjectPath(Guid projectId) => $"/api/purchasing/projects/{projectId}/supplier-settlement";

    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    private static async Task<WorkState> WorkAsync(HttpClient client, string path)
    {
        var json = await client.GetStringAsync(path, TestContext.Current.CancellationToken);
        return Read<WorkState>(json);
    }

    private static async Task<PurchaseDetail> CreatePurchaseAsync(HttpClient client, Guid supplierId, string total, string specifications)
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
                    quantity = "1",
                    unitPrice = total,
                    lineTotal = total,
                    confirmDiscrepancy = false,
                    discrepancyReason = (string?)null,
                },
            },
        });
        return await ReadPurchaseAsync(response);
    }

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

    private static object Target(string kind, Guid? orderId, Guid? projectId, string amount) =>
        new { allocationId = (Guid?)null, targetKind = kind, orderId, projectId, purchaseLineId = (Guid?)null, amount };

    private static async Task<PurchaseDetail> CorrectAsync(
        HttpClient client,
        Guid purchaseId,
        int sequence,
        string supplierTotal,
        string taxState,
        string recoverable,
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
        return await ReadPurchaseAsync(response);
    }

    private static async Task<PurchaseDetail> ReadPurchaseAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return Read<PurchaseDetail>(json);
    }

    private static async Task<AccountBody> CreateAccountAsync(HttpClient client, string name, string amount)
    {
        var response = await AuthClient.PostAsync(client, "/api/finance/accounts", new
        {
            idempotencyKey = Guid.NewGuid(),
            name,
            kind = "cash",
            currency = "AMD",
            openingAmount = amount,
            openingOn = "2026-10-01",
            responsibleEmployeeId = (Guid?)null,
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created, json);
        return Read<AccountBody>(json);
    }

    private static async Task<AdvanceBody> RecordAdvanceAsync(HttpClient client, Guid supplierId, Guid accountId, string amount)
    {
        var response = await PostAsync(client, "/api/finance/supplier-advances", new
        {
            idempotencyKey = Guid.NewGuid(),
            supplierId,
            accountId,
            amount,
            businessOn = "2026-10-10",
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return Read<AdvanceBody>(json);
    }

    private static async Task<ApplicationBody> ApplyAsync(HttpClient client, Guid advanceId, Guid purchaseId, string amount)
    {
        var response = await PostAsync(client, "/api/finance/supplier-advance-applications", new
        {
            idempotencyKey = Guid.NewGuid(),
            advanceId,
            purchaseId,
            amount,
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return Read<ApplicationBody>(json);
    }

    private static async Task<PaymentBody> PayAsync(HttpClient client, Guid purchaseId, Guid accountId, string amount)
    {
        var response = await PostAsync(client, "/api/finance/supplier-payments", new
        {
            idempotencyKey = Guid.NewGuid(),
            purchaseId,
            accountId,
            amount,
            businessOn = "2026-11-18",
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return Read<PaymentBody>(json);
    }

    private static Task<HttpResponseMessage> VoidAsync(HttpClient client, Guid paymentId) =>
        PostAsync(client, "/api/finance/supplier-payment-corrections", new
        {
            idempotencyKey = Guid.NewGuid(),
            targetPaymentId = paymentId,
            targetCorrectionId = (Guid?)null,
            action = "void",
            accountId = (Guid?)null,
            amount = (string?)null,
            businessOn = (string?)null,
            reason = "The payment was recorded against the wrong purchase.",
            correctionDeclared = true,
        });

    private static Task<HttpResponseMessage> ReleaseAsync(HttpClient client, Guid applicationId, string amount) =>
        PostAsync(client, "/api/finance/supplier-advance-releases", new
        {
            idempotencyKey = Guid.NewGuid(),
            applicationId,
            amount,
            reason = "Release part of the mistaken application.",
            correctionDeclared = true,
        });

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string path, object body) =>
        AuthClient.PostAsync(client, path, body);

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

    private sealed record Counts(
        int Payments,
        int PaymentCorrections,
        int Applications,
        int Releases,
        int Refunds,
        int Movements,
        int Adjustments,
        int ReceiptAllocations,
        int Prices,
        int AllocationRevisions,
        int Orders,
        int Idempotency);

    private sealed record WorkState(string SettlementState, int Version, DateTimeOffset? WorkFinishedAt);

    private sealed record Card(PurchaseLine[] Purchases);

    private sealed record PurchaseLine(
        Guid PurchaseId,
        string Payable,
        string DirectPayments,
        string AdvanceApplied,
        string Remaining,
        string? AllocatedToThisWork);

    private sealed record PurchaseDetail(Guid Id, string ActualCost, string AllocatedAmount, PurchasePayable Payable);

    private sealed record PurchasePayable(string Amount);

    private sealed record CompanyRow(Guid Id);

    private sealed record OrderTypeRow(Guid Id);

    private sealed record WorkRow(Guid Id);

    private sealed record AccountBody(Guid Id);

    private sealed record AdvanceBody(Guid Id);

    private sealed record ApplicationBody(Guid Id);

    private sealed record PaymentBody(Guid Id);

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record RoleRow(Guid Id);
}
