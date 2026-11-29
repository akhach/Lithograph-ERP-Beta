using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

internal static class ReimbursementBalances
{
    // A sealed payout movement both spent the money and settled this entitlement.
    // Current reads sum effective movements; they never modify the original approval.
    internal static IQueryable<Row> Query(LithographDbContext db) =>
        from r in db.ApprovedReimbursements.AsNoTracking()
        join employee in db.Employees on r.EmployeeId equals employee.Id
        select new Row
        {
            Id = r.Id,
            EmployeeId = r.EmployeeId,
            EmployeeName = employee.FullName,
            ApprovedAt = r.RecordedAt,
            Approved = r.Amount,
            Paid = LithographDbContext.EffectiveReimbursementPaid(r.Id),
        };

    public static async Task<decimal> PaidAsync(
        LithographDbContext db,
        Guid reimbursementId,
        CancellationToken cancellationToken)
    {
        var payouts = await db.Movements.AsNoTracking()
            .Where(m => m.ReimbursementId == reimbursementId && m.Purpose == ReimbursementPayoutRules.Purpose)
            .ToListAsync(cancellationToken);
        if (payouts.Count == 0)
        {
            return 0m;
        }

        var corrections = await CorrectionChains.ReimbursementPayoutsTouchingAsync(
            db,
            payouts.Select(p => p.Id).ToArray(),
            [],
            cancellationToken);
        return SupplierPaymentEffect.Applied(
            payouts.Select(p => new LedgerPayment(p.Id, p.AccountId, p.Amount, p.BusinessOn)),
            corrections.Select(Map).ToArray());
    }

    public static LedgerSupplierPaymentCorrection Map(ReimbursementPayoutCorrection correction) =>
        new(
            correction.Id,
            correction.TargetPayoutId,
            correction.TargetCorrectionId,
            correction.Action,
            correction.ReplacementAccountId,
            correction.ReplacementAmount,
            correction.ReplacementBusinessOn,
            correction.Reason);

    internal sealed class Row
    {
        public Guid Id { get; init; }
        public Guid EmployeeId { get; init; }
        public required string EmployeeName { get; init; }
        public DateTimeOffset ApprovedAt { get; init; }
        public decimal Approved { get; init; }
        public decimal Paid { get; init; }
    }
}
