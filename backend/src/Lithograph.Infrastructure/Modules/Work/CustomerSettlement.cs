using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Work;

/// <summary>
/// Per-owner settlement from the customer receivable. A project child is not a row here.
/// No receivable is not priced, even when an unapplied receipt exists.
/// Remaining above zero is outstanding. Remaining zero is settled.
/// A cancellation-pending receivable whose remaining is zero is unavailable (A-SET-02).
/// A resolved cancellation whose authorization is not yet fully paid is unavailable (A-FIN-50, A-FIN-53).
/// </summary>
internal static class CustomerSettlement
{
    public static IQueryable<OwnerSettlement> ForReceivables(LithographDbContext db) =>
        from obligation in db.Obligations.AsNoTracking()
        where obligation.Kind == FinanceRules.CustomerReceivable
        let total = db.ObligationAdjustments.Where(row => row.ObligationId == obligation.Id).Sum(row => (decimal?)row.Delta) ?? 0m
        let allocated = db.ReceiptAllocations.Where(row => row.ObligationId == obligation.Id).Sum(row => (decimal?)row.Delta) ?? 0m
        let remaining = total - allocated
        let refundDue = db.CancellationDecisions
            .Where(decision => decision.ObligationId == obligation.Id)
            .Select(decision => (decimal?)decision.RefundDue)
            .FirstOrDefault() ?? 0m
        let paid = (
            from decision in db.CancellationDecisions
            where decision.ObligationId == obligation.Id
            from payout in db.CustomerRefunds
            where payout.DecisionId == decision.Id
            select (decimal?)payout.Amount).Sum() ?? 0m
        select new OwnerSettlement
        {
            OwnerId = obligation.OwnerId,
            State = (obligation.CancellationTreatment == FinanceRules.CancellationPending && remaining <= 0m)
                || (obligation.CancellationTreatment == FinanceRules.CancellationResolved && refundDue - paid > 0m)
                ? SettlementStates.Unavailable
                : remaining > 0m
                    ? SettlementStates.Outstanding
                    : SettlementStates.Settled,
        };

    public static async Task<string> ForOwnerAsync(
        LithographDbContext db,
        Guid ownerId,
        bool projectChild,
        CancellationToken cancellationToken)
    {
        if (projectChild)
        {
            return SettlementStates.NotApplicable;
        }

        var state = await ForReceivables(db)
            .Where(row => row.OwnerId == ownerId)
            .Select(row => row.State)
            .FirstOrDefaultAsync(cancellationToken);
        return state ?? SettlementStates.NotPriced;
    }
}

internal sealed class OwnerSettlement
{
    public Guid OwnerId { get; set; }

    public string State { get; set; } = string.Empty;
}
