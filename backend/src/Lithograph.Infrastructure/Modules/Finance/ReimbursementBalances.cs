using Lithograph.Application.Errors;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

internal static class ReimbursementBalances
{
    // Carried approvals have no contribution. Keep ordinary M7 authorization unchanged.
    internal static async Task RequireOpeningRecorder(LithographDbContext db, Guid id, Guid userId,
        CancellationToken ct, ICommandContext? context = null)
    {
        var subject = await db.ApprovedReimbursements.Where(r => r.Id == id && r.ContributionId == null)
            .Select(r => (Guid?)r.EmployeeId).SingleOrDefaultAsync(ct);
        if (subject == null) return;
        Task<Guid?> Identity() => db.Employees.Where(e => e.UserId == userId && e.IsActive)
            .Select(e => (Guid?)e.Id).SingleOrDefaultAsync(ct);
        var recorder = await Identity();
        if (context != null && recorder.HasValue)
            await context.AcquireAsync(PeopleAdvisoryLocks.Employee(recorder.Value), ct);
        if (recorder == null || recorder == subject || (context != null && await Identity() != recorder))
            throw new RequestException(ErrorCodes.Forbidden, "A verified non-recipient recorder is required.", 403);
    }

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
