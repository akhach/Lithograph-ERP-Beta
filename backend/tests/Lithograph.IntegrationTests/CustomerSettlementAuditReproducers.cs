using System.Data;
using System.Net;
using Lithograph.Application.Errors;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

/// <summary>
/// Regressions for docs/reviews/customer-settlement-implementation-review.md.
/// The cancelled-order replacement stays a blocked business question (G2). Its success means neither choice was committed.
/// </summary>
public sealed partial class WorkTests
{
    [Fact]
    [Trait("Category", "BlockedBusinessQuestion")]
    public async Task BlockedBusinessQuestion_ReplacingAReceiptAllocatedToACancelledOrder_CommitsNeitherChoice()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var bank = await OpenAccountAsync(director, "Main bank", "bank");
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Paid then stopped"));
            var priced = await AgreeAsync(director, order.Id, 0, order.Version, 10_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var receipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "10000", obligation, "10000", Guid.NewGuid()));
            await CancelOrderAsync(director, order.Id, priced.Version, "The client stopped this order.");

            var corrected = await PostCorrectionAsync(director, receipt.Id, "replace", bank, "company", company.Id, "10000", AllocationDay, null, "Wrong account", Guid.NewGuid(), false);

            Assert.NotEqual(HttpStatusCode.OK, corrected.StatusCode);
            Assert.NotEqual(HttpStatusCode.Created, corrected.StatusCode);
            Assert.Equal(0, await FinanceCountAsync("finance.receipt_corrections"));
            Assert.Equal(10_000m, await AllocatedNetAsync(obligation));
            Assert.Equal("10000", await AccountBalanceAsync(director, "Desk cash"));
            Assert.Equal("0", await AccountBalanceAsync(director, "Main bank"));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task AllocationQueuedBehindACancellation_RejectsThePendingReceivable()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Racing cancellation"));
            var priced = await AgreeAsync(director, order.Id, 0, order.Version, 10_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var receipt = await ReadReceiptAsync(await PostReceiptAsync(director, cash, "company", company.Id, "10000", "Waiting"));
            var gate = FinanceAdvisoryLocks.Receivable(order.Id);

            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            await using var holder = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock({gate.Key1}, {gate.Key2})",
                TestContext.Current.CancellationToken);

            var cancel = PostReasonAsync(director, $"/api/work/orders/{order.Id}/cancel", "The client stopped this order.", priced.Version);
            await WaitForAdvisoryWaitersAsync(1);
            var allocate = PostAllocateAsync(director, receipt.Id, "allocate", obligation, "10000", Guid.NewGuid());
            await WaitForAdvisoryWaitersAsync(2);
            await holder.RollbackAsync(TestContext.Current.CancellationToken);

            var cancelled = await cancel;
            var rejected = await AuthClient.AssertErrorAsync(await allocate, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

            Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
            Assert.Contains(AllocationRules.PendingMessage, rejected.Errors!.Values.SelectMany(messages => messages));
            Assert.Equal(0m, await AllocatedNetAsync(obligation));
            Assert.Equal("10000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{receipt.Id}", TestContext.Current.CancellationToken))).UnappliedAmount);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task ReceiptWithInitialAllocationQueuedBehindACancellation_RejectsThePendingReceivable()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Initial allocation race"));
            var priced = await AgreeAsync(director, order.Id, 0, order.Version, 10_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var receiptsBefore = await FinanceCountAsync("finance.receipts");
            var gate = FinanceAdvisoryLocks.Receivable(order.Id);

            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            await using var holder = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock({gate.Key1}, {gate.Key2})",
                TestContext.Current.CancellationToken);

            var cancel = PostReasonAsync(director, $"/api/work/orders/{order.Id}/cancel", "The client stopped this order.", priced.Version);
            await WaitForAdvisoryWaitersAsync(1);
            var create = PostAllocatedReceiptAsync(director, cash, company.Id, "10000", obligation, "10000", Guid.NewGuid());
            await WaitForAdvisoryWaitersAsync(2);
            await holder.RollbackAsync(TestContext.Current.CancellationToken);

            var cancelled = await cancel;
            var rejected = await AuthClient.AssertErrorAsync(await create, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

            Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
            Assert.Contains(AllocationRules.PendingMessage, rejected.Errors!.Values.SelectMany(messages => messages));
            Assert.Equal(receiptsBefore, await FinanceCountAsync("finance.receipts"));
            Assert.Equal(0, await FinanceCountAsync("finance.receipt_allocations"));
            Assert.Equal(0m, await AllocatedNetAsync(obligation));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task RepeatableReadWriter_CannotOverAllocate()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Narrow receivable"));
            await AgreeAsync(director, order.Id, 0, order.Version, 100m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var first = await ReadReceiptAsync(await PostReceiptAsync(director, cash, "company", company.Id, "100", "First"));
            var second = await ReadReceiptAsync(await PostReceiptAsync(director, cash, "company", company.Id, "100", "Second"));

            await using var lateScope = fixture.Factory.Services.CreateAsyncScope();
            var late = lateScope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var actorId = await late.Users.AsNoTracking()
                .Where(user => user.Username == "director")
                .Select(user => user.Id)
                .SingleAsync(TestContext.Current.CancellationToken);
            await using var lateTransaction = await late.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, TestContext.Current.CancellationToken);
            await late.Database.ExecuteSqlRawAsync("SELECT count(*) FROM finance.receipt_allocations", TestContext.Current.CancellationToken);

            await using (var earlyScope = fixture.Factory.Services.CreateAsyncScope())
            {
                var early = earlyScope.ServiceProvider.GetRequiredService<LithographDbContext>();
                await using var earlyTransaction = await early.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, TestContext.Current.CancellationToken);
                await InsertAllocationAsync(early, first.Id, obligation, actorId, 100m);
                await earlyTransaction.CommitAsync(TestContext.Current.CancellationToken);
            }

            Exception? rejected = null;
            try
            {
                await InsertAllocationAsync(late, second.Id, obligation, actorId, 100m);
                await lateTransaction.CommitAsync(TestContext.Current.CancellationToken);
            }
            catch (Exception exception)
            {
                rejected = exception;
            }

            Assert.NotNull(rejected);
            var text = ExceptionText(rejected);
            Assert.True(
                text.Contains("exceed", StringComparison.Ordinal) || text.Contains("could not serialize access", StringComparison.Ordinal),
                text);
            Assert.Equal(100m, await AllocatedNetAsync(obligation));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task RepeatableReadAdjustment_CannotFallBelowACommittedAllocation()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Adjustment race"));
            await AgreeAsync(director, order.Id, 0, order.Version, 200m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var first = await ReadReceiptAsync(await PostReceiptAsync(director, cash, "company", company.Id, "100", "First"));
            var second = await ReadReceiptAsync(await PostReceiptAsync(director, cash, "company", company.Id, "100", "Second"));

            await using var lateScope = fixture.Factory.Services.CreateAsyncScope();
            var late = lateScope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var actorId = await late.Users.AsNoTracking()
                .Where(user => user.Username == "director")
                .Select(user => user.Id)
                .SingleAsync(TestContext.Current.CancellationToken);
            await InsertAllocationAsync(late, first.Id, obligation, actorId, 100m);
            await using var lateTransaction = await late.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, TestContext.Current.CancellationToken);
            await late.Database.ExecuteSqlRawAsync("SELECT COALESCE(SUM(delta), 0) FROM finance.obligation_adjustments", TestContext.Current.CancellationToken);

            await using (var earlyScope = fixture.Factory.Services.CreateAsyncScope())
            {
                var early = earlyScope.ServiceProvider.GetRequiredService<LithographDbContext>();
                await using var earlyTransaction = await early.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, TestContext.Current.CancellationToken);
                await InsertAllocationAsync(early, second.Id, obligation, actorId, 100m);
                await earlyTransaction.CommitAsync(TestContext.Current.CancellationToken);
            }

            Exception? rejected = null;
            try
            {
                await late.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO finance.obligation_adjustments
                        (id, obligation_id, delta, reason, actor_user_id, adjusted_at, idempotency_key)
                    VALUES
                        ({Guid.NewGuid()}, {obligation}, {-100m}, {"Lower than the allocation"}, {actorId}, {DateTimeOffset.UtcNow}, {Guid.NewGuid()})
                    """,
                    TestContext.Current.CancellationToken);
                await lateTransaction.CommitAsync(TestContext.Current.CancellationToken);
            }
            catch (Exception exception)
            {
                rejected = exception;
            }

            Assert.NotNull(rejected);
            var text = ExceptionText(rejected);
            Assert.True(
                text.Contains("below", StringComparison.OrdinalIgnoreCase) || text.Contains("could not serialize access", StringComparison.Ordinal),
                text);
            Assert.Equal(200m, await AllocatedNetAsync(obligation));
            Assert.Equal(200m, await ObligationTotalAsync(obligation));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task AllocationPair_CannotGoNegativeToHideAnotherAllocation()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var firstOrder = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "First job"));
            var secondOrder = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Second job"));
            await AgreeAsync(director, firstOrder.Id, 0, firstOrder.Version, 200m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            await AgreeAsync(director, secondOrder.Id, 0, secondOrder.Version, 200m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var firstObligation = await ObligationIdAsync(director, $"/api/work/orders/{firstOrder.Id}");
            var secondObligation = await ObligationIdAsync(director, $"/api/work/orders/{secondOrder.Id}");
            var receiptA = await ReadReceiptAsync(await PostReceiptAsync(director, cash, "company", company.Id, "200", "A"));
            var receiptB = await ReadReceiptAsync(await PostReceiptAsync(director, cash, "company", company.Id, "200", "B"));

            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var actorId = await db.Users.AsNoTracking()
                .Where(user => user.Username == "director")
                .Select(user => user.Id)
                .SingleAsync(TestContext.Current.CancellationToken);
            await InsertAllocationAsync(db, receiptA.Id, firstObligation, actorId, 100m);
            await InsertAllocationAsync(db, receiptB.Id, firstObligation, actorId, 100m);

            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, TestContext.Current.CancellationToken);
            Exception? rejected = null;
            try
            {
                await InsertAllocationAsync(db, receiptA.Id, firstObligation, actorId, -150m, "release");
                await InsertAllocationAsync(db, receiptA.Id, secondObligation, actorId, 150m);
                await transaction.CommitAsync(TestContext.Current.CancellationToken);
            }
            catch (Exception exception)
            {
                rejected = exception;
            }

            Assert.NotNull(rejected);
            Assert.Contains("one receivable", ExceptionText(rejected), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(200m, await AllocatedNetAsync(firstObligation));
            Assert.Equal(0m, await AllocatedNetAsync(secondObligation));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task ReceiptCorrection_CannotCommitWhileAllocationsRemain()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Still allocated"));
            await AgreeAsync(director, order.Id, 0, order.Version, 10_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var receipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "10000", obligation, "10000", Guid.NewGuid()));

            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var actorId = await db.Users.AsNoTracking()
                .Where(user => user.Username == "director")
                .Select(user => user.Id)
                .SingleAsync(TestContext.Current.CancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, TestContext.Current.CancellationToken);
            Exception? rejected = null;
            try
            {
                await InsertVoidAsync(db, receipt.Id, cash, actorId, 10_000m, new DateOnly(2026, 10, 16));
                await transaction.CommitAsync(TestContext.Current.CancellationToken);
            }
            catch (Exception exception)
            {
                rejected = exception;
            }

            Assert.NotNull(rejected);
            Assert.Contains("cannot leave an allocation", ExceptionText(rejected), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await FinanceCountAsync("finance.receipt_corrections"));
            Assert.Equal(10_000m, await AllocatedNetAsync(obligation));
            Assert.Equal("10000", await AccountBalanceAsync(director, "Desk cash"));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task ReceiptCorrection_CommitsWhenTheSameTransactionReleasesAllocations()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Released with the void"));
            await AgreeAsync(director, order.Id, 0, order.Version, 10_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var receipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "10000", obligation, "10000", Guid.NewGuid()));

            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var actorId = await db.Users.AsNoTracking()
                .Where(user => user.Username == "director")
                .Select(user => user.Id)
                .SingleAsync(TestContext.Current.CancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, TestContext.Current.CancellationToken);
            await InsertAllocationAsync(db, receipt.Id, obligation, actorId, -10_000m, "release");
            await InsertVoidAsync(db, receipt.Id, cash, actorId, 10_000m, new DateOnly(2026, 10, 16));
            await transaction.CommitAsync(TestContext.Current.CancellationToken);

            Assert.Equal(1, await FinanceCountAsync("finance.receipt_corrections"));
            Assert.Equal(0m, await AllocatedNetAsync(obligation));
            Assert.Equal("0", await AccountBalanceAsync(director, "Desk cash"));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task ReceiptCorrection_WarnsWhenWorkIsFinishedBeforeTheFinancialLocks()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInDirectorAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Finished during correction"));
            var priced = await AgreeAsync(director, order.Id, 0, order.Version, 10_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var receipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "10000", obligation, "10000", Guid.NewGuid()));
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.ReceiptFault.ArmBeforeFinancialLocks(entered, release.Task);

            var correcting = PostCorrectionAsync(director, receipt.Id, "void", null, null, null, null, null, null, "Wrong drawer", Guid.NewGuid(), false);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            var finished = await FinishOrderAsync(second, order.Id, priced.Version, "The print is done.");
            Assert.NotNull(finished.WorkFinishedAt);
            release.TrySetResult();

            var rejected = await AuthClient.AssertErrorAsync(await correcting, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(AllocationRules.OutstandingMessage, rejected.Errors!.Values.SelectMany(messages => messages));
            Assert.Equal(0, await FinanceCountAsync("finance.receipt_corrections"));
            Assert.Equal(10_000m, await AllocatedNetAsync(obligation));

            var accepted = await ReadCorrectionAsync(await PostCorrectionAsync(
                director, receipt.Id, "void", null, null, null, null, null, null, "Wrong drawer", Guid.NewGuid(), true));
            Assert.NotEqual(Guid.Empty, accepted.Id);
            Assert.Equal(1, await FinanceCountAsync("finance.receipt_corrections"));
            Assert.Equal(0m, await AllocatedNetAsync(obligation));
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.ReceiptFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    private static Task InsertAllocationAsync(
        LithographDbContext db,
        Guid receiptId,
        Guid obligationId,
        Guid actorId,
        decimal delta,
        string kind = "allocate") =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.receipt_allocations
                (id, receipt_id, obligation_id, kind, delta, actor_user_id, idempotency_key, recorded_at)
            VALUES
                ({Guid.NewGuid()}, {receiptId}, {obligationId}, {kind}, {delta}, {actorId}, {Guid.NewGuid()}, {DateTimeOffset.UtcNow})
            """,
            TestContext.Current.CancellationToken);

    private static async Task InsertVoidAsync(
        LithographDbContext db,
        Guid receiptId,
        Guid accountId,
        Guid actorId,
        decimal amount,
        DateOnly businessOn)
    {
        var correctionId = Guid.NewGuid();
        var sequence = await db.Movements.Where(movement => movement.AccountId == accountId)
            .MaxAsync(movement => (int?)movement.PostingSequence, TestContext.Current.CancellationToken) ?? 0;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.receipt_corrections
                (id, target_receipt_id, action, reason, declaration, actor_user_id, idempotency_key, recorded_at)
            VALUES
                ({correctionId}, {receiptId}, {"void"}, {"Wrong drawer"}, {CorrectionRules.Declaration}, {actorId}, {Guid.NewGuid()}, {DateTimeOffset.UtcNow})
            """,
            TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.movements
                (id, account_id, receipt_correction_id, direction, purpose, leg_role, amount, currency, business_on, posting_sequence, actor_user_id, recorded_at)
            VALUES
                ({Guid.NewGuid()}, {accountId}, {correctionId}, {"out"}, {"receipt_correction"}, {"offset"}, {amount}, {"AMD"}, {businessOn}, {sequence + 1}, {actorId}, {DateTimeOffset.UtcNow})
            """,
            TestContext.Current.CancellationToken);
    }

    private async Task<decimal> ObligationTotalAsync(Guid obligationId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.ObligationAdjustments.AsNoTracking()
            .Where(row => row.ObligationId == obligationId)
            .SumAsync(row => (decimal?)row.Delta, TestContext.Current.CancellationToken) ?? 0m;
    }

    private async Task WaitForAdvisoryWaitersAsync(int count)
    {
        var deadline = DateTime.UtcNow.AddSeconds(4);
        while (DateTime.UtcNow < deadline)
        {
            if (await FinanceCountAsync("pg_locks WHERE locktype = 'advisory' AND NOT granted") >= count)
            {
                return;
            }

            await Task.Delay(25, TestContext.Current.CancellationToken);
        }

        throw new TimeoutException("The commands did not queue on the receivable lock.");
    }
}
