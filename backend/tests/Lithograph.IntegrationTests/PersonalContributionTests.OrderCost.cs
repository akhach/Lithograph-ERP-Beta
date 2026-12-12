using System.Net.Http.Json;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

public sealed partial class PersonalContributionTests
{
    [Fact]
    public async Task M7_StandaloneOrderCostSurvivesReimbursementReplacementReplayAndFinalPayout()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        try
        {
            var ct = TestContext.Current.CancellationToken;
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Synthetic mill");
            var customer = await CreateCompanyAsync(director, "Synthetic customer");
            var type = await CreateOrderTypeAsync(director, "Print");
            var order = await CreateOrderAsync(director, customer.Id, type.Id, "Standalone posters");
            var employee = await CreateEmployeeAsync(director, "Synthetic Buyer", "SB", "teal");
            var cash = await CreateAccountAsync(director, "Desk cash", "80000");
            Assert.Equal("80000", cash.Balance);
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var costPath = $"/api/purchasing/orders/{order.Id}/actual-cost?page=1&pageSize=50";

            var advance = await IssueAsync(director, employee.Id, cash.Id, "50000", businessOn: "2026-10-10");
            var issue = Assert.Single(await CheckCashHistoryAsync(director, cash.Id, "30000", "50000"));
            Assert.Equal(ExpenseAdvanceRules.Label, issue.Label);
            Assert.Equal(1, await CountMovementsAsync(cash.Id));
            await CheckHeldAsync(director, advance.AdvanceId, employee.Id, "0", "50000");
            var purchases = await director.GetFromJsonAsync<PurchasingPage<PurchaseSummaryResponse>>("/api/purchasing/purchases", ct);
            Assert.Equal(0, purchases!.Total);
            Assert.False(await db.Obligations.AnyAsync(ct));
            Assert.Equal(0, await CountReimbursementsAsync());
            var empty = (await director.GetFromJsonAsync<OrderActualCostResponse>(costPath, ct))!;
            Assert.Equal(("AMD", "0", 0), (empty.Currency, empty.Total, empty.TotalCount));
            Assert.Empty(empty.Lines);

            // Paid now is omitted. The order receives the entire unadjusted purchase cost.
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "60000");
            await AllocateAsync(director, purchase.Id, order.Id, "60000");
            var purchasePath = $"/api/purchasing/purchases/{purchase.Id}";
            var allocated = (await director.GetFromJsonAsync<PurchaseDetailResponse>(purchasePath, ct))!;
            var payable = allocated.Payable;
            var allocation = Assert.Single(allocated.Allocations);
            Assert.Equal(("AMD", "60000"), (payable.Currency, payable.Amount));
            Assert.Equal(AllocationTargets.Order, allocation.TargetKind);
            Assert.Equal(order.Id, allocation.OrderId);
            Assert.Null(allocation.ProjectId);
            Assert.Equal("60000", allocation.Amount);

            async Task CheckPurchaseAsync(string applied, string remaining)
            {
                var detail = (await director.GetFromJsonAsync<PurchaseDetailResponse>(purchasePath, ct))!;
                Assert.Equal((purchase.Id, supplier.Id, "AMD", "60000", "60000"),
                    (detail.Id, detail.SupplierId, detail.Currency, detail.SupplierTotal, detail.ActualCost));
                Assert.Equal(PurchaseRules.Unconfirmed, detail.TaxState);
                Assert.Null(detail.RecoverableAmount);
                Assert.Equal(payable, detail.Payable);
                Assert.Equal((applied, remaining), (detail.AppliedAmount, detail.RemainingAmount));
                Assert.Empty(detail.Payments);
                Assert.Empty(detail.AdvanceApplications);
                Assert.Equal(("60000", "0", allocated.AllocationSequence),
                    (detail.AllocatedAmount, detail.UnallocatedAmount, detail.AllocationSequence));
                Assert.Equal(allocation, Assert.Single(detail.Allocations));
                var cost = (await director.GetFromJsonAsync<OrderActualCostResponse>(costPath, ct))!;
                Assert.Equal(("AMD", "60000", 1), (cost.Currency, cost.Total, cost.TotalCount));
                var line = Assert.Single(cost.Lines);
                Assert.Equal((purchase.Id, allocation.Id, "60000"), (line.PurchaseId, line.AllocationId, line.Amount));
                Assert.Equal(order.Id, line.OrderId);
                Assert.Equal(payable.ObligationId, await db.Obligations.Select(o => o.Id).SingleAsync(ct));
                Assert.Equal(allocation.Id, await db.CostAllocations.Select(a => a.Id).SingleAsync(ct));
            }

            await CheckPurchaseAsync("0", "60000");
            Assert.Equal(issue, Assert.Single(await CheckCashHistoryAsync(director, cash.Id, "30000", "50000")));
            var applied = await ApplyAsync(director, advance.AdvanceId, purchase.Id, "50000");
            Assert.Equal(("0", "10000"), (applied.Held, applied.PayableRemaining));
            await CheckHeldAsync(director, advance.AdvanceId, employee.Id, "50000", "0");
            await CheckPurchaseAsync("50000", "10000");
            Assert.Equal(issue, Assert.Single(await CheckCashHistoryAsync(director, cash.Id, "30000", "50000")));
            Assert.Equal(0, await CountReimbursementsAsync());
            var link = await db.ExpenseAdvanceApplications.Select(a => new { a.AdvanceId, a.PurchaseId, a.ObligationId }).SingleAsync(ct);
            Assert.Equal((advance.AdvanceId, purchase.Id, payable.ObligationId), (link.AdvanceId, link.PurchaseId, link.ObligationId));

            var confirmed = await ConfirmAsync(director, employee.Id, purchase.Id, "10000", Guid.NewGuid());
            var approval = confirmed.ReimbursementId;
            Assert.Equal(("0", "10000"), (confirmed.PayableRemaining, confirmed.ReimbursementDue));
            async Task<ReimbursementPayoutCorrectionList> CheckSettlementAsync(string paid, string due)
            {
                await CheckPurchaseAsync("60000", "0");
                await CheckHeldAsync(director, advance.AdvanceId, employee.Id, "50000", "0");
                await CheckApprovalAsync(director, confirmed, employee.Id, purchase.Id, paid, due);
                var contribution = await db.PersonalContributions.Select(c => new { c.Id, c.ObligationId }).SingleAsync(ct);
                Assert.Equal((confirmed.ContributionId, payable.ObligationId), (contribution.Id, contribution.ObligationId));
                var payoutList = await ReadAsync<ReimbursementPayoutCorrectionList>(await ReadPayoutCorrectionsAsync(director, approval));
                Assert.Equal((approval, "AMD", "10000", paid, due), (payoutList.ReimbursementId, payoutList.Currency,
                    payoutList.ApprovedAmount, payoutList.PaidAmount, payoutList.RemainingAmount));
                return payoutList;
            }

            Assert.Empty((await CheckSettlementAsync("0", "10000")).Entries);
            Assert.Equal(issue, Assert.Single(await CheckCashHistoryAsync(director, cash.Id, "30000", "50000")));
            Assert.Equal(1, await CountMovementsAsync(cash.Id));

            const string day = "2026-11-28";
            var payoutKey = Guid.NewGuid();
            async Task<ReimbursementReceipt> PaySixAsync(Guid key) =>
                await ReadAsync<ReimbursementReceipt>(await Payout(director, approval, cash.Id, "6000", key, day));

            var original = await PaySixAsync(payoutKey);
            Assert.Equal((cash.Id, "6000", Today, approval), (original.AccountId, original.Amount, original.BusinessOn,
                original.Reimbursement.ReimbursementId));
            var first = Assert.Single((await CheckSettlementAsync("6000", "4000")).Entries);
            Assert.Equal(original.PayoutId, first.TargetPayoutId);
            Assert.Equal("6000", first.Amount);
            var debits = await CheckCashHistoryAsync(director, cash.Id, "24000", "50000", "6000");
            Assert.Equal(issue, debits[0]);
            Assert.Equal(original.PayoutId, debits[1].Id);
            Assert.Equal(2, await CountMovementsAsync(cash.Id));

            var correctionKey = Guid.NewGuid();
            async Task<ReimbursementPayoutCorrectionResponse> ReplaceAsync() =>
                await ReadAsync<ReimbursementPayoutCorrectionResponse>(await PostPayoutCorrectionAsync(
                    director, correctionKey, "replace", targetPayoutId: original.PayoutId, accountId: cash.Id, amount: "4000", date: day));

            var correction = await ReplaceAsync();
            Assert.Equal((original.PayoutId, approval, "replace", CorrectionReason, CorrectionRules.Declaration),
                (correction.PayoutId, correction.ReimbursementId, correction.Action, correction.Reason, correction.Declaration));
            Assert.Equal(original.PayoutId, correction.TargetPayoutId);
            Assert.Equal(("4000", "6000"), (correction.PaidAmount, correction.RemainingAmount));

            // The account API deliberately hides the correction links and audit offset.
            var audit = await db.Movements.OrderBy(m => m.PostingSequence)
                .Select(m => new { m.Id, m.ReimbursementId, m.ReimbursementPayoutCorrectionId, m.LegRole }).ToListAsync(ct);
            Assert.Equal(4, audit.Count);
            Assert.Equal(issue.Id, audit[0].Id);
            Assert.Equal(original.PayoutId, audit[1].Id);
            Assert.Equal(approval, audit[1].ReimbursementId);
            Assert.Equal(correction.Id, audit[2].ReimbursementPayoutCorrectionId);
            Assert.Equal(ReimbursementPayoutCorrectionRules.Offset, audit[2].LegRole);
            Assert.Equal(correction.Id, audit[3].ReimbursementPayoutCorrectionId);
            Assert.Equal(ReimbursementPayoutCorrectionRules.Replacement, audit[3].LegRole);

            async Task CheckCorrectedAsync(Guid? finalPayout = null)
            {
                var settled = finalPayout.HasValue;
                var list = settled ? await CheckSettlementAsync("10000", "0") : await CheckSettlementAsync("4000", "6000");
                Assert.Equal(settled ? 2 : 1, list.Entries.Count);
                var replacement = Assert.Single(list.Entries, e => e.PayoutId == original.PayoutId);
                Assert.False(replacement.Voided);
                Assert.Null(replacement.TargetPayoutId);
                Assert.Equal(correction.Id, replacement.TargetCorrectionId);
                Assert.Equal(cash.Id, replacement.AccountId);
                Assert.Equal(("4000", day), (replacement.Amount, replacement.BusinessOn));
                var history = settled
                    ? await CheckCashHistoryAsync(director, cash.Id, "20000", "50000", "4000", "6000")
                    : await CheckCashHistoryAsync(director, cash.Id, "26000", "50000", "4000");
                Assert.Equal(issue, history[0]);
                Assert.Equal((audit[3].Id, day, debits[1].PostingSequence, "26000"),
                    (history[1].Id, history[1].BusinessOn, history[1].PostingSequence, history[1].BalanceAfter));
                Assert.Equal(correction.Id, await db.ReimbursementPayoutCorrections.Select(c => c.Id).SingleAsync(ct));
                var ids = await db.Movements.OrderBy(m => m.PostingSequence).Select(m => m.Id).ToListAsync(ct);
                var expectedIds = audit.Select(m => m.Id).ToList();
                if (finalPayout is Guid last)
                {
                    expectedIds.Add(last);
                    var final = Assert.Single(list.Entries, e => e.PayoutId == last);
                    Assert.False(final.Voided);
                    Assert.Equal(last, final.TargetPayoutId);
                    Assert.Equal(cash.Id, final.AccountId);
                    Assert.Equal("6000", final.Amount);
                    Assert.Equal(last, history[2].Id);
                    Assert.Equal(10000m, list.Entries.Sum(e => decimal.Parse(e.Amount!, System.Globalization.CultureInfo.InvariantCulture)));
                }
                Assert.Equal(expectedIds, ids);
            }

            await CheckCorrectedAsync();
            // Original receipt facts survive, but its approval figures reflect the correction.
            var replay = await PaySixAsync(payoutKey);
            Assert.Equal(original with { Reimbursement = original.Reimbursement with { Paid = "4000", Remaining = "6000" } }, replay);
            await CheckCorrectedAsync();
            Assert.Equal(correction, await ReplaceAsync());
            await CheckCorrectedAsync();

            var final = await PaySixAsync(Guid.NewGuid());
            Assert.NotEqual(original.PayoutId, final.PayoutId);
            Assert.Equal((approval, "10000", "0"), (final.Reimbursement.ReimbursementId, final.Reimbursement.Paid, final.Reimbursement.Remaining));
            await CheckCorrectedAsync(final.PayoutId);
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"Order {order.Id}, purchase {purchase.Id}, payable {payable.ObligationId}, allocation {allocation.Id}, " +
                $"advance {advance.AdvanceId}, contribution {confirmed.ContributionId}, approval {approval}, " +
                $"original payout {original.PayoutId}, replacement {correction.Id}, final payout {final.PayoutId}.");
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task M7_CompanyMoneyHeldAndSeparateReimbursementDueAreNotNetted()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var employee = await CreateEmployeeAsync(director, "Synthetic Buyer", "SB", "teal");
            var supplier = await CreateCompanyAsync(director, "Synthetic mill");
            var cash = await CreateAccountAsync(director, "Desk cash", "80000");
            var advance = await IssueAsync(director, employee.Id, cash.Id, "50000", businessOn: "2026-10-10");
            var companyPurchase = await CreatePurchaseAsync(director, supplier.Id, "30000");
            await ApplyAsync(director, advance.AdvanceId, companyPurchase.Id, "30000");
            var personalPurchase = await CreatePurchaseAsync(director, supplier.Id, "10000");
            Assert.NotEqual(companyPurchase.Id, personalPurchase.Id);
            var personal = await ConfirmAsync(director, employee.Id, personalPurchase.Id, "10000", Guid.NewGuid());

            await CheckHeldAsync(director, advance.AdvanceId, employee.Id, "30000", "20000");
            await CheckApprovalAsync(director, personal, employee.Id, personalPurchase.Id, "0", "10000");
            Assert.Equal("0", (await ReadPurchaseAsync(director, companyPurchase.Id)).RemainingAmount);
            Assert.Single(await CheckCashHistoryAsync(director, cash.Id, "30000", "50000"));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    private static async Task CheckHeldAsync(HttpClient client, Guid advanceId, Guid employeeId, string applied, string held)
    {
        var balance = await client.GetFromJsonAsync<ExpenseAdvanceBalanceResponse>(
            $"/api/finance/expense-advances/{advanceId}", TestContext.Current.CancellationToken);
        Assert.Equal(new ExpenseAdvanceBalanceResponse(advanceId, employeeId, "50000", applied, "0", held, "AMD"), balance);
    }

    private static async Task CheckApprovalAsync(HttpClient client, ContributionRow confirmed,
        Guid employeeId, Guid purchaseId, string paid, string due)
    {
        var ct = TestContext.Current.CancellationToken;
        var personal = await client.GetFromJsonAsync<PersonalContributionResponse>(
            $"/api/finance/personal-contributions/{confirmed.ContributionId}", ct);
        Assert.Equal(new PersonalContributionResponse(confirmed.ContributionId, confirmed.ReimbursementId,
            employeeId, purchaseId, "10000", "AMD", "0", due), personal);
        var approvals = (await client.GetFromJsonAsync<ReimbursementPage>($"{PayoutRoute}/reimbursements?outstandingOnly=false", ct))!;
        Assert.Equal(1, approvals.Total);
        var item = Assert.Single(approvals.Items);
        Assert.Equal((confirmed.ReimbursementId, employeeId, "AMD", "10000", paid, due),
            (item.ReimbursementId, item.EmployeeId, item.Currency, item.Approved, item.Paid, item.Remaining));
    }

    private static async Task<IReadOnlyList<AccountHistoryEntry>> CheckCashHistoryAsync(
        HttpClient client, Guid cashId, string balance, params string[] outgoing)
    {
        var history = (await client.GetFromJsonAsync<AccountHistoryResponse>(
            $"/api/finance/accounts/{cashId}/history?page=1&pageSize=50", TestContext.Current.CancellationToken))!;
        Assert.Equal((cashId, "AMD", "80000", balance, outgoing.Length),
            (history.AccountId, history.Currency, history.OpeningAmount, history.Balance, history.TotalCount));
        Assert.Equal(outgoing, history.Entries.Select(e => e.Amount));
        Assert.All(history.Entries, e => Assert.Equal(("out", "AMD"), (e.Direction, e.Currency)));
        return history.Entries;
    }
}
