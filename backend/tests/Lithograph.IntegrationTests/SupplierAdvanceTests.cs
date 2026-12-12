using System.Net;
using System.Net.Http.Json;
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
public sealed class SupplierAdvanceTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";
    private const string Reason = "The application was recorded against the wrong purchase.";

    [Fact]
    public async Task DepositThenApplication_KeepsOneMovementAndThePurchaseCost()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Team Print Supplier");
            var cash = await CreateAccountAsync(director, "Advance cash", "200000");
            var depositKey = Guid.NewGuid();
            var deposit = await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", depositKey);
            Assert.Equal("50000", deposit.Available);
            Assert.Equal("150000", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierAdvanceRules.Purpose));
            Assert.Equal(50000m, await PurposeAmountAsync(cash.Id, SupplierAdvanceRules.Purpose));
            Assert.Equal(0, await CountAsync("finance.supplier_payments"));
            var history = await director.GetStringAsync($"/api/finance/accounts/{cash.Id}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains(SupplierAdvanceRules.Label, history, StringComparison.Ordinal);
            Assert.DoesNotContain(supplier.Name, history, StringComparison.Ordinal);

            var purchase = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var open = await ReadPurchaseAsync(director, purchase.Id);
            Assert.Equal("100000", open.SupplierTotal);
            Assert.Equal("100000", open.ActualCost);
            Assert.Equal("0", open.AppliedAmount);
            Assert.Equal("100000", open.RemainingAmount);
            Assert.Equal("50000", (await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", depositKey)).Available);

            var applied = await ApplyAsync(director, deposit.Id, purchase.Id, "30000");
            Assert.Equal("20000", applied.Available);
            Assert.Equal("30000", applied.Applied);
            Assert.Equal("70000", applied.Remaining);
            var settled = await ReadPurchaseAsync(director, purchase.Id);
            Assert.Equal("30000", settled.AppliedAmount);
            Assert.Equal("70000", settled.RemainingAmount);
            Assert.Equal("100000", settled.ActualCost);
            Assert.Equal("150000", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierAdvanceRules.Purpose));
            Assert.Equal(0, await CountAsync("finance.supplier_payments"));
            Assert.Equal(1, await CountAsync("finance.supplier_advance_applications"));

            var tooMuchAdvance = await PostApplicationAsync(director, deposit.Id, purchase.Id, "50000", Guid.NewGuid());
            var advanceError = await AuthClient.AssertErrorAsync(tooMuchAdvance, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierAdvanceApplicationRules.OverAdvanceMessage, advanceError.Errors!["amount"][0], StringComparison.Ordinal);
            Assert.Equal(1, await CountAsync("finance.supplier_advance_applications"));
            Assert.Equal("70000", (await ReadPurchaseAsync(director, purchase.Id)).RemainingAmount);
            Assert.Equal("20000", (await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", depositKey)).Available);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task PaidPurchase_RejectsAnApplicationPastTheRemainder()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Paid printer");
            var cash = await CreateAccountAsync(director, "Paid cash", "200000");
            var depositKey = Guid.NewGuid();
            var deposit = await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", depositKey);
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "100000");
            await PayAsync(director, purchase.Id, cash.Id, "60000");
            var rejected = await PostApplicationAsync(director, deposit.Id, purchase.Id, "50000", Guid.NewGuid());
            var error = await AuthClient.AssertErrorAsync(rejected, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierAdvanceApplicationRules.OverPayableMessage, error.Errors!["amount"][0], StringComparison.Ordinal);
            Assert.Equal(0, await CountAsync("finance.supplier_advance_applications"));
            var after = await ReadPurchaseAsync(director, purchase.Id);
            Assert.Equal("60000", after.AppliedAmount);
            Assert.Equal("40000", after.RemainingAmount);
            Assert.Equal("100000", after.ActualCost);
            Assert.Equal("50000", (await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", depositKey)).Available);
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierAdvanceRules.Purpose));
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierPaymentRules.Purpose));
            Assert.Equal(50000m, await PurposeAmountAsync(cash.Id, SupplierAdvanceRules.Purpose));
            Assert.Equal(60000m, await PurposeAmountAsync(cash.Id, SupplierPaymentRules.Purpose));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task TwoPurchases_CompeteForOneAdvance()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInDirectorAsync();
            var supplier = await CreateCompanyAsync(director, "Shared printer");
            var cash = await CreateAccountAsync(director, "Shared cash", "200000");
            var depositKey = Guid.NewGuid();
            var deposit = await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", depositKey);
            var left = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var right = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var raced = await Task.WhenAll(
                PostApplicationAsync(director, deposit.Id, left.Id, "30000", Guid.NewGuid()),
                PostApplicationAsync(second, deposit.Id, right.Id, "30000", Guid.NewGuid()));
            Assert.Contains(HttpStatusCode.OK, raced.Select(response => response.StatusCode));
            Assert.Contains(HttpStatusCode.BadRequest, raced.Select(response => response.StatusCode));
            Assert.Equal(1, await CountAsync("finance.supplier_advance_applications"));
            Assert.Equal("20000", (await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", depositKey)).Available);
            Assert.Equal("100000", (await ReadPurchaseAsync(director, left.Id)).ActualCost);
            Assert.Equal("100000", (await ReadPurchaseAsync(director, right.Id)).ActualCost);
            var remainders = new[]
            {
                (await ReadPurchaseAsync(director, left.Id)).RemainingAmount,
                (await ReadPurchaseAsync(director, right.Id)).RemainingAmount,
            };
            Assert.Contains("70000", remainders);
            Assert.Contains("100000", remainders);
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierAdvanceRules.Purpose));
            Assert.Equal(50000m, await PurposeAmountAsync(cash.Id, SupplierAdvanceRules.Purpose));

            var winner = remainders[0] == "70000" ? left.Id : right.Id;
            var retry = await PostApplicationAsync(director, deposit.Id, winner, "30000", Guid.NewGuid());
            var error = await AuthClient.AssertErrorAsync(retry, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierAdvanceApplicationRules.OverAdvanceMessage, error.Errors!["amount"][0], StringComparison.Ordinal);
            Assert.Equal(1, await CountAsync("finance.supplier_advance_applications"));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task PaymentAndApplication_OneCommitsAndTheOtherWritesNothing()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInDirectorAsync();
            var supplier = await CreateCompanyAsync(director, "Race printer");
            var cash = await CreateAccountAsync(director, "Race cash", "200000");
            var depositKey = Guid.NewGuid();
            var deposit = await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", depositKey);
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var raced = await Task.WhenAll(
                PostPaymentAsync(director, purchase.Id, cash.Id, "60000", Guid.NewGuid()),
                PostApplicationAsync(second, deposit.Id, purchase.Id, "50000", Guid.NewGuid()));
            Assert.Contains(HttpStatusCode.OK, raced.Select(response => response.StatusCode));
            Assert.Contains(HttpStatusCode.BadRequest, raced.Select(response => response.StatusCode));
            var after = await ReadPurchaseAsync(director, purchase.Id);
            Assert.Equal("100000", after.ActualCost);
            var available = (await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", depositKey)).Available;
            if (raced[0].StatusCode == HttpStatusCode.OK)
            {
                Assert.Equal("40000", after.RemainingAmount);
                Assert.Equal("60000", after.AppliedAmount);
                Assert.Equal("50000", available);
                Assert.Equal(0, await CountAsync("finance.supplier_advance_applications"));
                Assert.Equal(1, await CountAsync("finance.supplier_payments"));
            }
            else
            {
                Assert.Equal("50000", after.RemainingAmount);
                Assert.Equal("50000", after.AppliedAmount);
                Assert.Equal("0", available);
                Assert.Equal(1, await CountAsync("finance.supplier_advance_applications"));
                Assert.Equal(0, await CountAsync("finance.supplier_payments"));
                var followUp = await PostPaymentAsync(director, purchase.Id, cash.Id, "60000", Guid.NewGuid());
                var error = await AuthClient.AssertErrorAsync(followUp, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
                Assert.Contains(SupplierPaymentRules.OverPaymentMessage, error.Errors!["amount"][0], StringComparison.Ordinal);
                Assert.Equal(0, await CountAsync("finance.supplier_payments"));
            }

            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierAdvanceRules.Purpose));
            Assert.Equal(50000m, await PurposeAmountAsync(cash.Id, SupplierAdvanceRules.Purpose));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task LostResponses_ReturnTheSameDepositAndApplication()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Recovery printer");
            var cash = await CreateAccountAsync(director, "Recovery cash", "200000");
            var depositKey = Guid.NewGuid();
            fixture.Factory.SupplierAdvanceFault.BeforeAdvance = 1;
            var failedDeposit = await PostAdvanceAsync(director, supplier.Id, cash.Id, "50000", depositKey);
            await AuthClient.AssertErrorAsync(failedDeposit, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            fixture.Factory.SupplierAdvanceFault.Clear();
            Assert.Equal(0, await CountAsync("finance.supplier_advances"));
            Assert.Equal(0, await CountPurposeAsync(cash.Id, SupplierAdvanceRules.Purpose));

            var deposit = await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", depositKey);
            var replayedDeposit = await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", depositKey);
            Assert.Equal(deposit.Id, replayedDeposit.Id);
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierAdvanceRules.Purpose));
            var changedDeposit = await PostAdvanceAsync(director, supplier.Id, cash.Id, "40000", depositKey);
            await AuthClient.AssertErrorAsync(changedDeposit, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
            Assert.Equal(1, await CountAsync("finance.supplier_advances"));
            var recoveredDeposit = (await director.GetFromJsonAsync<AdvanceBody>(
                $"/api/finance/supplier-advances/recoveries/{depositKey}",
                TestContext.Current.CancellationToken))!;
            Assert.Equal(deposit.Id, recoveredDeposit.Id);
            Assert.Equal("50000", recoveredDeposit.Available);

            var purchaseKey = Guid.NewGuid();
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "100000", purchaseKey);
            var applicationKey = Guid.NewGuid();
            fixture.Factory.SupplierAdvanceFault.BeforeApplication = 1;
            var failedApplication = await PostApplicationAsync(director, deposit.Id, purchase.Id, "30000", applicationKey);
            await AuthClient.AssertErrorAsync(failedApplication, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            fixture.Factory.SupplierAdvanceFault.Clear();
            Assert.Equal(0, await CountAsync("finance.supplier_advance_applications"));
            Assert.Equal("50000", (await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", depositKey)).Available);
            Assert.Equal("100000", (await ReadPurchaseAsync(director, purchase.Id)).RemainingAmount);

            var applied = await ApplyAsync(director, deposit.Id, purchase.Id, "30000", applicationKey);
            var replayed = await ApplyAsync(director, deposit.Id, purchase.Id, "30000", applicationKey);
            Assert.Equal(applied.Id, replayed.Id);
            Assert.Equal("20000", replayed.Available);
            Assert.Equal("70000", replayed.Remaining);
            Assert.Equal("100000", (await ReadPurchaseAsync(director, purchase.Id)).ActualCost);
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierAdvanceRules.Purpose));
            var changed = await PostApplicationAsync(director, deposit.Id, purchase.Id, "20000", applicationKey);
            await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
            Assert.Equal(1, await CountAsync("finance.supplier_advance_applications"));
            var recovered = (await director.GetFromJsonAsync<ApplicationBody>(
                $"/api/finance/supplier-advance-applications/recoveries/{applicationKey}",
                TestContext.Current.CancellationToken))!;
            Assert.Equal(applied.Id, recovered.Id);

            await AuthClient.AssertErrorAsync(
                await director.GetAsync($"/api/finance/supplier-payments/recoveries/{applicationKey}", TestContext.Current.CancellationToken),
                HttpStatusCode.NotFound,
                ErrorCodes.NotFound);
            await AuthClient.AssertErrorAsync(
                await director.GetAsync($"/api/finance/supplier-payments/recoveries/{depositKey}", TestContext.Current.CancellationToken),
                HttpStatusCode.NotFound,
                ErrorCodes.NotFound);
            var purchaseRecovery = (await director.GetFromJsonAsync<PurchaseBody>(
                $"/api/purchasing/purchases/recoveries/{purchaseKey}",
                TestContext.Current.CancellationToken))!;
            Assert.Equal(purchase.Id, purchaseRecovery.Id);
            Assert.Equal(1, await CountAsync("finance.supplier_advance_applications"));
            Assert.Equal(1, await CountAsync("purchasing.purchases"));
        }
        finally
        {
            fixture.Factory.SupplierAdvanceFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task ReleaseUndoesTheApplication_AndCorrectionWaitsUntilThen()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Correction printer");
            var cash = await CreateAccountAsync(director, "Correction cash", "200000");
            var depositKey = Guid.NewGuid();
            var deposit = await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", depositKey, "2026-10-10");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var applied = await ApplyAsync(director, deposit.Id, purchase.Id, "30000");
            var blocked = await PostCorrectionAsync(director, Guid.NewGuid(), "void", deposit.Id, null, null, null, null, Reason);
            var blockedError = await AuthClient.AssertErrorAsync(blocked, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierAdvanceRules.BelowAppliedMessage, blockedError.Errors!["amount"][0], StringComparison.Ordinal);
            Assert.Equal(0, await CountAsync("finance.supplier_advance_corrections"));
            Assert.Equal("20000", (await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", depositKey, "2026-10-10")).Available);
            Assert.Equal("100000", (await ReadPurchaseAsync(director, purchase.Id)).ActualCost);
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierAdvanceRules.Purpose));

            var floor = await PostPurchaseCorrectionAsync(director, purchase.Id, 0, "29999");
            var floorError = await AuthClient.AssertErrorAsync(floor, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierPaymentRules.BelowAppliedMessage, floorError.Errors!["supplierTotal"][0], StringComparison.Ordinal);
            Assert.Equal("100000", (await ReadPurchaseAsync(director, purchase.Id)).SupplierTotal);

            var missing = await PostReleaseAsync(director, Guid.NewGuid(), applied.Id, "30000", Reason, false);
            await AuthClient.AssertErrorAsync(missing, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            var released = await ReleaseAsync(director, applied.Id, "30000");
            Assert.Equal(CorrectionRules.Declaration, released.Declaration);
            Assert.Equal("50000", released.Available);
            Assert.Equal("0", released.Applied);
            Assert.Equal("100000", released.Remaining);
            Assert.Equal("100000", (await ReadPurchaseAsync(director, purchase.Id)).ActualCost);
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierAdvanceRules.Purpose));
            Assert.Equal(0, await CountPurposeAsync(cash.Id, SupplierAdvanceCorrectionRules.Purpose));
            Assert.Equal("150000", (await ReadAccountAsync(director, cash.Id)).Balance);

            var again = await PostReleaseAsync(director, Guid.NewGuid(), applied.Id, "30000", Reason, true);
            var againError = await AuthClient.AssertErrorAsync(again, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierAdvanceReleaseRules.OverApplicationMessage, againError.Errors!["amount"][0], StringComparison.Ordinal);
            Assert.Equal(1, await CountAsync("finance.supplier_advance_releases"));

            var voided = await CorrectAsync(director, "void", deposit.Id, null, null, null, null, Reason);
            Assert.Equal("void", voided.Action);
            Assert.Equal("0", voided.Available);
            var afterVoid = await director.GetStringAsync($"/api/finance/accounts/{cash.Id}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.DoesNotContain(SupplierAdvanceRules.Label, afterVoid, StringComparison.Ordinal);
            Assert.DoesNotContain(supplier.Name, afterVoid, StringComparison.Ordinal);
            Assert.Equal("200000", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierAdvanceRules.Purpose));
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierAdvanceCorrectionRules.Purpose));

            var replacedDeposit = await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", businessOn: "2026-10-10");
            var replaced = await CorrectAsync(director, "replace", replacedDeposit.Id, null, cash.Id, "40000", "2026-10-10", Reason);
            Assert.Equal("40000", replaced.Available);
            var afterReplace = await director.GetStringAsync($"/api/finance/accounts/{cash.Id}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains(SupplierAdvanceRules.Label, afterReplace, StringComparison.Ordinal);
            Assert.Equal("160000", (await ReadAccountAsync(director, cash.Id)).Balance);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task AuthoritiesStaySeparate_AndOnlyAnActiveSupplierCompanyCanBeNamed()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        List<Grant> removed = [];
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Eligible printer");
            var other = await CreateCompanyAsync(director, "Other printer");
            var cash = await CreateAccountAsync(director, "Authority cash", "200000");
            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            Guid Code(string code) => permissions.Single(permission => permission.Code == code).Id;
            var recordRole = await CreateRoleAsync(director, "Advance recorder", [
                Code(PermissionCatalog.RecordSupplierAdvancesCode),
                Code(PermissionCatalog.ViewAccountsCode),
                Code(PermissionCatalog.RecordPurchasesCode),
            ]);
            var applyRole = await CreateRoleAsync(director, "Advance applier", [
                Code(PermissionCatalog.ApplySupplierAdvancesCode),
                Code(PermissionCatalog.RecordPurchasesCode),
            ]);
            var payerRole = await CreateRoleAsync(director, "Payment only", [
                Code(PermissionCatalog.RecordSupplierPaymentsCode),
                Code(PermissionCatalog.ViewAccountsCode),
                Code(PermissionCatalog.RecordPurchasesCode),
            ]);
            var readerRole = await CreateRoleAsync(director, "Purchase reader", [Code(PermissionCatalog.RecordPurchasesCode)]);
            await CreateUserAsync(director, "advance-recorder", [recordRole]);
            await CreateUserAsync(director, "advance-applier", [applyRole]);
            await CreateUserAsync(director, "advance-payer", [payerRole]);
            await CreateUserAsync(director, "advance-reader", [readerRole]);
            using var recorder = await SignedInAsync("advance-recorder");
            using var applier = await SignedInAsync("advance-applier");
            using var payer = await SignedInAsync("advance-payer");
            using var reader = await SignedInAsync("advance-reader");

            var deposit = await RecordAdvanceAsync(recorder, supplier.Id, cash.Id, "50000");
            await AuthClient.AssertErrorAsync(
                await PostApplicationAsync(recorder, deposit.Id, Guid.NewGuid(), "1000", Guid.NewGuid()),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(
                await PostAdvanceAsync(applier, supplier.Id, cash.Id, "1000", Guid.NewGuid()),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(
                await applier.GetAsync($"/api/finance/accounts/{cash.Id}", TestContext.Current.CancellationToken),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(
                await PostAdvanceAsync(payer, supplier.Id, cash.Id, "1000", Guid.NewGuid()),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(
                await PostApplicationAsync(payer, deposit.Id, Guid.NewGuid(), "1000", Guid.NewGuid()),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);

            var purchase = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var otherPurchase = await CreatePurchaseAsync(director, other.Id, "100000");
            var unrelated = await PostApplicationAsync(applier, deposit.Id, otherPurchase.Id, "1000", Guid.NewGuid());
            var unrelatedError = await AuthClient.AssertErrorAsync(unrelated, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierAdvanceApplicationRules.UnrelatedMessage, unrelatedError.Errors!["purchaseId"][0], StringComparison.Ordinal);
            var applyKey = Guid.NewGuid();
            var applyResponse = await PostApplicationAsync(applier, deposit.Id, purchase.Id, "30000", applyKey);
            var applyJson = await applyResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.True(applyResponse.IsSuccessStatusCode, applyJson);
            Assert.DoesNotContain(cash.Id.ToString(), applyJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(cash.Name, applyJson, StringComparison.Ordinal);
            var applied = System.Text.Json.JsonSerializer.Deserialize<ApplicationBody>(
                applyJson,
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            Assert.Equal("70000", applied.Remaining);
            var recovery = await applier.GetAsync(
                $"/api/finance/supplier-advance-applications/recoveries/{applyKey}",
                TestContext.Current.CancellationToken);
            var recoveryJson = await recovery.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, recovery.StatusCode);
            Assert.DoesNotContain(cash.Id.ToString(), recoveryJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(cash.Name, recoveryJson, StringComparison.Ordinal);
            var purchaseJson = await applier.GetStringAsync(
                $"/api/purchasing/purchases/{purchase.Id}",
                TestContext.Current.CancellationToken);
            Assert.DoesNotContain(cash.Id.ToString(), purchaseJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(cash.Name, purchaseJson, StringComparison.Ordinal);
            await AuthClient.AssertErrorAsync(
                await PostReleaseAsync(applier, Guid.NewGuid(), applied.Id, "30000", Reason, true),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(
                await PostReleaseAsync(reader, Guid.NewGuid(), applied.Id, "30000", Reason, true),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);

            var clientOnly = await CreateCompanyAsync(director, "Client only", supplierRole: false);
            var notSupplier = await PostAdvanceAsync(director, clientOnly.Id, cash.Id, "1000", Guid.NewGuid());
            var notSupplierError = await AuthClient.AssertErrorAsync(notSupplier, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierAdvanceRules.SupplierMessage, notSupplierError.Errors!["supplierId"][0], StringComparison.Ordinal);
            var contact = await CreateContactAsync(director, "Press contact", supplier.Id);
            var contactRejected = await PostAdvanceAsync(director, contact.Id, cash.Id, "1000", Guid.NewGuid());
            var contactError = await AuthClient.AssertErrorAsync(contactRejected, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierAdvanceRules.SupplierMessage, contactError.Errors!["supplierId"][0], StringComparison.Ordinal);

            await DeactivateSupplierAsync(director, supplier);
            var inactiveDeposit = await PostAdvanceAsync(director, supplier.Id, cash.Id, "1000", Guid.NewGuid());
            await AuthClient.AssertErrorAsync(inactiveDeposit, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            var secondPurchase = await CreatePurchaseAsync(director, other.Id, "100000");
            var inactiveApplication = await PostApplicationAsync(director, deposit.Id, secondPurchase.Id, "1000", Guid.NewGuid());
            await AuthClient.AssertErrorAsync(inactiveApplication, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

            removed = await RemoveDirectorGrantsAsync(PermissionCatalog.ViewAccountsCode);
            var released = await ReleaseAsync(director, applied.Id, "30000");
            Assert.Equal("50000", released.Available);
            var hiddenCorrection = await PostCorrectionAsync(director, Guid.NewGuid(), "void", deposit.Id, null, null, null, null, Reason);
            await AuthClient.AssertErrorAsync(hiddenCorrection, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            Assert.Equal(0, await CountAsync("finance.supplier_advance_corrections"));
        }
        finally
        {
            if (removed.Count > 0)
            {
                await RestoreAsync(removed);
            }

            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task PartialRelease_LeavesTwentyThousandApplied_AndFurtherReleasesStayOnThatApplication()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Partial printer");
            var cash = await CreateAccountAsync(director, "Partial cash", "200000");
            var deposit = await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", businessOn: "2026-10-10");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var applied = await ApplyAsync(director, deposit.Id, purchase.Id, "30000");
            var released = await ReleaseAsync(director, applied.Id, "10000");
            Assert.Equal("10000", released.Amount);
            Assert.Equal("30000", released.Available);
            Assert.Equal("20000", released.Applied);
            Assert.Equal("80000", released.Remaining);
            var details = await ReadPurchaseAsync(director, purchase.Id);
            Assert.Equal("20000", details.AppliedAmount);
            Assert.Equal("80000", details.RemainingAmount);
            Assert.Equal("100000", details.ActualCost);
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierAdvanceRules.Purpose));
            Assert.Equal(50000m, await PurposeAmountAsync(cash.Id, SupplierAdvanceRules.Purpose));

            var over = await PostReleaseAsync(director, Guid.NewGuid(), applied.Id, "20001", Reason, true);
            var overError = await AuthClient.AssertErrorAsync(over, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierAdvanceReleaseRules.OverApplicationMessage, overError.Errors!["amount"][0], StringComparison.Ordinal);
            Assert.Equal(1, await CountAsync("finance.supplier_advance_releases"));
            var database = await RawReleaseAsync(applied.Id, 20001m);
            Assert.Contains(SupplierAdvanceReleaseRules.OverApplicationMessage, database, StringComparison.Ordinal);
            Assert.Equal(1, await CountAsync("finance.supplier_advance_releases"));
            Assert.Equal("20000", (await ReadPurchaseAsync(director, purchase.Id)).AppliedAmount);

            var further = await ReleaseAsync(director, applied.Id, "5000");
            Assert.Equal("35000", further.Available);
            Assert.Equal("15000", further.Applied);
            Assert.Equal("85000", further.Remaining);
            Assert.Equal("100000", (await ReadPurchaseAsync(director, purchase.Id)).ActualCost);
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierAdvanceRules.Purpose));
            var pastRemainder = await PostReleaseAsync(director, Guid.NewGuid(), applied.Id, "15001", Reason, true);
            var pastError = await AuthClient.AssertErrorAsync(pastRemainder, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierAdvanceReleaseRules.OverApplicationMessage, pastError.Errors!["amount"][0], StringComparison.Ordinal);

            var overPayment = await PostPaymentAsync(director, purchase.Id, cash.Id, "85001", Guid.NewGuid());
            var overPaymentError = await AuthClient.AssertErrorAsync(overPayment, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierPaymentRules.OverPaymentMessage, overPaymentError.Errors!["amount"][0], StringComparison.Ordinal);
            await PayAsync(director, purchase.Id, cash.Id, "60000");
            var combined = await ReadPurchaseAsync(director, purchase.Id);
            Assert.Equal("75000", combined.AppliedAmount);
            Assert.Equal("25000", combined.RemainingAmount);
            Assert.Equal("100000", combined.ActualCost);
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierAdvanceRules.Purpose));
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierPaymentRules.Purpose));
            var pastCombined = await PostPaymentAsync(director, purchase.Id, cash.Id, "25001", Guid.NewGuid());
            await AuthClient.AssertErrorAsync(pastCombined, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

            var below = await PostPurchaseCorrectionAsync(director, purchase.Id, 0, "74999");
            var belowError = await AuthClient.AssertErrorAsync(below, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierPaymentRules.BelowAppliedMessage, belowError.Errors!["supplierTotal"][0], StringComparison.Ordinal);
            Assert.Equal("100000", (await ReadPurchaseAsync(director, purchase.Id)).SupplierTotal);
            var matched = await PostPurchaseCorrectionAsync(director, purchase.Id, 0, "75000");
            Assert.Equal(HttpStatusCode.OK, matched.StatusCode);
            var settled = await ReadPurchaseAsync(director, purchase.Id);
            Assert.Equal("75000", settled.SupplierTotal);
            Assert.Equal("75000", settled.AppliedAmount);
            Assert.Equal("0", settled.RemainingAmount);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task ReplacementAboveTheAppliedAmount_KeepsTheApplication()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Kept printer");
            var cash = await CreateAccountAsync(director, "Kept cash", "200000");
            var bank = await CreateAccountAsync(director, "Kept bank", "100000", "bank");
            var empty = await CreateAccountAsync(director, "Empty cash", "0");
            var deposit = await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", businessOn: "2026-10-10");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var applied = await ApplyAsync(director, deposit.Id, purchase.Id, "30000");
            var reduced = await CorrectAsync(director, "replace", deposit.Id, null, cash.Id, "40000", "2026-10-10", Reason);
            Assert.Equal("10000", reduced.Available);
            var kept = await ReadPurchaseAsync(director, purchase.Id);
            Assert.Equal("30000", kept.AppliedAmount);
            Assert.Equal("70000", kept.RemainingAmount);
            Assert.Equal("100000", kept.ActualCost);
            Assert.Equal(1, await CountAsync("finance.supplier_advance_applications"));
            Assert.Equal("160000", (await ReadAccountAsync(director, cash.Id)).Balance);

            var tooSmall = await PostCorrectionAsync(director, Guid.NewGuid(), "replace", null, reduced.Id, cash.Id, "20000", "2026-10-10", Reason);
            var tooSmallError = await AuthClient.AssertErrorAsync(tooSmall, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierAdvanceRules.BelowAppliedMessage, tooSmallError.Errors!["amount"][0], StringComparison.Ordinal);
            var voided = await PostCorrectionAsync(director, Guid.NewGuid(), "void", null, reduced.Id, null, null, null, Reason);
            var voidedError = await AuthClient.AssertErrorAsync(voided, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierAdvanceRules.BelowAppliedMessage, voidedError.Errors!["amount"][0], StringComparison.Ordinal);
            var breached = await PostCorrectionAsync(director, Guid.NewGuid(), "replace", null, reduced.Id, empty.Id, "40000", "2026-10-12", Reason);
            var breachedError = await AuthClient.AssertErrorAsync(breached, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierPaymentRules.BelowZeroMessage, breachedError.Errors!["accountId"][0], StringComparison.Ordinal);
            Assert.Equal(1, await CountAsync("finance.supplier_advance_corrections"));
            Assert.Equal("30000", (await ReadPurchaseAsync(director, purchase.Id)).AppliedAmount);
            Assert.Equal("0", (await ReadAccountAsync(director, empty.Id)).Balance);

            var moved = await ReadAsync<CorrectionBody>(await PostCorrectionAsync(
                director, Guid.NewGuid(), "replace", null, reduced.Id, bank.Id, "40000", "2026-10-12", Reason));
            Assert.Equal("10000", moved.Available);
            var afterMove = await ReadPurchaseAsync(director, purchase.Id);
            Assert.Equal("30000", afterMove.AppliedAmount);
            Assert.Equal("70000", afterMove.RemainingAmount);
            Assert.Equal("100000", afterMove.ActualCost);
            Assert.Equal("200000", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal("60000", (await ReadAccountAsync(director, bank.Id)).Balance);
            var bankHistory = await director.GetStringAsync($"/api/finance/accounts/{bank.Id}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains(SupplierAdvanceRules.Label, bankHistory, StringComparison.Ordinal);
            var cashHistory = await director.GetStringAsync($"/api/finance/accounts/{cash.Id}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.DoesNotContain(SupplierAdvanceRules.Label, cashHistory, StringComparison.Ordinal);

            var released = await ReleaseAsync(director, applied.Id, "10000");
            Assert.Equal("20000", released.Available);
            Assert.Equal("20000", released.Applied);
            var fitted = await ReadAsync<CorrectionBody>(await PostCorrectionAsync(
                director, Guid.NewGuid(), "replace", null, moved.Id, bank.Id, "20000", "2026-10-12", Reason));
            Assert.Equal("0", fitted.Available);
            var afterFit = await ReadPurchaseAsync(director, purchase.Id);
            Assert.Equal("20000", afterFit.AppliedAmount);
            Assert.Equal("80000", afterFit.RemainingAmount);
            Assert.Equal("100000", afterFit.ActualCost);
            Assert.Equal("80000", (await ReadAccountAsync(director, bank.Id)).Balance);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task FormerSupplier_BlocksNewUseAndKeepsTheHistoricalRecord()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var retired = await CreateCompanyAsync(director, "Retired printer");
            var inactive = await CreateCompanyAsync(director, "Inactive printer");
            var cash = await CreateAccountAsync(director, "History cash", "200000");
            var retiredDeposit = await RecordAdvanceAsync(director, retired.Id, cash.Id, "50000", businessOn: "2026-10-10");
            var retiredPurchase = await CreatePurchaseAsync(director, retired.Id, "100000");
            var retiredApplication = await ApplyAsync(director, retiredDeposit.Id, retiredPurchase.Id, "30000");
            var inactiveDeposit = await RecordAdvanceAsync(director, inactive.Id, cash.Id, "50000", businessOn: "2026-10-10");
            var inactivePurchase = await CreatePurchaseAsync(director, inactive.Id, "100000");
            var inactiveApplication = await ApplyAsync(director, inactiveDeposit.Id, inactivePurchase.Id, "30000");

            await UpdateCompanyAsync(director, retired, supplier: false, active: true);
            await AssertRejectedSupplierAsync(await PostAdvanceAsync(director, retired.Id, cash.Id, "1000", Guid.NewGuid()));
            await AssertRejectedSupplierAsync(await PostApplicationAsync(director, retiredDeposit.Id, retiredPurchase.Id, "1000", Guid.NewGuid()));
            var afterRole = await director.GetStringAsync($"/api/finance/accounts/{cash.Id}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains(SupplierAdvanceRules.Label, afterRole, StringComparison.Ordinal);
            Assert.DoesNotContain(retired.Name, afterRole, StringComparison.Ordinal);
            var released = await ReleaseAsync(director, retiredApplication.Id, "10000");
            Assert.Equal("20000", released.Applied);
            var corrected = await CorrectAsync(director, "replace", retiredDeposit.Id, null, cash.Id, "40000", "2026-10-10", Reason);
            Assert.Equal("20000", corrected.Available);
            var retiredDetails = await ReadPurchaseAsync(director, retiredPurchase.Id);
            Assert.Equal("20000", retiredDetails.AppliedAmount);
            Assert.Equal("80000", retiredDetails.RemainingAmount);
            Assert.Equal("100000", retiredDetails.ActualCost);

            await DeactivateSupplierAsync(director, inactive);
            await AssertRejectedSupplierAsync(await PostAdvanceAsync(director, inactive.Id, cash.Id, "1000", Guid.NewGuid()));
            await AssertRejectedSupplierAsync(await PostApplicationAsync(director, inactiveDeposit.Id, inactivePurchase.Id, "1000", Guid.NewGuid()));
            var afterInactive = await director.GetStringAsync($"/api/finance/accounts/{cash.Id}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains(SupplierAdvanceRules.Label, afterInactive, StringComparison.Ordinal);
            var inactiveReleased = await ReleaseAsync(director, inactiveApplication.Id, "10000");
            Assert.Equal("20000", inactiveReleased.Applied);
            var inactiveCorrected = await CorrectAsync(director, "replace", inactiveDeposit.Id, null, cash.Id, "40000", "2026-10-10", Reason);
            Assert.Equal("20000", inactiveCorrected.Available);
            var inactiveDetails = await ReadPurchaseAsync(director, inactivePurchase.Id);
            Assert.Equal("20000", inactiveDetails.AppliedAmount);
            Assert.Equal("100000", inactiveDetails.ActualCost);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Reads_PageOnTheServer_HideTheAccountFromAnApplier_AndKeepFormerSuppliers()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Paper mill");
            var other = await CreateCompanyAsync(director, "Ink mill");
            var cash = await CreateAccountAsync(director, "Advance cash", "200000");
            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            Guid Code(string code) => permissions.Single(permission => permission.Code == code).Id;
            var applyRole = await CreateRoleAsync(director, "Advance reader", [
                Code(PermissionCatalog.ApplySupplierAdvancesCode),
                Code(PermissionCatalog.RecordPurchasesCode),
            ]);
            var readerRole = await CreateRoleAsync(director, "Purchase only", [Code(PermissionCatalog.RecordPurchasesCode)]);
            await CreateUserAsync(director, "advance-reader-only", [applyRole]);
            await CreateUserAsync(director, "purchase-only", [readerRole]);
            using var applier = await SignedInAsync("advance-reader-only");
            using var reader = await SignedInAsync("purchase-only");
            var deposit = await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "100000");
            await ApplyAsync(applier, deposit.Id, purchase.Id, "30000");
            await ReleaseAsync(director, (await ReadPurchaseApplicationsAsync(director, purchase.Id)).Single().Id, "10000");

            var selectionUrl = $"/api/finance/supplier-advances?supplierId={supplier.Id}&purchaseId={purchase.Id}&availableOnly=true&page=1&pageSize=50";
            var applierJson = await applier.GetStringAsync(selectionUrl, TestContext.Current.CancellationToken);
            Assert.DoesNotContain(cash.Id.ToString(), applierJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(cash.Name, applierJson, StringComparison.Ordinal);
            Assert.DoesNotContain("150000", applierJson, StringComparison.Ordinal);
            Assert.DoesNotContain("\"balance\"", applierJson, StringComparison.OrdinalIgnoreCase);
            using (var applierDocument = JsonDocument.Parse(applierJson))
            {
                var root = applierDocument.RootElement;
                var item = root.GetProperty("items")[0];
                Assert.False(item.TryGetProperty("accountId", out _));
                Assert.False(item.TryGetProperty("accountName", out _));
                Assert.False(item.TryGetProperty("balance", out _));
                Assert.Equal("30000", item.GetProperty("available").GetString());
                Assert.Equal("20000", item.GetProperty("applied").GetString());
                Assert.Equal("20000", root.GetProperty("purchaseApplied").GetString());
                Assert.Equal("80000", root.GetProperty("purchaseRemaining").GetString());
                Assert.Equal("100000", root.GetProperty("purchaseActualCost").GetString());
                Assert.Equal(1, root.GetProperty("total").GetInt32());
            }

            var directorJson = await director.GetStringAsync(selectionUrl, TestContext.Current.CancellationToken);
            using (var directorDocument = JsonDocument.Parse(directorJson))
            {
                var item = directorDocument.RootElement.GetProperty("items")[0];
                Assert.Equal(cash.Id, item.GetProperty("accountId").GetGuid());
                Assert.Equal(cash.Name, item.GetProperty("accountName").GetString());
                Assert.False(item.TryGetProperty("balance", out _));
            }

            var detailJson = await applier.GetStringAsync($"/api/finance/supplier-advances/{deposit.Id}?applicationPage=1&applicationPageSize=50", TestContext.Current.CancellationToken);
            Assert.DoesNotContain(cash.Id.ToString(), detailJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(cash.Name, detailJson, StringComparison.Ordinal);
            Assert.DoesNotContain("\"balance\"", detailJson, StringComparison.OrdinalIgnoreCase);
            using (var detail = JsonDocument.Parse(detailJson))
            {
                var root = detail.RootElement;
                Assert.False(root.TryGetProperty("accountId", out _));
                Assert.Equal("30000", root.GetProperty("available").GetString());
                Assert.Equal("20000", root.GetProperty("applied").GetString());
                var line = root.GetProperty("applications")[0];
                Assert.Equal("30000", line.GetProperty("amount").GetString());
                Assert.Equal("10000", line.GetProperty("released").GetString());
                Assert.Equal("20000", line.GetProperty("releasable").GetString());
                Assert.False(line.TryGetProperty("accountId", out _));
            }

            var purchaseJson = await applier.GetStringAsync($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken);
            Assert.DoesNotContain(cash.Id.ToString(), purchaseJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(cash.Name, purchaseJson, StringComparison.Ordinal);
            using (var purchaseDocument = JsonDocument.Parse(purchaseJson))
            {
                var root = purchaseDocument.RootElement;
                Assert.Equal("20000", root.GetProperty("appliedAmount").GetString());
                Assert.Equal("80000", root.GetProperty("remainingAmount").GetString());
                Assert.Equal("100000", root.GetProperty("actualCost").GetString());
                Assert.Equal(0, root.GetProperty("payments").GetArrayLength());
                var line = root.GetProperty("advanceApplications")[0];
                Assert.Equal("20000", line.GetProperty("releasable").GetString());
                Assert.False(line.TryGetProperty("accountId", out _));
                Assert.False(line.TryGetProperty("accountName", out _));
            }

            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierAdvanceRules.Purpose));
            Assert.Equal(50000m, await PurposeAmountAsync(cash.Id, SupplierAdvanceRules.Purpose));
            Assert.Equal(0, await CountPurposeAsync(cash.Id, SupplierPaymentRules.Purpose));
            await RecordAdvanceAsync(director, other.Id, cash.Id, "10000");
            await AuthClient.AssertErrorAsync(
                await applier.GetAsync("/api/finance/supplier-advances/suppliers?page=1&pageSize=50", TestContext.Current.CancellationToken),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(
                await reader.GetAsync(selectionUrl, TestContext.Current.CancellationToken),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(
                await applier.GetAsync($"/api/finance/supplier-advances?supplierId={supplier.Id}&page=1&pageSize=10", TestContext.Current.CancellationToken),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);

            var searched = await director.GetFromJsonAsync<SelectionPage>(
                "/api/finance/supplier-advances?search=Paper%20mill&page=1&pageSize=50",
                TestContext.Current.CancellationToken);
            Assert.Equal(1, searched!.Total);
            Assert.Equal(supplier.Name, searched.Items[0].SupplierName);

            await DeactivateSupplierAsync(director, supplier);
            var options = await director.GetFromJsonAsync<SelectionPage>(
                "/api/finance/supplier-advances/suppliers?search=Paper%20mill&page=1&pageSize=50",
                TestContext.Current.CancellationToken);
            Assert.Equal(0, options!.Total);
            var history = await director.GetFromJsonAsync<DepositHistory>(
                $"/api/finance/supplier-advances/{deposit.Id}?applicationPage=1&applicationPageSize=50",
                TestContext.Current.CancellationToken);
            Assert.Equal(supplier.Name, history!.SupplierName);
            Assert.False(history.SupplierActive);
            Assert.Equal(cash.Name, history.AccountName);
            var blocked = await PostAdvanceAsync(director, supplier.Id, cash.Id, "1000", Guid.NewGuid());
            await AssertRejectedSupplierAsync(blocked);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    private static async Task<PurchaseApplicationLine[]> ReadPurchaseApplicationsAsync(HttpClient client, Guid purchaseId)
    {
        var json = await client.GetStringAsync($"/api/purchasing/purchases/{purchaseId}", TestContext.Current.CancellationToken);
        return JsonSerializer.Deserialize<PurchaseApplicationsBody>(json, JsonSerializerOptions.Web)!.AdvanceApplications;
    }

    private async Task<List<Grant>> RemoveDirectorGrantsAsync(string code)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
        }

        var copies = new List<Grant>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM access.role_permissions AS assignment
            USING access.roles AS role, access.permissions AS permission
            WHERE assignment.role_id = role.id
              AND assignment.permission_id = permission.id
              AND role.is_system
              AND permission.code = @code
            RETURNING assignment.role_id, assignment.permission_id, assignment.assigned_at
            """;
        var parameter = command.CreateParameter();
        parameter.ParameterName = "code";
        parameter.Value = code;
        command.Parameters.Add(parameter);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            copies.Add(new Grant(reader.GetGuid(0), reader.GetGuid(1), reader.GetFieldValue<DateTimeOffset>(2)));
        }

        return copies;
    }

    private async Task RestoreAsync(IReadOnlyList<Grant> grants)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
        }

        foreach (var grant in grants)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO access.role_permissions (role_id, permission_id, assigned_at)
                VALUES (@role, @permission, @assigned)
                """;
            var role = command.CreateParameter();
            role.ParameterName = "role";
            role.Value = grant.RoleId;
            var permission = command.CreateParameter();
            permission.ParameterName = "permission";
            permission.Value = grant.PermissionId;
            var assigned = command.CreateParameter();
            assigned.ParameterName = "assigned";
            assigned.Value = grant.AssignedAt;
            command.Parameters.Add(role);
            command.Parameters.Add(permission);
            command.Parameters.Add(assigned);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
    }

    private async Task<int> CountPurposeAsync(Guid accountId, string purpose)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Movements.CountAsync(
            movement => movement.AccountId == accountId && movement.Purpose == purpose,
            TestContext.Current.CancellationToken);
    }

    private async Task<decimal> PurposeAmountAsync(Guid accountId, string purpose)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Movements
            .Where(movement => movement.AccountId == accountId && movement.Purpose == purpose && movement.Direction == AccountMovementDirection.Out)
            .SumAsync(movement => (decimal?)movement.Amount, TestContext.Current.CancellationToken) ?? 0m;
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

    private async Task<HttpClient> SignedInDirectorAsync()
    {
        var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password })).StatusCode);
        return client;
    }

    private async Task<HttpClient> SignedInAsync(string username)
    {
        var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username, password = ClerkPassword })).StatusCode);
        return client;
    }

    private static async Task<CompanyBody> CreateCompanyAsync(HttpClient client, string name, bool supplierRole = true)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/companies",
            new { name, phone = (string?)null, email = (string?)null, isClient = false, isSupplier = supplierRole, stage = "established", isActive = true },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        return await ReadAsync<CompanyBody>(response);
    }

    private static async Task UpdateCompanyAsync(HttpClient client, CompanyBody company, bool supplier, bool active)
    {
        var response = await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/partners/companies/{company.Id}", new
        {
            company.Name,
            isClient = false,
            isSupplier = supplier,
            stage = "established",
            isActive = active,
            company.Version,
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task AssertRejectedSupplierAsync(HttpResponseMessage response)
    {
        var error = await AuthClient.AssertErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Contains(SupplierAdvanceRules.SupplierMessage, error.Errors!["supplierId"][0], StringComparison.Ordinal);
    }

    private async Task<string> RawReleaseAsync(Guid applicationId, decimal amount)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var application = await db.SupplierAdvanceApplications.AsNoTracking()
            .SingleAsync(row => row.Id == applicationId, TestContext.Current.CancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO finance.supplier_advance_releases
                    (id, application_id, advance_id, obligation_id, amount, reason, declaration, actor_user_id, idempotency_key, recorded_at)
                VALUES
                    ({Guid.NewGuid()}, {application.Id}, {application.AdvanceId}, {application.ObligationId}, {amount}, {"Too much for this application."}, {"This corrects a recording mistake. It does not mean the money moved again."}, {application.ActorUserId}, {Guid.NewGuid()}, {DateTimeOffset.UtcNow})
                """,
                TestContext.Current.CancellationToken);
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
            return string.Empty;
        }
        catch (Exception exception)
        {
            try
            {
                await transaction.RollbackAsync(TestContext.Current.CancellationToken);
            }
            catch (Exception)
            {
                // The failed statement already aborted the transaction.
            }

            return exception.GetBaseException().Message;
        }
    }

    private static async Task DeactivateSupplierAsync(HttpClient client, CompanyBody company)
    {
        var response = await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/partners/companies/{company.Id}", new
        {
            company.Name,
            isClient = false,
            isSupplier = false,
            stage = "established",
            isActive = false,
            company.Version,
        });
        Assert.Equal(HttpStatusCode.OK, (await Task.FromResult(response)).StatusCode);
    }

    private static async Task<ContactBody> CreateContactAsync(HttpClient client, string name, Guid companyId)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/contacts",
            new { name, companyId, isRepresentative = true, isClient = false, isSupplier = false, stage = "potential", isActive = true },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        return await ReadAsync<ContactBody>(response);
    }

    private static async Task<PurchaseBody> CreatePurchaseAsync(HttpClient client, Guid supplierId, string total, Guid? key = null)
    {
        var response = await AuthClient.PostAsync(client, "/api/purchasing/purchases", new
        {
            supplierId,
            purchasedOn = "2026-10-15",
            taxState = PurchaseRules.Unconfirmed,
            recoverableAmount = (string?)null,
            idempotencyKey = key ?? Guid.NewGuid(),
            lines = new[]
            {
                new
                {
                    specifications = "Boards",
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
        return await ReadAsync<PurchaseBody>(response);
    }

    private static async Task<AccountBody> CreateAccountAsync(HttpClient client, string name, string amount, string kind = "cash")
    {
        var response = await AuthClient.PostAsync(client, "/api/finance/accounts", new
        {
            idempotencyKey = Guid.NewGuid(),
            name,
            kind,
            currency = "AMD",
            openingAmount = amount,
            openingOn = "2026-10-01",
            responsibleEmployeeId = (Guid?)null,
        });
        return await ReadAsync<AccountBody>(response);
    }

    internal static Task<HttpResponseMessage> PostAdvanceAsync(
        HttpClient client,
        Guid supplierId,
        Guid accountId,
        string amount,
        Guid key,
        string businessOn = "2026-10-10") =>
        AuthClient.PostAsync(client, "/api/finance/supplier-advances", new
        {
            idempotencyKey = key,
            supplierId,
            accountId,
            amount,
            businessOn,
        });

    private static async Task<AdvanceBody> RecordAdvanceAsync(
        HttpClient client,
        Guid supplierId,
        Guid accountId,
        string amount,
        Guid? key = null,
        string businessOn = "2026-10-10") =>
        await ReadAsync<AdvanceBody>(await PostAdvanceAsync(client, supplierId, accountId, amount, key ?? Guid.NewGuid(), businessOn));

    internal static Task<HttpResponseMessage> PostApplicationAsync(
        HttpClient client,
        Guid advanceId,
        Guid purchaseId,
        string amount,
        Guid key) =>
        AuthClient.PostAsync(client, "/api/finance/supplier-advance-applications", new
        {
            idempotencyKey = key,
            advanceId,
            purchaseId,
            amount,
        });

    private static async Task<ApplicationBody> ApplyAsync(
        HttpClient client,
        Guid advanceId,
        Guid purchaseId,
        string amount,
        Guid? key = null) =>
        await ReadAsync<ApplicationBody>(await PostApplicationAsync(client, advanceId, purchaseId, amount, key ?? Guid.NewGuid()));

    private static Task<HttpResponseMessage> PostReleaseAsync(
        HttpClient client,
        Guid key,
        Guid applicationId,
        string amount,
        string reason,
        bool declared) =>
        AuthClient.PostAsync(client, "/api/finance/supplier-advance-releases", new
        {
            idempotencyKey = key,
            applicationId,
            amount,
            reason,
            correctionDeclared = declared,
        });

    private static async Task<ReleaseBody> ReleaseAsync(HttpClient client, Guid applicationId, string amount) =>
        await ReadAsync<ReleaseBody>(await PostReleaseAsync(client, Guid.NewGuid(), applicationId, amount, Reason, true));

    private static Task<HttpResponseMessage> PostCorrectionAsync(
        HttpClient client,
        Guid key,
        string action,
        Guid? targetAdvanceId,
        Guid? targetCorrectionId,
        Guid? accountId,
        string? amount,
        string? businessOn,
        string reason) =>
        AuthClient.PostAsync(client, "/api/finance/supplier-advance-corrections", new
        {
            idempotencyKey = key,
            targetAdvanceId,
            targetCorrectionId,
            action,
            accountId,
            amount,
            businessOn,
            reason,
            correctionDeclared = true,
            purchaseId = (Guid?)null,
            supplierId = (Guid?)null,
        });

    private static async Task<CorrectionBody> CorrectAsync(
        HttpClient client,
        string action,
        Guid targetAdvanceId,
        Guid? targetCorrectionId,
        Guid? accountId,
        string? amount,
        string? businessOn,
        string reason) =>
        await ReadAsync<CorrectionBody>(await PostCorrectionAsync(
            client,
            Guid.NewGuid(),
            action,
            targetAdvanceId,
            targetCorrectionId,
            accountId,
            amount,
            businessOn,
            reason));

    private static Task<HttpResponseMessage> PostPaymentAsync(
        HttpClient client,
        Guid purchaseId,
        Guid accountId,
        string amount,
        Guid key) =>
        AuthClient.PostAsync(client, "/api/finance/supplier-payments", new
        {
            idempotencyKey = key,
            purchaseId,
            accountId,
            amount,
            businessOn = "2026-11-18",
        });

    private static async Task PayAsync(HttpClient client, Guid purchaseId, Guid accountId, string amount) =>
        await ReadAsync<PaymentBody>(await PostPaymentAsync(client, purchaseId, accountId, amount, Guid.NewGuid()));

    private static Task<HttpResponseMessage> PostPurchaseCorrectionAsync(HttpClient client, Guid purchaseId, int sequence, string supplierTotal) =>
        AuthClient.PostAsync(client, $"/api/purchasing/purchases/{purchaseId}/corrections", new
        {
            supplierTotal,
            taxState = PurchaseRules.Unconfirmed,
            recoverableAmount = (string?)null,
            reason = "Match the amount already applied.",
            expectedSequence = sequence,
            idempotencyKey = Guid.NewGuid(),
        });

    private static async Task<PurchaseBody> ReadPurchaseAsync(HttpClient client, Guid purchaseId) =>
        (await client.GetFromJsonAsync<PurchaseBody>($"/api/purchasing/purchases/{purchaseId}", TestContext.Current.CancellationToken))!;

    private static async Task<AccountBody> ReadAccountAsync(HttpClient client, Guid accountId) =>
        (await client.GetFromJsonAsync<AccountBody>($"/api/finance/accounts/{accountId}", TestContext.Current.CancellationToken))!;

    private static async Task<Guid> CreateRoleAsync(HttpClient client, string name, Guid[] permissionIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/roles", new { name, permissionIds });
        return (await ReadAsync<RoleBody>(response)).Id;
    }

    private static async Task CreateUserAsync(HttpClient client, string username, Guid[] roleIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/users", new { username, password = ClerkPassword, isActive = true, roleIds });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, json);
        return (await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken))!;
    }

    private sealed record CompanyBody(Guid Id, string Name, int Version);

    private sealed record ContactBody(Guid Id, string Name);

    private sealed record AccountBody(Guid Id, string Name, string Balance);

    private sealed record DepositHistory(string SupplierName, bool SupplierActive, string? AccountName);

    private sealed record SelectionPage(SelectionItem[] Items, int Total);

    private sealed record SelectionItem(string SupplierName);

    private sealed record PurchaseApplicationsBody(PurchaseApplicationLine[] AdvanceApplications);

    private sealed record PurchaseApplicationLine(Guid Id, string Releasable);

    private sealed record PurchaseBody(
        Guid Id,
        string SupplierTotal,
        string ActualCost,
        string AppliedAmount,
        string RemainingAmount);

    private sealed record AdvanceBody(Guid Id, string Amount, string Available, Guid AccountId);

    private sealed record ApplicationBody(Guid Id, string Amount, string Available, string Applied, string Remaining);

    private sealed record ReleaseBody(Guid Id, string Amount, string Available, string Applied, string Remaining, string Declaration);

    private sealed record CorrectionBody(Guid Id, string Action, string Available);

    private sealed record PaymentBody(Guid Id, string Amount);

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record RoleBody(Guid Id);

    private sealed record Grant(Guid RoleId, Guid PermissionId, DateTimeOffset AssignedAt);
}
