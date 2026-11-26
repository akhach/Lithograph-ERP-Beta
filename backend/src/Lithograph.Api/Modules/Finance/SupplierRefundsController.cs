using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/supplier-refunds")]
public sealed class SupplierRefundsController(ISupplierRefunds refunds, ICallerAccess callers) : ControllerBase
{
    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.RecordSupplierRefundsCode)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<SupplierRefundResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await refunds.ResolveAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.RecordSupplierRefundsCode)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<SupplierRefundResponse> Create([FromBody] RefundBody request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await refunds.CreateAsync(
            await RequireCallerAsync(cancellationToken),
            new SupplierRefundInput(
                request.AdvanceId,
                request.AccountId,
                request.Amount,
                request.BusinessOn,
                request.SupplierId,
                request.PurchaseId),
            idempotencyKey,
            cancellationToken);
    }

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class RefundBody
    {
        public Guid? IdempotencyKey { get; set; }

        public Guid? AdvanceId { get; set; }

        public Guid? AccountId { get; set; }

        public string? Amount { get; set; }

        public string? BusinessOn { get; set; }

        public Guid? SupplierId { get; set; }

        public Guid? PurchaseId { get; set; }
    }
}

[ApiController]
[Route("api/finance/supplier-refund-corrections")]
public sealed class SupplierRefundCorrectionsController(ISupplierRefunds refunds, ICallerAccess callers) : ControllerBase
{
    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<SupplierRefundCorrectionResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await refunds.ResolveCorrectionAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<SupplierRefundCorrectionResponse> Create([FromBody] CorrectionBody request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await refunds.CorrectAsync(
            await RequireCallerAsync(cancellationToken),
            new SupplierRefundCorrectionInput(
                request.TargetRefundId,
                request.TargetCorrectionId,
                request.Action,
                request.Reason,
                request.CorrectionDeclared,
                request.AccountId,
                request.Amount,
                request.BusinessOn,
                request.SupplierId,
                request.PurchaseId),
            idempotencyKey,
            cancellationToken);
    }

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class CorrectionBody
    {
        public Guid? IdempotencyKey { get; set; }

        public Guid? TargetRefundId { get; set; }

        public Guid? TargetCorrectionId { get; set; }

        public string? Action { get; set; }

        public string? Reason { get; set; }

        public bool? CorrectionDeclared { get; set; }

        public Guid? AccountId { get; set; }

        public string? Amount { get; set; }

        public string? BusinessOn { get; set; }

        public Guid? SupplierId { get; set; }

        public Guid? PurchaseId { get; set; }
    }
}
