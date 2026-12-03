using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/accounts/{accountId:guid}/balance-checks")]
[Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
[Authorize(Policy = BalanceCheckAccess.View)]
public sealed class BalanceChecksController(IBalanceChecks checks, ICallerAccess callers) : ControllerBase
{
    [HttpPost("preview")]
    public async Task<BalanceReview> Preview(Guid accountId, PreviewBalanceCheck request, CancellationToken ct) =>
        await checks.PreviewAsync(await Actor(ct), accountId, request, ct);

    [HttpPost]
    [Authorize(Policy = BalanceCheckAccess.Save)]
    public async Task<SavedObservation> Save(Guid accountId, SaveBalanceCheck request, CancellationToken ct) =>
        await checks.SaveAsync(await Actor(ct), accountId, request, ct);

    [HttpGet]
    public async Task<IReadOnlyList<SavedObservation>> List(Guid accountId, [FromQuery] int page = 1, CancellationToken ct = default) =>
        await checks.ListAsync(await Actor(ct), accountId, page, ct);

    [HttpGet("{id:guid}")]
    public async Task<BalanceCheckDetail> Detail(Guid accountId, Guid id, CancellationToken ct) =>
        await checks.DetailAsync(await Actor(ct), accountId, id, ct);

    [HttpGet("recoveries/{key:guid}")]
    [Authorize(Policy = BalanceCheckAccess.Save)]
    public async Task<SavedObservation> Recover(Guid accountId, Guid key, CancellationToken ct) =>
        await checks.RecoverAsync(await Actor(ct), accountId, key, ct);

    private async Task<Caller> Actor(CancellationToken ct) => await callers.GetAsync(ct)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", 401);
}
