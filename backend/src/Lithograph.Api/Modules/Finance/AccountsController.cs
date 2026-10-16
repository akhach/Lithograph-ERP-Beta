using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/accounts")]
public sealed class AccountsController(IAccountAdministration accounts, ICallerAccess callers) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<AccountListResponse> List(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await accounts.ListAsync(await RequireCallerAsync(cancellationToken), search, page, pageSize, cancellationToken);

    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PermissionCatalog.ManageAccountsCode)]
    public async Task<AccountResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await accounts.ResolveAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpGet("{accountId:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<AccountResponse> Get(Guid accountId, CancellationToken cancellationToken) =>
        await accounts.ReadAsync(await RequireCallerAsync(cancellationToken), accountId, cancellationToken);

    [HttpGet("{accountId:guid}/history")]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<AccountHistoryResponse> History(
        Guid accountId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await accounts.HistoryAsync(await RequireCallerAsync(cancellationToken), accountId, page, pageSize, cancellationToken);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PermissionCatalog.ManageAccountsCode)]
    public async Task<AccountResponse> Create([FromBody] AccountBody request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await accounts.CreateAsync(
            await RequireCallerAsync(cancellationToken),
            new AccountInput(
                request.Name,
                request.Kind,
                request.Currency,
                request.OpeningAmount,
                request.OpeningOn,
                request.ResponsibleEmployeeId),
            idempotencyKey,
            cancellationToken);
    }

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class AccountBody
    {
        public Guid? IdempotencyKey { get; set; }

        public string? Name { get; set; }

        public string? Kind { get; set; }

        public string? Currency { get; set; }

        public string? OpeningAmount { get; set; }

        public string? OpeningOn { get; set; }

        public Guid? ResponsibleEmployeeId { get; set; }
    }
}
