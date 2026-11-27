using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/customer-refunds")]
public sealed class CustomerRefundsController(ICustomerRefunds refunds, ICallerAccess callers) : ControllerBase
{
    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.RecordCustomerRefundsCode)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PermissionCatalog.ViewCustomerMoneyCode)]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    public async Task<CustomerRefundResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await refunds.ResolveAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpGet("orders/{orderId:guid}")]
    [Authorize(Policy = PermissionCatalog.RecordCustomerRefundsCode)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PermissionCatalog.ViewCustomerMoneyCode)]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    public async Task<CustomerRefundFacts> ReadOrder(Guid orderId, CancellationToken cancellationToken) =>
        await refunds.ReadOrderAsync(await RequireCallerAsync(cancellationToken), orderId, cancellationToken);

    [HttpGet("projects/{projectId:guid}")]
    [Authorize(Policy = PermissionCatalog.RecordCustomerRefundsCode)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PermissionCatalog.ViewCustomerMoneyCode)]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    public async Task<CustomerRefundFacts> ReadProject(Guid projectId, CancellationToken cancellationToken) =>
        await refunds.ReadProjectAsync(await RequireCallerAsync(cancellationToken), projectId, cancellationToken);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.RecordCustomerRefundsCode)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PermissionCatalog.ViewCustomerMoneyCode)]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    public async Task<CustomerRefundResponse> Create([FromBody] RefundBody request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await refunds.CreateAsync(
            await RequireCallerAsync(cancellationToken),
            new CustomerRefundInput(request.DecisionId, request.AccountId, request.Amount, request.BusinessOn),
            idempotencyKey,
            cancellationToken);
    }

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class RefundBody
    {
        public Guid? IdempotencyKey { get; set; }

        public Guid? DecisionId { get; set; }

        public Guid? AccountId { get; set; }

        public string? Amount { get; set; }

        public string? BusinessOn { get; set; }
    }
}
