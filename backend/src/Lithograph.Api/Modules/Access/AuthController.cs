using System.ComponentModel.DataAnnotations;
using Lithograph.Api.Authentication;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.People;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Lithograph.Api.Modules.Access;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(IAccessService access, IEmployeeIdentity employees) : ControllerBase
{
    [HttpGet("csrf")]
    [AllowAnonymous]
    public IActionResult Csrf() => NoContent();

    [HttpGet("setup-status")]
    [AllowAnonymous]
    public async Task<SetupStatusResponse> SetupStatus(CancellationToken cancellationToken) =>
        await access.GetSetupStatusAsync(cancellationToken);

    [HttpPost("setup")]
    [AllowAnonymous]
    public async Task<IActionResult> Setup([FromBody] PasswordBody request, CancellationToken cancellationToken)
    {
        await access.SetupDirectorAsync(request.Password, cancellationToken);
        HttpContext.User = SessionPrincipal.Anonymous();
        return NoContent();
    }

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

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await access.LogoutAsync(SessionCookie.Read(HttpContext), cancellationToken);
        SessionCookie.Delete(HttpContext);
        HttpContext.User = SessionPrincipal.Anonymous();
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<CurrentUserResponse> Me(CancellationToken cancellationToken) =>
        await WithEmployeeAsync(await access.GetCurrentUserAsync(CurrentUserId.Require(User), cancellationToken), cancellationToken);

    private async Task<CurrentUserResponse> WithEmployeeAsync(CurrentUserResponse user, CancellationToken cancellationToken)
    {
        var badge = await employees.FindForUserAsync(user.Id, cancellationToken);
        return badge is null
            ? user
            : user with { Employee = new SessionEmployeeBadge(badge.Initials, badge.AvatarColor, badge.FullName) };
    }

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
