using Lithograph.Api.Errors;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Microsoft.AspNetCore.Antiforgery;

namespace Lithograph.Api.Authentication;

/// <summary>
/// Requires the ASP.NET Core antiforgery token on every state-changing /api request, including login and setup.
/// The token is data-protected and bound to the current user id. A matching raw cookie and header is rejected.
/// Each response issues a fresh request token for the identity at the end of the request, so login and logout
/// replace the token the browser will use next.
/// </summary>
public sealed class CsrfMiddleware(RequestDelegate next, IAntiforgery antiforgery)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        context.Response.OnStarting(() =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            if (!string.IsNullOrEmpty(tokens.RequestToken))
            {
                context.Response.Headers[AccessCookies.CsrfHeaderName] = tokens.RequestToken;
            }

            return Task.CompletedTask;
        });

        if (IsSafe(context.Request.Method))
        {
            await next(context);
            return;
        }

        try
        {
            await antiforgery.ValidateRequestAsync(context);
        }
        catch (AntiforgeryValidationException)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(
                new ApiError(ErrorCodes.CsrfValidationFailed, "The request could not be verified."),
                context.RequestAborted);
            return;
        }

        await next(context);
    }

    private static bool IsSafe(string method) =>
        HttpMethods.IsGet(method)
        || HttpMethods.IsHead(method)
        || HttpMethods.IsOptions(method)
        || HttpMethods.IsTrace(method);
}
