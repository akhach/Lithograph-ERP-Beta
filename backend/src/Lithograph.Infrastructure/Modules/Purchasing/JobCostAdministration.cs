using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Purchasing;

/// <summary>
/// Reads effective allocations for one order or project. The latest version of each allocation is chosen in PostgreSQL.
/// Overhead and purchases with no allocation are not part of the total.
/// </summary>
public sealed class JobCostAdministration(LithographDbContext db, ICommandRunner runner, EffectivePurchaseAllocations allocations) : IJobCosts
{
    public Task<OrderActualCostResponse> ReadOrderAsync(
        Caller actor,
        Guid orderId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        RequireActual(actor);
        var list = PurchasingValidation.CleanPage(null, page, pageSize);
        return runner.ReadSnapshotAsync(
            token => ReadOrderAsync(orderId, list.Page, list.PageSize, token),
            cancellationToken);
    }

    public Task<ProjectActualCostResponse> ReadProjectAsync(
        Caller actor,
        Guid projectId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        RequireActual(actor);
        var list = PurchasingValidation.CleanPage(null, page, pageSize);
        return runner.ReadSnapshotAsync(
            token => ReadProjectAsync(projectId, list.Page, list.PageSize, token),
            cancellationToken);
    }

    private async Task<OrderActualCostResponse> ReadOrderAsync(Guid orderId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var exists = await db.WorkOrders.AsNoTracking().AnyAsync(order => order.Id == orderId, cancellationToken);
        if (!exists)
        {
            throw NotFound();
        }

        var rows = allocations.Query().Where(row => row.TargetKind == AllocationTargets.Order && row.OrderId == orderId);
        await RejectForeignCurrencyAsync(rows, cancellationToken);
        var total = await rows.SumAsync(row => (decimal?)row.Amount, cancellationToken) ?? 0m;
        var count = await rows.CountAsync(cancellationToken);
        var pageRows = await rows
            .OrderByDescending(row => row.PurchasedOn)
            .ThenBy(row => row.SupplierName)
            .ThenBy(row => row.AllocationId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(row => new
            {
                row.AllocationId,
                row.PurchaseId,
                row.SupplierName,
                row.PurchasedOn,
                row.Amount,
                row.Currency,
                row.OrderId,
            })
            .ToListAsync(cancellationToken);
        var lines = pageRows.Select(row => new LineDraft(
            row.AllocationId,
            row.PurchaseId,
            row.SupplierName,
            row.PurchasedOn,
            row.Amount,
            row.Currency,
            AllocationTargets.Order,
            row.OrderId,
            null,
            null)).ToList();
        return new OrderActualCostResponse(
            PurchaseRules.Currency,
            PurchaseValidation.FormatWhole(total),
            page,
            pageSize,
            count,
            lines.Select(Format).ToArray());
    }

    private async Task<ProjectActualCostResponse> ReadProjectAsync(Guid projectId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var exists = await db.Projects.AsNoTracking().AnyAsync(project => project.Id == projectId, cancellationToken);
        if (!exists)
        {
            throw NotFound();
        }

        var rows =
            from cost in allocations.Query()
            join order in db.WorkOrders.AsNoTracking() on cost.OrderId equals (Guid?)order.Id into orders
            from order in orders.DefaultIfEmpty()
            where cost.ProjectId == projectId || (order != null && order.ProjectId == projectId)
            select new
            {
                cost.AllocationId,
                cost.PurchaseId,
                cost.SupplierName,
                cost.PurchasedOn,
                cost.Amount,
                cost.Currency,
                Scope = cost.TargetKind == AllocationTargets.Project ? "direct" : "child",
                cost.OrderId,
                OrderReference = order == null ? null : order.ReferenceNumber,
                OrderTitle = order == null ? null : order.Title,
            };
        if (await rows.AnyAsync(row => row.Currency != PurchaseRules.Currency, cancellationToken))
        {
            throw RequestException.Validation("currency", "Actual cost stays in AMD. An allocation in another currency is not added to this total.");
        }
        var direct = await rows.Where(row => row.Scope == "direct").SumAsync(row => (decimal?)row.Amount, cancellationToken) ?? 0m;
        var child = await rows.Where(row => row.Scope == "child").SumAsync(row => (decimal?)row.Amount, cancellationToken) ?? 0m;
        var count = await rows.CountAsync(cancellationToken);
        var pageRows = await rows
            .OrderBy(row => row.Scope == "direct" ? 0 : 1)
            .ThenBy(row => row.OrderReference ?? string.Empty)
            .ThenByDescending(row => row.PurchasedOn)
            .ThenBy(row => row.AllocationId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        var lines = pageRows.Select(row => new LineDraft(
            row.AllocationId,
            row.PurchaseId,
            row.SupplierName,
            row.PurchasedOn,
            row.Amount,
            row.Currency,
            row.Scope,
            row.OrderId,
            row.OrderReference,
            row.OrderTitle)).ToList();
        return new ProjectActualCostResponse(
            PurchaseRules.Currency,
            PurchaseValidation.FormatWhole(direct),
            PurchaseValidation.FormatWhole(child),
            PurchaseValidation.FormatWhole(direct + child),
            page,
            pageSize,
            count,
            lines.Select(Format).ToArray());
    }

    private static async Task RejectForeignCurrencyAsync(IQueryable<EffectiveCostRow> rows, CancellationToken cancellationToken)
    {
        if (await rows.AnyAsync(row => row.Currency != PurchaseRules.Currency, cancellationToken))
        {
            throw RequestException.Validation("currency", "Actual cost stays in AMD. An allocation in another currency is not added to this total.");
        }
    }

    private static JobCostLineResponse Format(LineDraft line) =>
        new(
            line.AllocationId,
            line.PurchaseId,
            line.SupplierName,
            line.PurchasedOn,
            PurchaseValidation.FormatWhole(line.Amount),
            line.Scope,
            line.OrderId,
            line.OrderReference,
            line.OrderTitle);

    private static void RequireActual(Caller actor)
    {
        if (!actor.Permissions.Contains(PermissionCatalog.ViewWorkCode) || !actor.Permissions.Contains(PermissionCatalog.ViewActualCostCode))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission for this action.", StatusCodes.Status403Forbidden);
        }
    }

    private static RequestException NotFound() =>
        new(ErrorCodes.NotFound, "That record was not found.", StatusCodes.Status404NotFound);

    private sealed record LineDraft(
        Guid AllocationId,
        Guid PurchaseId,
        string SupplierName,
        DateOnly PurchasedOn,
        decimal Amount,
        string Currency,
        string Scope,
        Guid? OrderId,
        string? OrderReference,
        string? OrderTitle);
}
