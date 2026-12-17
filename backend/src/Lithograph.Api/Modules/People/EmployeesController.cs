using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.People;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.People;

[ApiController]
[Route("api/people/employees")]
public sealed class EmployeesController(IEmployeeAdministration employees, ICallerAccess callers) : ControllerBase
{
    [PilotOperation("search", "status")]
    [HttpGet]
    [Authorize(Policy = PeoplePolicies.View)]
    public async Task<IReadOnlyList<EmployeeResponse>> List([FromQuery] string? search, [FromQuery] string? status, CancellationToken cancellationToken) =>
        await employees.ListAsync(search, status, cancellationToken);

    [PilotOperation]
    [HttpGet("{employeeId:guid}")]
    [Authorize(Policy = PeoplePolicies.View)]
    public async Task<EmployeeResponse> Get(Guid employeeId, CancellationToken cancellationToken) =>
        await employees.GetAsync(employeeId, cancellationToken);

    [PilotOperation]
    [HttpPost]
    [Authorize(Policy = PeoplePolicies.Create)]
    public async Task<ActionResult<EmployeeResponse>> Create([FromBody] EmployeeBody request, CancellationToken cancellationToken)
    {
        var created = await employees.CreateAsync(await RequireCallerAsync(cancellationToken), request.ToWrite(), cancellationToken);
        return Created($"/api/people/employees/{created.Id}", created);
    }

    [PilotOperation]
    [HttpPut("{employeeId:guid}")]
    [Authorize(Policy = PeoplePolicies.Maintain)]
    public async Task<EmployeeResponse> Update(Guid employeeId, [FromBody] EmployeeBody request, CancellationToken cancellationToken) =>
        await employees.UpdateAsync(await RequireCallerAsync(cancellationToken), employeeId, request.ToWrite(), cancellationToken);

    [PilotOperation]
    [HttpGet("login-accounts")]
    [Authorize(Policy = PeoplePolicies.Link)]
    public async Task<IReadOnlyList<LoginAccountChoice>> LoginAccounts(CancellationToken cancellationToken) =>
        await employees.ListLoginAccountsAsync(cancellationToken);

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class EmployeeBody
    {
        public string? FullName { get; set; }

        public string? Initials { get; set; }

        public string? AvatarColor { get; set; }

        public bool IsActive { get; set; }

        public Guid? UserId { get; set; }

        public EmployeeWrite ToWrite() => new(FullName, Initials, AvatarColor, IsActive, UserId);
    }
}
