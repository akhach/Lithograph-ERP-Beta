using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;

namespace Lithograph.Application.Modules.Purchasing;

public interface IPurchaseRecords
{
    Task<Guid> CreateAsync(ICommandContext context, Caller actor, PurchaseDraft draft, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<PurchasingPage<PurchaseSummaryResponse>> ListAsync(Caller actor, string? search, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<PurchaseRecord> ReadAsync(Guid purchaseId, CancellationToken cancellationToken = default);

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
    DateTimeOffset RecordedAt);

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
    PurchasePayableResponse Payable);
