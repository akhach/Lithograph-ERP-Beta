using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;

namespace Lithograph.Api.Authentication;

/// <summary>
/// Binds the antiforgery request token to the authenticated user id.
/// The framework still requires a data-protected cookie token and a matching request token.
/// A copied cookie value sent back in the header is not enough.
/// </summary>
public sealed class AntiforgeryIdentityData : IAntiforgeryAdditionalDataProvider
{
    public string GetAdditionalData(HttpContext context) => IdentityKey(context.User);

    public bool ValidateAdditionalData(HttpContext context, string additionalData) =>
        string.Equals(additionalData, IdentityKey(context.User), StringComparison.Ordinal);

    internal static string IdentityKey(ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true)
        {
            return "anonymous";
        }

        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        return string.IsNullOrEmpty(userId) ? "anonymous" : userId;
    }
}
