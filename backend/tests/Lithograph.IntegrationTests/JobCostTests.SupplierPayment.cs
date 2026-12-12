using System.Net.Http.Json;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

public sealed partial class JobCostTests
{
    [Fact]
    public async Task StandaloneOrder_ActualCostStaysAllocatedOnce_AfterLaterSupplierPayment()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Synthetic paper mill");
            var customer = await CreateCompanyAsync(director, "Synthetic print customer");
            var type = await CreateOrderTypeAsync(director, "Print");
            var order = await CreateOrderAsync(director, customer.Id, type.Id, "Standalone posters");
            var work = await GetOrderAsync(director, order.Id);
            Assert.Equal("standalone", work.Kind);
            Assert.Null(work.ProjectId);
            Assert.Equal(customer.Id, work.Customer.Id);
            var cash = await SupplierPaymentTests.CreateAccountAsync(director, "Synthetic cash", "cash", "100000");
            Assert.Equal("100000", cash.Balance);
            var historyPath = $"/api/finance/accounts/{cash.Id}/history?page=1&pageSize=50";

            // B1a: CreatePurchaseAsync omits Paid now and leaves recoverable tax unconfirmed.
            var purchase = await CreatePurchaseAsync(director, supplier.Id, ("100000", "Poster paper"));
            var purchasePath = $"/api/purchasing/purchases/{purchase.Id}";
            var posted = (await director.GetFromJsonAsync<PurchaseDetailResponse>(purchasePath, Ct))!;
            Assert.Equal(purchase.Id, posted.Id);
            Assert.Equal(supplier.Id, posted.SupplierId);
            Assert.Equal(PurchaseRules.Unconfirmed, posted.TaxState);
            Assert.Null(posted.RecoverableAmount);
            Assert.Equal(("AMD", "100000", "100000"), (posted.Currency, posted.SupplierTotal, posted.ActualCost));
            Assert.Equal(("AMD", "100000"), (posted.Payable.Currency, posted.Payable.Amount));
            Assert.Equal(("0", "100000"), (posted.AppliedAmount, posted.RemainingAmount));
            Assert.Empty(posted.Payments);
            Assert.Empty(posted.Allocations);

            var saved = await SaveAsync(director, posted.Id, posted.AllocationSequence,
                Target(AllocationTargets.Order, order.Id, null, "100000"));
            var allocation = Assert.Single(saved.Allocations);
            Assert.Equal(new AllocationRow(allocation.Id, AllocationTargets.Order, order.Id, null, "100000"), allocation);
            var before = await ReadStandaloneCostAsync(director, order.Id);
            Assert.Equal(allocation.Id, before.AllocationId);
            Assert.Equal(posted.Id, before.PurchaseId);
            var opening = (await director.GetFromJsonAsync<AccountHistoryResponse>(historyPath, Ct))!;
            Assert.Equal(("AMD", "100000", "100000"), (opening.Currency, opening.OpeningAmount, opening.Balance));
            Assert.Equal(0, opening.TotalCount);
            Assert.Empty(opening.Entries);

            // M5a is a separate POST against the purchase just read through B2.
            var payment = await SupplierPaymentTests.PayAsync(director, before.PurchaseId, cash.Id, "60000");
            Assert.Equal((posted.Id, cash.Id, "60000"), (payment.PurchaseId, payment.AccountId, payment.Amount));
            Assert.Equal(("60000", "40000"), (payment.AppliedAmount, payment.RemainingAmount));

            var paid = (await director.GetFromJsonAsync<PurchaseDetailResponse>(purchasePath, Ct))!;
            Assert.Equal(posted.Id, paid.Id);
            Assert.Equal(("AMD", "100000", "100000"), (paid.Currency, paid.SupplierTotal, paid.ActualCost));
            Assert.Equal(posted.Payable, paid.Payable);
            Assert.Equal(("60000", "40000"), (paid.AppliedAmount, paid.RemainingAmount));
            var applied = Assert.Single(paid.Payments);
            Assert.Equal(payment.Id, applied.Id);
            Assert.Equal(cash.Id, applied.AccountId);
            Assert.Equal("60000", applied.Amount);
            Assert.Equal(("100000", "0"), (paid.AllocatedAmount, paid.UnallocatedAmount));
            Assert.Equal(saved.AllocationSequence, paid.AllocationSequence);
            var effective = Assert.Single(paid.Allocations);
            Assert.Equal(allocation, new AllocationRow(effective.Id, effective.TargetKind, effective.OrderId, effective.ProjectId, effective.Amount));
            Assert.Equal(before, await ReadStandaloneCostAsync(director, order.Id));

            var closing = (await director.GetFromJsonAsync<AccountHistoryResponse>(historyPath, Ct))!;
            Assert.Equal(cash.Id, closing.AccountId);
            Assert.Equal(("AMD", "100000", "40000"), (closing.Currency, closing.OpeningAmount, closing.Balance));
            Assert.Equal(1, closing.TotalCount);
            var outgoing = Assert.Single(closing.Entries);
            Assert.Equal((SupplierPaymentRules.Label, "out", "AMD", "60000", "40000"),
                (outgoing.Label, outgoing.Direction, outgoing.Currency, outgoing.Amount, outgoing.BalanceAfter));

            // The API doesn't expose application rows or a payment link on account history.
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            Assert.Equal(posted.Id, await db.Purchases.Select(p => p.Id).SingleAsync(Ct));
            Assert.Equal(before.AllocationId, await db.CostAllocations.Select(a => a.Id).SingleAsync(Ct));
            Assert.Equal(payment.Id, await db.SupplierPayments.Select(p => p.Id).SingleAsync(Ct));
            var application = await db.SupplierPaymentApplications.AsNoTracking().SingleAsync(Ct);
            Assert.Equal((payment.Id, posted.Payable.ObligationId, "AMD", 60000m),
                (application.PaymentId, application.ObligationId, application.Currency, application.Amount));
            var movement = await db.Movements.AsNoTracking().SingleAsync(Ct);
            Assert.Equal(outgoing.Id, movement.Id);
            Assert.Equal(payment.Id, movement.SupplierPaymentId);
            Assert.Equal(SupplierPaymentRules.Purpose, movement.Purpose);
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"Order {order.Id}, purchase {before.PurchaseId}, allocation {before.AllocationId}, payable {posted.Payable.ObligationId}, payment {payment.Id}");
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    private static async Task<CostLine> ReadStandaloneCostAsync(HttpClient client, Guid orderId)
    {
        var cost = (await client.GetFromJsonAsync<OrderCost>(OrderPath(orderId), Ct))!;
        Assert.Equal(("AMD", "100000", 1), (cost.Currency, cost.Total, cost.TotalCount));
        var line = Assert.Single(cost.Lines);
        Assert.Equal(orderId, line.OrderId);
        Assert.Equal("100000", line.Amount);
        return line;
    }
}
