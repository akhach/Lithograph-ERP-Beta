using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Domain.Modules.Access;
using Lithograph.Infrastructure.Persistence;

namespace Lithograph.Api.Modules.Purchasing;

public static class AllocatedPurchaseCostEndpoint
{
    public static void MapAllocatedPurchaseCosts(this WebApplication app)
    {
        if (app.Environment.EnvironmentName != DatabaseOptionsValidator.TestingEnvironment) return;
        app.MapGet("/api/reports/allocated-purchase-costs", ReadAsync)
            .RequireAuthorization(PermissionCatalog.ViewWorkCode, PermissionCatalog.ViewActualCostCode);
    }

    private static async Task<AllocatedPurchaseCostReport> ReadAsync(HttpRequest request, ICallerAccess callers,
        IAllocatedPurchaseCosts costs, CancellationToken ct, Guid? projectId, Guid? orderId, Guid? supplierId,
        DateOnly? purchasedFrom, DateOnly? purchasedTo, int page = 1, int pageSize = 50)
    {
        foreach (var (key, values) in request.Query)
        {
            if (key is not ("projectId" or "orderId" or "supplierId" or "purchasedFrom" or "purchasedTo" or "page" or "pageSize")
                || values.Count != 1)
                throw RequestException.Validation("query", "Use only the supported parameters, once each.");
        }
        var caller = await callers.GetAsync(ct) ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", 401);
        return await costs.ReadAsync(caller.UserId,
            new AllocatedPurchaseCostFilter(projectId, orderId, supplierId, purchasedFrom, purchasedTo, page, pageSize), ct);
    }
}
