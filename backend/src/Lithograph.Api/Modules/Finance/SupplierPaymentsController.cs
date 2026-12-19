using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/supplier-payments")]
public sealed class SupplierPaymentsController(ISupplierPayments payments, ICallerAccess callers) : ControllerBase
{
    [HttpGet("debts")]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<IReadOnlyList<SupplierDebtOption>> Debts(CancellationToken ct) =>
        await payments.ListDebtsAsync(await RequireCallerAsync(ct), ct);

    [HttpGet("debts/{sourceId:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<SupplierDebtDetail> Debt(Guid sourceId, CancellationToken ct) =>
        await payments.ReadDebtAsync(await RequireCallerAsync(ct), sourceId, ct);

    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.RecordSupplierPaymentsCode)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<SupplierPaymentResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await payments.ResolveAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.RecordSupplierPaymentsCode)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<SupplierPaymentResponse> Create([FromBody] SupplierPaymentBody request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await payments.CreateAsync(
            await RequireCallerAsync(cancellationToken),
            new SupplierPaymentInput(request.PurchaseId, request.AccountId, request.Amount, request.BusinessOn),
            idempotencyKey,
            cancellationToken);
    }

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class SupplierPaymentBody
    {
        public Guid? IdempotencyKey { get; set; }

        public Guid? PurchaseId { get; set; }

        public Guid? AccountId { get; set; }

        public string? Amount { get; set; }

        public string? BusinessOn { get; set; }
    }
}
