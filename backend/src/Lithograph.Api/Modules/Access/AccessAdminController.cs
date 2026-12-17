using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Access;

[ApiController]
[Route("api/access")]
public sealed class AccessAdminController(IAccessAdministration administration, ICallerAccess callers) : ControllerBase
{
    [PilotOperation]
    [HttpGet("users")]
    [Authorize(Policy = AccessPolicies.AdministerUsers)]
    public async Task<IReadOnlyList<UserSummaryResponse>> ListUsers(CancellationToken cancellationToken) =>
        await administration.ListUsersAsync(cancellationToken);

    [PilotOperation]
    [HttpGet("users/{userId:guid}")]
    [Authorize(Policy = AccessPolicies.AdministerUsers)]
    public async Task<UserDetailResponse> GetUser(Guid userId, CancellationToken cancellationToken) =>
        await administration.GetUserAsync(userId, cancellationToken);

    [PilotOperation]
    [HttpPost("users")]
    [Authorize(Policy = AccessPolicies.AdministerUsers)]
    public async Task<ActionResult<UserDetailResponse>> CreateUser([FromBody] UserBody request, CancellationToken cancellationToken)
    {
        var actor = await RequireCallerAsync(cancellationToken);
        var created = await administration.CreateUserAsync(actor, request.ToWrite(), cancellationToken);
        return Created($"/api/access/users/{created.Id}", created);
    }

    [PilotOperation]
    [HttpPut("users/{userId:guid}")]
    [Authorize(Policy = AccessPolicies.AdministerUsers)]
    public async Task<UserDetailResponse> UpdateUser(Guid userId, [FromBody] UserBody request, CancellationToken cancellationToken) =>
        await administration.UpdateUserAsync(await RequireCallerAsync(cancellationToken), userId, request.ToWrite(), cancellationToken);

    [PilotOperation]
    [HttpPost("users/{userId:guid}/password")]
    [Authorize(Policy = AccessPolicies.AdministerUsers)]
    public async Task<IActionResult> ResetPassword(Guid userId, [FromBody] PasswordResetBody request, CancellationToken cancellationToken)
    {
        await administration.ResetPasswordAsync(await RequireCallerAsync(cancellationToken), userId, request.Password, cancellationToken);
        return NoContent();
    }

    [PilotOperation]
    [HttpGet("roles")]
    [Authorize(Policy = AccessPolicies.Administration)]
    public async Task<IReadOnlyList<RoleSummaryResponse>> ListRoles(CancellationToken cancellationToken) =>
        await administration.ListRolesAsync(cancellationToken);

    [PilotOperation]
    [HttpGet("roles/{roleId:guid}")]
    [Authorize(Policy = AccessPolicies.Administration)]
    public async Task<RoleDetailResponse> GetRole(Guid roleId, CancellationToken cancellationToken) =>
        await administration.GetRoleAsync(roleId, cancellationToken);

    [PilotOperation]
    [HttpPost("roles")]
    [Authorize(Policy = AccessPolicies.AdministerRoles)]
    public async Task<ActionResult<RoleDetailResponse>> CreateRole([FromBody] RoleBody request, CancellationToken cancellationToken)
    {
        var created = await administration.CreateRoleAsync(await RequireCallerAsync(cancellationToken), request.ToWrite(), cancellationToken);
        return Created($"/api/access/roles/{created.Id}", created);
    }

    [PilotOperation]
    [HttpPut("roles/{roleId:guid}")]
    [Authorize(Policy = AccessPolicies.AdministerRoles)]
    public async Task<RoleDetailResponse> UpdateRole(Guid roleId, [FromBody] RoleBody request, CancellationToken cancellationToken) =>
        await administration.UpdateRoleAsync(await RequireCallerAsync(cancellationToken), roleId, request.ToWrite(), cancellationToken);

    [HttpDelete("roles/{roleId:guid}")]
    [Authorize(Policy = AccessPolicies.AdministerRoles)]
    public async Task<IActionResult> DeleteRole(Guid roleId, CancellationToken cancellationToken)
    {
        await administration.DeleteRoleAsync(await RequireCallerAsync(cancellationToken), roleId, cancellationToken);
        return NoContent();
    }

    [PilotOperation]
    [HttpGet("permissions")]
    [Authorize(Policy = AccessPolicies.Administration)]
    public async Task<IReadOnlyList<PermissionResponse>> ListPermissions(CancellationToken cancellationToken) =>
        await administration.ListPermissionsAsync(cancellationToken);

    [HttpGet("changes")]
    [Authorize(Policy = AccessPolicies.Administration)]
    public async Task<IReadOnlyList<AccessChangeResponse>> ListChanges([FromQuery] Guid? subjectId, CancellationToken cancellationToken) =>
        await administration.ListChangesAsync(subjectId, cancellationToken);

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class UserBody
    {
        public string? Username { get; set; }

        public string? Password { get; set; }

        public bool IsActive { get; set; } = true;

        public Guid[]? RoleIds { get; set; }

        public UserWrite ToWrite() => new(Username, Password, IsActive, RoleIds);
    }

    public sealed class PasswordResetBody
    {
        public string? Password { get; set; }
    }

    public sealed class RoleBody
    {
        public string? Name { get; set; }

        public string? Description { get; set; }

        public Guid[]? PermissionIds { get; set; }

        public RoleWrite ToWrite() => new(Name, Description, PermissionIds);
    }
}
