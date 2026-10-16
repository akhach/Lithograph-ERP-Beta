using System.Text.Json.Serialization;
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
    RuntimeRateFactResponse? Rate,
    bool? Released = null,
    bool AgreedPriceEligible = false);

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
    bool CostBasisConfirmed,
    Guid? SupplierId = null,
    string? SupplierName = null,
    bool? SupplierActive = null,
    Guid? ItemId = null,
    string? ItemName = null,
    string? RateName = null,
    DateTimeOffset? AuthorizedAt = null,
    bool Reused = false,
    string? QuantityUnit = null);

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

public sealed record PurchaseRateOptionResponse(
    Guid PriceId,
    Guid VersionId,
    int Sequence,
    bool IsCurrent,
    Guid SupplierId,
    string SupplierName,
    bool SupplierActive,
    string Amount,
    string Currency,
    string PriceBasis,
    string QuantityUnit,
    string? QuotedBatchQuantity,
    string? QuantityFrom,
    string? QuantityTo,
    string TaxTreatment,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PurchaseId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PurchaseLineId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? PurchasedOn,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SourceSpecifications);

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

    Task<RateOptionPage<PurchaseRateOptionResponse>> ListPurchasePriceVersionsAsync(Caller actor, string? search, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<SavedCalculationResponse> SaveAsync(Caller actor, Guid orderId, SaveCalculationCommand command, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<CalculationHistoryPage> ListResultsAsync(Caller actor, Guid orderId, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<SavedCalculationResponse> ReadResultAsync(Caller actor, Guid orderId, int sequence, CancellationToken cancellationToken = default);

    Task<ReleasedSellingPrice> ReadReleasedSellingPriceAsync(
        Caller actor,
        Guid orderId,
        Guid resultId,
        string outputFieldId,
        CancellationToken cancellationToken = default);

    Task<OrderEstimateResponse> ReadOrderEstimateAsync(Caller actor, Guid orderId, CancellationToken cancellationToken = default);

    Task<ProjectEstimateResponse> ReadProjectEstimateAsync(Caller actor, Guid projectId, CancellationToken cancellationToken = default);
}

/// <summary>
/// The saved-calculation state used by an order or project cost card.
/// An amount is present only when the pinned template version designates one calculated number and that saved output has a numeric value.
/// </summary>
public static class JobEstimateStates
{
    public const string Missing = "missing";

    public const string PreviousOrderType = "previous_order_type";

    public const string Undesignated = "undesignated";

    public const string Unavailable = "unavailable";

    public const string Saved = "saved";

    public const string NotDerived = "not_derived";
}

public sealed record OrderEstimateResponse(
    string Status,
    int? ResultSequence,
    string? OrderTypeName,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Amount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Unit = null);

/// <summary>A test seam. Production does nothing. It pauses an order estimate read after the order type is loaded.</summary>
public interface IOrderEstimateReadFault
{
    Task AfterOrderLoadedAsync(CancellationToken cancellationToken);
}

public sealed class NoOrderEstimateReadFault : IOrderEstimateReadFault
{
    public Task AfterOrderLoadedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public sealed record ProjectEstimateResponse(string Status);

/// <summary>The exact amount read from one immutable saved output. The client does not supply it.</summary>
public sealed record ReleasedSellingPrice(Guid ResultId, string FieldId, decimal Amount);

public static class CalculationAcceptance
{
    public const string WrongOrder = "This calculation does not belong to this order.";

    public const string MissingOutput = "This calculation does not have that output.";

    public const string NotSellingPrice = "Choose a released selling price.";

    public const string NotReleased = "This selling price is not released.";

    public const string NoValue = "This selling price has no value.";

    public const string NotCalculated = "This selling price could not be calculated.";

    public const string NotWholeAmount = "Enter a whole AMD amount from 1 to 999,999,999,999.";

    public const string NotAmd = "Agreed prices are in AMD.";

    public const string EarlierResultNotDecided =
        "Whether an earlier calculation or a calculation for a previous order type can be accepted is not decided.";
}

/// <summary>The client names inputs and stored rate versions. It does not send results, amounts, or authorization.</summary>
public sealed record SaveCalculationCommand(
    int ExpectedSequence,
    int ExpectedOrderVersion,
    Guid TemplateVersionId,
    IReadOnlyList<RuntimeInputWrite> Inputs,
    IReadOnlyList<RuntimeRateSelectionWrite> Selections);

public sealed record CalculationHistoryPage(
    IReadOnlyList<CalculationHistoryItemResponse> Items,
    int Page,
    int PageSize,
    int Total,
    int LatestSequence);

public sealed record CalculationHistoryItemResponse(
    int Sequence,
    bool IsCurrent,
    Guid OrderTypeId,
    string OrderTypeName,
    bool PreviousType,
    Guid TemplateVersionId,
    int EngineMajor,
    int EngineMinor,
    string EngineVersion,
    DateTimeOffset CalculatedAt);

public sealed record SavedCalculationResponse(
    Guid OrderId,
    Guid ResultId,
    int Sequence,
    bool IsCurrent,
    Guid OrderTypeId,
    string OrderTypeName,
    bool PreviousType,
    Guid TemplateVersionId,
    int EngineMajor,
    int EngineMinor,
    string EngineVersion,
    DateTimeOffset CalculatedAt,
    RuntimeStateResponse[] Fields);

/// <summary>A test seam. Production does nothing. A throw after the result flush rolls the save back.</summary>
public interface ICalculationSaveFault
{
    void AfterResultFlush();

    Task AfterResultHeldAsync(CancellationToken cancellationToken);
}

public sealed class NoCalculationSaveFault : ICalculationSaveFault
{
    public void AfterResultFlush()
    {
    }

    public Task AfterResultHeldAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
