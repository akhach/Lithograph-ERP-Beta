using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Purchasing;

internal static class PurchaseFigures
{
    internal sealed record Snapshot(
        decimal SupplierTotal,
        string TaxState,
        decimal? RecoverableAmount,
        decimal ActualCost,
        int Sequence);

    public static Snapshot FromPurchase(Purchase purchase) =>
        new(purchase.SupplierTotal, purchase.TaxState, purchase.RecoverableAmount, purchase.ActualCost, 0);

    public static Snapshot FromCorrection(PurchaseCorrection correction) =>
        new(correction.SupplierTotal, correction.TaxState, correction.RecoverableAmount, correction.ActualCost, correction.Sequence);

    public static async Task<Snapshot> CurrentAsync(LithographDbContext db, Guid purchaseId, CancellationToken cancellationToken)
    {
        var latest = await db.PurchaseCorrections.AsNoTracking()
            .Where(correction => correction.PurchaseId == purchaseId)
            .OrderByDescending(correction => correction.Sequence)
            .FirstOrDefaultAsync(cancellationToken);
        if (latest is not null)
        {
            return FromCorrection(latest);
        }

        var purchase = await db.Purchases.AsNoTracking().SingleAsync(row => row.Id == purchaseId, cancellationToken);
        return FromPurchase(purchase);
    }

    public static async Task<Dictionary<Guid, Snapshot>> LatestAsync(
        LithographDbContext db,
        IReadOnlyCollection<Guid> purchaseIds,
        CancellationToken cancellationToken)
    {
        if (purchaseIds.Count == 0)
        {
            return [];
        }

        var rows = await db.PurchaseCorrections.AsNoTracking()
            .Where(correction => purchaseIds.Contains(correction.PurchaseId))
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(correction => correction.PurchaseId)
            .ToDictionary(group => group.Key, group => FromCorrection(group.OrderByDescending(correction => correction.Sequence).First()));
    }
}
