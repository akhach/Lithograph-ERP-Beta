using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

internal static class SupplierPayableBalance
{
    public static IQueryable<OpeningFact> PriorPayments(LithographDbContext db) =>
        db.OpeningFacts.Where(f => f.Kind == "supplierPayment" && !db.OpeningFacts.Any(next => next.PreviousId == f.Id));

    public static Task<decimal> PriorAsync(LithographDbContext db, Guid obligationId, CancellationToken ct) =>
        PriorPayments(db).Where(f => f.ObligationId == obligationId).SumAsync(f => f.Amount, ct);

    public static async Task<decimal> AppliedAsync(
        LithographDbContext db,
        Guid obligationId,
        CancellationToken cancellationToken)
    {
        var payments = await db.SupplierPayments.AsNoTracking()
            .Where(payment => payment.ObligationId == obligationId)
            .Select(payment => new LedgerPayment(payment.Id, payment.AccountId, payment.Amount, payment.BusinessOn))
            .ToListAsync(cancellationToken);
        var paymentApplied = 0m;
        if (payments.Count > 0)
        {
            var corrections = await CorrectionChains.SupplierPaymentsTouchingAsync(
                db,
                payments.Select(payment => payment.Id).ToArray(),
                [],
                cancellationToken);
            paymentApplied = SupplierPaymentEffect.Applied(payments, corrections.Select(Map).ToArray());
        }

        return paymentApplied
            + await PriorAsync(db, obligationId, cancellationToken)
            + await UnreleasedApplicationsAsync(db, obligationId, cancellationToken)
            + await ExpenseApplicationsAsync(db, obligationId, cancellationToken)
            + await PersonalContributionsAsync(db, obligationId, cancellationToken);
    }

    public static async Task<decimal> UnreleasedApplicationsAsync(
        LithographDbContext db,
        Guid obligationId,
        CancellationToken cancellationToken)
    {
        var applied = await db.SupplierAdvanceApplications.AsNoTracking()
            .Where(application => application.ObligationId == obligationId)
            .SumAsync(application => (decimal?)application.Amount, cancellationToken) ?? 0m;
        var released = await db.SupplierAdvanceReleases.AsNoTracking()
            .Where(release => release.ObligationId == obligationId)
            .SumAsync(release => (decimal?)release.Amount, cancellationToken) ?? 0m;
        return applied - released;
    }

    public static async Task<decimal> ExpenseApplicationsAsync(
        LithographDbContext db,
        Guid obligationId,
        CancellationToken cancellationToken) =>
        await db.ExpenseAdvanceApplications.AsNoTracking()
            .Where(application => application.ObligationId == obligationId)
            .SumAsync(application => (decimal?)application.Amount, cancellationToken) ?? 0m;

    public static async Task<decimal> PersonalContributionsAsync(
        LithographDbContext db,
        Guid obligationId,
        CancellationToken cancellationToken) =>
        await db.PersonalContributions.AsNoTracking()
            .Where(contribution => contribution.ObligationId == obligationId)
            .SumAsync(contribution => (decimal?)contribution.Amount, cancellationToken) ?? 0m;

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
