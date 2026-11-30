using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Finance;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/salary-periods")]
[Authorize(Policy = SalaryAccess.View)]
public sealed class SalaryPeriodsController(ISalaryPeriods salaries, ICallerAccess callers) : ControllerBase
{
    [HttpGet("employees")]
    [Authorize(Policy = SalaryAccess.Prepare)]
    public async Task<SalaryLookupPage<SalaryEmployeeOption>> Employees([FromQuery] string? search = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken token = default) =>
        await salaries.ListEmployeesAsync(await Actor(token), search, page, pageSize, token);

    [HttpGet]
    public async Task<SalaryLookupPage<SalaryPeriodOption>> Periods([FromQuery] string? search = null,
        [FromQuery] string? month = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken token = default) =>
        await salaries.ListPeriodsAsync(await Actor(token), search, month, page, pageSize, token);

    [HttpPost]
    [Authorize(Policy = SalaryAccess.Prepare)]
    public async Task<SalaryDetail> Create(CreateSalary input, CancellationToken token) =>
        await salaries.CreateAsync(await Actor(token), input, token);

    [HttpGet("{id:guid}")]
    public async Task<SalaryDetail> Read(Guid id, CancellationToken token) =>
        await salaries.ReadAsync(await Actor(token), id, token);

    [HttpPut("{id:guid}")]
    [Authorize(Policy = SalaryAccess.Prepare)]
    public async Task<SalaryDetail> Edit(Guid id, EditSalary input, CancellationToken token) =>
        await salaries.EditAsync(await Actor(token), id, input, token);

    [HttpPost("{id:guid}/approval")]
    [Authorize(Policy = SalaryAccess.Approve)]
    public async Task<SalaryDetail> Approve(Guid id, ApproveSalary input, CancellationToken token) =>
        await salaries.ApproveAsync(await Actor(token), id, input, token);

    [HttpGet("draft-recoveries/{key:guid}")]
    [Authorize(Policy = SalaryAccess.Prepare)]
    public async Task<SalaryDetail> RecoverDraft(Guid key, CancellationToken token) =>
        await salaries.RecoverAsync(await Actor(token), key, false, token);

    [HttpGet("approval-recoveries/{key:guid}")]
    [Authorize(Policy = SalaryAccess.Approve)]
    public async Task<SalaryDetail> RecoverApproval(Guid key, CancellationToken token) =>
        await salaries.RecoverAsync(await Actor(token), key, true, token);

    private async Task<Caller> Actor(CancellationToken token) => await callers.GetAsync(token)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", 401);
}
