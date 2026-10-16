using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/receipts")]
public sealed class ReceiptsController(IReceiptAdministration receipts, ICallerAccess callers) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = FinancePolicies.ReadReceipts)]
    public async Task<ReceiptListResponse> List(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await receipts.ListAsync(await RequireCallerAsync(cancellationToken), search, page, pageSize, cancellationToken);

    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PermissionCatalog.ViewCustomerMoneyCode)]
    [Authorize(Policy = PermissionCatalog.RecordCustomerReceiptsCode)]
    public async Task<ReceiptResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await receipts.ResolveAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpGet("customers")]
    [Authorize(Policy = PermissionCatalog.ViewCustomerMoneyCode)]
    public async Task<ReceiptCustomerListResponse> Customers(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await receipts.SearchCustomersAsync(await RequireCallerAsync(cancellationToken), search, page, pageSize, cancellationToken);

    [HttpGet("{receiptId:guid}")]
    [Authorize(Policy = FinancePolicies.ReadReceipts)]
    public async Task<ReceiptResponse> Get(Guid receiptId, CancellationToken cancellationToken) =>
        await receipts.ReadAsync(await RequireCallerAsync(cancellationToken), receiptId, cancellationToken);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PermissionCatalog.ViewCustomerMoneyCode)]
    [Authorize(Policy = PermissionCatalog.RecordCustomerReceiptsCode)]
    public async Task<ReceiptResponse> Create([FromBody] ReceiptBody request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await receipts.CreateAsync(
            await RequireCallerAsync(cancellationToken),
            new ReceiptInput(
                request.AccountId,
                request.CustomerKind,
                request.CustomerId,
                request.Amount,
                request.Currency,
                request.BusinessOn,
                request.Note,
                request.ReceiptDeclared),
            idempotencyKey,
            cancellationToken);
    }

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class ReceiptBody
    {
        public Guid? IdempotencyKey { get; set; }

        public Guid? AccountId { get; set; }

        public string? CustomerKind { get; set; }

        public Guid? CustomerId { get; set; }

        public string? Amount { get; set; }

        public string? Currency { get; set; }

        public string? BusinessOn { get; set; }

        public string? Note { get; set; }

        public bool? ReceiptDeclared { get; set; }
    }
}
