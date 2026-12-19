using System.ComponentModel.DataAnnotations;
using Lithograph.Api.Authentication;
using Lithograph.Api.Errors;
using Lithograph.Api.Hosting;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.People;
using Lithograph.Infrastructure;
using Lithograph.Infrastructure.Persistence;
using Lithograph.Infrastructure.Rehearsal;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Lithograph.Api.Modules.Access;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    IAccessService access,
    IEmployeeIdentity employees,
    IHostEnvironment environment,
    WorkTrackingPilot pilot,
    IOfficeInitializationReader? initialization = null) : ControllerBase
{
    private bool AllowsHttpSetup => environment.IsDevelopment()
        || environment.EnvironmentName == DatabaseOptionsValidator.TestingEnvironment
        || RehearsalPairs.IsNamedEnvironment(environment.EnvironmentName);

    [PilotOperation]
    [HttpGet("csrf")]
    [AllowAnonymous]
    public IActionResult Csrf() => NoContent();

    [PilotOperation]
    [HttpGet("setup-status")]
    [AllowAnonymous]
    public async Task<ActionResult<SetupStatusResponse>> SetupStatus(CancellationToken cancellationToken)
    {
        if (AllowsHttpSetup || environment.IsProduction())
        {
            var status = await access.GetSetupStatusAsync(cancellationToken);
            if (AllowsHttpSetup || !status.RequiresSetup)
            {
                return status;
            }
        }
        else if (environment.EnvironmentName is OfficeEnvironment.Name or OfficeEnvironment.Local && initialization is not null)
        {
            try
            {
                var (prerequisites, facts) = await initialization.ReadAsync(cancellationToken);
                if (OfficeInitialization.SatisfiesServicePrerequisite(prerequisites, facts))
                {
                    return new SetupStatusResponse(false);
                }
            }
            catch (Exception)
            {
                // Do not forward protected reader details to the HTTP error pipeline or logs.
                cancellationToken.ThrowIfCancellationRequested();
            }
        }

        return StatusCode(StatusCodes.Status503ServiceUnavailable,
            new ApiError(ErrorCodes.HttpError, "The service is unavailable."));
    }

    [HttpPost("setup")]
    [AllowAnonymous]
    public async Task<IActionResult> Setup([FromBody] PasswordBody request, CancellationToken cancellationToken)
    {
        // Ordinary HTTP is never an Office installation operation, even for a Director on localhost.
        if (!AllowsHttpSetup)
        {
            return StatusCode(StatusCodes.Status403Forbidden,
                new ApiError(ErrorCodes.Forbidden, "You do not have permission for this action."));
        }

        await access.SetupDirectorAsync(request.Password, cancellationToken);
        HttpContext.User = SessionPrincipal.Anonymous();
        return NoContent();
    }

    [PilotOperation]
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<CurrentUserResponse> Login([FromBody] LoginBody request, CancellationToken cancellationToken)
    {
        var result = await access.LoginAsync(request.Username, request.Password, cancellationToken);
        SessionCookie.Append(HttpContext, result.SessionToken, result.ExpiresAt);
        HttpContext.User = SessionPrincipal.Create(result.User.Id, result.User.Username);
        return await WithEmployeeAsync(result.User, cancellationToken);
    }

    [PilotOperation]
    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await access.LogoutAsync(SessionCookie.Read(HttpContext), cancellationToken);
        SessionCookie.Delete(HttpContext);
        HttpContext.User = SessionPrincipal.Anonymous();
        return NoContent();
    }

    [PilotOperation]
    [HttpGet("me")]
    [Authorize]
    public async Task<CurrentUserResponse> Me(CancellationToken cancellationToken) =>
        await WithEmployeeAsync(await access.GetCurrentUserAsync(CurrentUserId.Require(User), cancellationToken), cancellationToken);

    private async Task<CurrentUserResponse> WithEmployeeAsync(CurrentUserResponse user, CancellationToken cancellationToken)
    {
        var badge = await employees.FindForUserAsync(user.Id, cancellationToken);
        await OfficeStatusEndpoints.SetNavigationAsync(HttpContext);
        if (pilot.Enabled)
        {
            user = user with { WorkTrackingOnly = true, Permissions = user.Permissions.Where(pilot.Allows).ToArray() };
        }
        else if (environment.EnvironmentName == OfficeEnvironment.Local)
        {
            user = user with { LocalFinancialOpening = true };
        }

        return badge is null
            ? user
            : user with { Employee = new SessionEmployeeBadge(badge.Initials, badge.AvatarColor, badge.FullName) };
    }

    [PilotOperation]
    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordBody request, CancellationToken cancellationToken)
    {
        await access.ChangePasswordAsync(
            CurrentUserId.Require(User),
            SessionCookie.Read(HttpContext),
            request.CurrentPassword,
            request.NewPassword,
            cancellationToken);
        return NoContent();
    }

    public sealed class PasswordBody
    {
        [Required]
        public string Password { get; set; } = string.Empty;
    }

    public sealed class LoginBody
    {
        [Required]
        public string Username { get; set; } = string.Empty;

        [Required]
        public string Password { get; set; } = string.Empty;
    }

    public sealed class ChangePasswordBody
    {
        [Required]
        public string CurrentPassword { get; set; } = string.Empty;

        [Required]
        public string NewPassword { get; set; } = string.Empty;
    }
}
