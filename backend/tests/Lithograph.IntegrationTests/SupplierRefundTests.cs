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
public sealed class SupplierRefundTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";
    private const string Reason = "The refund amount was recorded against the wrong advance.";

    [Fact]
    public async Task RefundOfAvailable_LeavesThePurchaseAndPostsOneIncoming()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Hidden Mill");
            var cash = await CreateAccountAsync(director, "Funding cash", "200000");
            var bank = await CreateAccountAsync(director, "Receiving bank", "100000", "bank");
            var arranged = await ArrangeAsync(director, supplier.Id, cash.Id);
            var rejectedKey = Guid.NewGuid();
            var rejected = await PostRefundAsync(director, arranged.AdvanceId, bank.Id, "30001", "2026-11-18", rejectedKey);
            var rejectedError = await AuthClient.AssertErrorAsync(rejected, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierRefundRules.OverAvailableMessage, rejectedError.Errors!["amount"][0], StringComparison.Ordinal);
            Assert.Equal(0, await CountAsync("finance.supplier_refunds"));

            var named = await PostRefundAsync(director, arranged.AdvanceId, bank.Id, "15000", "2026-11-18", Guid.NewGuid(), supplier.Id);
            var namedError = await AuthClient.AssertErrorAsync(named, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierRefundRules.SupplierMessage, namedError.Errors!["supplierId"][0], StringComparison.Ordinal);

            var refund = await ReadAsync<RefundBody>(await PostRefundAsync(
                director, arranged.AdvanceId, bank.Id, "15000", "2026-11-18", rejectedKey));
            Assert.Equal("15000", refund.Available);
            Assert.Equal("20000", refund.Applied);
            Assert.Equal(bank.Id, refund.AccountId);
            Assert.Equal(bank.Name, refund.AccountName);
            Assert.Equal(1, await CountPurposeAsync(bank.Id, SupplierRefundRules.Purpose, AccountMovementDirection.In));
            Assert.Equal(15000m, await PurposeAmountAsync(bank.Id, SupplierRefundRules.Purpose, AccountMovementDirection.In));
            Assert.Equal(0, await CountPurposeAsync(cash.Id, SupplierRefundRules.Purpose, AccountMovementDirection.In));
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierAdvanceRules.Purpose, AccountMovementDirection.Out));
            Assert.Equal(50000m, await PurposeAmountAsync(cash.Id, SupplierAdvanceRules.Purpose, AccountMovementDirection.Out));
            Assert.Equal(0, await CountPurposeAsync(bank.Id, SupplierPaymentRules.Purpose, AccountMovementDirection.Out));
            Assert.Equal("150000", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal("115000", (await ReadAccountAsync(director, bank.Id)).Balance);

            var purchase = await ReadPurchaseAsync(director, arranged.PurchaseId);
            Assert.Equal("20000", purchase.AppliedAmount);
            Assert.Equal("80000", purchase.RemainingAmount);
            Assert.Equal("100000", purchase.ActualCost);
            var detail = await ReadDetailAsync(director, arranged.AdvanceId);
            Assert.Equal("15000", detail.Available);
            Assert.Equal("20000", detail.Applied);
            Assert.Equal("15000", detail.Refunds[0].Effective);
            var history = await director.GetStringAsync(
                $"/api/finance/accounts/{bank.Id}/history?page=1&pageSize=50",
                TestContext.Current.CancellationToken);
            Assert.Contains(SupplierRefundRules.Label, history, StringComparison.Ordinal);
            Assert.DoesNotContain(supplier.Name, history, StringComparison.Ordinal);
            Assert.DoesNotContain(supplier.Id.ToString(), history, StringComparison.OrdinalIgnoreCase);

            var tooMuch = await PostRefundAsync(director, arranged.AdvanceId, bank.Id, "20000", "2026-11-18", Guid.NewGuid());
            await AuthClient.AssertErrorAsync(tooMuch, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(1, await CountAsync("finance.supplier_refunds"));

            var replacedRefund = await ReadAsync<CorrectionBody>(await PostCorrectionAsync(
                director, "replace", refund.Id, null, bank.Id, "20000", "2026-11-18", Reason));
            Assert.Equal("10000", replacedRefund.Available);
            Assert.Equal("20000", replacedRefund.Applied);
            var replacedDetail = await ReadDetailAsync(director, arranged.AdvanceId);
            Assert.Equal("10000", replacedDetail.Available);
            Assert.Equal("20000", replacedDetail.Applied);
            Assert.Equal("20000", replacedDetail.Refunds.Single().Effective);
            var replacedPurchase = await ReadPurchaseAsync(director, arranged.PurchaseId);
            Assert.Equal("20000", replacedPurchase.AppliedAmount);
            Assert.Equal("80000", replacedPurchase.RemainingAmount);
            Assert.Equal("100000", replacedPurchase.ActualCost);
            Assert.Equal(1, await CountAsync("finance.supplier_refunds"));
            Assert.Equal(1, await CountPurposeAsync(bank.Id, SupplierRefundRules.Purpose, AccountMovementDirection.In));
            Assert.Equal(15000m, await PurposeAmountAsync(bank.Id, SupplierRefundRules.Purpose, AccountMovementDirection.In));
            Assert.Equal(1, await CountPurposeAsync(bank.Id, SupplierRefundCorrectionRules.Purpose, AccountMovementDirection.In));
            Assert.Equal(20000m, await PurposeAmountAsync(bank.Id, SupplierRefundCorrectionRules.Purpose, AccountMovementDirection.In));

            var again = await PostRefundAsync(director, arranged.AdvanceId, bank.Id, "30001", "2026-11-18", Guid.NewGuid());
            await AuthClient.AssertErrorAsync(again, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(1, await CountAsync("finance.supplier_refunds"));
            Assert.Equal(1, await CountPurposeAsync(bank.Id, SupplierRefundRules.Purpose, AccountMovementDirection.In));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task RefundRacesAnApplication_AndTwoRefunds_OneWritesNothing()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInDirectorAsync();
            var supplier = await CreateCompanyAsync(director, "Race mill");
            var cash = await CreateAccountAsync(director, "Race cash", "200000");
            var arranged = await ArrangeAsync(director, supplier.Id, cash.Id);
            var raced = await Task.WhenAll(
                PostApplicationAsync(director, arranged.AdvanceId, arranged.PurchaseId, "30000", Guid.NewGuid()),
                PostRefundAsync(second, arranged.AdvanceId, cash.Id, "15000", "2026-11-18", Guid.NewGuid()));
            Assert.Contains(HttpStatusCode.OK, raced.Select(response => response.StatusCode));
            Assert.Contains(HttpStatusCode.BadRequest, raced.Select(response => response.StatusCode));
            var purchase = await ReadPurchaseAsync(director, arranged.PurchaseId);
            Assert.Equal("100000", purchase.ActualCost);
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierAdvanceRules.Purpose, AccountMovementDirection.Out));
            if (raced[1].StatusCode == HttpStatusCode.OK)
            {
                Assert.Equal("15000", (await ReadDetailAsync(director, arranged.AdvanceId)).Available);
                Assert.Equal("20000", purchase.AppliedAmount);
                Assert.Equal("80000", purchase.RemainingAmount);
                Assert.Equal(1, await CountAsync("finance.supplier_refunds"));
                Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierRefundRules.Purpose, AccountMovementDirection.In));
                var retry = await PostApplicationAsync(director, arranged.AdvanceId, arranged.PurchaseId, "30000", Guid.NewGuid());
                await AuthClient.AssertErrorAsync(retry, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
                Assert.Equal(1, await CountAsync("finance.supplier_advance_applications"));
            }
            else
            {
                Assert.Equal("0", (await ReadDetailAsync(director, arranged.AdvanceId)).Available);
                Assert.Equal("50000", purchase.AppliedAmount);
                Assert.Equal("50000", purchase.RemainingAmount);
                Assert.Equal(0, await CountAsync("finance.supplier_refunds"));
                Assert.Equal(0, await CountPurposeAsync(cash.Id, SupplierRefundRules.Purpose, AccountMovementDirection.In));
                var retry = await PostRefundAsync(director, arranged.AdvanceId, cash.Id, "15000", "2026-11-18", Guid.NewGuid());
                await AuthClient.AssertErrorAsync(retry, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
                Assert.Equal(0, await CountAsync("finance.supplier_refunds"));
            }

            await fixture.ResetAsync();
            using var left = await DirectorClientAsync();
            using var right = await SignedInDirectorAsync();
            var other = await CreateCompanyAsync(left, "Second mill");
            var otherCash = await CreateAccountAsync(left, "Second cash", "200000");
            var secondCase = await ArrangeAsync(left, other.Id, otherCash.Id);
            var refunds = await Task.WhenAll(
                PostRefundAsync(left, secondCase.AdvanceId, otherCash.Id, "20000", "2026-11-18", Guid.NewGuid()),
                PostRefundAsync(right, secondCase.AdvanceId, otherCash.Id, "20000", "2026-11-18", Guid.NewGuid()));
            Assert.Contains(HttpStatusCode.OK, refunds.Select(response => response.StatusCode));
            Assert.Contains(HttpStatusCode.BadRequest, refunds.Select(response => response.StatusCode));
            Assert.Equal("10000", (await ReadDetailAsync(left, secondCase.AdvanceId)).Available);
            Assert.Equal("20000", (await ReadPurchaseAsync(left, secondCase.PurchaseId)).AppliedAmount);
            Assert.Equal("80000", (await ReadPurchaseAsync(left, secondCase.PurchaseId)).RemainingAmount);
            Assert.Equal("100000", (await ReadPurchaseAsync(left, secondCase.PurchaseId)).ActualCost);
            Assert.Equal(1, await CountAsync("finance.supplier_refunds"));
            Assert.Equal(1, await CountPurposeAsync(otherCash.Id, SupplierRefundRules.Purpose, AccountMovementDirection.In));
            Assert.Equal(20000m, await PurposeAmountAsync(otherCash.Id, SupplierRefundRules.Purpose, AccountMovementDirection.In));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task RefundRacesADepositCorrection_OneWritesNothing()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInDirectorAsync();
            var supplier = await CreateCompanyAsync(director, "Floor race mill");
            var cash = await CreateAccountAsync(director, "Floor race cash", "200000");
            var arranged = await ArrangeAsync(director, supplier.Id, cash.Id);
            var raced = await Task.WhenAll(
                PostRefundAsync(director, arranged.AdvanceId, cash.Id, "15000", "2026-11-18", Guid.NewGuid()),
                PostAdvanceCorrectionAsync(second, "replace", arranged.AdvanceId, null, cash.Id, "34999", "2026-10-10", Reason));
            Assert.Equal(1, raced.Count(response => response.StatusCode == HttpStatusCode.OK));
            Assert.Equal(1, raced.Count(response => response.StatusCode == HttpStatusCode.BadRequest));
            var detail = await ReadDetailAsync(director, arranged.AdvanceId);
            var purchase = await ReadPurchaseAsync(director, arranged.PurchaseId);
            Assert.Equal("20000", detail.Applied);
            Assert.Equal("20000", purchase.AppliedAmount);
            Assert.Equal("80000", purchase.RemainingAmount);
            Assert.Equal("100000", purchase.ActualCost);
            if (raced[0].StatusCode == HttpStatusCode.OK)
            {
                Assert.Equal("50000", detail.Amount);
                Assert.Equal("15000", detail.Available);
                Assert.Equal(1, await CountAsync("finance.supplier_refunds"));
                Assert.Equal(0, await CountAsync("finance.supplier_advance_corrections"));
                var retry = await PostAdvanceCorrectionAsync(director, "replace", arranged.AdvanceId, null, cash.Id, "34999", "2026-10-10", Reason);
                var error = await AuthClient.AssertErrorAsync(retry, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
                Assert.Contains(SupplierAdvanceRules.BelowClaimsMessage, error.Errors!["amount"][0], StringComparison.Ordinal);
            }
            else
            {
                Assert.Equal("34999", detail.Amount);
                Assert.Equal("14999", detail.Available);
                Assert.Equal(0, await CountAsync("finance.supplier_refunds"));
                Assert.Equal(1, await CountAsync("finance.supplier_advance_corrections"));
                var retry = await PostRefundAsync(director, arranged.AdvanceId, cash.Id, "15000", "2026-11-18", Guid.NewGuid());
                await AuthClient.AssertErrorAsync(retry, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
                Assert.Equal(0, await CountAsync("finance.supplier_refunds"));
            }
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task RevokedRecordPermission_BlocksReplayAndRecoveryWithoutADuplicate()
    {
        var removed = new List<Grant>();
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Revoked mill");
            var cash = await CreateAccountAsync(director, "Revoked cash", "200000");
            var arranged = await ArrangeAsync(director, supplier.Id, cash.Id);
            var key = Guid.NewGuid();
            var refund = await ReadAsync<RefundBody>(await PostRefundAsync(
                director, arranged.AdvanceId, cash.Id, "15000", "2026-11-18", key));
            removed = await RemoveDirectorGrantsAsync(PermissionCatalog.RecordSupplierRefundsCode);
            await AuthClient.AssertErrorAsync(
                await PostRefundAsync(director, arranged.AdvanceId, cash.Id, "15000", "2026-11-18", key),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(
                await director.GetAsync($"/api/finance/supplier-refunds/recoveries/{key}", TestContext.Current.CancellationToken),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            Assert.Equal(1, await CountAsync("finance.supplier_refunds"));
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierRefundRules.Purpose, AccountMovementDirection.In));

            var corrected = await ReadAsync<CorrectionBody>(await PostCorrectionAsync(
                director, "replace", refund.Id, null, cash.Id, "10000", "2026-11-18", Reason));
            Assert.Equal("20000", corrected.Available);
            Assert.Equal("20000", corrected.Applied);
            Assert.Equal(1, await CountAsync("finance.supplier_refunds"));
            Assert.Equal("20000", (await ReadDetailAsync(director, arranged.AdvanceId)).Available);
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
    public async Task LostResponse_RecoversOneIncoming_AndAFaultWritesNothing()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInDirectorAsync();
            var supplier = await CreateCompanyAsync(director, "Recovery mill");
            var cash = await CreateAccountAsync(director, "Recovery cash", "200000");
            var arranged = await ArrangeAsync(director, supplier.Id, cash.Id);
            var key = Guid.NewGuid();
            fixture.Factory.SupplierRefundFault.BeforeRefund = 1;
            var failed = await PostRefundAsync(director, arranged.AdvanceId, cash.Id, "15000", "2026-11-18", key);
            await AuthClient.AssertErrorAsync(failed, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            fixture.Factory.SupplierRefundFault.Clear();
            Assert.Equal(0, await CountAsync("finance.supplier_refunds"));
            Assert.Equal("30000", (await ReadDetailAsync(director, arranged.AdvanceId)).Available);

            var refund = await ReadAsync<RefundBody>(await PostRefundAsync(director, arranged.AdvanceId, cash.Id, "15000", "2026-11-18", key));
            var replayed = await ReadAsync<RefundBody>(await PostRefundAsync(director, arranged.AdvanceId, cash.Id, "15000", "2026-11-18", key));
            Assert.Equal(refund.Id, replayed.Id);
            Assert.Equal("15000", replayed.Available);
            Assert.Equal("20000", replayed.Applied);
            var changed = await PostRefundAsync(director, arranged.AdvanceId, cash.Id, "10000", "2026-11-18", key);
            await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierRefundRules.Purpose, AccountMovementDirection.In));
            var recovered = (await director.GetFromJsonAsync<RefundBody>(
                $"/api/finance/supplier-refunds/recoveries/{key}",
                TestContext.Current.CancellationToken))!;
            Assert.Equal(refund.Id, recovered.Id);

            var raceKey = Guid.NewGuid();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.SupplierRefundFault.ArmLock(entered, release.Task);
            try
            {
                var first = PostRefundAsync(director, arranged.AdvanceId, cash.Id, "10000", "2026-11-18", raceKey);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
                var waiting = await PostRefundAsync(second, arranged.AdvanceId, cash.Id, "10000", "2026-11-18", raceKey);
                await AuthClient.AssertErrorAsync(waiting, HttpStatusCode.Conflict, ErrorCodes.IdempotencyInProgress);
                release.TrySetResult();
                var committed = await ReadAsync<RefundBody>(await first);
                Assert.Equal("10000", committed.Amount);
            }
            finally
            {
                release.TrySetResult();
                fixture.Factory.SupplierRefundFault.Clear();
            }

            Assert.Equal(2, await CountPurposeAsync(cash.Id, SupplierRefundRules.Purpose, AccountMovementDirection.In));
        }
        finally
        {
            fixture.Factory.SupplierRefundFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CorrectionStaysAppendOnly_AndTheDepositFloorIncludesRefunds()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Correction mill");
            var cash = await CreateAccountAsync(director, "Correction cash", "50000");
            var bank = await CreateAccountAsync(director, "Replacement bank", "0", "bank");
            var deposit = await RecordAdvanceAsync(director, supplier.Id, cash.Id, "50000", "2026-10-10");
            var refund = await ReadAsync<RefundBody>(await PostRefundAsync(
                director, deposit.Id, cash.Id, "15000", "2026-11-18", Guid.NewGuid()));
            await RecordAdvanceAsync(director, supplier.Id, cash.Id, "15000", "2026-11-18");
            var voided = await PostCorrectionAsync(director, "void", refund.Id, null, null, null, null, Reason);
            var breach = await AuthClient.AssertErrorAsync(voided, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierPaymentRules.BelowZeroMessage, breach.Errors!["accountId"][0], StringComparison.Ordinal);
            Assert.Equal(0, await CountAsync("finance.supplier_refund_corrections"));
            Assert.Equal(1, await CountPurposeAsync(cash.Id, SupplierRefundRules.Purpose, AccountMovementDirection.In));

            await fixture.ResetAsync();
            using var again = await DirectorClientAsync();
            var company = await CreateCompanyAsync(again, "Floor mill");
            var account = await CreateAccountAsync(again, "Floor cash", "200000");
            var other = await CreateAccountAsync(again, "Floor bank", "0", "bank");
            var arranged = await ArrangeAsync(again, company.Id, account.Id);
            var posted = await ReadAsync<RefundBody>(await PostRefundAsync(
                again, arranged.AdvanceId, account.Id, "15000", "2026-11-18", Guid.NewGuid()));
            var undeclared = await AuthClient.PostAsync(again, "/api/finance/supplier-refund-corrections", new
            {
                idempotencyKey = Guid.NewGuid(),
                targetRefundId = posted.Id,
                action = "void",
                reason = Reason,
                correctionDeclared = false,
            });
            await AuthClient.AssertErrorAsync(undeclared, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(0, await CountAsync("finance.supplier_refund_corrections"));

            var replaced = await ReadAsync<CorrectionBody>(await PostCorrectionAsync(
                again, "replace", posted.Id, null, other.Id, "10000", "2026-11-17", Reason));
            Assert.Equal(CorrectionRules.Declaration, replaced.Declaration);
            Assert.Equal("20000", replaced.Available);
            Assert.Equal("20000", replaced.Applied);
            Assert.Equal(other.Id, replaced.AccountId);
            Assert.Equal(1, await CountAsync("finance.supplier_refunds"));
            Assert.Equal(1, await CountPurposeAsync(other.Id, SupplierRefundCorrectionRules.Purpose, AccountMovementDirection.In));
            Assert.Equal(1, await CountPurposeAsync(account.Id, SupplierRefundCorrectionRules.Purpose, AccountMovementDirection.Out));
            var stale = await PostCorrectionAsync(again, "void", posted.Id, null, null, null, null, Reason);
            var staleError = await AuthClient.AssertErrorAsync(stale, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(CorrectionRules.StaleTargetMessage, staleError.Errors!["targetRefundId"][0], StringComparison.Ordinal);

            var removed = await ReadAsync<CorrectionBody>(await PostCorrectionAsync(
                again, "void", null, replaced.Id, null, null, null, Reason));
            Assert.Equal("30000", removed.Available);
            var history = await again.GetStringAsync(
                $"/api/finance/accounts/{account.Id}/history?page=1&pageSize=50",
                TestContext.Current.CancellationToken);
            Assert.DoesNotContain(SupplierRefundRules.Label, history, StringComparison.Ordinal);
            Assert.Equal(1, await CountAsync("finance.supplier_refunds"));
            Assert.Equal(2, await CountAsync("finance.supplier_refund_corrections"));

            var restored = await ReadAsync<RefundBody>(await PostRefundAsync(
                again, arranged.AdvanceId, account.Id, "15000", "2026-11-18", Guid.NewGuid()));
            var tooLow = await PostAdvanceCorrectionAsync(again, "replace", arranged.AdvanceId, null, account.Id, "34999", "2026-10-10", Reason);
            var floor = await AuthClient.AssertErrorAsync(tooLow, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierAdvanceRules.BelowClaimsMessage, floor.Errors!["amount"][0], StringComparison.Ordinal);
            var kept = await ReadAsync<AdvanceCorrectionBody>(await PostAdvanceCorrectionAsync(
                again, "replace", arranged.AdvanceId, null, account.Id, "35000", "2026-10-10", Reason));
            Assert.Equal("0", kept.Available);
            var after = await ReadDetailAsync(again, arranged.AdvanceId);
            Assert.Equal("35000", after.Amount);
            Assert.Equal("0", after.Available);
            Assert.Equal("20000", after.Applied);
            Assert.Equal("15000", after.Refunds.Single(line => line.Id == restored.Id).Effective);
            var blocked = await PostAdvanceCorrectionAsync(again, "void", null, kept.Id, null, null, null, Reason);
            var blockedError = await AuthClient.AssertErrorAsync(blocked, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierAdvanceRules.BelowClaimsMessage, blockedError.Errors!["amount"][0], StringComparison.Ordinal);
            Assert.Equal("0", (await ReadDetailAsync(again, arranged.AdvanceId)).Available);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task FormerSupplier_CanBeRefunded_AndPermissionsStaySeparate()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Retired mill");
            var cash = await CreateAccountAsync(director, "Retired cash", "200000");
            var bank = await CreateAccountAsync(director, "Retired bank", "0", "bank");
            var arranged = await ArrangeAsync(director, supplier.Id, cash.Id);
            await DeactivateSupplierAsync(director, supplier);
            var refund = await ReadAsync<RefundBody>(await PostRefundAsync(
                director, arranged.AdvanceId, bank.Id, "15000", "2026-11-18", Guid.NewGuid()));
            Assert.Equal("15000", refund.Available);
            await AuthClient.AssertErrorAsync(
                await PostAdvanceAsync(director, supplier.Id, cash.Id, "1000", Guid.NewGuid()),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);
            await AuthClient.AssertErrorAsync(
                await PostApplicationAsync(director, arranged.AdvanceId, arranged.PurchaseId, "1000", Guid.NewGuid()),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);

            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            Guid Code(string code) => permissions.Single(permission => permission.Code == code).Id;
            var refundRole = await CreateRoleAsync(director, "Refund recorder", [
                Code(PermissionCatalog.RecordSupplierRefundsCode),
                Code(PermissionCatalog.ViewAccountsCode),
                Code(PermissionCatalog.RecordPurchasesCode),
            ]);
            var advanceRole = await CreateRoleAsync(director, "Advance only", [
                Code(PermissionCatalog.RecordSupplierAdvancesCode),
                Code(PermissionCatalog.ViewAccountsCode),
                Code(PermissionCatalog.RecordPurchasesCode),
            ]);
            var applyRole = await CreateRoleAsync(director, "Apply only", [
                Code(PermissionCatalog.ApplySupplierAdvancesCode),
                Code(PermissionCatalog.RecordPurchasesCode),
            ]);
            var viewerRole = await CreateRoleAsync(director, "Accounts only", [
                Code(PermissionCatalog.ViewAccountsCode),
                Code(PermissionCatalog.RecordPurchasesCode),
            ]);
            await CreateUserAsync(director, "refund-recorder", [refundRole]);
            await CreateUserAsync(director, "advance-only", [advanceRole]);
            await CreateUserAsync(director, "apply-only", [applyRole]);
            await CreateUserAsync(director, "account-viewer", [viewerRole]);
            using var recorder = await SignedInAsync("refund-recorder");
            using var advanceOnly = await SignedInAsync("advance-only");
            using var applier = await SignedInAsync("apply-only");
            using var viewer = await SignedInAsync("account-viewer");
            var active = await CreateCompanyAsync(director, "Active mill");
            var activeCash = await CreateAccountAsync(director, "Active cash", "200000");
            var activeBank = await CreateAccountAsync(director, "Active bank", "0", "bank");
            var activeAdvance = await RecordAdvanceAsync(director, active.Id, activeCash.Id, "50000");
            var readable = await recorder.GetAsync(
                $"/api/finance/supplier-advances/{activeAdvance.Id}?applicationPage=1&applicationPageSize=50",
                TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, readable.StatusCode);
            await ReadAsync<RefundBody>(await PostRefundAsync(
                recorder, activeAdvance.Id, activeBank.Id, "10000", "2026-11-18", Guid.NewGuid()));
            await AuthClient.AssertErrorAsync(
                await PostAdvanceAsync(recorder, active.Id, activeCash.Id, "1000", Guid.NewGuid()),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(
                await PostRefundAsync(advanceOnly, activeAdvance.Id, activeBank.Id, "1000", "2026-11-18", Guid.NewGuid()),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(
                await PostRefundAsync(applier, activeAdvance.Id, activeBank.Id, "1000", "2026-11-18", Guid.NewGuid()),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(
                await PostCorrectionAsync(viewer, "void", refund.Id, null, null, null, null, Reason),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(
                await PostCorrectionAsync(recorder, "void", refund.Id, null, null, null, null, Reason),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            Assert.Equal(0, await CountAsync("finance.supplier_refund_corrections"));

            var recordOnlyRole = await CreateRoleAsync(director, "Record permission only", [
                Code(PermissionCatalog.RecordSupplierRefundsCode),
            ]);
            await CreateUserAsync(director, "record-only", [recordOnlyRole]);
            using var recordOnly = await SignedInAsync("record-only");
            await AuthClient.AssertErrorAsync(
                await PostRefundAsync(recordOnly, activeAdvance.Id, activeBank.Id, "1000", "2026-11-18", Guid.NewGuid()),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);

            var hidden = await applier.GetStringAsync(
                $"/api/finance/supplier-advances/{arranged.AdvanceId}?applicationPage=1&applicationPageSize=50",
                TestContext.Current.CancellationToken);
            Assert.DoesNotContain(bank.Id.ToString(), hidden, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(bank.Name, hidden, StringComparison.Ordinal);
            Assert.DoesNotContain(cash.Id.ToString(), hidden, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(cash.Name, hidden, StringComparison.Ordinal);
            Assert.DoesNotContain("\"balance\"", hidden, StringComparison.OrdinalIgnoreCase);
            using var document = JsonDocument.Parse(hidden);
            var line = document.RootElement.GetProperty("refunds")[0];
            Assert.Equal("15000", line.GetProperty("effective").GetString());
            Assert.False(line.TryGetProperty("accountId", out _));
            Assert.False(line.TryGetProperty("accountName", out _));
            Assert.False(line.TryGetProperty("balance", out _));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    private async Task<Arranged> ArrangeAsync(HttpClient client, Guid supplierId, Guid accountId)
    {
        var deposit = await RecordAdvanceAsync(client, supplierId, accountId, "50000");
        var purchase = await CreatePurchaseAsync(client, supplierId, "100000");
        var applied = await ApplyAsync(client, deposit.Id, purchase.Id, "30000");
        await ReleaseAsync(client, applied.Id, "10000");
        return new Arranged(deposit.Id, purchase.Id);
    }

    private async Task<int> CountPurposeAsync(Guid accountId, string purpose, string direction)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Movements.CountAsync(
            movement => movement.AccountId == accountId && movement.Purpose == purpose && movement.Direction == direction,
            TestContext.Current.CancellationToken);
    }

    private async Task<decimal> PurposeAmountAsync(Guid accountId, string purpose, string direction)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Movements
            .Where(movement => movement.AccountId == accountId && movement.Purpose == purpose && movement.Direction == direction)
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
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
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

    private static Task<HttpResponseMessage> PostAdvanceAsync(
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
        string businessOn = "2026-10-10") =>
        await ReadAsync<AdvanceBody>(await PostAdvanceAsync(client, supplierId, accountId, amount, Guid.NewGuid(), businessOn));

    private static Task<HttpResponseMessage> PostApplicationAsync(HttpClient client, Guid advanceId, Guid purchaseId, string amount, Guid key) =>
        AuthClient.PostAsync(client, "/api/finance/supplier-advance-applications", new
        {
            idempotencyKey = key,
            advanceId,
            purchaseId,
            amount,
        });

    private static async Task<ApplicationBody> ApplyAsync(HttpClient client, Guid advanceId, Guid purchaseId, string amount) =>
        await ReadAsync<ApplicationBody>(await PostApplicationAsync(client, advanceId, purchaseId, amount, Guid.NewGuid()));

    private static async Task ReleaseAsync(HttpClient client, Guid applicationId, string amount)
    {
        var response = await AuthClient.PostAsync(client, "/api/finance/supplier-advance-releases", new
        {
            idempotencyKey = Guid.NewGuid(),
            applicationId,
            amount,
            reason = Reason,
            correctionDeclared = true,
        });
        await ReadAsync<ReleaseBody>(response);
    }

    private static Task<HttpResponseMessage> PostRefundAsync(
        HttpClient client,
        Guid advanceId,
        Guid accountId,
        string amount,
        string businessOn,
        Guid key,
        Guid? supplierId = null) =>
        AuthClient.PostAsync(client, "/api/finance/supplier-refunds", new
        {
            idempotencyKey = key,
            advanceId,
            accountId,
            amount,
            businessOn,
            supplierId,
            purchaseId = (Guid?)null,
        });

    private static Task<HttpResponseMessage> PostCorrectionAsync(
        HttpClient client,
        string action,
        Guid? targetRefundId,
        Guid? targetCorrectionId,
        Guid? accountId,
        string? amount,
        string? businessOn,
        string reason) =>
        AuthClient.PostAsync(client, "/api/finance/supplier-refund-corrections", new
        {
            idempotencyKey = Guid.NewGuid(),
            targetRefundId,
            targetCorrectionId,
            action,
            accountId,
            amount,
            businessOn,
            reason,
            correctionDeclared = true,
        });

    private static Task<HttpResponseMessage> PostAdvanceCorrectionAsync(
        HttpClient client,
        string action,
        Guid? targetAdvanceId,
        Guid? targetCorrectionId,
        Guid? accountId,
        string? amount,
        string? businessOn,
        string reason) =>
        AuthClient.PostAsync(client, "/api/finance/supplier-advance-corrections", new
        {
            idempotencyKey = Guid.NewGuid(),
            targetAdvanceId,
            targetCorrectionId,
            action,
            accountId,
            amount,
            businessOn,
            reason,
            correctionDeclared = true,
        });

    private static async Task<PurchaseBody> ReadPurchaseAsync(HttpClient client, Guid purchaseId) =>
        (await client.GetFromJsonAsync<PurchaseBody>($"/api/purchasing/purchases/{purchaseId}", TestContext.Current.CancellationToken))!;

    private static async Task<AccountBody> ReadAccountAsync(HttpClient client, Guid accountId) =>
        (await client.GetFromJsonAsync<AccountBody>($"/api/finance/accounts/{accountId}", TestContext.Current.CancellationToken))!;

    private static async Task<DetailBody> ReadDetailAsync(HttpClient client, Guid advanceId) =>
        (await client.GetFromJsonAsync<DetailBody>(
            $"/api/finance/supplier-advances/{advanceId}?applicationPage=1&applicationPageSize=50",
            TestContext.Current.CancellationToken))!;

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

    private sealed record Arranged(Guid AdvanceId, Guid PurchaseId);

    private sealed record CompanyBody(Guid Id, string Name, int Version);

    private sealed record AccountBody(Guid Id, string Name, string Balance);

    private sealed record PurchaseBody(Guid Id, string AppliedAmount, string RemainingAmount, string ActualCost);

    private sealed record AdvanceBody(Guid Id);

    private sealed record ApplicationBody(Guid Id);

    private sealed record ReleaseBody(Guid Id);

    private sealed record RefundBody(
        Guid Id,
        string Amount,
        string Available,
        string Applied,
        Guid? AccountId,
        string? AccountName);

    private sealed record CorrectionBody(
        Guid Id,
        string Declaration,
        string Available,
        string Applied,
        Guid? AccountId);

    private sealed record AdvanceCorrectionBody(Guid Id, string Available);

    private sealed record DetailBody(string Amount, string Available, string Applied, RefundLine[] Refunds);

    private sealed record RefundLine(Guid Id, string Effective);

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record RoleBody(Guid Id);

    private sealed record Grant(Guid RoleId, Guid PermissionId, DateTimeOffset AssignedAt);
}
