using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Calculation;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Calculation;

public sealed partial class OrderCalculation
{
    public Task<OrderEstimateResponse> ReadOrderEstimateAsync(Caller actor, Guid orderId, CancellationToken cancellationToken = default)
    {
        RequireEstimate(actor);
        return runner.ReadSnapshotAsync(token => ReadOrderEstimateSnapshotAsync(orderId, token), cancellationToken);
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

    private async Task<OrderEstimateResponse> ReadOrderEstimateSnapshotAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var orderTypeId = await db.WorkOrders.AsNoTracking()
            .Where(order => order.Id == orderId)
            .Select(order => (Guid?)order.OrderTypeId)
            .SingleOrDefaultAsync(cancellationToken);
        if (orderTypeId is null)
        {
            throw NotFound();
        }

        await estimateReads.AfterOrderLoadedAsync(cancellationToken);

        var result = await db.CalculationResults.AsNoTracking()
            .Where(row => row.OrderId == orderId)
            .OrderByDescending(row => row.Sequence)
            .Select(row => new { row.Id, row.Sequence, row.OrderTypeId, row.OrderTypeName, row.TemplateVersionId })
            .FirstOrDefaultAsync(cancellationToken);
        if (result is null)
        {
            return new OrderEstimateResponse(JobEstimateStates.Missing, null, null);
        }

        if (result.OrderTypeId != orderTypeId)
        {
            return new OrderEstimateResponse(JobEstimateStates.PreviousOrderType, result.Sequence, result.OrderTypeName);
        }

        var designated = await db.TemplateElements.AsNoTracking()
            .Where(element => element.VersionId == result.TemplateVersionId && element.ForEstimatedTotal)
            .Select(element => new { element.FieldId, element.Unit })
            .Take(2)
            .ToListAsync(cancellationToken);
        if (designated.Count != 1)
        {
            return new OrderEstimateResponse(JobEstimateStates.Undesignated, result.Sequence, result.OrderTypeName);
        }

        var chosen = designated[0];
        var output = await db.CalculationResultOutputs.AsNoTracking()
            .Where(row => row.ResultId == result.Id && row.FieldId == chosen.FieldId)
            .Select(row => new { row.State, row.ValueText })
            .SingleOrDefaultAsync(cancellationToken);
        if (output is null
            || output.State != CalculationResultRules.ValueState
            || output.ValueText is null
            || !TryExactStoredDecimal(output.ValueText, out _))
        {
            return new OrderEstimateResponse(JobEstimateStates.Unavailable, result.Sequence, result.OrderTypeName);
        }

        var unit = string.IsNullOrWhiteSpace(chosen.Unit) ? null : chosen.Unit;
        return new OrderEstimateResponse(JobEstimateStates.Saved, result.Sequence, result.OrderTypeName, output.ValueText, unit);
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
