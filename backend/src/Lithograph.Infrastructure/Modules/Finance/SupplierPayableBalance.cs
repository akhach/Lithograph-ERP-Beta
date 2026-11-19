using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

internal static class SupplierPayableBalance
{
    public static async Task<decimal> AppliedAsync(
        LithographDbContext db,
        Guid obligationId,
        CancellationToken cancellationToken)
    {
        var payments = await db.SupplierPayments.AsNoTracking()
            .Where(payment => payment.ObligationId == obligationId)
            .Select(payment => new LedgerPayment(payment.Id, payment.AccountId, payment.Amount, payment.BusinessOn))
            .ToListAsync(cancellationToken);
        if (payments.Count == 0)
        {
            return 0m;
        }

        var corrections = await CorrectionChains.SupplierPaymentsTouchingAsync(
            db,
            payments.Select(payment => payment.Id).ToArray(),
            [],
            cancellationToken);
        return SupplierPaymentEffect.Applied(payments, corrections.Select(Map).ToArray());
    }

    public static LedgerSupplierPaymentCorrection Map(SupplierPaymentCorrection correction) =>
        new(
            correction.Id,
            correction.TargetPaymentId,
            correction.TargetCorrectionId,
            correction.Action,
            correction.ReplacementAccountId,
            correction.ReplacementAmount,
            correction.ReplacementBusinessOn,
            correction.Reason);
}
