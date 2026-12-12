using System.Data;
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
using Npgsql;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class SupplierPaymentTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";
    private static readonly DateOnly Today = new(2026, 11, 18);

    [Fact]
    public async Task PartialPayments_KeepTheCost_AndRejectAnUnfundedAccount()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Paper mill");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var allocated = await AllocateOverheadAsync(director, purchase.Id, "100000");
            Assert.Equal("100000", allocated.ActualCost);
            Assert.Equal("100000", allocated.AllocatedAmount);
            var cash = await CreateAccountAsync(director, "Petty cash", "cash", "60000");
            var bank = await CreateAccountAsync(director, "Operating bank", "bank", "0");

            var first = await PayAsync(director, purchase.Id, cash.Id, "30000");
            Assert.Equal("30000", first.AppliedAmount);
            Assert.Equal("70000", first.RemainingAmount);
            var afterCash = await ReadPurchaseAsync(director, purchase.Id);
            Assert.Equal("100000", afterCash.ActualCost);
            Assert.Equal("100000", afterCash.AllocatedAmount);
            Assert.Equal("100000", afterCash.Payable.Amount);
            Assert.Equal("70000", afterCash.RemainingAmount);
            Assert.Equal(cash.Id, afterCash.Payments.Single().AccountId);

            var unfunded = await PostPaymentAsync(director, purchase.Id, bank.Id, "30000", Guid.NewGuid());
            var unfundedError = await AuthClient.AssertErrorAsync(unfunded, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierPaymentRules.BelowZeroMessage, unfundedError.Errors!["accountId"][0], StringComparison.Ordinal);
            Assert.Equal("70000", (await ReadPurchaseAsync(director, purchase.Id)).RemainingAmount);
            Assert.Equal(0, await CountPurposeAsync(bank.Id));

            Assert.Equal(HttpStatusCode.OK, (await PostTransferAsync(director, cash.Id, bank.Id, "30000")).StatusCode);
            var second = await PayAsync(director, purchase.Id, bank.Id, "30000");
            Assert.Equal("40000", second.RemainingAmount);
            var settled = await ReadPurchaseAsync(director, purchase.Id);
            Assert.Equal("100000", settled.ActualCost);
            Assert.Equal("100000", settled.AllocatedAmount);
            Assert.Equal("100000", settled.SupplierTotal);
            Assert.Equal("40000", settled.RemainingAmount);
            Assert.Equal(2, settled.Payments.Count);
            Assert.Equal("0", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal("0", (await ReadAccountAsync(director, bank.Id)).Balance);
            Assert.Equal(1, await CountPurposeAsync(cash.Id));
            Assert.Equal(1, await CountPurposeAsync(bank.Id));

            var cashHistory = await director.GetStringAsync($"/api/finance/accounts/{cash.Id}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains(SupplierPaymentRules.Label, cashHistory, StringComparison.Ordinal);
            Assert.DoesNotContain(supplier.Name, cashHistory, StringComparison.Ordinal);
            Assert.DoesNotContain(purchase.Id.ToString(), cashHistory, StringComparison.Ordinal);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task PaymentsAndCorrections_CannotPassTheAmountStillOwed()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInDirectorAsync();
            var supplier = await CreateCompanyAsync(director, "Ink mill");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var cash = await CreateAccountAsync(director, "Cash box", "cash", "100000");
            var bank = await CreateAccountAsync(director, "Bank box", "bank", "100000");

            var firstKey = Guid.NewGuid();
            var secondKey = Guid.NewGuid();
            var raced = await Task.WhenAll(
                PostPaymentAsync(director, purchase.Id, cash.Id, "60000", firstKey),
                PostPaymentAsync(second, purchase.Id, bank.Id, "60000", secondKey));
            var outcomes = new[] { raced[0].StatusCode, raced[1].StatusCode };
            Assert.Contains(HttpStatusCode.OK, outcomes);
            Assert.Contains(HttpStatusCode.BadRequest, outcomes);
            var afterRace = await ReadPurchaseAsync(director, purchase.Id);
            Assert.Equal("60000", afterRace.AppliedAmount);
            Assert.Equal("40000", afterRace.RemainingAmount);
            Assert.Equal("100000", afterRace.ActualCost);
            Assert.Equal(1, await CountAsync("finance.supplier_payments"));

            var equal = await PostCorrectionAsync(director, purchase.Id, 0, "60000");
            Assert.Equal(HttpStatusCode.OK, equal.StatusCode);
            var atEquality = await ReadPurchaseAsync(director, purchase.Id);
            Assert.Equal("60000", atEquality.SupplierTotal);
            Assert.Equal("0", atEquality.RemainingAmount);
            var below = await PostCorrectionAsync(director, purchase.Id, 1, "59999");
            var belowError = await AuthClient.AssertErrorAsync(below, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierPaymentRules.BelowAppliedMessage, belowError.Errors!["supplierTotal"][0], StringComparison.Ordinal);
            Assert.Equal("60000", (await ReadPurchaseAsync(director, purchase.Id)).SupplierTotal);
            Assert.Equal(1, await CountAsync("purchasing.purchase_corrections"));

            var fresh = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var freshAccount = await CreateAccountAsync(director, "Fresh cash", "cash", "100000");
            await RunCommitOrderAsync(payFirst: true, director, second, fresh.Id, freshAccount.Id);
            var paidFirst = await ReadPurchaseAsync(director, fresh.Id);
            Assert.Equal("100000", paidFirst.SupplierTotal);
            Assert.Equal("60000", paidFirst.AppliedAmount);

            var other = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var otherAccount = await CreateAccountAsync(director, "Other cash", "cash", "100000");
            await RunCommitOrderAsync(payFirst: false, director, second, other.Id, otherAccount.Id);
            var reducedFirst = await ReadPurchaseAsync(director, other.Id);
            Assert.Equal("50000", reducedFirst.SupplierTotal);
            Assert.Equal("0", reducedFirst.AppliedAmount);
            Assert.Equal(0, await CountPurposeAsync(otherAccount.Id));
        }
        finally
        {
            fixture.Factory.SupplierPaymentFault.Clear();
            fixture.Factory.CorrectionFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task TwoPurchases_CompeteForOneAccount()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInDirectorAsync();
            var supplier = await CreateCompanyAsync(director, "Board mill");
            var left = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var right = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var cash = await CreateAccountAsync(director, "Shared cash", "cash", "50000");
            var raced = await Task.WhenAll(
                PostPaymentAsync(director, left.Id, cash.Id, "40000", Guid.NewGuid()),
                PostPaymentAsync(second, right.Id, cash.Id, "40000", Guid.NewGuid()));
            Assert.Equal(1, raced.Count(response => response.StatusCode == HttpStatusCode.OK));
            Assert.Equal(1, raced.Count(response => response.StatusCode == HttpStatusCode.BadRequest));
            Assert.Equal("10000", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal(1, await CountPurposeAsync(cash.Id));
            var leftRemaining = decimal.Parse((await ReadPurchaseAsync(director, left.Id)).RemainingAmount, System.Globalization.CultureInfo.InvariantCulture);
            var rightRemaining = decimal.Parse((await ReadPurchaseAsync(director, right.Id)).RemainingAmount, System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(160000m, leftRemaining + rightRemaining);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task DatabaseBackstop_RejectsAMismatch_AndSerializesBothIsolationLevels()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Direct mill");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var other = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var cash = await CreateAccountAsync(director, "Direct cash", "cash", "200000");
            var bank = await CreateAccountAsync(director, "Direct bank", "bank", "200000");
            var actorId = await ActorIdAsync("director");
            var obligationId = (await ReadPurchaseAsync(director, purchase.Id)).Payable.ObligationId;
            var otherObligationId = (await ReadPurchaseAsync(director, other.Id)).Payable.ObligationId;

            var mismatch = await RawPaymentAsync(IsolationLevel.ReadCommitted, actorId, cash.Id, purchase.Id, obligationId, 30000m, 3000m, 30000m, 1);
            Assert.Contains(SupplierPaymentRules.AgreementMessage, mismatch, StringComparison.Ordinal);
            var incomplete = await RawPaymentAsync(IsolationLevel.ReadCommitted, actorId, cash.Id, purchase.Id, obligationId, 30000m, 30000m, null, 1);
            Assert.Contains(SupplierPaymentRules.AgreementMessage, incomplete, StringComparison.Ordinal);
            Assert.Equal(0, await CountAsync("finance.supplier_payments"));
            Assert.Equal(0, await CountAsync("finance.movements"));

            var saved = await RawPaymentAsync(IsolationLevel.ReadCommitted, actorId, cash.Id, purchase.Id, obligationId, 10000m, 10000m, 10000m, 1);
            Assert.Null(saved);
            var sealedChange = await RawChangeAsync(actorId);
            Assert.Contains(SupplierPaymentRules.SealedMessage, sealedChange, StringComparison.Ordinal);
            var duplicate = await RawMovementAsync(actorId, cash.Id, 2);
            Assert.NotNull(duplicate);
            var wrongPurchase = await RawPaymentAsync(IsolationLevel.ReadCommitted, actorId, bank.Id, purchase.Id, otherObligationId, 10000m, 10000m, 10000m, 1);
            Assert.Contains(SupplierPaymentRules.AgreementMessage, wrongPurchase, StringComparison.Ordinal);
            Assert.Equal(1, await CountAsync("finance.supplier_payments"));

            foreach (var level in new[] { IsolationLevel.ReadCommitted, IsolationLevel.RepeatableRead })
            {
                var racedPurchase = await CreatePurchaseAsync(director, supplier.Id, "100000");
                var racedObligation = (await ReadPurchaseAsync(director, racedPurchase.Id)).Payable.ObligationId;
                var leftAccount = await CreateAccountAsync(director, $"Left {level}", "cash", "100000");
                var rightAccount = await CreateAccountAsync(director, $"Right {level}", "bank", "100000");
                var results = await RacePaymentsAsync(level, actorId, leftAccount.Id, rightAccount.Id, racedPurchase.Id, racedObligation);
                Assert.Contains(results, result => result is null);
                Assert.Contains(results, result => result is not null);
                Assert.Equal(60000m, await AppliedAsync(racedObligation));
                Assert.True(await AppliedAsync(racedObligation) <= await PayableAsync(racedObligation));
            }

            var reductionPurchase = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var reductionObligation = (await ReadPurchaseAsync(director, reductionPurchase.Id)).Payable.ObligationId;
            var reductionAccount = await CreateAccountAsync(director, "Reduction cash", "cash", "100000");
            var paymentFirst = await RacePaymentAndReductionAsync(IsolationLevel.ReadCommitted, paymentFirst: true, actorId, reductionAccount.Id, reductionPurchase.Id, reductionObligation);
            Assert.Equal(60000m, await AppliedAsync(reductionObligation));
            Assert.Equal(100000m, await PayableAsync(reductionObligation));
            Assert.NotNull(paymentFirst);

            var laterPurchase = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var laterObligation = (await ReadPurchaseAsync(director, laterPurchase.Id)).Payable.ObligationId;
            var laterAccount = await CreateAccountAsync(director, "Later cash", "cash", "100000");
            var reductionFirst = await RacePaymentAndReductionAsync(IsolationLevel.RepeatableRead, paymentFirst: false, actorId, laterAccount.Id, laterPurchase.Id, laterObligation);
            Assert.Equal(0m, await AppliedAsync(laterObligation));
            Assert.Equal(50000m, await PayableAsync(laterObligation));
            Assert.NotNull(reductionFirst);
            Assert.True(await AppliedAsync(laterObligation) <= await PayableAsync(laterObligation));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task BackdatedPayment_RejectsAHistoricalDeficit()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "History mill");
            var early = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var later = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var cash = await CreateAccountAsync(director, "History cash", "cash", "100000");
            var posted = await PayAsync(director, later.Id, cash.Id, "80000", "2026-11-18");
            Assert.Equal("80000", posted.Amount);
            var backdated = await PostPaymentAsync(director, early.Id, cash.Id, "30000", Guid.NewGuid(), "2026-10-10");
            var error = await AuthClient.AssertErrorAsync(backdated, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierPaymentRules.BelowZeroMessage, error.Errors!["accountId"][0], StringComparison.Ordinal);
            Assert.Equal("20000", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal("100000", (await ReadPurchaseAsync(director, early.Id)).RemainingAmount);
            Assert.Equal(1, await CountPurposeAsync(cash.Id));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Payment_RollsBackRecoversAndRejectsAChangedOrUnauthorizedRetry()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Recovery mill");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "100000");
            var cash = await CreateAccountAsync(director, "Recovery cash", "cash", "100000");
            var key = Guid.NewGuid();
            foreach (var stage in new[] { "payment", "application", "movement" })
            {
                ArmStage(stage);
                var failed = await PostPaymentAsync(director, purchase.Id, cash.Id, "30000", key);
                await AuthClient.AssertErrorAsync(failed, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
                fixture.Factory.SupplierPaymentFault.Clear();
                Assert.Equal(0, await CountAsync("finance.supplier_payments"));
                Assert.Equal(0, await CountAsync("finance.supplier_payment_applications"));
                Assert.Equal(0, await CountAsync("finance.movements"));
            }

            fixture.Factory.SupplierPaymentFault.AfterCommitted = 1;
            var dropped = await PostPaymentAsync(director, purchase.Id, cash.Id, "30000", key);
            await AuthClient.AssertErrorAsync(dropped, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            fixture.Factory.SupplierPaymentFault.Clear();
            Assert.Equal(1, await CountAsync("finance.supplier_payments"));
            Assert.Equal(1, await CountAsync("finance.movements"));
            var recovered = await director.GetFromJsonAsync<PaymentBody>($"/api/finance/supplier-payments/recoveries/{key}", TestContext.Current.CancellationToken);
            var replay = await PayAsync(director, purchase.Id, cash.Id, "30000", key: key);
            Assert.Equal(recovered!.Id, replay.Id);
            Assert.Equal(1, await CountAsync("finance.supplier_payments"));

            var changed = await PostPaymentAsync(director, purchase.Id, cash.Id, "20000", key);
            await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
            Assert.Equal(1, await CountAsync("finance.supplier_payments"));

            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            Guid Code(string code) => permissions.Single(permission => permission.Code == code).Id;
            var payerRole = await CreateRoleAsync(director, "Payer", [
                Code(PermissionCatalog.RecordSupplierPaymentsCode),
                Code(PermissionCatalog.ViewAccountsCode),
                Code(PermissionCatalog.RecordPurchasesCode),
            ]);
            var purchaseRole = await CreateRoleAsync(director, "Purchase only", [Code(PermissionCatalog.RecordPurchasesCode)]);
            var accountRole = await CreateRoleAsync(director, "Account only", [Code(PermissionCatalog.ViewAccountsCode)]);
            var paymentRole = await CreateRoleAsync(director, "Payment only", [Code(PermissionCatalog.RecordSupplierPaymentsCode)]);
            await CreateUserAsync(director, "payer", [payerRole]);
            await CreateUserAsync(director, "buyer", [purchaseRole]);
            await CreateUserAsync(director, "teller", [accountRole]);
            await CreateUserAsync(director, "payer-only", [paymentRole]);
            using var payer = await SignedInAsync("payer");
            using var buyer = await SignedInAsync("buyer");
            using var teller = await SignedInAsync("teller");
            using var payerOnly = await SignedInAsync("payer-only");

            var payerKey = Guid.NewGuid();
            var payerPayment = await PayAsync(payer, purchase.Id, cash.Id, "10000", key: payerKey);
            var buyerView = await buyer.GetStringAsync($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken);
            Assert.Contains("\"appliedAmount\":\"40000\"", buyerView, StringComparison.Ordinal);
            Assert.DoesNotContain(cash.Name, buyerView, StringComparison.Ordinal);
            Assert.DoesNotContain(cash.Id.ToString(), buyerView, StringComparison.Ordinal);
            await AuthClient.AssertErrorAsync(await buyer.GetAsync($"/api/finance/accounts/{cash.Id}", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            var tellerHistory = await teller.GetStringAsync($"/api/finance/accounts/{cash.Id}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains(SupplierPaymentRules.Label, tellerHistory, StringComparison.Ordinal);
            Assert.DoesNotContain(supplier.Name, tellerHistory, StringComparison.Ordinal);
            Assert.DoesNotContain(purchase.Id.ToString(), tellerHistory, StringComparison.Ordinal);
            await AuthClient.AssertErrorAsync(await teller.GetAsync($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await PostPaymentAsync(payerOnly, purchase.Id, cash.Id, "1000", Guid.NewGuid()), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await PostPaymentAsync(buyer, purchase.Id, cash.Id, "1000", Guid.NewGuid()), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

            var payerId = await ActorIdAsync("payer");
            Assert.Equal(HttpStatusCode.OK, (await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/users/{payerId}", new { username = "payer", isActive = true, roleIds = new[] { purchaseRole } })).StatusCode);
            var revoked = await PostPaymentAsync(payer, purchase.Id, cash.Id, "10000", payerKey);
            var revokedBody = await revoked.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            await AuthClient.AssertErrorAsync(revoked, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            Assert.DoesNotContain(payerPayment.Amount, revokedBody, StringComparison.Ordinal);
            var recovery = await payer.GetAsync($"/api/finance/supplier-payments/recoveries/{payerKey}", TestContext.Current.CancellationToken);
            var recoveryBody = await recovery.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            await AuthClient.AssertErrorAsync(recovery, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            Assert.DoesNotContain(supplier.Name, recoveryBody, StringComparison.Ordinal);
            await CreateUserAsync(director, "other-payer", [payerRole]);
            using var someoneElse = await SignedInAsync("other-payer");
            var hidden = await someoneElse.GetAsync($"/api/finance/supplier-payments/recoveries/{key}", TestContext.Current.CancellationToken);
            var hiddenBody = await hidden.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            await AuthClient.AssertErrorAsync(hidden, HttpStatusCode.NotFound, ErrorCodes.NotFound);
            Assert.DoesNotContain("30000", hiddenBody, StringComparison.Ordinal);
            Assert.Equal(2, await CountAsync("finance.supplier_payments"));
        }
        finally
        {
            fixture.Factory.SupplierPaymentFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task PaymentResponse_KeepsAppliedAndRemainingInOneSnapshot()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Snapshot mill");
            var cash = await CreateAccountAsync(director, "Snapshot cash", "cash", "400000");
            var posted = await ReadOneSnapshotAsync(director, supplier.Id, cash.Id, recover: false);
            AssertSameSnapshot(posted);
            var recovered = await ReadOneSnapshotAsync(director, supplier.Id, cash.Id, recover: true);
            AssertSameSnapshot(recovered);
        }
        finally
        {
            fixture.Factory.SupplierPaymentFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    private async Task<PaymentBody> ReadOneSnapshotAsync(HttpClient director, Guid supplierId, Guid accountId, bool recover)
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var purchase = await CreatePurchaseAsync(director, supplierId, "100000");
            var firstKey = Guid.NewGuid();
            if (recover)
            {
                var saved = await PayAsync(director, purchase.Id, accountId, "60000", key: firstKey);
                Assert.Equal("60000", saved.AppliedAmount);
                Assert.Equal("40000", saved.RemainingAmount);
            }

            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.SupplierPaymentFault.Clear();
            fixture.Factory.SupplierPaymentFault.ArmAfterPayableTotal(entered, release.Task);
            var reading = recover
                ? director.GetAsync($"/api/finance/supplier-payments/recoveries/{firstKey}", TestContext.Current.CancellationToken)
                : PostPaymentAsync(director, purchase.Id, accountId, "60000", firstKey);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, (await PostCorrectionAsync(director, purchase.Id, 0, "150000")).StatusCode);
            var second = await PayAsync(director, purchase.Id, accountId, "60000");
            Assert.Equal("120000", second.AppliedAmount);
            Assert.Equal("30000", second.RemainingAmount);
            release.TrySetResult();
            var response = await reading;
            var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.True(response.StatusCode == HttpStatusCode.OK, json);
            return (await response.Content.ReadFromJsonAsync<PaymentBody>(TestContext.Current.CancellationToken))!;
        }
        finally
        {
            release.TrySetResult();
        }
    }

    private static void AssertSameSnapshot(PaymentBody body)
    {
        var consistent = (body.AppliedAmount, body.RemainingAmount) is ("60000", "40000") or ("120000", "30000");
        Assert.True(
            consistent,
            $"Applied {body.AppliedAmount} and remaining {body.RemainingAmount} do not belong to one snapshot.");
    }

    private async Task RunCommitOrderAsync(bool payFirst, HttpClient director, HttpClient second, Guid purchaseId, Guid accountId)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (payFirst)
        {
            fixture.Factory.SupplierPaymentFault.ArmLock(entered, release.Task);
        }
        else
        {
            fixture.Factory.CorrectionFault.ArmBeforeWrite(entered, release.Task);
        }

        try
        {
            var leading = payFirst
                ? PostPaymentAsync(director, purchaseId, accountId, "60000", Guid.NewGuid())
                : PostCorrectionAsync(director, purchaseId, 0, "50000");
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            var trailing = payFirst
                ? PostCorrectionAsync(second, purchaseId, 0, "50000")
                : PostPaymentAsync(second, purchaseId, accountId, "60000", Guid.NewGuid());
            release.TrySetResult();
            var leadResult = await leading;
            var trailResult = await trailing;
            Assert.Equal(HttpStatusCode.OK, leadResult.StatusCode);
            if (payFirst)
            {
                var error = await AuthClient.AssertErrorAsync(trailResult, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
                Assert.Contains(SupplierPaymentRules.BelowAppliedMessage, error.Errors!["supplierTotal"][0], StringComparison.Ordinal);
            }
            else
            {
                var error = await AuthClient.AssertErrorAsync(trailResult, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
                Assert.Contains(SupplierPaymentRules.OverPaymentMessage, error.Errors!["amount"][0], StringComparison.Ordinal);
            }
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.SupplierPaymentFault.Clear();
            fixture.Factory.CorrectionFault.Clear();
        }
    }

    private void ArmStage(string stage)
    {
        fixture.Factory.SupplierPaymentFault.Clear();
        if (stage == "payment")
        {
            fixture.Factory.SupplierPaymentFault.AfterPayment = 1;
        }
        else if (stage == "application")
        {
            fixture.Factory.SupplierPaymentFault.AfterApplication = 1;
        }
        else
        {
            fixture.Factory.SupplierPaymentFault.AfterMovement = 1;
        }
    }

    private async Task<string?[]> RacePaymentsAsync(
        IsolationLevel isolation,
        Guid actorId,
        Guid leftAccountId,
        Guid rightAccountId,
        Guid purchaseId,
        Guid obligationId)
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = 0;
        async Task<string?> OneAsync(Guid accountId, int sequence)
        {
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(isolation, TestContext.Current.CancellationToken);
            if (Interlocked.Increment(ref started) == 2)
            {
                ready.TrySetResult();
            }

            await ready.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            var error = await WritePaymentAsync(db, transaction, actorId, accountId, purchaseId, obligationId, 60000m, 60000m, 60000m, sequence);
            return error;
        }

        return await Task.WhenAll(OneAsync(leftAccountId, 1), OneAsync(rightAccountId, 1));
    }

    private async Task<string?> RacePaymentAndReductionAsync(
        IsolationLevel isolation,
        bool paymentFirst,
        Guid actorId,
        Guid accountId,
        Guid purchaseId,
        Guid obligationId)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
        var leading = Task.Run(async () =>
        {
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(isolation, TestContext.Current.CancellationToken);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE finance.obligations SET payment_epoch = payment_epoch + 1 WHERE id = {obligationId}",
                TestContext.Current.CancellationToken);
            if (paymentFirst)
            {
                await InsertPaymentAsync(db, actorId, accountId, purchaseId, obligationId, 60000m, 60000m, 60000m, 1);
            }
            else
            {
                await InsertReductionAsync(db, actorId, obligationId, -50000m);
            }

            entered.TrySetResult();
            await release.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }, TestContext.Current.CancellationToken);

        await entered.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        var trailing = Task.Run(async () =>
        {
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(isolation, TestContext.Current.CancellationToken);
            try
            {
                if (paymentFirst)
                {
                    await InsertReductionAsync(db, actorId, obligationId, -50000m);
                }
                else
                {
                    await InsertPaymentAsync(db, actorId, accountId, purchaseId, obligationId, 60000m, 60000m, 60000m, 1);
                }

                await transaction.CommitAsync(TestContext.Current.CancellationToken);
                return (string?)null;
            }
            catch (Exception exception)
            {
                await SafeRollbackAsync(transaction);
                return exception.GetBaseException().Message;
            }
        }, TestContext.Current.CancellationToken);

        await WaitForDatabaseWaiterAsync();
        release.TrySetResult();
        await leading;
        return await trailing;
        }
        finally
        {
            release.TrySetResult();
        }
    }

    private async Task WaitForDatabaseWaiterAsync()
    {
        var timeout = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < timeout)
        {
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var connection = db.Database.GetDbConnection();
            if (connection.State != ConnectionState.Open)
            {
                await connection.OpenAsync(TestContext.Current.CancellationToken);
            }

            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM pg_locks WHERE NOT granted";
            var waiting = Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
            if (waiting > 0)
            {
                return;
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        throw new TimeoutException("The competing database transaction did not wait.");
    }

    private async Task<string?> RawPaymentAsync(
        IsolationLevel isolation,
        Guid actorId,
        Guid accountId,
        Guid purchaseId,
        Guid obligationId,
        decimal paymentAmount,
        decimal applicationAmount,
        decimal? movementAmount,
        int sequence)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(isolation, TestContext.Current.CancellationToken);
        return await WritePaymentAsync(db, transaction, actorId, accountId, purchaseId, obligationId, paymentAmount, applicationAmount, movementAmount, sequence);
    }

    private static async Task<string?> WritePaymentAsync(
        LithographDbContext db,
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction,
        Guid actorId,
        Guid accountId,
        Guid purchaseId,
        Guid obligationId,
        decimal paymentAmount,
        decimal applicationAmount,
        decimal? movementAmount,
        int sequence)
    {
        try
        {
            await InsertPaymentAsync(db, actorId, accountId, purchaseId, obligationId, paymentAmount, applicationAmount, movementAmount, sequence);
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
            return null;
        }
        catch (Exception exception)
        {
            await SafeRollbackAsync(transaction);
            return exception.GetBaseException().Message;
        }
    }

    private static async Task InsertPaymentAsync(
        LithographDbContext db,
        Guid actorId,
        Guid accountId,
        Guid purchaseId,
        Guid obligationId,
        decimal paymentAmount,
        decimal applicationAmount,
        decimal? movementAmount,
        int sequence)
    {
        var paymentId = Guid.NewGuid();
        var key = Guid.NewGuid();
        var recorded = DateTimeOffset.UtcNow;
        var businessOn = Today;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.supplier_payments
                (id, account_id, purchase_id, obligation_id, amount, currency, business_on, actor_user_id, idempotency_key, recorded_at)
            VALUES
                ({paymentId}, {accountId}, {purchaseId}, {obligationId}, {paymentAmount}, {"AMD"}, {businessOn}, {actorId}, {key}, {recorded})
            """,
            TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.supplier_payment_applications
                (id, payment_id, obligation_id, amount, currency, actor_user_id, idempotency_key, recorded_at)
            VALUES
                ({Guid.NewGuid()}, {paymentId}, {obligationId}, {applicationAmount}, {"AMD"}, {actorId}, {key}, {recorded})
            """,
            TestContext.Current.CancellationToken);
        if (movementAmount is decimal amount)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO finance.movements
                    (id, account_id, transfer_id, correction_id, receipt_id, receipt_correction_id, supplier_payment_id, leg_role, direction, purpose, amount, currency, business_on, posting_sequence, actor_user_id, recorded_at)
                VALUES
                    ({Guid.NewGuid()}, {accountId}, NULL, NULL, NULL, NULL, {paymentId}, NULL, {"out"}, {"supplier_payment"}, {amount}, {"AMD"}, {businessOn}, {sequence}, {actorId}, {recorded})
                """,
                TestContext.Current.CancellationToken);
        }
    }

    private static async Task InsertReductionAsync(LithographDbContext db, Guid actorId, Guid obligationId, decimal delta)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.obligation_adjustments
                (id, obligation_id, delta, reason, price_version_id, correction_id, actor_user_id, adjusted_at, idempotency_key)
            VALUES
                ({Guid.NewGuid()}, {obligationId}, {delta}, {"Reduce below the payment."}, NULL, NULL, {actorId}, {DateTimeOffset.UtcNow}, {Guid.NewGuid()})
            """,
            TestContext.Current.CancellationToken);
    }

    private async Task<string> RawChangeAsync(Guid actorId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE finance.supplier_payments SET amount = amount + 1 WHERE actor_user_id = {actorId}",
                TestContext.Current.CancellationToken);
            return string.Empty;
        }
        catch (Exception exception)
        {
            return exception.GetBaseException().Message;
        }
    }

    private async Task<string> RawMovementAsync(Guid actorId, Guid accountId, int sequence)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var paymentId = await db.SupplierPayments.Select(payment => payment.Id).SingleAsync(TestContext.Current.CancellationToken);
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO finance.movements
                    (id, account_id, transfer_id, correction_id, receipt_id, receipt_correction_id, supplier_payment_id, leg_role, direction, purpose, amount, currency, business_on, posting_sequence, actor_user_id, recorded_at)
                VALUES
                    ({Guid.NewGuid()}, {accountId}, NULL, NULL, NULL, NULL, {paymentId}, NULL, {"out"}, {"supplier_payment"}, {10000m}, {"AMD"}, {Today}, {sequence}, {actorId}, {DateTimeOffset.UtcNow})
                """,
                TestContext.Current.CancellationToken);
            return string.Empty;
        }
        catch (Exception exception)
        {
            return exception.GetBaseException().Message;
        }
    }

    private static async Task SafeRollbackAsync(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }
        catch (Exception)
        {
            // The failed statement already aborted the transaction.
        }
    }

    private async Task<decimal> AppliedAsync(Guid obligationId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.SupplierPaymentApplications.Where(row => row.ObligationId == obligationId).SumAsync(row => (decimal?)row.Amount, TestContext.Current.CancellationToken) ?? 0m;
    }

    private async Task<decimal> PayableAsync(Guid obligationId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.ObligationAdjustments.Where(row => row.ObligationId == obligationId).SumAsync(row => (decimal?)row.Delta, TestContext.Current.CancellationToken) ?? 0m;
    }

    private async Task<int> CountPurposeAsync(Guid accountId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Movements.CountAsync(
            movement => movement.AccountId == accountId && movement.Purpose == SupplierPaymentRules.Purpose,
            TestContext.Current.CancellationToken);
    }

    private async Task<int> CountAsync(string table)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table}";
        return Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<Guid> ActorIdAsync(string username)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Users.Where(user => user.Username == username).Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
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

    private static async Task<CompanyBody> CreateCompanyAsync(HttpClient client, string name)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/companies",
            new { name, phone = (string?)null, email = (string?)null, isClient = false, isSupplier = true, stage = "established", isActive = true },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        return await ReadAsync<CompanyBody>(response);
    }

    private static async Task<PurchaseBody> CreatePurchaseAsync(HttpClient client, Guid supplierId, string total)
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

    private static async Task<PurchaseBody> AllocateOverheadAsync(HttpClient client, Guid purchaseId, string amount)
    {
        var response = await AuthClient.PostAsync(client, $"/api/purchasing/purchases/{purchaseId}/allocations", new
        {
            expectedSequence = 0,
            idempotencyKey = Guid.NewGuid(),
            lines = new[]
            {
                new { allocationId = (Guid?)null, targetKind = "overhead", orderId = (Guid?)null, projectId = (Guid?)null, purchaseLineId = (Guid?)null, amount },
            },
        });
        return await ReadAsync<PurchaseBody>(response);
    }

    internal static async Task<AccountBody> CreateAccountAsync(HttpClient client, string name, string kind, string amount)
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

    private static Task<HttpResponseMessage> PostTransferAsync(HttpClient client, Guid sourceId, Guid destinationId, string amount) =>
        AuthClient.PostAsync(client, "/api/finance/transfers", new
        {
            idempotencyKey = Guid.NewGuid(),
            sourceAccountId = sourceId,
            destinationAccountId = destinationId,
            amount,
            currency = "AMD",
            businessOn = "2026-11-18",
            note = (string?)null,
            completionDeclared = true,
        });

    private static Task<HttpResponseMessage> PostPaymentAsync(
        HttpClient client,
        Guid purchaseId,
        Guid accountId,
        string amount,
        Guid key,
        string businessOn = "2026-11-18") =>
        AuthClient.PostAsync(client, "/api/finance/supplier-payments", new
        {
            idempotencyKey = key,
            purchaseId,
            accountId,
            amount,
            businessOn,
        });

    internal static async Task<PaymentBody> PayAsync(
        HttpClient client,
        Guid purchaseId,
        Guid accountId,
        string amount,
        string businessOn = "2026-11-18",
        Guid? key = null)
    {
        var response = await PostPaymentAsync(client, purchaseId, accountId, amount, key ?? Guid.NewGuid(), businessOn);
        return await ReadAsync<PaymentBody>(response);
    }

    private static Task<HttpResponseMessage> PostCorrectionAsync(HttpClient client, Guid purchaseId, int sequence, string supplierTotal) =>
        AuthClient.PostAsync(client, $"/api/purchasing/purchases/{purchaseId}/corrections", new
        {
            supplierTotal,
            taxState = PurchaseRules.Unconfirmed,
            recoverableAmount = (string?)null,
            reason = "Match the amount already paid.",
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
        Assert.DoesNotContain(ClerkPassword, json, StringComparison.Ordinal);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, json);
        return (await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken))!;
    }

    private sealed record CompanyBody(Guid Id, string Name);

    internal sealed record AccountBody(Guid Id, string Name, string Balance);

    private sealed record PayableBody(Guid ObligationId, string Amount, string Currency);

    private sealed record PaymentLineBody(Guid Id, string Amount, Guid? AccountId, string? AccountName);

    private sealed record PurchaseBody(
        Guid Id,
        string SupplierTotal,
        string ActualCost,
        string AllocatedAmount,
        string AppliedAmount,
        string RemainingAmount,
        PayableBody Payable,
        IReadOnlyList<PaymentLineBody> Payments);

    internal sealed record PaymentBody(
        Guid Id,
        Guid PurchaseId,
        string Amount,
        string AppliedAmount,
        string RemainingAmount,
        Guid AccountId,
        string AccountName);

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record RoleBody(Guid Id);
}
