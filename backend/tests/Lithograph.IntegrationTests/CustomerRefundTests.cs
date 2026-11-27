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
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Lithograph.IntegrationTests;

public sealed partial class WorkTests
{
    [Fact]
    public async Task CustomerRefund_ScenarioF_PaysHalfThenTheRestWithoutReleasingTheCommitment()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var arranged = await ArrangeCancelledOrderAsync(director, "150000");
            var decision = await DecideAsync(director, "order", arranged.Order.Id, "50000");
            var cash = await OpenFundedAccountAsync(director, "Desk cash", "80000");
            await RejectDatabaseOverAuthorizationAsync(decision.DecisionId, arranged.AccountId, cash);

            var backdated = await AuthClient.AssertErrorAsync(
                await PostRefundAsync(director, decision.DecisionId, arranged.AccountId, "50000", "2026-10-12", Guid.NewGuid()),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierPaymentRules.BelowZeroMessage, backdated.Errors!["accountId"][0], StringComparison.Ordinal);
            Assert.Equal(0, await RefundCountAsync());
            Assert.Equal("150000", await AccountBalanceAsync(director, "City bank"));

            var first = await ReadRefundAsync(await PostRefundAsync(director, decision.DecisionId, cash, "50000", "2026-10-16", Guid.NewGuid()));
            Assert.Equal("50000", first.Amount);
            Assert.Equal("100000", first.AuthorizedAmount);
            Assert.Equal("50000", first.PaidAmount);
            Assert.Equal("50000", first.RemainingAmount);
            Assert.Equal(CustomerRefundRules.RecordedMessage, first.Recorded);
            Assert.Equal(cash, first.AccountId);
            Assert.Equal(1, await RefundCountAsync());
            Assert.Equal(1, await RefundMovementCountAsync(cash));
            Assert.Equal(0, await RefundMovementCountAsync(arranged.AccountId));
            Assert.Equal("150000", await AccountBalanceAsync(director, "City bank"));
            Assert.Equal("30000", await AccountBalanceAsync(director, "Desk cash"));
            var stored = await ReadStoredAsync(arranged.Order.Id);
            Assert.Equal(100_000m, stored.RefundDue);
            Assert.Equal(100_000m, stored.Commitment);
            Assert.Equal(50_000m, stored.Allocated);
            Assert.Equal(0m, stored.Remaining);
            Assert.Equal(DerivedWorkStatus.Cancelled, (await GetOrderAsync(director, arranged.Order.Id)).DerivedStatus);
            Assert.Equal(SettlementStates.Unavailable, (await GetOrderAsync(director, arranged.Order.Id)).SettlementState);
            var shown = await director.GetFromJsonAsync<DecisionRecord>(
                $"/api/finance/cancellation-decisions/orders/{arranged.Order.Id}",
                TestContext.Current.CancellationToken);
            Assert.Equal("100000", shown!.RefundDue);
            Assert.Equal("50000", shown.PaidAmount);
            Assert.Equal("50000", shown.RemainingAmount);
            Assert.Equal(string.Empty, shown.NotPaid);
            var receipt = await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{arranged.Receipt.Id}", TestContext.Current.CancellationToken));
            Assert.Equal("50000", receipt.AllocatedAmount);
            Assert.Equal("0", receipt.UnappliedAmount);
            Assert.Equal(ReceiptRules.RefundCommitment, receipt.Effect);

            var history = await director.GetStringAsync(
                $"/api/finance/accounts/{cash}/history?page=1&pageSize=50",
                TestContext.Current.CancellationToken);
            Assert.Contains(CustomerRefundRules.Label, history, StringComparison.Ordinal);
            Assert.Contains("50000", history, StringComparison.Ordinal);
            Assert.DoesNotContain("North Press", history, StringComparison.Ordinal);
            Assert.DoesNotContain("Poster", history, StringComparison.Ordinal);

            var over = await AuthClient.AssertErrorAsync(
                await PostRefundAsync(director, decision.DecisionId, cash, "50001", "2026-10-16", Guid.NewGuid()),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);
            Assert.Equal(CustomerRefundRules.OverRemainingMessage, over.Errors!["amount"][0]);
            Assert.Equal(1, await RefundCountAsync());
            Assert.Equal("30000", await AccountBalanceAsync(director, "Desk cash"));

            var secondKey = Guid.NewGuid();
            var second = await ReadRefundAsync(await PostRefundAsync(director, decision.DecisionId, arranged.AccountId, "50000", "2026-10-16", secondKey));
            Assert.Equal("0", second.RemainingAmount);
            Assert.Equal("100000", second.PaidAmount);
            Assert.Equal("100000", second.AuthorizedAmount);
            var replay = await ReadRefundAsync(await PostRefundAsync(director, decision.DecisionId, arranged.AccountId, "50000", "2026-10-16", secondKey));
            Assert.Equal(second.RefundId, replay.RefundId);
            Assert.Equal(2, await RefundCountAsync());
            Assert.Equal(1, await RefundMovementCountAsync(arranged.AccountId));
            Assert.Equal("100000", await AccountBalanceAsync(director, "City bank"));
            stored = await ReadStoredAsync(arranged.Order.Id);
            Assert.Equal(100_000m, stored.RefundDue);
            Assert.Equal(100_000m, stored.Commitment);
            Assert.Equal(1, stored.PriceVersions);
            var finished = await GetOrderAsync(director, arranged.Order.Id);
            Assert.Equal(DerivedWorkStatus.Cancelled, finished.DerivedStatus);
            Assert.Equal(SettlementStates.Settled, finished.SettlementState);
            var closed = await director.GetFromJsonAsync<DecisionRecord>(
                $"/api/finance/cancellation-decisions/orders/{arranged.Order.Id}",
                TestContext.Current.CancellationToken);
            Assert.Equal("100000", closed!.PaidAmount);
            Assert.Equal("0", closed.RemainingAmount);
            Assert.Equal(string.Empty, closed.NotPaid);
            Assert.DoesNotContain(AllocationRules.RefundNotPaidMessage, JsonSerializer.Serialize(closed), StringComparison.Ordinal);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CustomerRefund_CompetingPayoutsFromDifferentAccounts_LeaveOneWithinTheAuthorization()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInDirectorAsync();
            var arranged = await ArrangeCancelledOrderAsync(director, "150000");
            var decision = await DecideAsync(director, "order", arranged.Order.Id, "50000");
            var cash = await OpenFundedAccountAsync(director, "Desk cash", "80000");
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.CustomerRefundFault.ArmLock(entered, release.Task);
            var first = PostRefundAsync(director, decision.DecisionId, cash, "60000", "2026-10-16", Guid.NewGuid());
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            var competing = PostRefundAsync(second, decision.DecisionId, arranged.AccountId, "50000", "2026-10-16", Guid.NewGuid());
            await Task.Delay(300, TestContext.Current.CancellationToken);
            release.TrySetResult();
            var saved = await ReadRefundAsync(await first);
            var rejected = await AuthClient.AssertErrorAsync(await competing, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(CustomerRefundRules.OverRemainingMessage, rejected.Errors!["amount"][0]);
            Assert.Equal("60000", saved.PaidAmount);
            Assert.Equal("40000", saved.RemainingAmount);
            Assert.Equal(1, await RefundCountAsync());
            Assert.Equal(100_000m, (await ReadStoredAsync(arranged.Order.Id)).Commitment);
            Assert.Equal("150000", await AccountBalanceAsync(director, "City bank"));
            Assert.Equal("20000", await AccountBalanceAsync(director, "Desk cash"));
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.CustomerRefundFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CustomerRefund_RollsBackThenRecoversTheSameKeyOnce()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var arranged = await ArrangeCancelledOrderAsync(director, "150000");
            var decision = await DecideAsync(director, "order", arranged.Order.Id, "50000");
            var key = Guid.NewGuid();
            fixture.Factory.CustomerRefundFault.FailBeforeCommit = 1;
            await AuthClient.AssertErrorAsync(
                await PostRefundAsync(director, decision.DecisionId, arranged.AccountId, "50000", "2026-10-16", key),
                HttpStatusCode.InternalServerError,
                ErrorCodes.InternalError);
            Assert.Equal(0, await RefundCountAsync());
            Assert.Equal("150000", await AccountBalanceAsync(director, "City bank"));
            fixture.Factory.CustomerRefundFault.Clear();

            var paid = await ReadRefundAsync(await PostRefundAsync(director, decision.DecisionId, arranged.AccountId, "50000", "2026-10-16", key));
            var recovered = await director.GetFromJsonAsync<RefundBody>(
                $"/api/finance/customer-refunds/recoveries/{key}",
                TestContext.Current.CancellationToken);
            var replay = await ReadRefundAsync(await PostRefundAsync(director, decision.DecisionId, arranged.AccountId, "50000", "2026-10-16", key));
            Assert.Equal(paid.RefundId, recovered!.RefundId);
            Assert.Equal(paid.RefundId, replay.RefundId);
            Assert.Equal("50000", recovered.RemainingAmount);
            Assert.Equal(1, await RefundCountAsync());
            Assert.Equal(1, await RefundMovementCountAsync(arranged.AccountId));
            var changed = await AuthClient.AssertErrorAsync(
                await PostRefundAsync(director, decision.DecisionId, arranged.AccountId, "40000", "2026-10-16", key),
                HttpStatusCode.UnprocessableEntity,
                ErrorCodes.IdempotencyKeyReused);
            Assert.Equal(1, await RefundCountAsync());
            Assert.NotNull(changed);
        }
        finally
        {
            fixture.Factory.CustomerRefundFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CustomerRefund_RejectsZeroAuthorizationAChildAndOtherPermissions()
    {
        var removed = new List<RefundGrant>();
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var exact = await ArrangeCancelledOrderAsync(director, "150000");
            var none = await DecideAsync(director, "order", exact.Order.Id, "150000");
            var zero = await AuthClient.AssertErrorAsync(
                await PostRefundAsync(director, none.DecisionId, exact.AccountId, "1", "2026-10-16", Guid.NewGuid()),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);
            Assert.Equal(AllocationRules.NoRefundAuthorizedMessage, zero.Errors!["decisionId"][0]);
            Assert.Equal(0, await RefundCountAsync());
            var zeroRead = await director.GetFromJsonAsync<DecisionRecord>(
                $"/api/finance/cancellation-decisions/orders/{exact.Order.Id}",
                TestContext.Current.CancellationToken);
            Assert.Equal(AllocationRules.NoRefundAuthorizedMessage, zeroRead!.NotPaid);
            Assert.Equal("0", zeroRead.RefundDue);

            var paid = await ArrangeCancelledOrderAsync(director, "150000");
            var decision = await DecideAsync(director, "order", paid.Order.Id, "50000");
            var project = await CreateProjectAsync(director, paid.CompanyId, "Spring catalog", null, null);
            var child = await CreateOrderAsync(director, ProjectOrder(project.Id, paid.OrderTypeId, "Cover"));
            await AgreeProjectAsync(director, project.Id, 0, project.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            await CancelOrderAsync(director, child.Id, child.Version, "The cover stopped.");
            var childFacts = await director.GetAsync($"/api/finance/customer-refunds/orders/{child.Id}", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.BadRequest, childFacts.StatusCode);
            var childBody = await childFacts.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Contains(AllocationRules.ChildMessage, childBody, StringComparison.Ordinal);
            Assert.DoesNotContain("150000", childBody, StringComparison.Ordinal);
            Assert.DoesNotContain("100000", childBody, StringComparison.Ordinal);
            var missing = await AuthClient.AssertErrorAsync(
                await PostRefundAsync(director, child.Id, paid.AccountId, "50000", "2026-10-16", Guid.NewGuid()),
                HttpStatusCode.NotFound,
                ErrorCodes.NotFound);
            Assert.DoesNotContain("150000", missing.Message, StringComparison.Ordinal);
            Assert.Equal(0, await RefundCountAsync());

            var record = await PermissionIdAsync(director, PermissionCatalog.RecordCustomerRefundsCode);
            var accounts = await PermissionIdAsync(director, PermissionCatalog.ViewAccountsCode);
            var money = await PermissionIdAsync(director, PermissionCatalog.ViewCustomerMoneyCode);
            var work = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
            var receipts = await PermissionIdAsync(director, PermissionCatalog.RecordCustomerReceiptsCode);
            await CreateUserAsync(director, "refund-recorder", [await CreateRoleAsync(director, "Refund recorder", [record, accounts, money, work])]);
            await CreateUserAsync(director, "receipt-recorder", [await CreateRoleAsync(director, "Receipt recorder", [receipts, accounts, money, work])]);
            using var recorder = await SignedInAsync("refund-recorder");
            using var receiptRecorder = await SignedInAsync("receipt-recorder");
            var facts = await recorder.GetFromJsonAsync<RefundFacts>(
                $"/api/finance/customer-refunds/orders/{paid.Order.Id}",
                TestContext.Current.CancellationToken);
            Assert.Equal(decision.DecisionId, facts!.DecisionId);
            Assert.Equal("100000", facts.AuthorizedAmount);
            Assert.Equal("0", facts.PaidAmount);
            Assert.Equal("100000", facts.RemainingAmount);
            var factsJson = JsonSerializer.Serialize(facts);
            Assert.DoesNotContain("150000", factsJson, StringComparison.Ordinal);
            Assert.DoesNotContain("50000", factsJson, StringComparison.Ordinal);
            Assert.DoesNotContain("North Press", factsJson, StringComparison.Ordinal);
            var hidden = await recorder.GetAsync($"/api/finance/cancellation-decisions/orders/{paid.Order.Id}", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, hidden.StatusCode);
            var hiddenBody = await hidden.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.DoesNotContain("150000", hiddenBody, StringComparison.Ordinal);
            Assert.DoesNotContain("50000", hiddenBody, StringComparison.Ordinal);
            Assert.DoesNotContain("North Press", hiddenBody, StringComparison.Ordinal);
            var recorded = await ReadRefundAsync(await PostRefundAsync(recorder, decision.DecisionId, paid.AccountId, "50000", "2026-10-16", Guid.NewGuid()));
            Assert.Equal("50000", recorded.RemainingAmount);
            var blocked = await receiptRecorder.PostAsJsonAsync("/api/finance/customer-refunds", new
            {
                idempotencyKey = Guid.NewGuid(),
                decisionId = decision.DecisionId,
                accountId = paid.AccountId,
                amount = "50000",
                businessOn = "2026-10-16",
            }, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
            var blockedBody = await blocked.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.DoesNotContain("100000", blockedBody, StringComparison.Ordinal);
            Assert.DoesNotContain("North Press", blockedBody, StringComparison.Ordinal);
            Assert.Equal(1, await RefundCountAsync());

            removed = await RemoveCustomerRefundGrantAsync();
            await AuthClient.AssertErrorAsync(
                await PostRefundAsync(director, decision.DecisionId, paid.AccountId, "50000", "2026-10-16", Guid.NewGuid()),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            Assert.Equal(1, await RefundCountAsync());
        }
        finally
        {
            if (removed.Count > 0)
            {
                await RestoreCustomerRefundGrantAsync(removed);
            }

            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CustomerRefund_DatabaseCap_SerializesIndependentTransactions()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            foreach (var level in new[] { IsolationLevel.ReadCommitted, IsolationLevel.RepeatableRead })
            {
                var raced = await ArrangeCancelledOrderAsync(director, "150000");
                var racedDecision = await DecideAsync(director, "order", raced.Order.Id, "50000");
                var racedCash = await OpenFundedAccountAsync(director, $"Race cash {level}", "80000");
                var actorId = await DirectorActorIdAsync();
                var loser = await RacePayoutsAsync(level, racedDecision.DecisionId, racedCash, raced.AccountId, actorId);
                if (level == IsolationLevel.ReadCommitted)
                {
                    Assert.Contains(CustomerRefundRules.ExceedsAuthorizationMessage, loser, StringComparison.Ordinal);
                }
                else
                {
                    Assert.Contains("could not serialize access due to concurrent update", loser, StringComparison.OrdinalIgnoreCase);
                }

                Assert.Equal(1, await RefundCountForAsync(racedDecision.DecisionId));
                Assert.Equal(1, await RefundMovementCountAsync(racedCash));
                Assert.Equal(0, await RefundMovementCountAsync(raced.AccountId));
                Assert.Equal(100_000m, (await ReadStoredAsync(raced.Order.Id)).Commitment);
                Assert.Equal(100_000m, (await ReadStoredAsync(raced.Order.Id)).RefundDue);
                Assert.Equal("20000", await BalanceByIdAsync(director, racedCash));
                Assert.Equal("150000", await BalanceByIdAsync(director, raced.AccountId));
                var racedShown = await director.GetFromJsonAsync<DecisionRecord>(
                    $"/api/finance/cancellation-decisions/orders/{raced.Order.Id}",
                    TestContext.Current.CancellationToken);
                Assert.Equal("60000", racedShown!.PaidAmount);
                Assert.Equal("40000", racedShown.RemainingAmount);

                var finished = await ArrangeCancelledOrderAsync(director, "150000");
                var finishedDecision = await DecideAsync(director, "order", finished.Order.Id, "50000");
                var finishedCash = await OpenFundedAccountAsync(director, $"Finish cash {level}", "80000");
                await CommitRawPayoutAsync(level, finishedDecision.DecisionId, finishedCash, 50_000m, 1, actorId);
                await CommitRawPayoutAsync(level, finishedDecision.DecisionId, finished.AccountId, 50_000m, 2, actorId);
                Assert.Equal(2, await RefundCountForAsync(finishedDecision.DecisionId));
                Assert.Equal(1, await RefundMovementCountAsync(finishedCash));
                Assert.Equal(1, await RefundMovementCountAsync(finished.AccountId));
                Assert.Equal(100_000m, (await ReadStoredAsync(finished.Order.Id)).Commitment);
                Assert.Equal("30000", await BalanceByIdAsync(director, finishedCash));
                Assert.Equal("100000", await BalanceByIdAsync(director, finished.AccountId));
                var finishedShown = await director.GetFromJsonAsync<DecisionRecord>(
                    $"/api/finance/cancellation-decisions/orders/{finished.Order.Id}",
                    TestContext.Current.CancellationToken);
                Assert.Equal("100000", finishedShown!.PaidAmount);
                Assert.Equal("0", finishedShown.RemainingAmount);
                Assert.Equal(DerivedWorkStatus.Cancelled, (await GetOrderAsync(director, finished.Order.Id)).DerivedStatus);
            }
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    private async Task<string> RacePayoutsAsync(IsolationLevel isolation, Guid decisionId, Guid cashId, Guid bankId, Guid actorId)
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
                await InsertRawPayoutAsync(db, decisionId, cashId, 60_000m, 1, actorId);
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
                    await InsertRawPayoutAsync(db, decisionId, bankId, 50_000m, 2, actorId);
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

    private async Task CommitRawPayoutAsync(IsolationLevel isolation, Guid decisionId, Guid accountId, decimal amount, int sequence, Guid actorId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(isolation, TestContext.Current.CancellationToken);
        await InsertRawPayoutAsync(db, decisionId, accountId, amount, sequence, actorId);
        await transaction.CommitAsync(TestContext.Current.CancellationToken);
    }

    private static async Task InsertRawPayoutAsync(LithographDbContext db, Guid decisionId, Guid accountId, decimal amount, int sequence, Guid actorId)
    {
        var refundId = Guid.CreateVersion7();
        var recorded = DateTimeOffset.UtcNow;
        var businessOn = new DateOnly(2026, 10, 16);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.customer_refunds (
                id, decision_id, account_id, amount, currency, business_on, actor_user_id, idempotency_key, recorded_at)
            VALUES (
                {refundId}, {decisionId}, {accountId}, {amount}, {"AMD"}, {businessOn}, {actorId}, {Guid.CreateVersion7()}, {recorded})
            """,
            TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.movements (
                id, account_id, customer_refund_id, direction, purpose, amount, currency, business_on, posting_sequence, actor_user_id, recorded_at)
            VALUES (
                {Guid.CreateVersion7()}, {accountId}, {refundId}, {"out"}, {"customer_refund"}, {amount}, {"AMD"}, {businessOn}, {sequence}, {actorId}, {recorded})
            """,
            TestContext.Current.CancellationToken);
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

    private static async Task SafeRollbackAsync(IDbContextTransaction transaction)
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

    private async Task<Guid> DirectorActorIdAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Users.Where(user => user.Username == "director").Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
    }

    private async Task<int> RefundCountForAsync(Guid decisionId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.CustomerRefunds.CountAsync(refund => refund.DecisionId == decisionId, TestContext.Current.CancellationToken);
    }

    private static async Task<string> BalanceByIdAsync(HttpClient client, Guid accountId)
    {
        using var document = JsonDocument.Parse(await client.GetStringAsync("/api/finance/accounts?page=1&pageSize=50", TestContext.Current.CancellationToken));
        foreach (var account in document.RootElement.GetProperty("accounts").EnumerateArray())
        {
            if (account.GetProperty("id").GetGuid() == accountId)
            {
                return account.GetProperty("balance").GetString()!;
            }
        }

        throw new InvalidOperationException("The account was not listed.");
    }

    private static Task<HttpResponseMessage> PostRefundAsync(
        HttpClient client,
        Guid decisionId,
        Guid accountId,
        string amount,
        string businessOn,
        Guid key) =>
        AuthClient.PostAsync(client, "/api/finance/customer-refunds", new
        {
            idempotencyKey = key,
            decisionId,
            accountId,
            amount,
            businessOn,
        });

    private static async Task<RefundBody> ReadRefundAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<RefundBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<Guid> OpenFundedAccountAsync(HttpClient client, string name, string opening)
    {
        var response = await AuthClient.PostAsync(client, "/api/finance/accounts", new
        {
            idempotencyKey = Guid.NewGuid(),
            name,
            kind = "cash",
            currency = "AMD",
            openingAmount = opening,
            openingOn = "2026-10-10",
            responsibleEmployeeId = (Guid?)null,
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<IdBody>(TestContext.Current.CancellationToken))!.Id;
    }

    private async Task RejectDatabaseOverAuthorizationAsync(Guid decisionId, Guid bankId, Guid cashId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.customer_refunds (
                id, decision_id, account_id, amount, currency, business_on, actor_user_id, idempotency_key, recorded_at)
            VALUES (
                {Guid.CreateVersion7()}, {decisionId}, {bankId}, {60000m}, {"AMD"}, {new DateOnly(2026, 10, 16)}, {Guid.CreateVersion7()}, {Guid.CreateVersion7()}, {DateTimeOffset.UnixEpoch})
            """,
            TestContext.Current.CancellationToken);
        var failure = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.customer_refunds (
                id, decision_id, account_id, amount, currency, business_on, actor_user_id, idempotency_key, recorded_at)
            VALUES (
                {Guid.CreateVersion7()}, {decisionId}, {cashId}, {50000m}, {"AMD"}, {new DateOnly(2026, 10, 16)}, {Guid.CreateVersion7()}, {Guid.CreateVersion7()}, {DateTimeOffset.UnixEpoch})
            """,
            TestContext.Current.CancellationToken));
        Assert.Contains(CustomerRefundRules.ExceedsAuthorizationMessage, failure.MessageText, StringComparison.OrdinalIgnoreCase);
        await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, await RefundCountAsync());
    }

    private async Task<int> RefundCountAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.CustomerRefunds.CountAsync(TestContext.Current.CancellationToken);
    }

    private async Task<int> RefundMovementCountAsync(Guid accountId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Movements.CountAsync(
            movement => movement.AccountId == accountId && movement.Purpose == CustomerRefundRules.Purpose && movement.Direction == AccountMovementDirection.Out,
            TestContext.Current.CancellationToken);
    }

    private async Task<List<RefundGrant>> RemoveCustomerRefundGrantAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
        }

        var copies = new List<RefundGrant>();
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
        parameter.Value = PermissionCatalog.RecordCustomerRefundsCode;
        command.Parameters.Add(parameter);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            copies.Add(new RefundGrant(reader.GetGuid(0), reader.GetGuid(1), reader.GetFieldValue<DateTimeOffset>(2)));
        }

        return copies;
    }

    private async Task RestoreCustomerRefundGrantAsync(IReadOnlyList<RefundGrant> grants)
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
            command.Parameters.Add(role);
            var permission = command.CreateParameter();
            permission.ParameterName = "permission";
            permission.Value = grant.PermissionId;
            command.Parameters.Add(permission);
            var assigned = command.CreateParameter();
            assigned.ParameterName = "assigned";
            assigned.Value = grant.AssignedAt;
            command.Parameters.Add(assigned);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
    }

    private sealed record RefundGrant(Guid RoleId, Guid PermissionId, DateTimeOffset AssignedAt);

    private sealed record RefundBody(
        Guid RefundId,
        Guid DecisionId,
        Guid AccountId,
        string Amount,
        string AuthorizedAmount,
        string PaidAmount,
        string RemainingAmount,
        string Recorded);

    private sealed record RefundFacts(
        Guid DecisionId,
        string AuthorizedAmount,
        string PaidAmount,
        string RemainingAmount);
}
