using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Purchasing;

internal static class AllocationSet
{
    internal sealed record Row(
        Guid PurchaseId,
        Guid AllocationId,
        string TargetKind,
        Guid? OrderId,
        Guid? ProjectId,
        Guid? PurchaseLineId,
        decimal Amount,
        bool Removed,
        int Sequence);

    public static async Task<IReadOnlyList<Row>> LoadAsync(
        LithographDbContext db,
        IReadOnlyCollection<Guid> purchaseIds,
        CancellationToken cancellationToken)
    {
        if (purchaseIds.Count == 0)
        {
            return [];
        }

        var versions = await (
            from version in db.CostAllocationVersions.AsNoTracking()
            join revision in db.CostAllocationRevisions.AsNoTracking() on version.RevisionId equals revision.Id
            join allocation in db.CostAllocations.AsNoTracking() on version.AllocationId equals allocation.Id
            where purchaseIds.Contains(revision.PurchaseId)
            select new
            {
                revision.PurchaseId,
                AllocationId = allocation.Id,
                allocation.TargetKind,
                allocation.OrderId,
                allocation.ProjectId,
                version.PurchaseLineId,
                version.Amount,
                version.Removed,
                revision.Sequence,
            }).ToListAsync(cancellationToken);
        return versions
            .GroupBy(row => row.AllocationId)
            .Select(group => group.OrderByDescending(row => row.Sequence).First())
            .Select(row => new Row(
                row.PurchaseId,
                row.AllocationId,
                row.TargetKind,
                row.OrderId,
                row.ProjectId,
                row.PurchaseLineId,
                row.Amount,
                row.Removed,
                row.Sequence))
            .ToArray();
    }

    public static async Task<int> SequenceAsync(LithographDbContext db, Guid purchaseId, CancellationToken cancellationToken) =>
        await db.CostAllocationRevisions.AsNoTracking()
            .Where(revision => revision.PurchaseId == purchaseId)
            .MaxAsync(revision => (int?)revision.Sequence, cancellationToken) ?? 0;
}
