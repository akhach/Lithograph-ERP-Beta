using System.Security.Claims;
using Lithograph.Application.Modules.Access;
using Microsoft.Extensions.Hosting;

namespace Lithograph.Api.Authentication;

public static class SessionCookie
{
    public static void Append(HttpContext httpContext, string token, DateTimeOffset expiresAt) =>
        httpContext.Response.Cookies.Append(AccessCookies.SessionName, token, Options(httpContext, expiresAt));

    public static void Delete(HttpContext httpContext) =>
        httpContext.Response.Cookies.Delete(AccessCookies.SessionName, Options(httpContext, expiresAt: null));

    public static string? Read(HttpContext httpContext) =>
        httpContext.Request.Cookies.TryGetValue(AccessCookies.SessionName, out var token) ? token : null;

    private static CookieOptions Options(HttpContext httpContext, DateTimeOffset? expiresAt)
    {
        var environment = httpContext.RequestServices.GetRequiredService<IHostEnvironment>();
        return new CookieOptions
        {
            HttpOnly = true,
            Secure = CookieSecurity.SecureSessionCookie(environment.EnvironmentName, httpContext.Request.IsHttps),
            SameSite = SameSiteMode.Lax,
            Path = "/",
            IsEssential = true,
            Expires = expiresAt,
        };
    }
}

public static class SessionPrincipal
{
    public static ClaimsPrincipal Create(Guid userId, string username)
    {
        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Name, username),
            ],
            SessionAuthenticationHandler.SchemeName);
        return new ClaimsPrincipal(identity);
    }

    public static ClaimsPrincipal Anonymous() => new(new ClaimsIdentity());
}

public static class CurrentUserId
{
    public static Guid Require(ClaimsPrincipal principal)
    {
        var value = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(value, out var userId))
        {
            throw new Lithograph.Application.Errors.RequestException(
                Lithograph.Application.Errors.ErrorCodes.Unauthenticated,
                "Authentication is required.",
                StatusCodes.Status401Unauthorized);
        }

        return userId;
    }
}
