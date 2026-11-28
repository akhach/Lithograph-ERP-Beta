using System.Data;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Lithograph.IntegrationTests;

public sealed partial class WorkTests
{
    private const string CorrectionReason = "The payout was recorded against the wrong account.";

    [Fact]
    public async Task CustomerRefundCorrection_VoidsOrReplacesTheCurrentPayoutWithoutReopeningTheWork()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var arranged = await ArrangeCancelledOrderAsync(director, "150000");
            var decision = await DecideAsync(director, "order", arranged.Order.Id, "50000");
            var cash = await OpenFundedAccountAsync(director, "Desk cash", "80000");
            var payoutKey = Guid.NewGuid();
            var payout = await ReadRefundAsync(await PostRefundAsync(director, decision.DecisionId, cash, "50000", "2026-10-16", payoutKey));

            var undeclared = await PostCorrectionAsync(director, Guid.NewGuid(), "void", payout.RefundId, null, null, null, null, CorrectionReason, declared: false);
            Assert.Equal(
                CorrectionRules.ConfirmationMessage,
                (await AuthClient.AssertErrorAsync(undeclared, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["correctionDeclared"][0]);
            Assert.Equal(0, await CorrectionCountAsync());
            Assert.Equal("30000", await AccountBalanceAsync(director, "Desk cash"));

            var changedDecision = await PostCorrectionAsync(
                director,
                Guid.NewGuid(),
                "void",
                payout.RefundId,
                null,
                null,
                null,
                null,
                CorrectionReason,
                decisionId: decision.DecisionId);
            Assert.Equal(
                CustomerRefundCorrectionRules.DecisionMessage,
                (await AuthClient.AssertErrorAsync(changedDecision, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["decisionId"][0]);
            Assert.Equal(0, await CorrectionCountAsync());

            var voided = await ReadCustomerCorrectionAsync(await PostCorrectionAsync(
                director, Guid.NewGuid(), "void", payout.RefundId, null, null, null, null, CorrectionReason));
            Assert.Equal("void", voided.Action);
            Assert.Equal(CorrectionRules.Declaration, voided.Declaration);
            Assert.Equal("0", voided.PaidAmount);
            Assert.Equal("100000", voided.RemainingAmount);
            Assert.Equal("100000", voided.AuthorizedAmount);
            Assert.Equal(1, await RefundCountAsync());
            Assert.Equal(1, await CorrectionCountAsync());
            Assert.Equal("80000", await AccountBalanceAsync(director, "Desk cash"));
            Assert.Equal("150000", await AccountBalanceAsync(director, "City bank"));
            var cashHistory = await director.GetStringAsync($"/api/finance/accounts/{cash}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.DoesNotContain(CustomerRefundRules.Label, cashHistory, StringComparison.Ordinal);
            Assert.DoesNotContain(ReceiptRules.Label, cashHistory, StringComparison.Ordinal);
            Assert.DoesNotContain("North Press", cashHistory, StringComparison.Ordinal);
            var stored = await ReadStoredAsync(arranged.Order.Id);
            Assert.Equal(100_000m, stored.RefundDue);
            Assert.Equal(100_000m, stored.Commitment);
            Assert.Equal(50_000m, stored.Allocated);
            Assert.Equal(DerivedWorkStatus.Cancelled, (await GetOrderAsync(director, arranged.Order.Id)).DerivedStatus);
            Assert.Equal(SettlementStates.Unavailable, (await GetOrderAsync(director, arranged.Order.Id)).SettlementState);
            var shown = await director.GetFromJsonAsync<DecisionRecord>(
                $"/api/finance/cancellation-decisions/orders/{arranged.Order.Id}",
                TestContext.Current.CancellationToken);
            Assert.Equal("0", shown!.PaidAmount);
            Assert.Equal("100000", shown.RemainingAmount);
            Assert.Equal(AllocationRules.RefundNotPaidMessage, shown.NotPaid);
            var facts = await director.GetFromJsonAsync<RefundFacts>(
                $"/api/finance/customer-refunds/orders/{arranged.Order.Id}",
                TestContext.Current.CancellationToken);
            Assert.Equal("0", facts!.PaidAmount);
            Assert.Equal("100000", facts.RemainingAmount);

            var replay = await ReadRefundAsync(await PostRefundAsync(director, decision.DecisionId, cash, "50000", "2026-10-16", payoutKey));
            Assert.Equal(payout.RefundId, replay.RefundId);
            Assert.Equal("0", replay.PaidAmount);
            Assert.Equal(1, await RefundCountAsync());
            Assert.Equal(1, await CorrectionCountAsync());
            Assert.Equal("80000", await AccountBalanceAsync(director, "Desk cash"));

            await fixture.ResetAsync();
            using var reducedDirector = await DirectorClientAsync();
            arranged = await ArrangeCancelledOrderAsync(reducedDirector, "150000");
            decision = await DecideAsync(reducedDirector, "order", arranged.Order.Id, "50000");
            cash = await OpenFundedAccountAsync(reducedDirector, "Desk cash", "80000");
            payout = await ReadRefundAsync(await PostRefundAsync(reducedDirector, decision.DecisionId, cash, "50000", "2026-10-16", Guid.NewGuid()));
            var reduced = await ReadCustomerCorrectionAsync(await PostCorrectionAsync(
                reducedDirector, Guid.NewGuid(), "replace", payout.RefundId, null, cash, "40000", "2026-10-16", CorrectionReason));
            Assert.Equal("40000", reduced.Amount);
            Assert.Equal("40000", reduced.PaidAmount);
            Assert.Equal("60000", reduced.RemainingAmount);
            Assert.Equal("40000", await AccountBalanceAsync(reducedDirector, "Desk cash"));
            Assert.Equal("150000", await AccountBalanceAsync(reducedDirector, "City bank"));
            Assert.Equal(1, await RefundCountAsync());
            Assert.Equal(1, await CorrectionCountAsync());
            shown = await reducedDirector.GetFromJsonAsync<DecisionRecord>(
                $"/api/finance/cancellation-decisions/orders/{arranged.Order.Id}",
                TestContext.Current.CancellationToken);
            Assert.Equal(string.Empty, shown!.NotPaid);
            Assert.Equal(SettlementStates.Unavailable, (await GetOrderAsync(reducedDirector, arranged.Order.Id)).SettlementState);
            Assert.Equal(100_000m, (await ReadStoredAsync(arranged.Order.Id)).Commitment);

            var secondKey = Guid.NewGuid();
            var stale = await PostCorrectionAsync(reducedDirector, secondKey, "void", payout.RefundId, null, null, null, null, CorrectionReason);
            Assert.Equal(
                CorrectionRules.StaleTargetMessage,
                (await AuthClient.AssertErrorAsync(stale, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed)).Errors!["targetRefundId"][0]);
            Assert.Equal(1, await CorrectionCountAsync());
            Assert.Equal("40000", await AccountBalanceAsync(reducedDirector, "Desk cash"));
            var replacedAgain = await ReadCustomerCorrectionAsync(await PostCorrectionAsync(
                reducedDirector, Guid.NewGuid(), "void", null, reduced.Id, null, null, null, CorrectionReason));
            Assert.Equal("0", replacedAgain.PaidAmount);
            Assert.Equal(2, await CorrectionCountAsync());

            await fixture.ResetAsync();
            using var movedDirector = await DirectorClientAsync();
            arranged = await ArrangeCancelledOrderAsync(movedDirector, "150000");
            decision = await DecideAsync(movedDirector, "order", arranged.Order.Id, "50000");
            cash = await OpenFundedAccountAsync(movedDirector, "Desk cash", "80000");
            payout = await ReadRefundAsync(await PostRefundAsync(movedDirector, decision.DecisionId, cash, "50000", "2026-10-16", Guid.NewGuid()));
            var moved = await ReadCustomerCorrectionAsync(await PostCorrectionAsync(
                movedDirector, Guid.NewGuid(), "replace", payout.RefundId, null, arranged.AccountId, "50000", "2026-10-16", CorrectionReason));
            Assert.Equal("50000", moved.PaidAmount);
            Assert.Equal("50000", moved.RemainingAmount);
            Assert.Equal("80000", await AccountBalanceAsync(movedDirector, "Desk cash"));
            Assert.Equal("100000", await AccountBalanceAsync(movedDirector, "City bank"));
            cashHistory = await movedDirector.GetStringAsync($"/api/finance/accounts/{cash}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
            var bankHistory = await movedDirector.GetStringAsync($"/api/finance/accounts/{arranged.AccountId}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.DoesNotContain(CustomerRefundRules.Label, cashHistory, StringComparison.Ordinal);
            Assert.Equal(1, CountLabel(bankHistory, CustomerRefundRules.Label));
            Assert.DoesNotContain("North Press", bankHistory, StringComparison.Ordinal);
            Assert.DoesNotContain("Poster", bankHistory, StringComparison.Ordinal);
            Assert.Equal(1, CountLabel(bankHistory, ReceiptRules.Label));
            var selectable = await movedDirector.GetFromJsonAsync<CorrectionListBody>(
                $"/api/finance/customer-refund-corrections/orders/{arranged.Order.Id}",
                TestContext.Current.CancellationToken);
            var entry = Assert.Single(selectable!.Entries);
            Assert.Equal(payout.RefundId, entry.RefundId);
            Assert.Equal(moved.Id, entry.TargetCorrectionId);
            Assert.Null(entry.TargetRefundId);
            Assert.False(entry.Voided);
            Assert.Equal(arranged.AccountId, entry.AccountId);
            Assert.Equal("City bank", entry.AccountName);
            Assert.Equal("50000", entry.Amount);
            Assert.Equal("50000", selectable.PaidAmount);
            Assert.Equal("50000", selectable.RemainingAmount);
            var selectableJson = JsonSerializer.Serialize(selectable);
            Assert.DoesNotContain("North Press", selectableJson, StringComparison.Ordinal);
            Assert.DoesNotContain("150000", selectableJson, StringComparison.Ordinal);

            await fixture.ResetAsync();
            using var settledDirector = await DirectorClientAsync();
            arranged = await ArrangeCancelledOrderAsync(settledDirector, "150000");
            decision = await DecideAsync(settledDirector, "order", arranged.Order.Id, "50000");
            cash = await OpenFundedAccountAsync(settledDirector, "Desk cash", "80000");
            await ReadRefundAsync(await PostRefundAsync(settledDirector, decision.DecisionId, cash, "50000", "2026-10-16", Guid.NewGuid()));
            var bankPayout = await ReadRefundAsync(await PostRefundAsync(settledDirector, decision.DecisionId, arranged.AccountId, "50000", "2026-10-16", Guid.NewGuid()));
            Assert.Equal(SettlementStates.Settled, (await GetOrderAsync(settledDirector, arranged.Order.Id)).SettlementState);
            var reopened = await ReadCustomerCorrectionAsync(await PostCorrectionAsync(
                settledDirector, Guid.NewGuid(), "void", bankPayout.RefundId, null, null, null, null, CorrectionReason));
            Assert.Equal("50000", reopened.PaidAmount);
            Assert.Equal("50000", reopened.RemainingAmount);
            Assert.Equal("30000", await AccountBalanceAsync(settledDirector, "Desk cash"));
            Assert.Equal("150000", await AccountBalanceAsync(settledDirector, "City bank"));
            Assert.Equal(2, await RefundCountAsync());
            Assert.Equal(1, await CorrectionCountAsync());
            Assert.Equal(100_000m, (await ReadStoredAsync(arranged.Order.Id)).Commitment);
            Assert.Equal(50_000m, (await ReadStoredAsync(arranged.Order.Id)).Allocated);
            var order = await GetOrderAsync(settledDirector, arranged.Order.Id);
            Assert.Equal(DerivedWorkStatus.Cancelled, order.DerivedStatus);
            Assert.Equal(SettlementStates.Unavailable, order.SettlementState);
            bankHistory = await settledDirector.GetStringAsync($"/api/finance/accounts/{arranged.AccountId}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.DoesNotContain(CustomerRefundRules.Label, bankHistory, StringComparison.Ordinal);
            Assert.Equal(1, CountLabel(bankHistory, ReceiptRules.Label));
        }
        finally
        {
            fixture.Factory.CustomerRefundFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CustomerRefundCorrection_RollsBackRecoversAndRejectsALaterBalanceBreach()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var arranged = await ArrangeCancelledOrderAsync(director, "150000");
            var decision = await DecideAsync(director, "order", arranged.Order.Id, "50000");
            var cash = await OpenFundedAccountAsync(director, "Desk cash", "80000");
            var payout = await ReadRefundAsync(await PostRefundAsync(director, decision.DecisionId, cash, "50000", "2026-10-16", Guid.NewGuid()));

            var faultKey = Guid.NewGuid();
            fixture.Factory.CustomerRefundFault.FailCorrectionBeforeCommit = 1;
            var faulted = await PostCorrectionAsync(director, faultKey, "void", payout.RefundId, null, null, null, null, CorrectionReason);
            await AuthClient.AssertErrorAsync(faulted, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            fixture.Factory.CustomerRefundFault.Clear();
            Assert.Equal(0, await CorrectionCountAsync());
            Assert.Equal(1, await RefundCountAsync());
            Assert.Equal("30000", await AccountBalanceAsync(director, "Desk cash"));
            Assert.Equal("50000", (await director.GetFromJsonAsync<RefundFacts>(
                $"/api/finance/customer-refunds/orders/{arranged.Order.Id}",
                TestContext.Current.CancellationToken))!.PaidAmount);

            var lostKey = Guid.NewGuid();
            fixture.Factory.CustomerRefundFault.FailCorrectionAfterRead = 1;
            var lost = await PostCorrectionAsync(director, lostKey, "void", payout.RefundId, null, null, null, null, CorrectionReason);
            await AuthClient.AssertErrorAsync(lost, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            Assert.Equal(1, await CorrectionCountAsync());
            var recovered = await director.GetFromJsonAsync<CorrectionBody>(
                $"/api/finance/customer-refund-corrections/recoveries/{lostKey}",
                TestContext.Current.CancellationToken);
            var recoveredAgain = await director.GetFromJsonAsync<CorrectionBody>(
                $"/api/finance/customer-refund-corrections/recoveries/{lostKey}",
                TestContext.Current.CancellationToken);
            Assert.Equal(recovered!.Id, recoveredAgain!.Id);
            Assert.Equal(1, await CorrectionCountAsync());
            Assert.Equal("0", recovered.PaidAmount);
            Assert.Equal("80000", await AccountBalanceAsync(director, "Desk cash"));
            var restored = await director.GetStringAsync($"/api/finance/accounts/{cash}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.DoesNotContain(ReceiptRules.Label, restored, StringComparison.Ordinal);
            Assert.DoesNotContain(CustomerRefundRules.Label, restored, StringComparison.Ordinal);

            await fixture.ResetAsync();
            using var laterDirector = await DirectorClientAsync();
            fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 2, 19, 0, 0, TimeSpan.Zero));
            arranged = await ArrangeCancelledOrderAsync(laterDirector, "150000");
            decision = await DecideAsync(laterDirector, "order", arranged.Order.Id, "50000");
            cash = await OpenFundedAccountAsync(laterDirector, "Desk cash", "80000");
            payout = await ReadRefundAsync(await PostRefundAsync(laterDirector, decision.DecisionId, cash, "50000", "2026-10-16", Guid.NewGuid()));
            var later = await OpenAccountAsync(laterDirector, "Later bank", "bank", "80000", "2026-10-01");
            var holding = await OpenAccountAsync(laterDirector, "Holding cash", "cash", "1000", "2026-10-01");
            var transfer = await AuthClient.PostAsync(laterDirector, "/api/finance/transfers", new
            {
                idempotencyKey = Guid.NewGuid(),
                sourceAccountId = later,
                destinationAccountId = holding,
                amount = "60000",
                currency = "AMD",
                businessOn = "2026-11-01",
                note = "Later outgoing.",
                completionDeclared = true,
            });
            Assert.True(transfer.IsSuccessStatusCode, await transfer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            var breach = await PostCorrectionAsync(
                laterDirector, Guid.NewGuid(), "replace", payout.RefundId, null, later, "50000", "2026-10-16", CorrectionReason);
            var breachError = await AuthClient.AssertErrorAsync(breach, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierPaymentRules.BelowZeroMessage, breachError.Errors!["accountId"][0], StringComparison.Ordinal);
            Assert.Equal(0, await CorrectionCountAsync());
            Assert.Equal(1, await RefundCountAsync());
            Assert.Equal("30000", await AccountBalanceAsync(laterDirector, "Desk cash"));
            Assert.Equal("20000", await AccountBalanceAsync(laterDirector, "Later bank"));
            Assert.Equal("50000", (await laterDirector.GetFromJsonAsync<DecisionRecord>(
                $"/api/finance/cancellation-decisions/orders/{arranged.Order.Id}",
                TestContext.Current.CancellationToken))!.PaidAmount);

            var record = await PermissionIdAsync(laterDirector, PermissionCatalog.RecordCustomerRefundsCode);
            var accounts = await PermissionIdAsync(laterDirector, PermissionCatalog.ViewAccountsCode);
            var money = await PermissionIdAsync(laterDirector, PermissionCatalog.ViewCustomerMoneyCode);
            var work = await PermissionIdAsync(laterDirector, PermissionCatalog.ViewWorkCode);
            await CreateUserAsync(laterDirector, "refund-recorder", [await CreateRoleAsync(laterDirector, "Refund recorder", [record, accounts, money, work])]);
            await CreateUserAsync(laterDirector, "account-viewer", [await CreateRoleAsync(laterDirector, "Account viewer", [accounts])]);
            using var recorder = await SignedInAsync("refund-recorder");
            using var viewer = await SignedInAsync("account-viewer");
            var denied = await recorder.GetAsync($"/api/finance/customer-refund-corrections/orders/{arranged.Order.Id}", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            var deniedBody = await denied.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.DoesNotContain("50000", deniedBody, StringComparison.Ordinal);
            Assert.DoesNotContain("100000", deniedBody, StringComparison.Ordinal);
            var deniedPost = await PostCorrectionAsync(recorder, Guid.NewGuid(), "void", payout.RefundId, null, null, null, null, CorrectionReason);
            Assert.Equal(HttpStatusCode.Forbidden, deniedPost.StatusCode);
            Assert.DoesNotContain("50000", await deniedPost.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
            Assert.Equal(0, await CorrectionCountAsync());
            var recorderFacts = await recorder.GetFromJsonAsync<RefundFacts>(
                $"/api/finance/customer-refunds/orders/{arranged.Order.Id}",
                TestContext.Current.CancellationToken);
            Assert.Equal("50000", recorderFacts!.PaidAmount);
            Assert.Equal("50000", recorderFacts.RemainingAmount);
            var viewerHistory = await viewer.GetStringAsync($"/api/finance/accounts/{cash}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains(CustomerRefundRules.Label, viewerHistory, StringComparison.Ordinal);
            Assert.DoesNotContain("North Press", viewerHistory, StringComparison.Ordinal);
            Assert.DoesNotContain("Poster", viewerHistory, StringComparison.Ordinal);
        }
        finally
        {
            fixture.Factory.CustomerRefundFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CustomerRefundCorrection_DatabaseCap_SerializesAReplacementAgainstANewPayout()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var actorId = await DirectorActorIdAsync();
            foreach (var level in new[] { IsolationLevel.ReadCommitted, IsolationLevel.RepeatableRead })
            {
                var arranged = await ArrangeCancelledOrderAsync(director, "150000");
                var decision = await DecideAsync(director, "order", arranged.Order.Id, "50000");
                var cash = await OpenFundedAccountAsync(director, $"Race cash {level}", "80000");
                var payout = await ReadRefundAsync(await PostRefundAsync(director, decision.DecisionId, cash, "50000", "2026-10-16", Guid.NewGuid()));
                var loser = await RaceReplacementAgainstPayoutAsync(level, decision.DecisionId, payout.RefundId, cash, arranged.AccountId, actorId);
                if (level == IsolationLevel.ReadCommitted)
                {
                    Assert.Contains(CustomerRefundRules.ExceedsAuthorizationMessage, loser, StringComparison.Ordinal);
                }
                else
                {
                    Assert.Contains("could not serialize access due to concurrent update", loser, StringComparison.OrdinalIgnoreCase);
                }

                Assert.Equal(1, await RefundCountForAsync(decision.DecisionId));
                Assert.Equal(1, await CorrectionCountForAsync(payout.RefundId));
                Assert.Equal(100_000m, (await ReadStoredAsync(arranged.Order.Id)).Commitment);
                Assert.Equal("0", await BalanceByIdAsync(director, cash));
                Assert.Equal("150000", await BalanceByIdAsync(director, arranged.AccountId));
                var shown = await director.GetFromJsonAsync<DecisionRecord>(
                    $"/api/finance/cancellation-decisions/orders/{arranged.Order.Id}",
                    TestContext.Current.CancellationToken);
                Assert.Equal("80000", shown!.PaidAmount);
                Assert.Equal("20000", shown.RemainingAmount);
                Assert.Equal(DerivedWorkStatus.Cancelled, (await GetOrderAsync(director, arranged.Order.Id)).DerivedStatus);
                Assert.Equal(SettlementStates.Unavailable, (await GetOrderAsync(director, arranged.Order.Id)).SettlementState);
            }
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    private async Task<string> RaceReplacementAgainstPayoutAsync(
        IsolationLevel isolation,
        Guid decisionId,
        Guid refundId,
        Guid cashId,
        Guid bankId,
        Guid actorId)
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
                await InsertRawReplacementAsync(db, refundId, cashId, 50_000m, 80_000m, actorId);
                entered.TrySetResult();
                await release.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
                await transaction.CommitAsync(TestContext.Current.CancellationToken);
            }, TestContext.Current.CancellationToken);

            var started = await Task.WhenAny(entered.Task, leading).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            if (started != entered.Task)
            {
                await leading;
            }

            var trailing = Task.Run(async () =>
            {
                await using var scope = fixture.Factory.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                await using var transaction = await db.Database.BeginTransactionAsync(isolation, TestContext.Current.CancellationToken);
                try
                {
                    await InsertRawPayoutAsync(db, decisionId, bankId, 40_000m, await NextMovementSequenceAsync(db, bankId), actorId);
                    await transaction.CommitAsync(TestContext.Current.CancellationToken);
                    return string.Empty;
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

    private static async Task InsertRawReplacementAsync(
        LithographDbContext db,
        Guid refundId,
        Guid accountId,
        decimal currentAmount,
        decimal replacementAmount,
        Guid actorId)
    {
        var correctionId = Guid.CreateVersion7();
        var recorded = DateTimeOffset.UtcNow;
        var businessOn = new DateOnly(2026, 10, 16);
        var offsetSequence = await NextMovementSequenceAsync(db, accountId);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.customer_refund_corrections (
                id, target_refund_id, action, reason, declaration, actor_user_id, idempotency_key, recorded_at,
                replacement_account_id, replacement_amount, replacement_currency, replacement_business_on)
            VALUES (
                {correctionId}, {refundId}, {"replace"}, {"The payout amount was recorded too low."},
                {CorrectionRules.Declaration}, {actorId}, {Guid.CreateVersion7()}, {recorded},
                {accountId}, {replacementAmount}, {"AMD"}, {businessOn})
            """,
            TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.movements (
                id, account_id, customer_refund_correction_id, direction, purpose, leg_role, amount, currency, business_on, posting_sequence, actor_user_id, recorded_at)
            VALUES (
                {Guid.CreateVersion7()}, {accountId}, {correctionId}, {"in"}, {"customer_refund_correction"}, {"offset"},
                {currentAmount}, {"AMD"}, {businessOn}, {offsetSequence}, {actorId}, {recorded})
            """,
            TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.movements (
                id, account_id, customer_refund_correction_id, direction, purpose, leg_role, amount, currency, business_on, posting_sequence, actor_user_id, recorded_at)
            VALUES (
                {Guid.CreateVersion7()}, {accountId}, {correctionId}, {"out"}, {"customer_refund_correction"}, {"replacement"},
                {replacementAmount}, {"AMD"}, {businessOn}, {offsetSequence + 1}, {actorId}, {recorded})
            """,
            TestContext.Current.CancellationToken);
    }

    private static async Task<int> NextMovementSequenceAsync(LithographDbContext db, Guid accountId)
    {
        var max = await db.Movements
            .Where(movement => movement.AccountId == accountId)
            .MaxAsync(movement => (int?)movement.PostingSequence, TestContext.Current.CancellationToken);
        return (max ?? 0) + 1;
    }

    private async Task<int> CorrectionCountAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.CustomerRefundCorrections.CountAsync(TestContext.Current.CancellationToken);
    }

    private async Task<int> CorrectionCountForAsync(Guid refundId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.CustomerRefundCorrections.CountAsync(
            correction => correction.TargetRefundId == refundId,
            TestContext.Current.CancellationToken);
    }

    private static async Task<Guid> OpenAccountAsync(HttpClient client, string name, string kind, string opening, string openingOn)
    {
        var response = await AuthClient.PostAsync(client, "/api/finance/accounts", new
        {
            idempotencyKey = Guid.NewGuid(),
            name,
            kind,
            currency = "AMD",
            openingAmount = opening,
            openingOn,
            responsibleEmployeeId = (Guid?)null,
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<IdBody>(TestContext.Current.CancellationToken))!.Id;
    }

    private static Task<HttpResponseMessage> PostCorrectionAsync(
        HttpClient client,
        Guid key,
        string action,
        Guid? refundId,
        Guid? correctionId,
        Guid? accountId,
        string? amount,
        string? businessOn,
        string reason,
        bool declared = true,
        Guid? decisionId = null) =>
        AuthClient.PostAsync(client, "/api/finance/customer-refund-corrections", new
        {
            idempotencyKey = key,
            targetRefundId = refundId,
            targetCorrectionId = correctionId,
            action,
            accountId,
            amount,
            businessOn,
            reason,
            correctionDeclared = declared,
            decisionId,
        });

    private static async Task<CorrectionBody> ReadCustomerCorrectionAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<CorrectionBody>(TestContext.Current.CancellationToken))!;
    }

    private static int CountLabel(string json, string label)
    {
        var count = 0;
        var index = 0;
        while ((index = json.IndexOf(label, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += label.Length;
        }

        return count;
    }

    private sealed record CorrectionBody(
        Guid Id,
        string Action,
        Guid? TargetRefundId,
        Guid? TargetCorrectionId,
        Guid RefundId,
        string Reason,
        string Declaration,
        string? Amount,
        string AuthorizedAmount,
        string PaidAmount,
        string RemainingAmount);

    private sealed record CorrectionListBody(
        Guid DecisionId,
        string AuthorizedAmount,
        string PaidAmount,
        string RemainingAmount,
        string Currency,
        CorrectionEntryBody[] Entries);

    private sealed record CorrectionEntryBody(
        Guid RefundId,
        Guid? TargetRefundId,
        Guid? TargetCorrectionId,
        bool Voided,
        Guid? AccountId,
        string? AccountName,
        string? Amount,
        string? BusinessOn);
}
