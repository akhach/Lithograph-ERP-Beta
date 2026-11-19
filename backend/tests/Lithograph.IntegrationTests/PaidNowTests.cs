using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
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
public sealed class PaidNowTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";
    private const string PaymentDate = "2026-11-18";

    [Fact]
    public async Task PaidNow_RecordsUnpaidPartialAndFull_AndAppliesThePaymentToTheSupplierTotal()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 19, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Paid mill");
            var cash = await CreateAccountAsync(director, "Paid cash", "100000");
            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            Guid Code(string code) => permissions.Single(permission => permission.Code == code).Id;
            var recorderRole = await CreateRoleAsync(director, "Recorder", [Code(PermissionCatalog.RecordPurchasesCode)]);
            await CreateUserAsync(director, "recorder", [recorderRole]);
            using var recorder = await SignedInAsync("recorder");

            var unpaidKey = Guid.NewGuid();
            var omitted = await ReadPurchaseAsync(await PostPurchaseAsync(recorder, supplier.Id, unpaidKey, "100000", includePayment: false));
            Assert.Equal("100000", omitted.SupplierTotal);
            Assert.Equal("100000", omitted.ActualCost);
            Assert.Equal("100000", omitted.Payable.Amount);
            Assert.Equal("0", omitted.AppliedAmount);
            Assert.Equal("100000", omitted.RemainingAmount);
            Assert.Empty(omitted.Payments);
            var nullPayment = await PostPurchaseAsync(recorder, supplier.Id, unpaidKey, "100000", includePayment: true, payment: null);
            var replayed = await ReadPurchaseAsync(nullPayment);
            Assert.Equal(omitted.Id, replayed.Id);
            Assert.Equal(0, await CountAsync("finance.supplier_payments"));
            Assert.Equal(0, await CountAsync("finance.movements"));

            var partial = await ReadPurchaseAsync(await PostPurchaseAsync(
                director, supplier.Id, Guid.NewGuid(), "100000", includePayment: true, payment: Payment(cash.Id, "60000")));
            Assert.Equal("100000", partial.Payable.Amount);
            Assert.Equal("60000", partial.AppliedAmount);
            Assert.Equal("40000", partial.RemainingAmount);
            Assert.Equal("100000", partial.ActualCost);
            Assert.Equal("60000", Assert.Single(partial.Payments).Amount);
            Assert.Equal(cash.Id, Assert.Single(partial.Payments).AccountId);
            Assert.Equal("40000", (await ReadAccountAsync(director, cash.Id)).Balance);

            var fullAccount = await CreateAccountAsync(director, "Full cash", "100000");
            var full = await ReadPurchaseAsync(await PostPurchaseAsync(
                director, supplier.Id, Guid.NewGuid(), "100000", includePayment: true, payment: Payment(fullAccount.Id, "100000")));
            Assert.Equal("0", full.RemainingAmount);
            Assert.Equal("100000", full.ActualCost);
            Assert.Equal("0", (await ReadAccountAsync(director, fullAccount.Id)).Balance);

            var taxCash = await CreateAccountAsync(director, "Tax cash", "100000");
            var taxed = await ReadPurchaseAsync(await PostPurchaseAsync(
                director,
                supplier.Id,
                Guid.NewGuid(),
                "100000",
                includePayment: true,
                payment: Payment(taxCash.Id, "60000"),
                taxState: PurchaseRules.Confirmed,
                recoverable: "20000"));
            Assert.Equal("100000", taxed.SupplierTotal);
            Assert.Equal("80000", taxed.ActualCost);
            Assert.Equal("100000", taxed.Payable.Amount);
            Assert.Equal("60000", taxed.AppliedAmount);
            Assert.Equal("40000", taxed.RemainingAmount);

            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var movements = await db.Movements.ToListAsync(TestContext.Current.CancellationToken);
            Assert.Equal(3, movements.Count);
            Assert.All(movements, movement =>
            {
                Assert.Equal(AccountMovementDirection.Out, movement.Direction);
                Assert.Equal(SupplierPaymentRules.Purpose, movement.Purpose);
                Assert.NotNull(movement.SupplierPaymentId);
            });
            Assert.Equal(new[] { 60000m, 60000m, 100000m }, movements.Select(movement => movement.Amount).OrderBy(amount => amount).ToArray());
            Assert.Equal(3, movements.Select(movement => movement.SupplierPaymentId).Distinct().Count());
            Assert.Equal(4, await db.Purchases.CountAsync(TestContext.Current.CancellationToken));
            Assert.Equal(3, await db.SupplierPayments.CountAsync(TestContext.Current.CancellationToken));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task PaidNow_RejectsABadPaymentWithoutSavingThePurchase()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 19, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInAsync("director");
            var supplier = await CreateCompanyAsync(director, "Guard mill");
            var cash = await CreateAccountAsync(director, "Guard cash", "100000");
            var thin = await CreateAccountAsync(director, "Thin cash", "10000");
            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            Guid Code(string code) => permissions.Single(permission => permission.Code == code).Id;
            var recorderRole = await CreateRoleAsync(director, "Recorder", [Code(PermissionCatalog.RecordPurchasesCode)]);
            var viewRole = await CreateRoleAsync(director, "Record and view", [
                Code(PermissionCatalog.RecordPurchasesCode),
                Code(PermissionCatalog.ViewAccountsCode),
            ]);
            await CreateUserAsync(director, "recorder", [recorderRole]);
            await CreateUserAsync(director, "viewer", [viewRole]);
            using var recorder = await SignedInAsync("recorder");
            using var viewer = await SignedInAsync("viewer");

            var forged = await PostPurchaseAsync(recorder, supplier.Id, Guid.NewGuid(), "100000", includePayment: true, payment: Payment(cash.Id, "60000"));
            Assert.Contains("permission", (await AuthClient.AssertErrorAsync(forged, HttpStatusCode.Forbidden, ErrorCodes.Forbidden)).Message, StringComparison.OrdinalIgnoreCase);
            var viewed = await PostPurchaseAsync(viewer, supplier.Id, Guid.NewGuid(), "100000", includePayment: true, payment: Payment(cash.Id, "60000"));
            await AuthClient.AssertErrorAsync(viewed, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

            var over = await PostPurchaseAsync(director, supplier.Id, Guid.NewGuid(), "100000", includePayment: true, payment: Payment(cash.Id, "100001"));
            Assert.Contains(SupplierPaymentRules.OverPaymentMessage, (await AuthClient.AssertErrorAsync(over, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["amount"][0], StringComparison.Ordinal);
            var shortFunds = await PostPurchaseAsync(director, supplier.Id, Guid.NewGuid(), "100000", includePayment: true, payment: Payment(thin.Id, "60000"));
            Assert.Contains(SupplierPaymentRules.BelowZeroMessage, (await AuthClient.AssertErrorAsync(shortFunds, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["accountId"][0], StringComparison.Ordinal);

            var posted = await ReadPurchaseAsync(await PostPurchaseAsync(
                director, supplier.Id, Guid.NewGuid(), "100000", includePayment: true, payment: Payment(cash.Id, "80000", "2026-11-18")));
            var backdated = await PostPurchaseAsync(director, supplier.Id, Guid.NewGuid(), "100000", includePayment: true, payment: Payment(cash.Id, "30000", "2026-10-10"));
            Assert.Contains(SupplierPaymentRules.BelowZeroMessage, (await AuthClient.AssertErrorAsync(backdated, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["accountId"][0], StringComparison.Ordinal);
            Assert.Equal("20000", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal("20000", (await ReadPurchaseAsync(await director.GetAsync($"/api/purchasing/purchases/{posted.Id}", TestContext.Current.CancellationToken))).RemainingAmount);

            var leftKey = Guid.NewGuid();
            var rightKey = Guid.NewGuid();
            var shared = await CreateAccountAsync(director, "Shared cash", "50000");
            var results = await Task.WhenAll(
                PostPurchaseAsync(director, supplier.Id, leftKey, "100000", includePayment: true, payment: Payment(shared.Id, "40000")),
                PostPurchaseAsync(second, supplier.Id, rightKey, "100000", includePayment: true, payment: Payment(shared.Id, "40000")));
            Assert.Equal(1, results.Count(response => response.IsSuccessStatusCode));
            Assert.Equal("10000", (await ReadAccountAsync(director, shared.Id)).Balance);

            Assert.Equal(2, await CountAsync("purchasing.purchases"));
            Assert.Equal(2, await CountAsync("finance.supplier_payments"));
            Assert.Equal(2, await CountAsync("finance.movements"));
            Assert.Equal(1, await CountCommandAsync(leftKey) + await CountCommandAsync(rightKey));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task PaidNow_RollsBackEachWrite_RecoversOneEffect_AndRejectsAChangedOrUnauthorizedRetry()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 19, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Atomic mill");
            var cash = await CreateAccountAsync(director, "Atomic cash", "100000");
            var other = await CreateAccountAsync(director, "Other cash", "100000");
            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            Guid Code(string code) => permissions.Single(permission => permission.Code == code).Id;
            var payerRole = await CreateRoleAsync(director, "Payer", [
                Code(PermissionCatalog.RecordPurchasesCode),
                Code(PermissionCatalog.ViewAccountsCode),
                Code(PermissionCatalog.RecordSupplierPaymentsCode),
            ]);
            var recorderRole = await CreateRoleAsync(director, "Recorder", [Code(PermissionCatalog.RecordPurchasesCode)]);
            await CreateUserAsync(director, "payer", [payerRole]);
            using var payer = await SignedInAsync("payer");
            var key = Guid.NewGuid();
            foreach (var stage in new[] { "purchase", "payable", "payment" })
            {
                Arm(stage);
                var failed = await PostPurchaseAsync(payer, supplier.Id, key, "100000", includePayment: true, payment: Payment(cash.Id, "60000"));
                await AuthClient.AssertErrorAsync(failed, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
                fixture.Factory.PurchaseFault.Clear();
                Assert.Equal(0, await CountAsync("purchasing.purchases"));
                Assert.Equal(0, await CountAsync("finance.obligations"));
                Assert.Equal(0, await CountAsync("finance.supplier_payments"));
                Assert.Equal(0, await CountAsync("finance.supplier_payment_applications"));
                Assert.Equal(0, await CountAsync("finance.movements"));
                Assert.Equal(0, await CountCommandAsync(key));
            }

            fixture.Factory.PurchaseFault.AfterCommitted = 1;
            var dropped = await PostPurchaseAsync(payer, supplier.Id, key, "100000", includePayment: true, payment: Payment(cash.Id, "60000"));
            await AuthClient.AssertErrorAsync(dropped, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            fixture.Factory.PurchaseFault.Clear();
            Assert.Equal(1, await CountAsync("purchasing.purchases"));
            Assert.Equal(1, await CountAsync("finance.supplier_payments"));
            Assert.Equal(1, await CountAsync("finance.movements"));
            var recovered = await payer.GetFromJsonAsync<PurchaseBody>($"/api/purchasing/purchases/recoveries/{key}", TestContext.Current.CancellationToken);
            var replay = await ReadPurchaseAsync(await PostPurchaseAsync(payer, supplier.Id, key, "100000", includePayment: true, payment: Payment(cash.Id, "60000")));
            Assert.Equal(recovered!.Id, replay.Id);
            Assert.Equal("40000", replay.RemainingAmount);
            Assert.Equal("100000", replay.ActualCost);
            Assert.Equal(1, await CountAsync("finance.supplier_payments"));
            await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                var claim = await db.IdempotencyRecords.SingleAsync(
                    row => row.IdempotencyKey == key && row.CommandType == PurchaseRules.RecordCommand,
                    TestContext.Current.CancellationToken);
                Assert.Equal(PurchaseRules.PaidResource, claim.ResourceType);
                Assert.Equal("financial", claim.CommandClass);
                Assert.Null(claim.ExpiresAt);
            }

            foreach (var changed in new object?[]
            {
                Payment(other.Id, "60000"),
                Payment(cash.Id, "50000"),
                Payment(cash.Id, "60000", "2026-11-17"),
            })
            {
                var reused = await PostPurchaseAsync(payer, supplier.Id, key, "100000", includePayment: true, payment: changed);
                await AuthClient.AssertErrorAsync(reused, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
            }

            Assert.Equal(1, await CountAsync("purchasing.purchases"));
            Assert.Equal(1, await CountAsync("finance.supplier_payments"));
            Guid payerId;
            await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                payerId = await db.Users.Where(user => user.Username == "payer").Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
            }

            var demote = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/users/{payerId}", new { username = "payer", isActive = true, roleIds = new[] { recorderRole } });
            Assert.Equal(HttpStatusCode.OK, demote.StatusCode);
            var deniedReplay = await PostPurchaseAsync(payer, supplier.Id, key, "100000", includePayment: true, payment: Payment(cash.Id, "60000"));
            await AuthClient.AssertErrorAsync(deniedReplay, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await payer.GetAsync($"/api/purchasing/purchases/recoveries/{key}", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            var still = await ReadPurchaseAsync(await director.GetAsync($"/api/purchasing/purchases/{replay.Id}", TestContext.Current.CancellationToken));
            Assert.Equal("40000", still.RemainingAmount);
            Assert.Equal(1, await CountAsync("finance.supplier_payments"));
            Assert.Equal(1, await CountAsync("finance.movements"));
        }
        finally
        {
            fixture.Factory.PurchaseFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task PaidNow_DoesNotTreatALaterPaymentAsPartOfTheOriginalUnpaidCommand()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 19, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Later mill");
            var cash = await CreateAccountAsync(director, "Later cash", "100000");
            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            var recorderRole = await CreateRoleAsync(director, "Recorder", [
                permissions.Single(permission => permission.Code == PermissionCatalog.RecordPurchasesCode).Id,
            ]);
            await CreateUserAsync(director, "recorder", [recorderRole]);
            using var recorder = await SignedInAsync("recorder");
            var key = Guid.NewGuid();
            var created = await ReadPurchaseAsync(await PostPurchaseAsync(recorder, supplier.Id, key, "100000", includePayment: false));
            var separate = await AuthClient.PostAsync(director, "/api/finance/supplier-payments", new
            {
                purchaseId = created.Id,
                accountId = cash.Id,
                amount = "60000",
                businessOn = PaymentDate,
                idempotencyKey = Guid.NewGuid(),
            });
            Assert.Equal(HttpStatusCode.OK, separate.StatusCode);
            var replay = await ReadPurchaseAsync(await PostPurchaseAsync(recorder, supplier.Id, key, "100000", includePayment: true, payment: null));
            Assert.Equal(created.Id, replay.Id);
            Assert.Equal("40000", replay.RemainingAmount);
            Assert.Equal("100000", replay.ActualCost);
            Assert.Equal(1, await CountAsync("purchasing.purchases"));
            Assert.Equal(1, await CountAsync("finance.supplier_payments"));
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var claim = await db.IdempotencyRecords.SingleAsync(
                row => row.IdempotencyKey == key && row.CommandType == PurchaseRules.RecordCommand,
                TestContext.Current.CancellationToken);
            Assert.Equal(PurchaseRules.Resource, claim.ResourceType);
            var forged = await PostPurchaseAsync(recorder, supplier.Id, key, "100000", includePayment: true, payment: Payment(cash.Id, "60000"));
            await AuthClient.AssertErrorAsync(forged, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            Assert.Equal(1, await CountAsync("purchasing.purchases"));
            Assert.Equal(1, await CountAsync("finance.supplier_payments"));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task PaidNow_KeepsTheCommittedPurchaseWhenPaymentAuthorityIsRevokedBeforeTheResultIsRead()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 19, 8, 0, 0, TimeSpan.Zero));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Revoked mill");
            var cash = await CreateAccountAsync(director, "Revoked cash", "100000");
            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            Guid Code(string code) => permissions.Single(permission => permission.Code == code).Id;
            var payerRole = await CreateRoleAsync(director, "Payer", [
                Code(PermissionCatalog.RecordPurchasesCode),
                Code(PermissionCatalog.ViewAccountsCode),
                Code(PermissionCatalog.RecordSupplierPaymentsCode),
            ]);
            var withoutPayment = await CreateRoleAsync(director, "Without payment", [
                Code(PermissionCatalog.RecordPurchasesCode),
                Code(PermissionCatalog.ViewAccountsCode),
            ]);
            await CreateUserAsync(director, "payer", [payerRole]);
            using var payer = await SignedInAsync("payer");
            Guid payerId;
            await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                payerId = await db.Users.Where(user => user.Username == "payer").Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
            }

            var key = Guid.NewGuid();
            fixture.Factory.PurchaseFault.ArmBeforeResult(entered, release.Task);
            var posting = PostPurchaseAsync(payer, supplier.Id, key, "100000", includePayment: true, payment: Payment(cash.Id, "60000"));
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, (await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/users/{payerId}", new { username = "payer", isActive = true, roleIds = new[] { withoutPayment } })).StatusCode);
            release.TrySetResult();
            var denied = await posting;
            var deniedBody = await denied.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            await AuthClient.AssertErrorAsync(denied, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            Assert.DoesNotContain(cash.Name, deniedBody, StringComparison.Ordinal);
            Assert.DoesNotContain("Revoked mill", deniedBody, StringComparison.Ordinal);
            Assert.DoesNotContain("60000", deniedBody, StringComparison.Ordinal);
            Assert.DoesNotContain("appliedAmount", deniedBody, StringComparison.Ordinal);
            Assert.Equal(1, await CountAsync("purchasing.purchases"));
            Assert.Equal(1, await CountAsync("finance.obligations"));
            Assert.Equal(1, await CountAsync("finance.supplier_payments"));
            Assert.Equal(1, await CountAsync("finance.supplier_payment_applications"));
            Assert.Equal(1, await CountAsync("finance.movements"));

            var deniedRecovery = await payer.GetAsync($"/api/purchasing/purchases/recoveries/{key}", TestContext.Current.CancellationToken);
            var deniedRecoveryBody = await deniedRecovery.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            await AuthClient.AssertErrorAsync(deniedRecovery, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            Assert.DoesNotContain(cash.Name, deniedRecoveryBody, StringComparison.Ordinal);
            Assert.DoesNotContain("60000", deniedRecoveryBody, StringComparison.Ordinal);

            Assert.Equal(HttpStatusCode.OK, (await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/users/{payerId}", new { username = "payer", isActive = true, roleIds = new[] { payerRole } })).StatusCode);
            var recovered = await ReadPurchaseAsync(await payer.GetAsync($"/api/purchasing/purchases/recoveries/{key}", TestContext.Current.CancellationToken));
            Assert.Equal("100000", recovered.Payable.Amount);
            Assert.Equal("60000", recovered.AppliedAmount);
            Assert.Equal("40000", recovered.RemainingAmount);
            Assert.Equal("100000", recovered.ActualCost);
            Assert.Single(recovered.Payments);
            var replay = await ReadPurchaseAsync(await PostPurchaseAsync(payer, supplier.Id, key, "100000", includePayment: true, payment: Payment(cash.Id, "60000")));
            Assert.Equal(recovered.Id, replay.Id);
            Assert.Equal(1, await CountAsync("finance.obligations"));
            Assert.Equal(1, await CountAsync("finance.supplier_payments"));
            Assert.Equal(1, await CountAsync("finance.supplier_payment_applications"));
            Assert.Equal(1, await CountAsync("finance.movements"));
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.PurchaseFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    private void Arm(string stage)
    {
        fixture.Factory.PurchaseFault.Clear();
        if (stage == "purchase")
        {
            fixture.Factory.PurchaseFault.AfterPurchase = 1;
        }
        else if (stage == "payable")
        {
            fixture.Factory.PurchaseFault.AfterPayable = 1;
        }
        else
        {
            fixture.Factory.PurchaseFault.AfterPayment = 1;
        }
    }

    private async Task<int> CountCommandAsync(Guid key)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.IdempotencyRecords.CountAsync(
            row => row.IdempotencyKey == key && row.CommandType == PurchaseRules.RecordCommand,
            TestContext.Current.CancellationToken);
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

    private static object Payment(Guid accountId, string amount, string businessOn = PaymentDate) =>
        new { accountId, amount, businessOn };

    private static async Task<HttpResponseMessage> PostPurchaseAsync(
        HttpClient client,
        Guid supplierId,
        Guid key,
        string lineTotal,
        bool includePayment,
        object? payment = null,
        string taxState = PurchaseRules.Unconfirmed,
        string? recoverable = null)
    {
        var body = new Dictionary<string, object?>
        {
            ["supplierId"] = supplierId,
            ["purchasedOn"] = "2026-10-15",
            ["taxState"] = taxState,
            ["recoverableAmount"] = recoverable,
            ["idempotencyKey"] = key,
            ["lines"] = new object[]
            {
                new
                {
                    specifications = "Boards",
                    quantityUnit = "sheet",
                    priceBasis = "per sheet",
                    quantity = "1",
                    unitPrice = lineTotal,
                    lineTotal,
                    confirmDiscrepancy = false,
                    discrepancyReason = (string?)null,
                },
            },
        };
        if (includePayment)
        {
            body["payment"] = payment;
        }

        if (includePayment && payment is null)
        {
            var token = await AuthClient.TokenAsync(client);
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/purchasing/purchases")
            {
                Content = new StringContent(JsonWithNullPayment(body), Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("X-CSRF-Token", token);
            return await client.SendAsync(request, TestContext.Current.CancellationToken);
        }

        return await AuthClient.PostAsync(client, "/api/purchasing/purchases", body);
    }

    private static string JsonWithNullPayment(Dictionary<string, object?> body)
    {
        body.Remove("payment");
        var json = JsonSerializer.Serialize(body, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return json[..^1] + ",\"payment\":null}";
    }

    private static async Task<PurchaseBody> ReadPurchaseAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<PurchaseBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<AccountBody> ReadAccountAsync(HttpClient client, Guid accountId) =>
        (await client.GetFromJsonAsync<AccountBody>($"/api/finance/accounts/{accountId}", TestContext.Current.CancellationToken))!;

    private static async Task<CompanyBody> CreateCompanyAsync(HttpClient client, string name)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/companies",
            new { name, phone = (string?)null, email = (string?)null, isClient = false, isSupplier = true, stage = "established", isActive = true },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return (await response.Content.ReadFromJsonAsync<CompanyBody>(TestContext.Current.CancellationToken))!;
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
        Assert.True(response.StatusCode == HttpStatusCode.OK || response.StatusCode == HttpStatusCode.Created, json);
        return (await response.Content.ReadFromJsonAsync<AccountBody>(TestContext.Current.CancellationToken))!;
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

    private sealed record RoleBody(Guid Id);

    private sealed record CompanyBody(Guid Id);

    private sealed record AccountBody(Guid Id, string Name, string Balance);

    private sealed record PayableBody(Guid ObligationId, string Amount, string Currency);

    private sealed record PaymentLine(Guid Id, string Amount, string BusinessOn, Guid? AccountId, string? AccountName);

    private sealed record PurchaseBody(
        Guid Id,
        string SupplierTotal,
        string ActualCost,
        string AppliedAmount,
        string RemainingAmount,
        PayableBody Payable,
        PaymentLine[] Payments);
}
