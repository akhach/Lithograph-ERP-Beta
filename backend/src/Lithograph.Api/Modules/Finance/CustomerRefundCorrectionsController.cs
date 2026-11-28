using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/customer-refund-corrections")]
public sealed class CustomerRefundCorrectionsController(
    ICustomerRefundCorrections corrections,
    ICallerAccess callers) : ControllerBase
{
    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<CustomerRefundCorrectionResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await corrections.ResolveAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpGet("orders/{orderId:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<CustomerRefundCorrectionList> ReadOrder(Guid orderId, CancellationToken cancellationToken) =>
        await corrections.ReadOrderAsync(await RequireCallerAsync(cancellationToken), orderId, cancellationToken);

    [HttpGet("projects/{projectId:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<CustomerRefundCorrectionList> ReadProject(Guid projectId, CancellationToken cancellationToken) =>
        await corrections.ReadProjectAsync(await RequireCallerAsync(cancellationToken), projectId, cancellationToken);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<CustomerRefundCorrectionResponse> Create(
        [FromBody] CorrectionBody request,
        CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await corrections.CreateAsync(
            await RequireCallerAsync(cancellationToken),
            new CustomerRefundCorrectionInput(
                request.TargetRefundId,
                request.TargetCorrectionId,
                request.Action,
                request.AccountId,
                request.Amount,
                request.BusinessOn,
                request.Reason,
                request.CorrectionDeclared,
                request.DecisionId),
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

        public Guid? AccountId { get; set; }

        public string? Amount { get; set; }

        public string? BusinessOn { get; set; }

        public string? Reason { get; set; }

        public bool? CorrectionDeclared { get; set; }

        public Guid? DecisionId { get; set; }
    }
}
