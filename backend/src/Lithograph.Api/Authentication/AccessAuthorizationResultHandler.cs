using Lithograph.Api.Errors;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace Lithograph.Api.Authentication;

public sealed class AccessAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Succeeded)
        {
            await next(context);
            return;
        }

        if (context.User.Identity?.IsAuthenticated == true && !authorizeResult.Challenged)
        {
            await _default.HandleAsync(next, context, policy, authorizeResult);
            return;
        }

        var failure = context.Items[AuthFailure.ItemKey] as SessionStatus?;
        var (code, message) = failure switch
        {
            SessionStatus.Expired => (ErrorCodes.SessionExpired, "Your session has expired."),
            SessionStatus.Revoked => (ErrorCodes.SessionRevoked, "Your session is no longer valid."),
            _ => (ErrorCodes.Unauthenticated, "Authentication is required."),
        };

        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new ApiError(code, message), context.RequestAborted);
    }
}
