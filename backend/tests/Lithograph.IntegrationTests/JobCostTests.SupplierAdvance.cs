using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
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
    public async Task StandaloneOrder_AdvanceSettlesPurchaseWithoutAnotherMovementOrCost()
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
            Assert.Equal(("standalone", customer.Id), (work.Kind, work.Customer.Id));
            Assert.Null(work.ProjectId);
            var cash = await SupplierPaymentTests.CreateAccountAsync(director, "Synthetic cash", "cash", "200000");
            Assert.Equal("200000", cash.Balance);

            using var deposit = await SupplierAdvanceTests.PostAdvanceAsync(
                director, supplier.Id, cash.Id, "100000", Guid.NewGuid(), "2026-10-10");
            deposit.EnsureSuccessStatusCode();
            var advance = (await deposit.Content.ReadFromJsonAsync<SupplierAdvanceResponse>(Ct))!;
            Assert.Equal((supplier.Id, cash.Id, "AMD", "100000", "100000"),
                (advance.SupplierId, advance.AccountId, advance.Currency, advance.Amount, advance.Available));

            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var historyPath = $"/api/finance/accounts/{cash.Id}/history?page=1&pageSize=50";
            var advancePath = $"/api/finance/supplier-advances/{advance.Id}";
            const string purchasesPath = "/api/purchasing/purchases?page=1&pageSize=50";
            // History omits the advance link. Pin the original movement across every subsequent read.
            var movement = await db.Movements.Select(m => new { m.Id, m.SupplierAdvanceId }).SingleAsync(Ct);
            Assert.Equal(advance.Id, movement.SupplierAdvanceId);

            async Task<SupplierAdvanceDetail> CheckDepositAsync(string available, string applied)
            {
                var advances = (await director.GetFromJsonAsync<SupplierAdvanceSelectionPage>("/api/finance/supplier-advances", Ct))!;
                Assert.Equal(1, advances.Total);
                Assert.Equal(advance.Id, Assert.Single(advances.Items).Id);
                var detail = (await director.GetFromJsonAsync<SupplierAdvanceDetail>(advancePath, Ct))!;
                Assert.Equal((advance.Id, supplier.Id, "100000", available, applied),
                    (detail.Id, detail.SupplierId, detail.Amount, detail.Available, detail.Applied));
                var history = (await director.GetFromJsonAsync<AccountHistoryResponse>(historyPath, Ct))!;
                Assert.Equal((cash.Id, "AMD", "200000", "100000", 1),
                    (history.AccountId, history.Currency, history.OpeningAmount, history.Balance, history.TotalCount));
                var debit = Assert.Single(history.Entries);
                Assert.Equal((SupplierAdvanceRules.Label, "out", "AMD", "100000", "100000"),
                    (debit.Label, debit.Direction, debit.Currency, debit.Amount, debit.BalanceAfter));

                Assert.Equal(movement.Id, debit.Id);
                Assert.Equal(movement.Id, await db.Movements.Select(m => m.Id).SingleAsync(Ct));
                Assert.False(await db.SupplierPayments.AnyAsync(Ct));
                return detail;
            }

            var initial = await CheckDepositAsync("100000", "0");
            Assert.Empty(initial.Applications);
            var purchases = (await director.GetFromJsonAsync<PurchasingPage<PurchaseSummaryResponse>>(purchasesPath, Ct))!;
            Assert.Equal(0, purchases.Total);
            Assert.Empty(purchases.Items);
            Assert.False(await db.Obligations.AnyAsync(Ct));
            Assert.False(await db.CostAllocations.AnyAsync(Ct));
            var empty = (await director.GetFromJsonAsync<OrderCost>(OrderPath(order.Id), Ct))!;
            Assert.Equal(("AMD", "0", 0), (empty.Currency, empty.Total, empty.TotalCount));
            Assert.Empty(empty.Lines);

            // The purchase helper omits Paid now. The deposit predates the 15 October purchase.
            var purchase = await CreatePurchaseAsync(director, supplier.Id, ("70000", "Poster paper"));
            var purchasePath = $"/api/purchasing/purchases/{purchase.Id}";
            async Task<PurchaseDetailResponse> ReadPurchaseDetailsAsync()
            {
                var page = (await director.GetFromJsonAsync<PurchasingPage<PurchaseSummaryResponse>>(purchasesPath, Ct))!;
                Assert.Equal(1, page.Total);
                Assert.Equal(purchase.Id, Assert.Single(page.Items).Id);
                var detail = (await director.GetFromJsonAsync<PurchaseDetailResponse>(purchasePath, Ct))!;
                Assert.Equal((purchase.Id, supplier.Id, "AMD", "70000", "70000"),
                    (detail.Id, detail.SupplierId, detail.Currency, detail.SupplierTotal, detail.ActualCost));
                Assert.Equal(PurchaseRules.Unconfirmed, detail.TaxState);
                Assert.Null(detail.RecoverableAmount);
                Assert.Equal(("AMD", "70000"), (detail.Payable.Currency, detail.Payable.Amount));
                Assert.Empty(detail.Payments);
                return detail;
            }

            var posted = await ReadPurchaseDetailsAsync();
            Assert.Equal(("0", "70000"), (posted.AppliedAmount, posted.RemainingAmount));
            Assert.Empty(posted.AdvanceApplications);
            Assert.Empty(posted.Allocations);
            Assert.Empty((await CheckDepositAsync("100000", "0")).Applications);

            var saved = await SaveAsync(director, purchase.Id, posted.AllocationSequence,
                Target(AllocationTargets.Order, order.Id, null, "70000"));
            var allocation = Assert.Single(saved.Allocations);
            Assert.Equal(new AllocationRow(allocation.Id, AllocationTargets.Order, order.Id, null, "70000"), allocation);
            async Task CheckOrderCostAsync()
            {
                var cost = (await director.GetFromJsonAsync<OrderCost>(OrderPath(order.Id), Ct))!;
                Assert.Equal(("AMD", "70000", 1), (cost.Currency, cost.Total, cost.TotalCount));
                Assert.Equal(new CostLine(allocation.Id, purchase.Id, "70000", AllocationTargets.Order, order.Id),
                    Assert.Single(cost.Lines));
            }

            await CheckOrderCostAsync();
            var applicationKey = Guid.NewGuid();
            async Task<SupplierAdvanceApplicationResponse> ApplyAsync()
            {
                using var response = await SupplierAdvanceTests.PostApplicationAsync(
                    director, advance.Id, purchase.Id, "70000", applicationKey);
                response.EnsureSuccessStatusCode();
                return (await response.Content.ReadFromJsonAsync<SupplierAdvanceApplicationResponse>(Ct))!;
            }

            var application = await ApplyAsync();
            Assert.Equal((advance.Id, purchase.Id, "70000", "30000", "70000", "0"),
                (application.AdvanceId, application.PurchaseId, application.Amount, application.Available, application.Applied, application.Remaining));

            async Task CheckSettledAsync()
            {
                var settled = await ReadPurchaseDetailsAsync();
                Assert.Equal(posted.Payable, settled.Payable);
                Assert.Equal(("70000", "0"), (settled.AppliedAmount, settled.RemainingAmount));
                Assert.Equal(("70000", "0", saved.AllocationSequence),
                    (settled.AllocatedAmount, settled.UnallocatedAmount, settled.AllocationSequence));
                Assert.Equal(allocation.Id, Assert.Single(settled.Allocations).Id);
                Assert.Equal(new PurchaseAdvanceApplicationResponse(application.Id, advance.Id, "70000", "0", "70000"),
                    Assert.Single(settled.AdvanceApplications));
                await CheckOrderCostAsync();
                var detail = await CheckDepositAsync("30000", "70000");
                Assert.Equal(1, detail.ApplicationTotal);
                var line = Assert.Single(detail.Applications);
                Assert.Equal((application.Id, purchase.Id, "70000", "0"), (line.Id, line.PurchaseId, line.Amount, line.Released));

                Assert.Equal(posted.Payable.ObligationId, await db.Obligations.Select(o => o.Id).SingleAsync(Ct));
                Assert.Equal(allocation.Id, await db.CostAllocations.Select(a => a.Id).SingleAsync(Ct));
                var link = await db.SupplierAdvanceApplications
                    .Select(a => new { a.Id, a.ObligationId, a.IdempotencyKey }).SingleAsync(Ct);
                Assert.Equal((application.Id, posted.Payable.ObligationId, applicationKey),
                    (link.Id, link.ObligationId, link.IdempotencyKey));
            }

            await CheckSettledAsync();
            Assert.Equal(application, await ApplyAsync());
            await CheckSettledAsync();

            // One AMD is available on the advance but no longer owed on this purchase.
            using var extra = await SupplierAdvanceTests.PostApplicationAsync(director, advance.Id, purchase.Id, "1", Guid.NewGuid());
            var error = await AuthClient.AssertErrorAsync(extra, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(SupplierAdvanceApplicationRules.OverPayableMessage, Assert.Single(error.Errors!["amount"]));
            await CheckSettledAsync();
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"Order {order.Id}, advance {advance.Id}, movement {movement.Id}, purchase {purchase.Id}, payable {posted.Payable.ObligationId}, " +
                $"allocation {allocation.Id}, application {application.Id}. Replay matched; extra 1 AMD: {error.Errors["amount"][0]}");
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }
}
