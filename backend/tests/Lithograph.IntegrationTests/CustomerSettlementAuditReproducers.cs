using System.Data;
using System.Net;
using Lithograph.Application.Errors;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

/// <summary>
/// Reproducers for docs/reviews/customer-settlement-implementation-review.md.
/// Each assertion pins the behavior observed at 13c5624, not the intended behavior.
/// A correction is expected to change these assertions.
/// </summary>
public sealed partial class WorkTests
{
    [Fact]
    [Trait("Category", "AuditReproducer")]
    public async Task AuditReproducer_ReplacingAReceiptAllocatedToACancelledOrder_FailsAtCommit()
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
            var body = await corrected.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.InternalServerError, corrected.StatusCode);
            Assert.Contains(ErrorCodes.InternalError, body, StringComparison.Ordinal);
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
    [Trait("Category", "AuditReproducer")]
    public async Task AuditReproducer_AllocationQueuedBehindACancellation_FailsAtCommit()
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
            var allocated = await allocate;
            var body = await allocated.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
            Assert.Equal(HttpStatusCode.InternalServerError, allocated.StatusCode);
            Assert.Contains(ErrorCodes.InternalError, body, StringComparison.Ordinal);
            Assert.Equal(0m, await AllocatedNetAsync(obligation));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    [Trait("Category", "AuditReproducer")]
    public async Task AuditReproducer_RepeatableReadWriterOverAllocatesPastTheTrigger()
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
                await using var earlyTransaction = await early.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
                await InsertAllocationAsync(early, first.Id, obligation, actorId);
                await earlyTransaction.CommitAsync(TestContext.Current.CancellationToken);
            }

            await InsertAllocationAsync(late, second.Id, obligation, actorId);
            await lateTransaction.CommitAsync(TestContext.Current.CancellationToken);

            Assert.Equal(200m, await AllocatedNetAsync(obligation));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    private static Task InsertAllocationAsync(LithographDbContext db, Guid receiptId, Guid obligationId, Guid actorId) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.receipt_allocations
                (id, receipt_id, obligation_id, kind, delta, actor_user_id, idempotency_key, recorded_at)
            VALUES
                ({Guid.NewGuid()}, {receiptId}, {obligationId}, {"allocate"}, {100m}, {actorId}, {Guid.NewGuid()}, {DateTimeOffset.UtcNow})
            """,
            TestContext.Current.CancellationToken);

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
