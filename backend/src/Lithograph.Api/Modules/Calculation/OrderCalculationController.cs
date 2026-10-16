using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Calculation;

[ApiController]
[Route("api/calculation")]
public sealed class OrderCalculationController(IOrderCalculation calculation, ICallerAccess callers) : ControllerBase
{
    [HttpGet("orders/{orderId:guid}/calculator")]
    [Authorize(Policy = PermissionCatalog.UseCalculatorCode)]
    public async Task<RuntimeCalculatorResponse> LoadOrder(Guid orderId, CancellationToken cancellationToken) =>
        await calculation.LoadForOrderAsync(await RequireCallerAsync(cancellationToken), orderId, cancellationToken);

    [HttpGet("order-types/{orderTypeId:guid}/calculator")]
    [Authorize(Policy = PermissionCatalog.UseCalculatorCode)]
    public async Task<RuntimeCalculatorResponse> LoadOrderType(Guid orderTypeId, CancellationToken cancellationToken) =>
        await calculation.LoadForOrderTypeAsync(await RequireCallerAsync(cancellationToken), orderTypeId, cancellationToken);

    [HttpPost("orders/{orderId:guid}/evaluations")]
    [Authorize(Policy = PermissionCatalog.UseCalculatorCode)]
    public async Task<RuntimeEvaluationResponse> EvaluateOrder(Guid orderId, [FromBody] EvaluationBody request, CancellationToken cancellationToken) =>
        await calculation.EvaluateOrderAsync(await RequireCallerAsync(cancellationToken), orderId, request.ToWrite(), cancellationToken);

    [HttpPost("order-types/{orderTypeId:guid}/evaluations")]
    [Authorize(Policy = PermissionCatalog.UseCalculatorCode)]
    public async Task<RuntimeEvaluationResponse> EvaluateOrderType(Guid orderTypeId, [FromBody] EvaluationBody request, CancellationToken cancellationToken) =>
        await calculation.EvaluateOrderTypeAsync(await RequireCallerAsync(cancellationToken), orderTypeId, request.ToWrite(), cancellationToken);

    [HttpGet("rate-options/quotations")]
    [Authorize(Policy = PermissionCatalog.UseCalculatorCode)]
    [Authorize(Policy = PermissionCatalog.ViewSupplierPricesCode)]
    public async Task<RateOptionPage<QuotationRateOptionResponse>> Quotations(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await calculation.ListQuotationVersionsAsync(await RequireCallerAsync(cancellationToken), search, page, pageSize, cancellationToken);

    [HttpPost("orders/{orderId:guid}/results")]
    [Authorize(Policy = PermissionCatalog.UseCalculatorCode)]
    public async Task<SavedCalculationResponse> Save(Guid orderId, [FromBody] SaveBody request, CancellationToken cancellationToken) =>
        await calculation.SaveAsync(
            await RequireCallerAsync(cancellationToken),
            orderId,
            CalculationSaveValidation.Normalize(
                request.ExpectedSequence,
                request.ExpectedOrderVersion,
                request.TemplateVersionId,
                request.Inputs?.Select(input => new RuntimeInputWrite(input.FieldId, input.Value)).ToArray(),
                request.Selections?.Select(selection => new RuntimeRateSelectionWrite(
                    selection.FieldId,
                    selection.SourceKind,
                    selection.VersionId,
                    selection.QuantityUnitConfirmed,
                    selection.CostBasisConfirmed)).ToArray()),
            RequireKey(),
            cancellationToken);

    [HttpGet("orders/{orderId:guid}/results")]
    [Authorize(Policy = PermissionCatalog.UseCalculatorCode)]
    public async Task<CalculationHistoryPage> List(
        Guid orderId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await calculation.ListResultsAsync(await RequireCallerAsync(cancellationToken), orderId, page, pageSize, cancellationToken);

    [HttpGet("orders/{orderId:guid}/results/{sequence:int}")]
    [Authorize(Policy = PermissionCatalog.UseCalculatorCode)]
    public async Task<SavedCalculationResponse> Read(Guid orderId, int sequence, CancellationToken cancellationToken) =>
        await calculation.ReadResultAsync(await RequireCallerAsync(cancellationToken), orderId, sequence, cancellationToken);

    [HttpGet("rate-options/internal-rates")]
    [Authorize(Policy = PermissionCatalog.UseCalculatorCode)]
    [Authorize(Policy = PermissionCatalog.ViewSupplierPricesCode)]
    public async Task<RateOptionPage<InternalRateOptionResponse>> InternalRates(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await calculation.ListInternalRateVersionsAsync(await RequireCallerAsync(cancellationToken), search, page, pageSize, cancellationToken);

    [HttpGet("rate-options/purchase-prices")]
    [Authorize(Policy = PermissionCatalog.UseCalculatorCode)]
    [Authorize(Policy = PermissionCatalog.ViewSupplierPricesCode)]
    public async Task<RateOptionPage<PurchaseRateOptionResponse>> PurchasePrices(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await calculation.ListPurchasePriceVersionsAsync(await RequireCallerAsync(cancellationToken), search, page, pageSize, cancellationToken);

    [HttpGet("orders/{orderId:guid}/estimated-cost")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    [Authorize(Policy = PermissionCatalog.ViewEstimatedCostCode)]
    public async Task<OrderEstimateResponse> OrderEstimate(Guid orderId, CancellationToken cancellationToken) =>
        await calculation.ReadOrderEstimateAsync(await RequireCallerAsync(cancellationToken), orderId, cancellationToken);

    [HttpGet("projects/{projectId:guid}/estimated-cost")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    [Authorize(Policy = PermissionCatalog.ViewEstimatedCostCode)]
    public async Task<ProjectEstimateResponse> ProjectEstimate(Guid projectId, CancellationToken cancellationToken) =>
        await calculation.ReadProjectEstimateAsync(await RequireCallerAsync(cancellationToken), projectId, cancellationToken);

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    private Guid RequireKey()
    {
        if (!Request.Headers.TryGetValue("Idempotency-Key", out var values)
            || values.Count != 1
            || !Guid.TryParse(values[0], out var key)
            || key == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return key;
    }

    public sealed class EvaluationBody
    {
        public Guid TemplateVersionId { get; set; }

        public InputBody[]? Inputs { get; set; }

        public SelectionBody[]? Selections { get; set; }

        public RuntimeEvaluationWrite ToWrite() => new(
            TemplateVersionId,
            Inputs?.Select(input => new RuntimeInputWrite(input.FieldId, input.Value)).ToArray(),
            Selections?.Select(selection => new RuntimeRateSelectionWrite(
                selection.FieldId,
                selection.SourceKind,
                selection.VersionId,
                selection.QuantityUnitConfirmed,
                selection.CostBasisConfirmed)).ToArray());
    }

    public sealed class InputBody
    {
        public string? FieldId { get; set; }

        public string? Value { get; set; }
    }

    public sealed class SaveBody
    {
        public int ExpectedSequence { get; set; }

        public int ExpectedOrderVersion { get; set; }

        public Guid TemplateVersionId { get; set; }

        public InputBody[]? Inputs { get; set; }

        public SelectionBody[]? Selections { get; set; }
    }

    public sealed class SelectionBody
    {
        public string? FieldId { get; set; }

        public string? SourceKind { get; set; }

        public Guid VersionId { get; set; }

        public bool QuantityUnitConfirmed { get; set; }

        public bool CostBasisConfirmed { get; set; }
    }
}
