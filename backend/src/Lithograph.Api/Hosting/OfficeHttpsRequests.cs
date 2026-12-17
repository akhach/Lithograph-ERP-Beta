using Lithograph.Api.Health;
using Lithograph.Infrastructure;
using Microsoft.AspNetCore.Http.Features;

namespace Lithograph.Api.Hosting;

// Direct transport only. Install before routing, forwarded-header processing, sessions
// and CSRF.
internal static class OfficeHttpsRequests
{
    internal sealed class AdmittedOfficeRequest;
    private static readonly AdmittedOfficeRequest Admitted = new();

    internal static void UseOfficeHttps(this WebApplication app, OfficeServiceRun run)
    {
        if (!((IApplicationBuilder)app).Properties.TryAdd(typeof(OfficeHttpsRequests).FullName!, true))
        {
            throw new InvalidOperationException("Office request protection is already registered.");
        }

        var local = app.Environment.EnvironmentName == OfficeEnvironment.Local;
        var office = local || app.Environment.EnvironmentName == OfficeEnvironment.Name;
        if (office)
        {
            OfficeStatusEndpoints.Map(app, run);
        }

        app.Use(async (context, next) =>
        {
            var request = context.Request;
            var headers = request.Headers;
            var target = context.Features.Get<IHttpRequestFeature>()?.RawTarget;
            if (!request.IsHttps || headers.Host.Count != 1
                || (local && (!System.Net.IPAddress.Loopback.Equals(context.Connection.RemoteIpAddress)
                    || !System.Net.IPAddress.Loopback.Equals(context.Connection.LocalIpAddress)
                    || (request.Method is not ("GET" or "HEAD") && headers.Origin.Count != 1)
                    || (headers.ContainsKey("Sec-Fetch-Site") && headers["Sec-Fetch-Site"].ToString() is not ("same-origin" or "none"))))
                || (headers.ContainsKey("Origin") && headers.Origin.Count != 1)
                || headers.Keys.Any(key => key.Equals("Forwarded", StringComparison.OrdinalIgnoreCase)
                    || key.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase))
                || headers.ContainsKey(":authority") || headers.ContainsKey(":scheme")
                || (target is { Length: > 0 } && (target[0] != '/' || target.StartsWith("//", StringComparison.Ordinal))))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            var origin = headers.Origin.Count == 0 ? null : headers.Origin[0];
            var path = request.Path.Value;
            if (request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
            {
                // Terminal short circuit before routing/authentication, not an anonymous
                // endpoint forwarding into a possibly database-backed session pipeline.
                if (request.Method != HttpMethods.Get || request.PathBase.HasValue || request.QueryString.HasValue
                    || path is not (HealthEndpoints.LivenessPath or HealthEndpoints.ReadinessPath)
                    || target != path || context.GetEndpoint() is not null)
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    return;
                }

                var ready = run.MonitoringStatus(headers.Host[0], origin, context.Connection.LocalIpAddress, context.Connection.LocalPort);
                if (ready is null)
                {
                    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    return;
                }

                var live = path == HealthEndpoints.LivenessPath;
                context.Response.Headers.CacheControl = "no-store";
                context.Response.StatusCode = live || ready.Value ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable;
                await context.Response.WriteAsync(live ? "live" : ready.Value ? "ready" : "unavailable", context.RequestAborted);
                return;
            }

            using var lease = run.TryAdmitHttps(headers.Host[0], origin,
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
                if (office)
                {
                    context.Features.Set(Admitted);
                }
                await next(context);
            }
            finally
            {
                context.RequestAborted = original;
            }
        });
    }
}
