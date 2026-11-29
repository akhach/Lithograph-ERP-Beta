using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/reimbursement-payouts")]
[Authorize(Policy = PermissionCatalog.ViewEmployeeMoneyCode)]
public sealed class ReimbursementPayoutsController(IReimbursementPayouts payouts, ICallerAccess callers) : ControllerBase
{
    [HttpGet("reimbursements")]
    public async Task<ReimbursementPage> List([FromQuery] Guid? employeeId = null, [FromQuery] string? search = null,
        [FromQuery] bool outstandingOnly = true, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken token = default) =>
        await payouts.ListAsync(await CallerAsync(token), employeeId, search, outstandingOnly, page, pageSize, token);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.RecordReimbursementPayoutsCode)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<ReimbursementReceipt> Record([FromBody] ReimbursementPayoutInput input, CancellationToken token) =>
        await payouts.RecordAsync(await CallerAsync(token), input, token);

    [HttpGet("recoveries/{key:guid}")]
    [Authorize(Policy = PermissionCatalog.RecordReimbursementPayoutsCode)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<ReimbursementReceipt> Recover(Guid key, CancellationToken token) =>
        await payouts.RecoverAsync(await CallerAsync(token), key, token);

    private async Task<Caller> CallerAsync(CancellationToken token) => await callers.GetAsync(token)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);
}
