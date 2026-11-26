using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

internal static class SupplierRefundBalance
{
    public static async Task<decimal> EffectiveAsync(
        LithographDbContext db,
        Guid advanceId,
        CancellationToken cancellationToken)
    {
        var totals = await EffectiveByAdvanceAsync(db, [advanceId], cancellationToken);
        return totals.GetValueOrDefault(advanceId);
    }

    public static async Task<Dictionary<Guid, decimal>> EffectiveByAdvanceAsync(
        LithographDbContext db,
        IReadOnlyCollection<Guid> advanceIds,
        CancellationToken cancellationToken)
    {
        var ids = advanceIds.Distinct().ToArray();
        var result = ids.ToDictionary(id => id, _ => 0m);
        if (ids.Length == 0)
        {
            return result;
        }

        var refunds = await db.SupplierRefunds.AsNoTracking()
            .Where(refund => ids.Contains(refund.AdvanceId))
            .ToListAsync(cancellationToken);
        if (refunds.Count == 0)
        {
            return result;
        }

        var corrections = await CorrectionChains.SupplierRefundsTouchingAsync(
            db,
            refunds.Select(refund => refund.Id).ToArray(),
            [],
            cancellationToken);
        var ledger = corrections.Select(Map).ToArray();
        foreach (var group in refunds.GroupBy(refund => refund.AdvanceId))
        {
            result[group.Key] = SupplierPaymentEffect.Applied(
                group.Select(refund => new LedgerPayment(refund.Id, refund.AccountId, refund.Amount, refund.BusinessOn)),
                ledger);
        }

        return result;
    }

    public static LedgerSupplierPaymentCorrection Map(SupplierRefundCorrection correction) =>
        new(
            correction.Id,
            correction.TargetRefundId,
            correction.TargetCorrectionId,
            correction.Action,
            correction.ReplacementAccountId,
            correction.ReplacementAmount,
            correction.ReplacementBusinessOn,
            correction.Reason);
}
