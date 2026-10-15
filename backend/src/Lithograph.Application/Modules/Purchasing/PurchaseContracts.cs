using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;

namespace Lithograph.Application.Modules.Purchasing;

public interface IPurchaseRecords
{
    Task<Guid> CreateAsync(ICommandContext context, Caller actor, PurchaseDraft draft, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<PurchasingPage<PurchaseSummaryResponse>> ListAsync(Caller actor, string? search, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<PurchaseRecord> ReadAsync(Guid purchaseId, bool includeWorkLabels, CancellationToken cancellationToken = default);

    Task<PurchasingPage<SupplierOptionResponse>> ListSuppliersAsync(Caller actor, string? search, int page, int pageSize, CancellationToken cancellationToken = default);
}

public sealed record PurchaseLineInput(
    string? Specifications,
    string? QuantityUnit,
    string? PriceBasis,
    string? Quantity,
    string? UnitPrice,
    string? LineTotal,
    bool ConfirmDiscrepancy,
    string? DiscrepancyReason);

public sealed record PurchaseInput(
    Guid SupplierId,
    DateOnly? PurchasedOn,
    string? TaxState,
    string? RecoverableAmount,
    IReadOnlyList<PurchaseLineInput>? Lines);

public sealed record PurchaseLineDraft(
    string? Specifications,
    string QuantityUnit,
    string PriceBasis,
    decimal Quantity,
    decimal UnitPrice,
    string ReferenceAmount,
    decimal LineTotal,
    bool DiscrepancyConfirmed,
    string? DiscrepancyReason);

public sealed record PurchaseDraft(
    Guid SupplierId,
    DateOnly PurchasedOn,
    string TaxState,
    decimal? RecoverableAmount,
    decimal SupplierTotal,
    decimal ActualCost,
    IReadOnlyList<PurchaseLineDraft> Lines);

public sealed record PurchaseLineResponse(
    Guid Id,
    int SortOrder,
    string? Specifications,
    string? QuantityUnit,
    string? PriceBasis,
    string Quantity,
    string UnitPrice,
    string ReferenceAmount,
    string LineTotal,
    string? DiscrepancyReason);

public sealed record PurchaseAllocationResponse(
    Guid Id,
    string TargetKind,
    Guid? OrderId,
    Guid? ProjectId,
    string? OrderReference,
    string? OrderTitle,
    string? ProjectReference,
    string? ProjectTitle,
    Guid? PurchaseLineId,
    int? PurchaseLineSortOrder,
    string Amount);

public sealed record PurchaseRecord(
    Guid Id,
    Guid SupplierId,
    string SupplierName,
    bool SupplierActive,
    DateOnly PurchasedOn,
    string Currency,
    string SupplierTotal,
    string TaxState,
    string? RecoverableAmount,
    string ActualCost,
    string UnallocatedAmount,
    IReadOnlyList<PurchaseLineResponse> Lines,
    DateTimeOffset RecordedAt,
    int AllocationSequence,
    string AllocatedAmount,
    IReadOnlyList<PurchaseAllocationResponse> Allocations);

public sealed record AllocationLineInput(
    Guid? AllocationId,
    string? TargetKind,
    Guid? OrderId,
    Guid? ProjectId,
    Guid? PurchaseLineId,
    string? Amount);

public sealed record AllocationLineDraft(
    int Index,
    Guid? AllocationId,
    string TargetKind,
    Guid? OrderId,
    Guid? ProjectId,
    Guid? PurchaseLineId,
    decimal Amount);

public sealed record AllocationDraft(
    Guid PurchaseId,
    int ExpectedSequence,
    IReadOnlyList<AllocationLineDraft> Lines);

public sealed record AllocationTargetOption(
    Guid Id,
    string Kind,
    string ReferenceNumber,
    string Title,
    string Status);

public interface ICostAllocations
{
    Task<Guid> ReplaceAsync(
        ICommandContext context,
        Caller actor,
        AllocationDraft draft,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<PurchasingPage<AllocationTargetOption>> SearchTargetsAsync(
        Caller actor,
        string? kind,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Guid?> FindPurchaseIdAsync(Guid revisionId, CancellationToken cancellationToken = default);

    Task<decimal> OrderAllocatedCostAsync(Guid orderId, CancellationToken cancellationToken = default);

    Task<decimal> ProjectAllocatedCostAsync(Guid projectId, CancellationToken cancellationToken = default);
}

public sealed record PurchaseSummaryResponse(
    Guid Id,
    string SupplierName,
    bool SupplierActive,
    DateOnly PurchasedOn,
    string SupplierTotal,
    string ActualCost,
    string TaxState,
    string? RecoverableAmount,
    string UnallocatedAmount);

public sealed record PurchasePayableResponse(Guid ObligationId, string Amount, string Currency);

public sealed record PurchaseDetailResponse(
    Guid Id,
    Guid SupplierId,
    string SupplierName,
    bool SupplierActive,
    DateOnly PurchasedOn,
    string Currency,
    string SupplierTotal,
    string TaxState,
    string? RecoverableAmount,
    string ActualCost,
    string UnallocatedAmount,
    IReadOnlyList<PurchaseLineResponse> Lines,
    DateTimeOffset RecordedAt,
    PurchasePayableResponse Payable,
    int AllocationSequence,
    string AllocatedAmount,
    IReadOnlyList<PurchaseAllocationResponse> Allocations);
