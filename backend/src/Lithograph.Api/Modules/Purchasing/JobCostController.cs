using Lithograph.Api.Authentication;
using Lithograph.Application.Coordination;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Purchasing;

[ApiController]
[Route("api/purchasing")]
public sealed class JobCostController(IJobCosts costs, IWorkSupplierSettlements settlements, ICallerAccess callers) : ControllerBase
{
    [HttpGet("orders/{orderId:guid}/actual-cost")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    [Authorize(Policy = PermissionCatalog.ViewActualCostCode)]
    public async Task<OrderActualCostResponse> Order(
        Guid orderId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await costs.ReadOrderAsync(await RequireCallerAsync(cancellationToken), orderId, page, pageSize, cancellationToken);

    [HttpGet("projects/{projectId:guid}/actual-cost")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    [Authorize(Policy = PermissionCatalog.ViewActualCostCode)]
    public async Task<ProjectActualCostResponse> Project(
        Guid projectId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await costs.ReadProjectAsync(await RequireCallerAsync(cancellationToken), projectId, page, pageSize, cancellationToken);

    [HttpGet("orders/{orderId:guid}/supplier-settlement")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<WorkSupplierSettlementResponse> OrderSettlement(Guid orderId, CancellationToken cancellationToken) =>
        await settlements.ReadOrderAsync(await RequireCallerAsync(cancellationToken), orderId, cancellationToken);

    [HttpGet("projects/{projectId:guid}/supplier-settlement")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<WorkSupplierSettlementResponse> ProjectSettlement(Guid projectId, CancellationToken cancellationToken) =>
        await settlements.ReadProjectAsync(await RequireCallerAsync(cancellationToken), projectId, cancellationToken);

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);
}