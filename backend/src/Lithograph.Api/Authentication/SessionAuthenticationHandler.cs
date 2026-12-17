using System.Security.Claims;
using System.Text.Encodings.Web;
using Lithograph.Api.Hosting;
using Lithograph.Application.Modules.Access;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Lithograph.Api.Authentication;

public static class AuthFailure
{
    public const string ItemKey = "Lithograph.AuthFailure";
}

public sealed class SessionAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    ISessionValidator sessions) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Session";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Cookies.TryGetValue(AccessCookies.SessionName, out var token) || string.IsNullOrWhiteSpace(token))
        {
            return AuthenticateResult.NoResult();
        }

        SessionValidation result;
        try
        {
            result = await sessions.ValidateAsync(token, Context.RequestAborted);
        }
        catch (Exception) when (Context.GetEndpoint()?.Metadata.GetMetadata<OfficeStatusEndpoints.ProtectedStatus>() is not null)
        {
            // This protected Office contract must not log raw validation failures.
            return AuthenticateResult.Fail("Session validation unavailable.");
        }

        if (result.Status != SessionStatus.Valid || result.UserId is null || result.Username is null)
        {
            Context.Items[AuthFailure.ItemKey] = result.Status;
            return AuthenticateResult.Fail("Session is not valid.");
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, result.UserId.Value.ToString()),
            new Claim(ClaimTypes.Name, result.Username),
        };
        var identity = new ClaimsIdentity(claims, SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }
}
