using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Reporting;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Reporting;
using Lithograph.Infrastructure.Persistence;

namespace Lithograph.Api.Modules.Reporting;

public static class AllocatedCostTemplateEndpoints
{
    public static void MapAllocatedCostTemplates(this WebApplication app)
    {
        if (app.Environment.EnvironmentName != DatabaseOptionsValidator.TestingEnvironment) return;
        var templates = app.MapGroup("/api/reports/allocated-cost-templates").RequireAuthorization();
        templates.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
        var design = templates.MapGroup("/design").RequireAuthorization(PilotDesignAccess.Design,
            PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewActualCostCode);
        design.MapPost("", async (PilotSettings settings, ICallerAccess callers, IAllocatedCostTemplates service, CancellationToken ct) =>
            await service.CreateAsync(await Actor(callers, ct), settings, ct));
        design.MapGet("/{id:guid}", async (Guid id, ICallerAccess callers, IAllocatedCostTemplates service, CancellationToken ct) =>
            await service.DraftAsync(await Actor(callers, ct), id, ct));
        design.MapPut("/{id:guid}", async (Guid id, EditPilot edit, ICallerAccess callers, IAllocatedCostTemplates service, CancellationToken ct) =>
            await service.EditAsync(await Actor(callers, ct), id, edit, ct));
        design.MapPost("/{id:guid}/publish", async (Guid id, PublishPilot publish, ICallerAccess callers, IAllocatedCostTemplates service, CancellationToken ct) =>
            await service.PublishAsync(await Actor(callers, ct), id, publish, ct));
        design.MapPut("/{id:guid}/recipients", async (Guid id, SharePilot share, ICallerAccess callers, IAllocatedCostTemplates service, CancellationToken ct) =>
            await service.ShareAsync(await Actor(callers, ct), id, share, ct));

        templates.MapGet("", async (ICallerAccess callers, IAllocatedCostTemplates service, CancellationToken ct) =>
            await service.ListAsync(await Actor(callers, ct), ct));
        templates.MapGet("/{id:guid}", async (Guid id, ICallerAccess callers, IAllocatedCostTemplates service, CancellationToken ct) =>
            await service.OpenAsync(await Actor(callers, ct), id, ct));
        templates.MapGet("/{id:guid}/versions/{version:int}/run", async (Guid id, int version, HttpRequest request,
            ICallerAccess callers, IAllocatedCostTemplates service, CancellationToken ct) =>
            await service.RunAsync(await Actor(callers, ct), id, version, request.Headers["X-Report-Open-Receipt"].ToString(),
                request.Query.ToDictionary(p => p.Key, p => p.Value.ToArray(), StringComparer.Ordinal), ct));
    }

    private static async Task<Guid> Actor(ICallerAccess callers, CancellationToken ct) =>
        (await callers.GetAsync(ct))?.UserId ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", 401);
}
