using Lithograph.Api.Authentication;
using Lithograph.Application.Coordination;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Purchasing;

[ApiController]
[Route("api/purchasing/purchases")]
public sealed class PurchasesController(RecordPurchaseWorkflow purchases, IPurchaseRecords records, ICallerAccess callers) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<PurchasingPage<PurchaseSummaryResponse>> List(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await records.ListAsync(await RequireCallerAsync(cancellationToken), search, page, pageSize, cancellationToken);

    [HttpGet("{purchaseId:guid}")]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<PurchaseDetailResponse> Get(Guid purchaseId, CancellationToken cancellationToken) =>
        await purchases.ReadAsync(await RequireCallerAsync(cancellationToken), purchaseId, cancellationToken);

    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<PurchaseDetailResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await purchases.ResolveAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpGet("supplier-options")]
    [Authorize(Policy = PermissionCatalog.RecordPurchasesCode)]
    public async Task<PurchasingPage<SupplierOptionResponse>> SupplierOptions(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await records.ListSuppliersAsync(await RequireCallerAsync(cancellationToken), search, page, pageSize, cancellationToken);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.RecordPurchasesCode)]
    public async Task<PurchaseDetailResponse> Create([FromBody] PurchaseBody request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await purchases.RecordAsync(
            await RequireCallerAsync(cancellationToken),
            new PurchaseInput(
                request.SupplierId,
                request.PurchasedOn,
                request.TaxState,
                request.RecoverableAmount,
                request.Lines?.Select(line => new PurchaseLineInput(
                    line.Specifications,
                    line.QuantityUnit,
                    line.PriceBasis,
                    line.Quantity,
                    line.UnitPrice,
                    line.LineTotal,
                    line.ConfirmDiscrepancy,
                    line.DiscrepancyReason)).ToArray()),
            idempotencyKey,
            cancellationToken);
    }

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class PurchaseBody
    {
        public Guid SupplierId { get; set; }

        public DateOnly? PurchasedOn { get; set; }

        public string? TaxState { get; set; }

        public string? RecoverableAmount { get; set; }

        public Guid? IdempotencyKey { get; set; }

        public PurchaseLineBody[]? Lines { get; set; }
    }

    public sealed class PurchaseLineBody
    {
        public string? Specifications { get; set; }

        public string? QuantityUnit { get; set; }

        public string? PriceBasis { get; set; }

        public string? Quantity { get; set; }

        public string? UnitPrice { get; set; }

        public string? LineTotal { get; set; }

        public bool ConfirmDiscrepancy { get; set; }

        public string? DiscrepancyReason { get; set; }
    }
}
