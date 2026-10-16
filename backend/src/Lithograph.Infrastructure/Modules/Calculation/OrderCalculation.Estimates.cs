using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Calculation;

public sealed partial class OrderCalculation
{
    public async Task<OrderEstimateResponse> ReadOrderEstimateAsync(Caller actor, Guid orderId, CancellationToken cancellationToken = default)
    {
        RequireEstimate(actor);
        var orderTypeId = await db.WorkOrders.AsNoTracking()
            .Where(order => order.Id == orderId)
            .Select(order => (Guid?)order.OrderTypeId)
            .SingleOrDefaultAsync(cancellationToken);
        if (orderTypeId is null)
        {
            throw NotFound();
        }

        var result = await db.CalculationResults.AsNoTracking()
            .Where(row => row.OrderId == orderId)
            .OrderByDescending(row => row.Sequence)
            .Select(row => new { row.Sequence, row.OrderTypeId, row.OrderTypeName })
            .FirstOrDefaultAsync(cancellationToken);
        if (result is null)
        {
            return new OrderEstimateResponse(JobEstimateStates.Missing, null, null);
        }

        if (result.OrderTypeId != orderTypeId)
        {
            return new OrderEstimateResponse(JobEstimateStates.PreviousOrderType, result.Sequence, result.OrderTypeName);
        }

        return new OrderEstimateResponse(JobEstimateStates.Undesignated, result.Sequence, result.OrderTypeName);
    }

    public async Task<ProjectEstimateResponse> ReadProjectEstimateAsync(Caller actor, Guid projectId, CancellationToken cancellationToken = default)
    {
        RequireEstimate(actor);
        var exists = await db.Projects.AsNoTracking().AnyAsync(project => project.Id == projectId, cancellationToken);
        if (!exists)
        {
            throw NotFound();
        }

        return new ProjectEstimateResponse(JobEstimateStates.NotDerived);
    }

    private static void RequireEstimate(Caller actor)
    {
        RequireWork(actor);
        if (!actor.Permissions.Contains(PermissionCatalog.ViewEstimatedCostCode))
        {
            throw Forbidden();
        }
    }

    private static RequestException NotFound() =>
        new(ErrorCodes.NotFound, "That record was not found.", StatusCodes.Status404NotFound);
}
