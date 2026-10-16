using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/transfers")]
public sealed class TransfersController(ITransferAdministration transfers, ICallerAccess callers) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<TransferListResponse> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await transfers.ListAsync(await RequireCallerAsync(cancellationToken), page, pageSize, cancellationToken);

    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PermissionCatalog.TransferBetweenAccountsCode)]
    public async Task<TransferResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await transfers.ResolveAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpGet("{transferId:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<TransferResponse> Get(Guid transferId, CancellationToken cancellationToken) =>
        await transfers.ReadAsync(await RequireCallerAsync(cancellationToken), transferId, cancellationToken);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PermissionCatalog.TransferBetweenAccountsCode)]
    public async Task<TransferResponse> Create([FromBody] TransferBody request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await transfers.CreateAsync(
            await RequireCallerAsync(cancellationToken),
            new TransferInput(
                request.SourceAccountId,
                request.DestinationAccountId,
                request.Amount,
                request.Currency,
                request.BusinessOn,
                request.Note,
                request.CompletionDeclared),
            idempotencyKey,
            cancellationToken);
    }

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class TransferBody
    {
        public Guid? IdempotencyKey { get; set; }

        public Guid? SourceAccountId { get; set; }

        public Guid? DestinationAccountId { get; set; }

        public string? Amount { get; set; }

        public string? Currency { get; set; }

        public string? BusinessOn { get; set; }

        public string? Note { get; set; }

        public bool? CompletionDeclared { get; set; }
    }
}
