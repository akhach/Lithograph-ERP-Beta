namespace Lithograph.Application.Modules.Purchasing;

public interface IAllocatedPurchaseCosts
{
    Task<AllocatedPurchaseCostReport> ReadAsync(Guid actorId, AllocatedPurchaseCostFilter filter, CancellationToken ct);
    // For Reporting: the caller already opened the snapshot to resolve the shared definition.
    Task<AllocatedPurchaseCostReport> ReadInSnapshotAsync(Guid actorId, AllocatedPurchaseCostFilter filter, CancellationToken ct);
}

public sealed record AllocatedPurchaseCostFilter(
    Guid? ProjectId, Guid? OrderId, Guid? SupplierId, DateOnly? PurchasedFrom, DateOnly? PurchasedTo,
    int Page = 1, int PageSize = 50);

public sealed record AllocatedPurchaseCostReport(
    int TotalCount, string Total, string Currency, int Page, int PageSize, IReadOnlyList<AllocatedPurchaseCostRow> Rows);

public sealed record AllocatedPurchaseCostRow(
    Guid AllocationId, Guid PurchaseId, DateOnly PurchasedOn, Guid SupplierId, string SupplierName,
    string TargetKind, string TargetReference, string? ProjectReference, string Amount, string Currency);
