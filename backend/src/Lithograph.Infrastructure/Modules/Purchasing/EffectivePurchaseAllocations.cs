using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Purchasing;

/// <summary>B2 and R1 read the same allocation facts. A removal must participate in the
/// latest-sequence comparison, even though it cannot appear in the result.</summary>
public class EffectivePurchaseAllocations(LithographDbContext db)
{
    public virtual IQueryable<EffectiveCostRow> Query() =>
        from version in db.CostAllocationVersions.AsNoTracking()
        join revision in db.CostAllocationRevisions on version.RevisionId equals revision.Id
        join allocation in db.CostAllocations on version.AllocationId equals allocation.Id
        join purchase in db.Purchases on allocation.PurchaseId equals purchase.Id
        join supplier in db.PartnerCompanies on purchase.SupplierId equals supplier.Id
        where !version.Removed
            && revision.Sequence == db.CostAllocationVersions
                .Where(candidate => candidate.AllocationId == allocation.Id)
                .Join(db.CostAllocationRevisions, candidate => candidate.RevisionId, later => later.Id,
                    (candidate, later) => later.Sequence)
                .Max()
        select new EffectiveCostRow
        {
            AllocationId = allocation.Id,
            PurchaseId = purchase.Id,
            TargetKind = allocation.TargetKind,
            OrderId = allocation.OrderId,
            ProjectId = allocation.ProjectId,
            Amount = version.Amount,
            Currency = purchase.Currency,
            PurchasedOn = purchase.PurchasedOn,
            SupplierId = supplier.Id,
            SupplierName = supplier.Name,
        };
}

public sealed class EffectiveCostRow
{
    public Guid AllocationId { get; init; }
    public Guid PurchaseId { get; init; }
    public required string TargetKind { get; init; }
    public Guid? OrderId { get; init; }
    public Guid? ProjectId { get; init; }
    public decimal Amount { get; init; }
    public required string Currency { get; init; }
    public DateOnly PurchasedOn { get; init; }
    public Guid SupplierId { get; init; }
    public required string SupplierName { get; init; }
}
