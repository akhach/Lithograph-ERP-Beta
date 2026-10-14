using Lithograph.Application.Modules.Access;

namespace Lithograph.Application.Modules.Calculation;

/// <summary>
/// Runtime calculator for an order or for an unsaved new order (C7a).
/// These responses are not designer responses: formulas, restricted values, and restricted identifiers are omitted.
/// </summary>
public sealed record RuntimeCalculatorResponse(
    Guid? OrderId,
    Guid OrderTypeId,
    Guid TemplateId,
    Guid TemplateVersionId,
    int EngineMajor,
    int EngineMinor,
    string EngineVersion,
    RuntimeFieldResponse[] Fields);

public sealed record RuntimeFieldResponse(
    string FieldId,
    string? Key,
    string Label,
    string Role,
    string? Kind,
    string? Unit,
    int? InputDecimalPlaces,
    string? RateSourceKind,
    string? RateBasis);

public sealed record RuntimeEvaluationWrite(
    Guid TemplateVersionId,
    IReadOnlyList<RuntimeInputWrite>? Inputs,
    IReadOnlyList<RuntimeRateSelectionWrite>? Selections);

public sealed record RuntimeInputWrite(string? FieldId, string? Value);

/// <summary>The client names a stored version. It does not send an amount or claim that a selection was authorized.</summary>
public sealed record RuntimeRateSelectionWrite(
    string? FieldId,
    string? SourceKind,
    Guid VersionId,
    bool QuantityUnitConfirmed,
    bool CostBasisConfirmed);

public sealed record RuntimeEvaluationResponse(
    bool OrderCalculation,
    Guid? OrderId,
    Guid OrderTypeId,
    Guid TemplateId,
    Guid TemplateVersionId,
    int EngineMajor,
    int EngineMinor,
    string EngineVersion,
    RuntimeStateResponse[] Fields);

public sealed record RuntimeStateResponse(
    string FieldId,
    string? Key,
    string Label,
    string Role,
    string State,
    string? Value,
    string? Unit,
    string? Code,
    string? Message,
    string? Provenance,
    RuntimeRateFactResponse? Rate);

/// <summary>
/// Facts a caller who may view supplier prices can see. Validity dates are the recorded dates.
/// A missing date is not a statement that the quotation is valid.
/// </summary>
public sealed record RuntimeRateFactResponse(
    string SourceKind,
    Guid VersionId,
    int Sequence,
    string Amount,
    string Currency,
    string PriceBasis,
    string? QuotedBatchQuantity,
    string? QuantityFrom,
    string? QuantityTo,
    string? TaxTreatment,
    string? ValidFrom,
    string? ValidTo,
    bool QuantityUnitConfirmed,
    bool CostBasisConfirmed);

public sealed record RateOptionPage<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

/// <summary>
/// Supplier and item facts match the quotation summary: identifier, name, and whether the supplier is active.
/// A missing item is left empty. Phone, email, stage, contacts, and catalog parameter values are not included.
/// </summary>
public sealed record QuotationRateOptionResponse(
    Guid QuotationId,
    Guid VersionId,
    int Sequence,
    bool IsCurrent,
    Guid SupplierId,
    string SupplierName,
    bool SupplierActive,
    Guid? ItemId,
    string? ItemName,
    string Currency,
    string PriceBasis,
    string? QuotedBatchQuantity,
    string? QuantityFrom,
    string? QuantityTo,
    string TaxTreatment,
    string? ValidFrom,
    string? ValidTo,
    string Amount);

public sealed record InternalRateOptionResponse(
    Guid RateId,
    Guid VersionId,
    int Sequence,
    bool IsCurrent,
    string Kind,
    string Name,
    string Currency,
    string PriceBasis,
    string? ValidFrom,
    string? ValidTo,
    string Amount);

public interface IOrderCalculation
{
    Task<RuntimeCalculatorResponse> LoadForOrderAsync(Caller actor, Guid orderId, CancellationToken cancellationToken = default);

    Task<RuntimeCalculatorResponse> LoadForOrderTypeAsync(Caller actor, Guid orderTypeId, CancellationToken cancellationToken = default);

    Task<RuntimeEvaluationResponse> EvaluateOrderAsync(Caller actor, Guid orderId, RuntimeEvaluationWrite request, CancellationToken cancellationToken = default);

    Task<RuntimeEvaluationResponse> EvaluateOrderTypeAsync(Caller actor, Guid orderTypeId, RuntimeEvaluationWrite request, CancellationToken cancellationToken = default);

    Task<RateOptionPage<QuotationRateOptionResponse>> ListQuotationVersionsAsync(Caller actor, string? search, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<RateOptionPage<InternalRateOptionResponse>> ListInternalRateVersionsAsync(Caller actor, string? search, int page, int pageSize, CancellationToken cancellationToken = default);
}
