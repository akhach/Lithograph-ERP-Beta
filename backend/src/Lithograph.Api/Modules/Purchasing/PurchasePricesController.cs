using Lithograph.Api.Authentication;
using Lithograph.Application.Coordination;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Purchasing;

[ApiController]
[Route("api/purchasing/purchase-prices")]
public sealed class PurchasePricesController(SavePurchasePriceWorkflow prices, IPurchasePrices records, ICallerAccess callers) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = PurchasingPolicies.ReadPrices)]
    public async Task<PurchasingPage<PurchasePriceSummaryResponse>> List(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await records.ListAsync(await RequireCallerAsync(cancellationToken), search, page, pageSize, cancellationToken);

    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize]
    public async Task<PurchasePriceDetailResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await prices.ResolveAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpGet("by-line/{purchaseLineId:guid}")]
    [Authorize]
    public async Task<PurchasePriceDetailResponse> ByLine(Guid purchaseLineId, CancellationToken cancellationToken)
    {
        var caller = await RequireCallerAsync(cancellationToken);
        return await prices.FindByLineAsync(caller, purchaseLineId, cancellationToken)
            ?? throw new RequestException(ErrorCodes.NotFound, "No supplier price is recorded for that purchase line.", StatusCodes.Status404NotFound);
    }

    [HttpGet("{priceId:guid}")]
    [Authorize(Policy = PurchasingPolicies.ReadPrices)]
    public async Task<PurchasePriceDetailResponse> Get(Guid priceId, CancellationToken cancellationToken) =>
        await records.ReadAsync(await RequireCallerAsync(cancellationToken), priceId, cancellationToken);

    [HttpGet("{priceId:guid}/versions")]
    [Authorize(Policy = PurchasingPolicies.ReadPrices)]
    public async Task<PurchasingPage<PurchasePriceVersionResponse>> Versions(
        Guid priceId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await records.ListVersionsAsync(await RequireCallerAsync(cancellationToken), priceId, page, pageSize, cancellationToken);

    [HttpPost]
    [Authorize]
    public async Task<PurchasePriceDetailResponse> Save([FromBody] PurchasePriceBody request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await prices.SaveAsync(
            await RequireCallerAsync(cancellationToken),
            new PurchasePriceInput(
                request.PurchaseId,
                request.PurchaseLineId,
                request.ExpectedVersion,
                request.Amount,
                request.Currency,
                request.PriceBasis,
                request.QuantityUnit,
                request.QuotedBatchQuantity,
                request.QuantityFrom,
                request.QuantityTo,
                request.TaxTreatment),
            idempotencyKey,
            cancellationToken);
    }

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class PurchasePriceBody
    {
        public Guid PurchaseId { get; set; }

        public Guid PurchaseLineId { get; set; }

        public int ExpectedVersion { get; set; }

        public string? Amount { get; set; }

        public string? Currency { get; set; }

        public string? PriceBasis { get; set; }

        public string? QuantityUnit { get; set; }

        public string? QuotedBatchQuantity { get; set; }

        public string? QuantityFrom { get; set; }

        public string? QuantityTo { get; set; }

        public string? TaxTreatment { get; set; }

        public Guid? IdempotencyKey { get; set; }
    }
}
