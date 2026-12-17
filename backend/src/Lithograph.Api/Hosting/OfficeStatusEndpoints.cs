using System.Text.Json;
using System.Text.Json.Serialization;
using Lithograph.Api.Authentication;
using Lithograph.Api.Errors;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure;
using Microsoft.AspNetCore.Authorization;

namespace Lithograph.Api.Hosting;

// Explicitly mapped with the Office admission guard only. No controller discovery,
// alternate credentials, permission shortcuts or incident identifiers in route paths.
internal static class OfficeStatusEndpoints
{
    internal sealed class ProtectedStatus;
    private sealed record Acknowledgement(Guid OccurrenceId, int Revision);
    private static readonly JsonSerializerOptions Input = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    internal static void Map(WebApplication app, OfficeServiceRun run)
    {
        var status = app.MapGroup("/api/system-status")
            .WithMetadata(new ProtectedStatus())
            .RequireAuthorization(new AuthorizationPolicyBuilder(SessionAuthenticationHandler.SchemeName)
                .RequireAuthenticatedUser().Build());

        status.MapGet("", async (HttpContext context) =>
        {
            var denial = await DenialAsync(context);
            if (denial is not null)
            {
                return denial;
            }

            return run.ReadDiagnostics() is { } report ? Results.Ok(report) : Unavailable();
        });

        status.MapPost("/acknowledge", async (HttpContext context) =>
        {
            Acknowledgement? input;
            try
            {
                input = context.Request.HasJsonContentType()
                    ? await context.Request.ReadFromJsonAsync<Acknowledgement>(Input, context.RequestAborted) : null;
            }
            catch (JsonException)
            {
                input = null;
            }

            var denial = await DenialAsync(context);
            if (denial is not null)
            {
                return denial;
            }

            if (input is null || input.OccurrenceId == Guid.Empty || input.Revision < 1)
            {
                return Results.BadRequest(new ApiError(ErrorCodes.BadRequest, "The request is invalid."));
            }

            return run.AcknowledgeIncident(input.OccurrenceId, input.Revision) switch
            {
                true => Results.NoContent(),
                false => Results.Conflict(new ApiError(ErrorCodes.ConcurrencyConflict, "Refresh system status before acknowledging.")),
                null => Unavailable(),
            };
        });
    }

    // Navigation hint only. Never use it in place of per-operation verification.
    internal static async Task SetNavigationAsync(HttpContext context)
    {
        if (context.Features.Get<OfficeHttpsRequests.AdmittedOfficeRequest>() is not null)
        {
            context.Response.Headers["X-Office-View"] = await DenialAsync(context) is null ? "director" : "employee";
        }
    }

    private static async Task<IResult?> DenialAsync(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        var token = context.RequestAborted;
        try
        {
            var membership = context.RequestServices.GetRequiredService<IDirectorMembership>();
            var allowed = await membership.IsActiveDirectorAsync(CurrentUserId.Require(context.User), token);
            token.ThrowIfCancellationRequested();
            return allowed ? null : Results.StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (Exception)
        {
            // Do not pass exception details from the authority provider to the host logger.
            return Unavailable();
        }
    }

    private static IResult Unavailable() => Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
}
