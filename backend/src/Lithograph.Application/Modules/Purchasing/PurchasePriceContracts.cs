using System.Text.Json.Serialization;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;

namespace Lithograph.Application.Modules.Purchasing;

public interface IPurchasePrices
{
    Task<Guid> SaveAsync(ICommandContext context, Caller actor, PurchasePriceDraft draft, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<PurchasePriceDetailResponse> ReadAsync(Caller actor, Guid priceId, CancellationToken cancellationToken = default);

    Task<PurchasePriceDetailResponse?> FindByLineAsync(Caller actor, Guid purchaseLineId, CancellationToken cancellationToken = default);

    Task<PurchasingPage<PurchasePriceSummaryResponse>> ListAsync(Caller actor, string? search, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<PurchasingPage<PurchasePriceVersionResponse>> ListVersionsAsync(Caller actor, Guid priceId, int page, int pageSize, CancellationToken cancellationToken = default);
}

public sealed record PurchasePriceInput(
    Guid PurchaseId,
    Guid PurchaseLineId,
    int ExpectedVersion,
    string? Amount,
    string? Currency,
    string? PriceBasis,
    string? QuantityUnit,
    string? QuotedBatchQuantity,
    string? QuantityFrom,
    string? QuantityTo,
    string? TaxTreatment);

public sealed record PurchasePriceDraft(
    Guid PurchaseId,
    Guid PurchaseLineId,
    int ExpectedVersion,
    decimal Amount,
    string Currency,
    string PriceBasis,
    string QuantityUnit,
    decimal? QuotedBatchQuantity,
    decimal? QuantityFrom,
    decimal? QuantityTo,
    string TaxTreatment);

public sealed record PurchasePriceVersionResponse(
    Guid Id,
    int Sequence,
    bool IsCurrent,
    string SourceKind,
    string Amount,
    string Currency,
    string PriceBasis,
    string QuantityUnit,
    string? QuotedBatchQuantity,
    string? QuantityFrom,
    string? QuantityTo,
    string TaxTreatment,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? SourceLineSortOrder,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SourceQuantity,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SourceQuantityUnit,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SourcePriceBasis,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SourceUnitPrice,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SourceLineTotal,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SourceSpecifications,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? PurchasedOn,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? PurchaseHadCorrection,
    DateTimeOffset RecordedAt);

public sealed record PurchasePriceSummaryResponse(
    Guid Id,
    int Version,
    int Sequence,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PurchaseId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PurchaseLineId,
    Guid SupplierId,
    string SupplierName,
    bool SupplierActive,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? PurchasedOn,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? SourceLineSortOrder,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SourceSpecifications,
    string Amount,
    string Currency,
    string PriceBasis,
    string QuantityUnit,
    string? QuotedBatchQuantity,
    string? QuantityFrom,
    string? QuantityTo,
    string TaxTreatment,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? PurchaseHadCorrection,
    string SourceKind);

public sealed record PurchasePriceDetailResponse(
    Guid Id,
    int Version,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PurchaseId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PurchaseLineId,
    Guid SupplierId,
    string SupplierName,
    bool SupplierActive,
    PurchasePriceVersionResponse Current);
