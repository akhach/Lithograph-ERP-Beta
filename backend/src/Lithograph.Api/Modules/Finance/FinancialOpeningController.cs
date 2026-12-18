using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/opening")]
[Authorize(Policy = PermissionCatalog.ManageAccountsCode)]
public sealed class FinancialOpeningController(IFinancialOpening opening, ICallerAccess callers) : ControllerBase
{
    [HttpGet]
    public async Task<OpeningReview> Review(CancellationToken ct) => await opening.ReadAsync(await Actor(ct), ct);

    [HttpPost("draft")]
    public async Task<OpeningReview> Save(SaveOpening request, CancellationToken ct) =>
        await opening.SaveAsync(await Actor(ct), request, ct);

    [HttpPost("confirm")]
    public async Task<OpeningReview> Confirm(ConfirmOpening request, CancellationToken ct) =>
        await opening.ConfirmAsync(await Actor(ct), request, ct);

    [HttpPost("corrections")]
    public async Task<OpeningReview> Correct(CorrectOpening request, CancellationToken ct) =>
        await opening.CorrectAsync(await Actor(ct), request, ct);

    private async Task<Caller> Actor(CancellationToken ct) => await callers.GetAsync(ct)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", 401);
}
