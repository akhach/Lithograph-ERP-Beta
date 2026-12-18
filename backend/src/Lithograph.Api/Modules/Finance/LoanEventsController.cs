using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/loan-events")]
[Authorize(Policy = LoanAccess.View)]
public sealed class LoanEventsController(ILoanEvents loans, ICallerAccess callers) : ControllerBase
{
    [HttpPost]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = LoanAccess.Record)]
    public async Task<LoanReceipt> Record(RecordLoanEvent input, CancellationToken ct) =>
        await loans.RecordAsync(await Actor(ct), input, ct);

    [HttpGet("recoveries/{key:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = LoanAccess.Record)]
    public async Task<LoanReceipt> Recover(Guid key, CancellationToken ct) =>
        await loans.RecoverAsync(await Actor(ct), key, ct);

    [HttpGet("{id:guid}")]
    public async Task<LoanDetail> Detail(Guid id, CancellationToken ct) =>
        await loans.DetailAsync(await Actor(ct), id, ct);

    [HttpGet("loans")]
    public async Task<LoanBalance[]> Loans(CancellationToken ct) =>
        await loans.LoansAsync(await Actor(ct), ct);

    private async Task<Caller> Actor(CancellationToken ct) => await callers.GetAsync(ct)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", 401);
}
