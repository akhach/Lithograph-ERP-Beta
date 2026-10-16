using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/receipt-allocations")]
public sealed class ReceiptAllocationsController(IReceiptAdministration receipts, ICallerAccess callers) : ControllerBase
{
    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewCustomerMoneyCode)]
    [Authorize(Policy = PermissionCatalog.AllocateCustomerReceiptsCode)]
    public async Task<ReceiptResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await receipts.ResolveAllocationAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.ViewCustomerMoneyCode)]
    [Authorize(Policy = PermissionCatalog.AllocateCustomerReceiptsCode)]
    public async Task<ReceiptResponse> Create([FromBody] AllocationBody request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await receipts.AllocateAsync(
            await RequireCallerAsync(cancellationToken),
            new AllocationCommandInput(
                request.ReceiptId,
                request.Action,
                request.Lines?.Select(line => new AllocationInput(line.ObligationId, line.Amount)).ToArray()),
            idempotencyKey,
            cancellationToken);
    }

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class AllocationBody
    {
        public Guid? IdempotencyKey { get; set; }

        public Guid? ReceiptId { get; set; }

        public string? Action { get; set; }

        public List<ReceiptsController.AllocationBody>? Lines { get; set; }
    }
}
