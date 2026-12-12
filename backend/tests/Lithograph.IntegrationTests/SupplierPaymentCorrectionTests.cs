using System.Globalization;
using System.Net;
using System.Net.Http.Json;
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
public sealed class SupplierPaymentCorrectionTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";
    private const string Reason = "The recorded payment was not the payment that was made.";

    [Fact]
    public async Task Correction_VoidsPaidNow_ReplacesCashWithBank_AndRejectsABackdatedOrRetargetedChange()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 19, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Correction mill");
            var otherSupplier = await CreateCompanyAsync(director, "Other mill");
            var cash = await CreateAccountAsync(director, "Correction cash", "cash", "100000");
            var bank = await CreateAccountAsync(director, "Correction bank", "bank", "100000");
            var key = Guid.NewGuid();
            var created = await ReadPurchaseAsync(await PostPurchaseAsync(director, supplier.Id, key, "100000", Payment(cash.Id, "60000")));
            Assert.Equal("100000", created.ActualCost);
            Assert.Equal("60000", created.AppliedAmount);
            Assert.Equal("40000", created.RemainingAmount);
            var paymentId = Assert.Single(created.Payments).Id;

            var voided = await CreateCorrectionAsync(director, Guid.NewGuid(), "void", paymentId, null, null, null, null, Reason);
            Assert.Equal("voided", voided.Effect);
            Assert.Equal(CorrectionRules.Declaration, voided.Declaration);
            Assert.Equal(paymentId, voided.PaymentId);
            var afterVoid = await ReadPurchaseAsync(await director.GetAsync($"/api/purchasing/purchases/{created.Id}", TestContext.Current.CancellationToken));
            Assert.Equal(created.Id, afterVoid.Id);
            Assert.Equal("100000", afterVoid.ActualCost);
            Assert.Equal("100000", afterVoid.Payable.Amount);
            Assert.Equal("0", afterVoid.AppliedAmount);
            Assert.Equal("100000", afterVoid.RemainingAmount);
            Assert.Equal("100000", (await ReadAccountAsync(director, cash.Id)).Balance);
            var cashHistory = await HistoryAsync(director, cash.Id);
            Assert.DoesNotContain(cashHistory.Entries, entry => entry.Label == SupplierPaymentRules.Label);
            Assert.Equal("100000", cashHistory.Balance);

            var replay = await ReadPurchaseAsync(await PostPurchaseAsync(director, supplier.Id, key, "100000", Payment(cash.Id, "60000")));
            Assert.Equal(created.Id, replay.Id);
            Assert.Equal("0", replay.AppliedAmount);
            Assert.Single(replay.Payments);
            Assert.Equal(1, await CountAsync("finance.supplier_payments"));
            await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                var claim = await db.IdempotencyRecords.SingleAsync(
                    row => row.IdempotencyKey == key && row.CommandType == PurchaseRules.RecordCommand,
                    TestContext.Current.CancellationToken);
                Assert.Equal(PurchaseRules.PaidResource, claim.ResourceType);
            }

            var standaloneCash = await CreateAccountAsync(director, "Standalone cash", "cash", "100000");
            var standaloneBank = await CreateAccountAsync(director, "Standalone bank", "bank", "100000");
            var standalonePurchase = await ReadPurchaseAsync(await PostPurchaseAsync(director, supplier.Id, Guid.NewGuid(), "100000", null));
            var standalone = await ReadPaymentAsync(await AuthClient.PostAsync(director, "/api/finance/supplier-payments", new
            {
                purchaseId = standalonePurchase.Id,
                accountId = standaloneCash.Id,
                amount = "60000",
                businessOn = "2026-11-18",
                idempotencyKey = Guid.NewGuid(),
            }));
            var replacedStandalone = await CreateCorrectionAsync(
                director, Guid.NewGuid(), "replace", standalone.Id, null, standaloneBank.Id, "60000", "2026-11-18", Reason);
            Assert.Equal("replaced", replacedStandalone.Effect);
            var standaloneAfter = await ReadPurchaseAsync(await director.GetAsync($"/api/purchasing/purchases/{standalonePurchase.Id}", TestContext.Current.CancellationToken));
            Assert.Equal("60000", standaloneAfter.AppliedAmount);
            Assert.Equal("40000", standaloneAfter.RemainingAmount);
            Assert.Equal("100000", standaloneAfter.ActualCost);
            Assert.Equal("100000", (await ReadAccountAsync(director, standaloneCash.Id)).Balance);
            Assert.Equal("40000", (await ReadAccountAsync(director, standaloneBank.Id)).Balance);
            Assert.DoesNotContain((await HistoryAsync(director, standaloneCash.Id)).Entries, entry => entry.Label == SupplierPaymentRules.Label);
            var bankEntry = Assert.Single((await HistoryAsync(director, standaloneBank.Id)).Entries);
            Assert.Equal(SupplierPaymentRules.Label, bankEntry.Label);
            Assert.Equal("out", bankEntry.Direction);
            Assert.Equal("60000", bankEntry.Amount);

            var paidCash = await CreateAccountAsync(director, "Paid replacement cash", "cash", "100000");
            var paidBank = await CreateAccountAsync(director, "Paid replacement bank", "bank", "100000");
            var paid = await ReadPurchaseAsync(await PostPurchaseAsync(director, supplier.Id, Guid.NewGuid(), "100000", Payment(paidCash.Id, "60000")));
            var paidReplacement = await CreateCorrectionAsync(
                director, Guid.NewGuid(), "replace", Assert.Single(paid.Payments).Id, null, paidBank.Id, "60000", "2026-11-18", Reason);
            Assert.Equal("60000", paidReplacement.Amount);
            var paidAfter = await ReadPurchaseAsync(await director.GetAsync($"/api/purchasing/purchases/{paid.Id}", TestContext.Current.CancellationToken));
            Assert.Equal("40000", paidAfter.RemainingAmount);
            Assert.Equal("100000", (await ReadAccountAsync(director, paidCash.Id)).Balance);
            Assert.Equal("40000", (await ReadAccountAsync(director, paidBank.Id)).Balance);
            Assert.DoesNotContain((await HistoryAsync(director, paidCash.Id)).Entries, entry => entry.Label == SupplierPaymentRules.Label);
            Assert.Equal(SupplierPaymentRules.Label, Assert.Single((await HistoryAsync(director, paidBank.Id)).Entries).Label);

            var earlyCash = await CreateAccountAsync(director, "Early cash", "cash", "100000");
            var earlyBank = await CreateAccountAsync(director, "Early bank", "bank", "80000");
            var early = await ReadPurchaseAsync(await PostPurchaseAsync(
                director, supplier.Id, Guid.NewGuid(), "100000", Payment(earlyCash.Id, "60000", "2026-10-15")));
            var laterPurchase = await ReadPurchaseAsync(await PostPurchaseAsync(director, supplier.Id, Guid.NewGuid(), "50000", null));
            Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(director, "/api/finance/supplier-payments", new
            {
                purchaseId = laterPurchase.Id,
                accountId = earlyBank.Id,
                amount = "50000",
                businessOn = "2026-11-01",
                idempotencyKey = Guid.NewGuid(),
            })).StatusCode);
            var beforeBackdate = await CountAsync("finance.supplier_payment_corrections");
            var backdated = await PostCorrectionAsync(
                director, Guid.NewGuid(), "replace", Assert.Single(early.Payments).Id, null, earlyBank.Id, "60000", "2026-10-15", Reason);
            Assert.Contains(SupplierPaymentRules.BelowZeroMessage, (await AuthClient.AssertErrorAsync(backdated, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["accountId"][0], StringComparison.Ordinal);
            Assert.Equal(beforeBackdate, await CountAsync("finance.supplier_payment_corrections"));
            var earlyAfter = await ReadPurchaseAsync(await director.GetAsync($"/api/purchasing/purchases/{early.Id}", TestContext.Current.CancellationToken));
            Assert.Equal("60000", earlyAfter.AppliedAmount);
            Assert.Equal("40000", earlyAfter.RemainingAmount);
            Assert.Equal("40000", (await ReadAccountAsync(director, earlyCash.Id)).Balance);
            Assert.Equal("30000", (await ReadAccountAsync(director, earlyBank.Id)).Balance);

            var otherPurchase = await ReadPurchaseAsync(await PostPurchaseAsync(director, otherSupplier.Id, Guid.NewGuid(), "100000", null));
            var keptCash = await CreateAccountAsync(director, "Kept cash", "cash", "100000");
            var kept = await ReadPurchaseAsync(await PostPurchaseAsync(director, supplier.Id, Guid.NewGuid(), "100000", Payment(keptCash.Id, "60000")));
            var paymentsBefore = await CountAsync("finance.supplier_payments");
            var correctionsBefore = await CountAsync("finance.supplier_payment_corrections");
            var retarget = await PostCorrectionAsync(
                director, Guid.NewGuid(), "void", Assert.Single(kept.Payments).Id, null, null, null, null, Reason, otherPurchase.Id, otherSupplier.Id);
            Assert.Equal(SupplierPaymentCorrectionRules.PurchaseMessage, (await AuthClient.AssertErrorAsync(retarget, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["purchaseId"][0]);
            var supplierChange = await PostCorrectionAsync(
                director, Guid.NewGuid(), "void", Assert.Single(kept.Payments).Id, null, null, null, null, Reason, null, otherSupplier.Id);
            Assert.Equal(SupplierPaymentCorrectionRules.SupplierMessage, (await AuthClient.AssertErrorAsync(supplierChange, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["supplierId"][0]);
            Assert.Equal(paymentsBefore, await CountAsync("finance.supplier_payments"));
            Assert.Equal(correctionsBefore, await CountAsync("finance.supplier_payment_corrections"));
            Assert.Equal("40000", (await ReadAccountAsync(director, keptCash.Id)).Balance);
            Assert.Equal("0", (await ReadPurchaseAsync(await director.GetAsync($"/api/purchasing/purchases/{otherPurchase.Id}", TestContext.Current.CancellationToken))).AppliedAmount);
            Assert.Equal("60000", (await ReadPurchaseAsync(await director.GetAsync($"/api/purchasing/purchases/{kept.Id}", TestContext.Current.CancellationToken))).AppliedAmount);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Correction_Allows70000_Rejects80000_AndAVoidedReplacementDoesNotReviveItsPredecessor()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 19, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Boundary mill");
            var cash = await CreateAccountAsync(director, "Boundary cash", "cash", "200000");
            var purchase = await ReadPurchaseAsync(await PostPurchaseAsync(director, supplier.Id, Guid.NewGuid(), "100000", Payment(cash.Id, "60000")));
            Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(director, "/api/finance/supplier-payments", new
            {
                purchaseId = purchase.Id,
                accountId = cash.Id,
                amount = "30000",
                businessOn = "2026-11-18",
                idempotencyKey = Guid.NewGuid(),
            })).StatusCode);
            var current = await ReadPurchaseAsync(await director.GetAsync($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken));
            Assert.Equal("90000", current.AppliedAmount);
            var first = current.Payments.Single(payment => payment.Amount == "60000");
            var corrections = await CountAsync("finance.supplier_payment_corrections");
            var movements = await CountAsync("finance.movements");
            var tooHigh = await PostCorrectionAsync(director, Guid.NewGuid(), "replace", first.Id, null, cash.Id, "80000", "2026-11-18", Reason);
            Assert.Equal(SupplierPaymentRules.OverPaymentMessage, (await AuthClient.AssertErrorAsync(tooHigh, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["amount"][0]);
            Assert.Equal(corrections, await CountAsync("finance.supplier_payment_corrections"));
            Assert.Equal(movements, await CountAsync("finance.movements"));
            Assert.Equal("110000", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal("90000", (await ReadPurchaseAsync(await director.GetAsync($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken))).AppliedAmount);

            var allowed = await CreateCorrectionAsync(director, Guid.NewGuid(), "replace", first.Id, null, cash.Id, "70000", "2026-11-18", Reason);
            Assert.Equal("70000", allowed.Amount);
            var filled = await ReadPurchaseAsync(await director.GetAsync($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken));
            Assert.Equal("100000", filled.AppliedAmount);
            Assert.Equal("0", filled.RemainingAmount);
            Assert.Equal("100000", filled.ActualCost);
            Assert.Equal("100000", (await ReadAccountAsync(director, cash.Id)).Balance);

            var chainCash = await CreateAccountAsync(director, "Chain cash", "cash", "100000");
            var chainPurchase = await ReadPurchaseAsync(await PostPurchaseAsync(director, supplier.Id, Guid.NewGuid(), "100000", Payment(chainCash.Id, "60000")));
            var replacement = await CreateCorrectionAsync(
                director, Guid.NewGuid(), "replace", Assert.Single(chainPurchase.Payments).Id, null, chainCash.Id, "50000", "2026-11-18", Reason);
            Assert.Equal("50000", (await ReadAccountAsync(director, chainCash.Id)).Balance);
            var undone = await CreateCorrectionAsync(director, Guid.NewGuid(), "void", null, replacement.Id, null, null, null, "The replacement was also wrong.");
            Assert.Equal("voided", undone.Effect);
            var chainAfter = await ReadPurchaseAsync(await director.GetAsync($"/api/purchasing/purchases/{chainPurchase.Id}", TestContext.Current.CancellationToken));
            Assert.Equal("0", chainAfter.AppliedAmount);
            Assert.Equal("100000", chainAfter.RemainingAmount);
            Assert.Equal("100000", chainAfter.ActualCost);
            Assert.Equal("100000", (await ReadAccountAsync(director, chainCash.Id)).Balance);
            Assert.Equal("60000", Assert.Single(chainAfter.Payments).Amount);

            var floorCash = await CreateAccountAsync(director, "Floor cash", "cash", "200000");
            var floorPurchase = await ReadPurchaseAsync(await PostPurchaseAsync(director, supplier.Id, Guid.NewGuid(), "100000", Payment(floorCash.Id, "60000")));
            Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(director, "/api/finance/supplier-payments", new
            {
                purchaseId = floorPurchase.Id,
                accountId = floorCash.Id,
                amount = "30000",
                businessOn = "2026-11-18",
                idempotencyKey = Guid.NewGuid(),
            })).StatusCode);
            var below = await PostPurchaseCorrectionAsync(director, floorPurchase.Id, 0, Guid.NewGuid(), "80000");
            Assert.Equal(SupplierPaymentRules.BelowAppliedMessage, (await AuthClient.AssertErrorAsync(below, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["supplierTotal"][0]);
            Assert.Equal(0, await CountWhereAsync("SELECT COUNT(*) FROM purchasing.purchase_corrections WHERE purchase_id = @key", floorPurchase.Id));
            var floorNow = await ReadPurchaseAsync(await director.GetAsync($"/api/purchasing/purchases/{floorPurchase.Id}", TestContext.Current.CancellationToken));
            var large = floorNow.Payments.Single(payment => payment.Amount == "60000");
            await CreateCorrectionAsync(director, Guid.NewGuid(), "void", large.Id, null, null, null, null, Reason);
            var lowered = await ReadPurchaseAsync(await PostPurchaseCorrectionAsync(director, floorPurchase.Id, 0, Guid.NewGuid(), "50000"));
            Assert.Equal("50000", lowered.SupplierTotal);
            Assert.Equal("50000", lowered.ActualCost);
            Assert.Equal("30000", lowered.AppliedAmount);
            Assert.Equal("20000", lowered.RemainingAmount);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Correction_KeepsOneResult_RecoversALostResponse_AndRollsBackAnOffsetFault()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 19, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var roles = (await director.GetFromJsonAsync<RoleRow[]>("/api/access/roles", TestContext.Current.CancellationToken))!;
            await CreateUserAsync(director, "second", [roles.Single(role => role.IsSystem).Id]);
            using var second = await SignedInAsync("second");
            var supplier = await CreateCompanyAsync(director, "Idempotent mill");
            var cash = await CreateAccountAsync(director, "Idempotent cash", "cash", "200000");
            var purchase = await ReadPurchaseAsync(await PostPurchaseAsync(director, supplier.Id, Guid.NewGuid(), "100000", Payment(cash.Id, "60000")));
            var paymentId = Assert.Single(purchase.Payments).Id;
            var key = Guid.NewGuid();
            var missing = await PostCorrectionAsync(director, key, "void", paymentId, null, null, null, null, Reason, declared: false);
            Assert.Equal(CorrectionRules.ConfirmationMessage, (await AuthClient.AssertErrorAsync(missing, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["correctionDeclared"][0]);
            Assert.Equal(0, await CountAsync("finance.supplier_payment_corrections"));

            var created = await CreateCorrectionAsync(director, key, "void", paymentId, null, null, null, null, Reason);
            var replay = await CreateCorrectionAsync(director, key, "void", paymentId, null, null, null, null, Reason);
            Assert.Equal(created.Id, replay.Id);
            Assert.Equal(1, await CountAsync("finance.supplier_payment_corrections"));
            var changed = await PostCorrectionAsync(director, key, "void", paymentId, null, null, null, null, "A different reason.");
            await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
            Assert.Equal(1, await CountAsync("finance.supplier_payment_corrections"));
            var secondKey = await PostCorrectionAsync(director, Guid.NewGuid(), "void", paymentId, null, null, null, null, Reason);
            Assert.Equal(CorrectionRules.VoidTargetMessage, (await AuthClient.AssertErrorAsync(secondKey, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["targetPaymentId"][0]);
            Assert.Equal(1, await CountAsync("finance.supplier_payment_corrections"));
            var supersededPurchase = await ReadPurchaseAsync(await PostPurchaseAsync(director, supplier.Id, Guid.NewGuid(), "100000", Payment(cash.Id, "15000")));
            var supersededPayment = Assert.Single(supersededPurchase.Payments).Id;
            await CreateCorrectionAsync(director, Guid.NewGuid(), "replace", supersededPayment, null, cash.Id, "10000", "2026-11-18", Reason);
            var stale = await PostCorrectionAsync(director, Guid.NewGuid(), "void", supersededPayment, null, null, null, null, Reason);
            Assert.Equal(CorrectionRules.StaleTargetMessage, (await AuthClient.AssertErrorAsync(stale, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["targetPaymentId"][0]);
            Assert.Equal(2, await CountAsync("finance.supplier_payment_corrections"));
            await AuthClient.AssertErrorAsync(
                await second.GetAsync($"/api/finance/supplier-payment-corrections/recoveries/{key}", TestContext.Current.CancellationToken),
                HttpStatusCode.NotFound,
                ErrorCodes.NotFound);

            var other = await ReadPurchaseAsync(await PostPurchaseAsync(director, supplier.Id, Guid.NewGuid(), "100000", Payment(cash.Id, "20000")));
            var lostKey = Guid.NewGuid();
            fixture.Factory.SupplierPaymentCorrectionFault.AfterCommitted = 1;
            var lost = await PostCorrectionAsync(director, lostKey, "void", Assert.Single(other.Payments).Id, null, null, null, null, Reason);
            await AuthClient.AssertErrorAsync(lost, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            Assert.Equal(3, await CountAsync("finance.supplier_payment_corrections"));
            var recovered = (await director.GetFromJsonAsync<CorrectionView>(
                $"/api/finance/supplier-payment-corrections/recoveries/{lostKey}",
                TestContext.Current.CancellationToken))!;
            Assert.Equal("voided", recovered.Effect);
            Assert.Equal(3, await CountAsync("finance.supplier_payment_corrections"));
            var recoveredAgain = (await director.GetFromJsonAsync<CorrectionView>(
                $"/api/finance/supplier-payment-corrections/recoveries/{lostKey}",
                TestContext.Current.CancellationToken))!;
            Assert.Equal(recovered.Id, recoveredAgain.Id);

            var faultPurchase = await ReadPurchaseAsync(await PostPurchaseAsync(director, supplier.Id, Guid.NewGuid(), "100000", Payment(cash.Id, "10000")));
            var faultKey = Guid.NewGuid();
            fixture.Factory.SupplierPaymentCorrectionFault.AfterOffset = 1;
            var faulted = await PostCorrectionAsync(director, faultKey, "void", Assert.Single(faultPurchase.Payments).Id, null, null, null, null, Reason);
            await AuthClient.AssertErrorAsync(faulted, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            fixture.Factory.SupplierPaymentCorrectionFault.Clear();
            Assert.Equal(3, await CountAsync("finance.supplier_payment_corrections"));
            Assert.Equal(0, await CountWhereAsync(
                "SELECT COUNT(*) FROM platform.idempotency_records WHERE idempotency_key = @key AND command_type = 'finance.correct_supplier_payment'",
                faultKey));
            var retried = await CreateCorrectionAsync(director, faultKey, "void", Assert.Single(faultPurchase.Payments).Id, null, null, null, null, Reason);
            Assert.Equal("voided", retried.Effect);
            Assert.Equal(4, await CountAsync("finance.supplier_payment_corrections"));
        }
        finally
        {
            fixture.Factory.SupplierPaymentCorrectionFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Correction_RequiresDirectorAccountViewAndPurchaseRead()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 19, 8, 0, 0, TimeSpan.Zero));
        List<Grant> removed = [];
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Authority mill");
            var cash = await CreateAccountAsync(director, "Authority cash", "cash", "100000");
            var purchase = await ReadPurchaseAsync(await PostPurchaseAsync(director, supplier.Id, Guid.NewGuid(), "100000", Payment(cash.Id, "60000")));
            var paymentId = Assert.Single(purchase.Payments).Id;
            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            Guid Code(string code) => permissions.Single(permission => permission.Code == code).Id;
            var payerRole = await CreateRoleAsync(director, "Payment only", [Code(PermissionCatalog.RecordSupplierPaymentsCode)]);
            var broadRole = await CreateRoleAsync(
                director,
                "Every permission",
                permissions.Where(permission => permission.Code != PermissionCatalog.AgreePrice.Code).Select(permission => permission.Id).ToArray());
            await CreateUserAsync(director, "payer", [payerRole]);
            await CreateUserAsync(director, "broad", [broadRole]);
            using var payer = await SignedInAsync("payer");
            using var broad = await SignedInAsync("broad");

            await AuthClient.AssertErrorAsync(
                await PostCorrectionAsync(payer, Guid.NewGuid(), "void", paymentId, null, null, null, null, Reason),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(
                await payer.GetAsync($"/api/finance/supplier-payment-corrections/recoveries/{Guid.NewGuid()}", TestContext.Current.CancellationToken),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            var broadDenied = await PostCorrectionAsync(broad, Guid.NewGuid(), "void", paymentId, null, null, null, null, Reason);
            Assert.Equal(SupplierPaymentCorrectionRules.PermissionMessage, (await AuthClient.AssertErrorAsync(broadDenied, HttpStatusCode.Forbidden, ErrorCodes.Forbidden)).Message);
            Assert.Equal(0, await CountAsync("finance.supplier_payment_corrections"));

            var savedKey = Guid.NewGuid();
            var saved = await CreateCorrectionAsync(director, savedKey, "void", paymentId, null, null, null, null, Reason);
            removed = await RemoveDirectorGrantsAsync(PermissionCatalog.ViewActualCostCode, PermissionCatalog.RecordPurchasesCode);
            var unread = await PostCorrectionAsync(director, savedKey, "void", paymentId, null, null, null, null, Reason);
            Assert.Equal(SupplierPaymentCorrectionRules.PermissionMessage, (await AuthClient.AssertErrorAsync(unread, HttpStatusCode.Forbidden, ErrorCodes.Forbidden)).Message);
            await AuthClient.AssertErrorAsync(
                await director.GetAsync($"/api/finance/supplier-payment-corrections/recoveries/{savedKey}", TestContext.Current.CancellationToken),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            await RestoreAsync(removed);
            removed = [];
            var restored = await CreateCorrectionAsync(director, savedKey, "void", paymentId, null, null, null, null, Reason);
            Assert.Equal(saved.Id, restored.Id);
            Assert.Equal(1, await CountAsync("finance.supplier_payment_corrections"));

            var later = await ReadPurchaseAsync(await PostPurchaseAsync(director, supplier.Id, Guid.NewGuid(), "100000", Payment(cash.Id, "20000")));
            var laterPayment = Assert.Single(later.Payments).Id;
            removed = await RemoveDirectorGrantsAsync(PermissionCatalog.RecordSupplierPaymentsCode);
            var grantKey = Guid.NewGuid();
            var withoutGrant = await CreateCorrectionAsync(director, grantKey, "void", laterPayment, null, null, null, null, Reason);
            Assert.Equal("voided", withoutGrant.Effect);
            Assert.Equal("100000", (await ReadAccountAsync(director, cash.Id)).Balance);
            var replay = await CreateCorrectionAsync(director, grantKey, "void", laterPayment, null, null, null, null, Reason);
            Assert.Equal(withoutGrant.Id, replay.Id);
            var recovered = (await director.GetFromJsonAsync<CorrectionView>(
                $"/api/finance/supplier-payment-corrections/recoveries/{grantKey}",
                TestContext.Current.CancellationToken))!;
            Assert.Equal(withoutGrant.Id, recovered.Id);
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

    private async Task<List<Grant>> RemoveDirectorGrantsAsync(params string[] codes)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
        }

        var copies = new List<Grant>();
        foreach (var code in codes)
        {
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
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username, password = ClerkPassword })).StatusCode);
        return client;
    }

    private static object Payment(Guid accountId, string amount, string businessOn = "2026-11-18") =>
        new { accountId, amount, businessOn };

    private static async Task<HttpResponseMessage> PostPurchaseAsync(HttpClient client, Guid supplierId, Guid key, string lineTotal, object? payment)
    {
        var body = new Dictionary<string, object?>
        {
            ["supplierId"] = supplierId,
            ["purchasedOn"] = "2026-10-15",
            ["taxState"] = PurchaseRules.Unconfirmed,
            ["recoverableAmount"] = null,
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
        if (payment is not null)
        {
            body["payment"] = payment;
        }

        return await AuthClient.PostAsync(client, "/api/purchasing/purchases", body);
    }

    internal static Task<HttpResponseMessage> PostCorrectionAsync(
        HttpClient client,
        Guid key,
        string action,
        Guid? paymentId,
        Guid? correctionId,
        Guid? accountId,
        string? amount,
        string? businessOn,
        string reason,
        Guid? purchaseId = null,
        Guid? supplierId = null,
        bool declared = true) =>
        AuthClient.PostAsync(client, "/api/finance/supplier-payment-corrections", new
        {
            idempotencyKey = key,
            targetPaymentId = paymentId,
            targetCorrectionId = correctionId,
            action,
            accountId,
            amount,
            businessOn,
            reason,
            correctionDeclared = declared,
            purchaseId,
            supplierId,
        });

    private static async Task<CorrectionView> CreateCorrectionAsync(
        HttpClient client,
        Guid key,
        string action,
        Guid? paymentId,
        Guid? correctionId,
        Guid? accountId,
        string? amount,
        string? businessOn,
        string reason)
    {
        var response = await PostCorrectionAsync(client, key, action, paymentId, correctionId, accountId, amount, businessOn, reason);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<CorrectionView>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PostPurchaseCorrectionAsync(HttpClient client, Guid purchaseId, int sequence, Guid key, string supplierTotal) =>
        AuthClient.PostAsync(client, $"/api/purchasing/purchases/{purchaseId}/corrections", new
        {
            supplierTotal,
            taxState = PurchaseRules.Unconfirmed,
            recoverableAmount = (string?)null,
            reason = Reason,
            expectedSequence = sequence,
            idempotencyKey = key,
        });

    private static async Task<PurchaseBody> ReadPurchaseAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<PurchaseBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<PaymentView> ReadPaymentAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<PaymentView>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<AccountBody> ReadAccountAsync(HttpClient client, Guid accountId) =>
        (await client.GetFromJsonAsync<AccountBody>($"/api/finance/accounts/{accountId}", TestContext.Current.CancellationToken))!;

    private static async Task<HistoryBody> HistoryAsync(HttpClient client, Guid accountId) =>
        (await client.GetFromJsonAsync<HistoryBody>($"/api/finance/accounts/{accountId}/history?pageSize=50", TestContext.Current.CancellationToken))!;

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

    private static async Task<AccountBody> CreateAccountAsync(HttpClient client, string name, string kind, string amount)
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

    private async Task<int> CountAsync(string table) => await CountWhereAsync($"SELECT COUNT(*) FROM {table}", null);

    private async Task<int> CountWhereAsync(string sql, Guid? key)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        if (key is Guid value)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = "key";
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        return Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
    }

    private sealed record Grant(Guid RoleId, Guid PermissionId, DateTimeOffset AssignedAt);

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record RoleRow(Guid Id, string Name, bool IsSystem);

    private sealed record RoleBody(Guid Id);

    private sealed record CompanyBody(Guid Id);

    private sealed record AccountBody(Guid Id, string Name, string Balance);

    private sealed record HistoryEntry(string Label, string Amount, string Direction, string BusinessOn, int PostingSequence, string BalanceAfter);

    private sealed record HistoryBody(string Balance, HistoryEntry[] Entries, int TotalCount);

    private sealed record PayableBody(Guid ObligationId, string Amount, string Currency);

    private sealed record PaymentLine(Guid Id, string Amount);

    private sealed record PurchaseBody(
        Guid Id,
        string SupplierTotal,
        string ActualCost,
        string AppliedAmount,
        string RemainingAmount,
        PayableBody Payable,
        PaymentLine[] Payments);

    private sealed record PaymentView(Guid Id);

    private sealed record CorrectionView(
        Guid Id,
        string Action,
        Guid PaymentId,
        Guid PurchaseId,
        string Declaration,
        string? Amount,
        string Effect);
}
