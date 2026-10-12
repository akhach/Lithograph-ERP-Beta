using Lithograph.Application.Modules.Access;

namespace Lithograph.Application.Modules.Purchasing;

public interface IPurchasingAdministration
{
    Task<PurchasingPage<QuotationSummaryResponse>> ListQuotationsAsync(Caller actor, QuotationListQuery query, CancellationToken cancellationToken = default);

    Task<QuotationDetailResponse> GetQuotationAsync(Caller actor, Guid quotationId, CancellationToken cancellationToken = default);

    Task<PurchasingPage<QuotationVersionResponse>> ListQuotationVersionsAsync(Caller actor, Guid quotationId, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<QuotationDetailResponse> CreateQuotationAsync(Caller actor, QuotationWrite request, CancellationToken cancellationToken = default);

    Task<QuotationDetailResponse> ReviseQuotationAsync(Caller actor, Guid quotationId, QuotationRevision request, CancellationToken cancellationToken = default);

    Task<PurchasingPage<InternalRateSummaryResponse>> ListInternalRatesAsync(Caller actor, InternalRateListQuery query, CancellationToken cancellationToken = default);

    Task<InternalRateDetailResponse> GetInternalRateAsync(Caller actor, Guid rateId, CancellationToken cancellationToken = default);

    Task<PurchasingPage<InternalRateVersionResponse>> ListInternalRateVersionsAsync(Caller actor, Guid rateId, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<InternalRateDetailResponse> CreateInternalRateAsync(Caller actor, InternalRateWrite request, CancellationToken cancellationToken = default);

    Task<InternalRateDetailResponse> ReviseInternalRateAsync(Caller actor, Guid rateId, InternalRateRevision request, CancellationToken cancellationToken = default);

    Task<PurchasingPage<SupplierOptionResponse>> ListSupplierOptionsAsync(Caller actor, string? search, bool includeInactive, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<PurchasingPage<ItemOptionResponse>> ListItemOptionsAsync(Caller actor, string? search, int page, int pageSize, CancellationToken cancellationToken = default);
}

public sealed record PurchasingPage<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

public sealed record QuotationListQuery(string? Search, Guid? SupplierId, Guid? ItemId, int Page, int PageSize);

public sealed record InternalRateListQuery(string? Search, string? Kind, int Page, int PageSize);

public sealed record QuotationWrite(
    Guid SupplierId,
    Guid? ItemId,
    string? Specifications,
    string? Source,
    string? PriceBasis,
    string? QuotedBatchQuantity,
    string? QuantityFrom,
    string? QuantityTo,
    string? Amount,
    string? Currency,
    string? TaxTreatment,
    DateOnly? QuotedOn,
    DateOnly? ValidFrom,
    DateOnly? ValidTo,
    string? Inclusions,
    string? Exclusions,
    string? Notes);

public sealed record QuotationRevision(
    int ExpectedVersion,
    string? Specifications,
    string? Source,
    string? PriceBasis,
    string? QuotedBatchQuantity,
    string? QuantityFrom,
    string? QuantityTo,
    string? Amount,
    string? Currency,
    string? TaxTreatment,
    DateOnly? QuotedOn,
    DateOnly? ValidFrom,
    DateOnly? ValidTo,
    string? Inclusions,
    string? Exclusions,
    string? Notes);

public sealed record InternalRateWrite(
    string? Kind,
    string? Name,
    string? PriceBasis,
    string? Amount,
    string? Currency,
    DateOnly? RecordedOn,
    DateOnly? ValidFrom,
    DateOnly? ValidTo,
    string? Notes);

public sealed record InternalRateRevision(
    int ExpectedVersion,
    string? Name,
    string? PriceBasis,
    string? Amount,
    string? Currency,
    DateOnly? RecordedOn,
    DateOnly? ValidFrom,
    DateOnly? ValidTo,
    string? Notes);

/// <summary>
/// Supplier and item facts on a quotation are limited to the identifier, the name, and whether the supplier is active.
/// Responses do not include phone, email, stage, contacts, catalog field values, or other partner or catalog fields.
/// </summary>
public sealed record QuotationSummaryResponse(
    Guid Id,
    int Version,
    int Sequence,
    Guid SupplierId,
    string SupplierName,
    bool SupplierActive,
    Guid? ItemId,
    string? ItemName,
    string? Specifications,
    string Source,
    string PriceBasis,
    string? QuotedBatchQuantity,
    string? QuantityFrom,
    string? QuantityTo,
    string Amount,
    string Currency,
    string TaxTreatment,
    DateOnly QuotedOn,
    DateOnly? ValidFrom,
    DateOnly? ValidTo);

public sealed record QuotationVersionResponse(
    Guid Id,
    int Sequence,
    bool IsCurrent,
    string? Specifications,
    string Source,
    string PriceBasis,
    string? QuotedBatchQuantity,
    string? QuantityFrom,
    string? QuantityTo,
    string Amount,
    string Currency,
    string TaxTreatment,
    DateOnly QuotedOn,
    DateOnly? ValidFrom,
    DateOnly? ValidTo,
    string? Inclusions,
    string? Exclusions,
    string? Notes,
    DateTimeOffset RecordedAt);

/// <summary>
/// Same supplier and item facts as <see cref="QuotationSummaryResponse"/>: identifier, name, and supplier active flag.
/// </summary>
public sealed record QuotationDetailResponse(
    Guid Id,
    int Version,
    Guid SupplierId,
    string SupplierName,
    bool SupplierActive,
    Guid? ItemId,
    string? ItemName,
    QuotationVersionResponse Current);

public sealed record InternalRateSummaryResponse(
    Guid Id,
    int Version,
    int Sequence,
    string Kind,
    string Name,
    string PriceBasis,
    string Amount,
    string Currency,
    DateOnly RecordedOn,
    DateOnly? ValidFrom,
    DateOnly? ValidTo);

public sealed record InternalRateVersionResponse(
    Guid Id,
    int Sequence,
    bool IsCurrent,
    string Name,
    string PriceBasis,
    string Amount,
    string Currency,
    DateOnly RecordedOn,
    DateOnly? ValidFrom,
    DateOnly? ValidTo,
    string? Notes,
    DateTimeOffset RecordedAt);

public sealed record InternalRateDetailResponse(
    Guid Id,
    int Version,
    string Kind,
    InternalRateVersionResponse Current);

/// <summary>Supplier directory row for a caller who can view partners: id, name, and active flag only.</summary>
public sealed record SupplierOptionResponse(Guid Id, string Name, bool Active);

/// <summary>Catalog directory row for a caller who can view or manage parameters: id and name only.</summary>
public sealed record ItemOptionResponse(Guid Id, string Name);
