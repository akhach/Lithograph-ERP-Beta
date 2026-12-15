using Lithograph.Infrastructure;
using Microsoft.AspNetCore.Http.Features;

namespace Lithograph.Api.Hosting;

// Direct transport only. Install before routing, forwarded-header processing, sessions
// and CSRF. Not registered by Program or by the non-listening service composition.
internal static class OfficeHttpsRequests
{
    internal static void UseOfficeHttps(this WebApplication app, OfficeServiceRun run)
    {
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            var headers = request.Headers;
            var target = context.Features.Get<IHttpRequestFeature>()?.RawTarget;
            if (!request.IsHttps || headers.Host.Count != 1
                || (headers.ContainsKey("Origin") && headers.Origin.Count != 1)
                || headers.Keys.Any(key => key.Equals("Forwarded", StringComparison.OrdinalIgnoreCase)
                    || key.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase))
                || headers.ContainsKey(":authority") || headers.ContainsKey(":scheme")
                || (target is { Length: > 0 } && (target[0] != '/' || target.StartsWith("//", StringComparison.Ordinal))))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            using var lease = run.TryAdmitHttps(headers.Host[0], headers.Origin.Count == 0 ? null : headers.Origin[0],
                context.Connection.LocalIpAddress, context.Connection.LocalPort, out var stopping);
            if (lease is null)
            {
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                return;
            }

            var original = context.RequestAborted;
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(original, stopping);
            context.RequestAborted = linked.Token;
            try
            {
                await next(context);
            }
            finally
            {
                context.RequestAborted = original;
            }
        });
    }
}
