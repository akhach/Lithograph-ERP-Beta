using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

internal static class CustomerRefundBalances
{
    public static async Task<decimal> PaidAsync(
        LithographDbContext db,
        Guid decisionId,
        CancellationToken cancellationToken)
    {
        var refunds = await db.CustomerRefunds.AsNoTracking()
            .Where(refund => refund.DecisionId == decisionId)
            .ToListAsync(cancellationToken);
        if (refunds.Count == 0)
        {
            return 0m;
        }

        var corrections = await CorrectionChains.CustomerRefundsTouchingAsync(
            db,
            refunds.Select(refund => refund.Id).ToArray(),
            [],
            cancellationToken);
        return SupplierPaymentEffect.Applied(
            refunds.Select(refund => new LedgerPayment(refund.Id, refund.AccountId, refund.Amount, refund.BusinessOn)),
            corrections.Select(Map).ToArray());
    }

    public static LedgerSupplierPaymentCorrection Map(CustomerRefundCorrection correction) =>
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
