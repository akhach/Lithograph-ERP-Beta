using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/salary-advances")]
[Authorize(Policy = SalaryAccess.View)]
public sealed class SalaryAdvancesController(ISalaryAdvances advances, ICallerAccess callers) : ControllerBase
{
    [HttpGet("recipients")]
    [Authorize(Policy = SalaryAccess.RecordAdvance)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<SalaryLookupPage<SalaryEmployeeOption>> Recipients(string? search = null, int page = 1, int pageSize = 50, CancellationToken ct = default) =>
        await advances.RecipientsAsync(await Actor(ct), search, page, pageSize, ct);

    [HttpGet]
    public async Task<SalaryLookupPage<AdvanceBalance>> List(Guid? employeeId = null, int page = 1, int pageSize = 50, CancellationToken ct = default) =>
        await advances.AdvancesAsync(await Actor(ct), employeeId, page, pageSize, ct);

    [HttpGet("employees/{employeeId:guid}/eligible-periods")]
    public async Task<SalaryLookupPage<EligibleSalaryPeriod>> Periods(Guid employeeId, int page = 1, int pageSize = 50, CancellationToken ct = default) =>
        await advances.EligiblePeriodsAsync(await Actor(ct), employeeId, page, pageSize, ct);

    [HttpGet("{advanceId:guid}/applications")]
    public async Task<SalaryLookupPage<AdvanceApplicationLine>> Applications(Guid advanceId, int page = 1, int pageSize = 50, CancellationToken ct = default) =>
        await advances.ApplicationsAsync(await Actor(ct), advanceId, page, pageSize, ct);

    [HttpPost]
    [Authorize(Policy = SalaryAccess.RecordAdvance)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<AdvanceReceipt> Record(RecordSalaryAdvance input, CancellationToken ct) =>
        await advances.RecordAdvanceAsync(await Actor(ct), input, ct);

    [HttpPost("{advanceId:guid}/applications")]
    [Authorize(Policy = SalaryAccess.ApplyAdvance)]
    public async Task<ApplicationReceipt> Apply(Guid advanceId, ApplySalaryAdvance input, CancellationToken ct) =>
        await advances.ApplyAdvanceAsync(await Actor(ct), advanceId, input, ct);

    [HttpGet("recoveries/{key:guid}")]
    [Authorize(Policy = SalaryAccess.RecordAdvance)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<AdvanceReceipt> Recover(Guid key, CancellationToken ct) =>
        await advances.RecoverAdvanceAsync(await Actor(ct), key, ct);

    [HttpGet("application-recoveries/{key:guid}")]
    [Authorize(Policy = SalaryAccess.ApplyAdvance)]
    public async Task<ApplicationReceipt> RecoverApplication(Guid key, CancellationToken ct) =>
        await advances.RecoverApplicationAsync(await Actor(ct), key, ct);

    private async Task<Caller> Actor(CancellationToken ct) => await callers.GetAsync(ct)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", 401);
}
