using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Hosting;

namespace Lithograph.Infrastructure.Modules.Purchasing;

public sealed class AllocatedPurchaseCosts(
    LithographDbContext db, EffectivePurchaseAllocations allocations, ICommandRunner runner, IHostEnvironment environment)
    : IAllocatedPurchaseCosts
{
    internal static IQueryable<UserAccount> Viewers(LithographDbContext db) => db.Users.Where(u => u.IsActive &&
        u.RoleAssignments.Any(r => r.Role.PermissionAssignments.Any(g => g.Permission.Code == PermissionCatalog.ViewWorkCode)) &&
        u.RoleAssignments.Any(r => r.Role.PermissionAssignments.Any(g => g.Permission.Code == PermissionCatalog.ViewActualCostCode)));

    public Task<AllocatedPurchaseCostReport> ReadAsync(Guid actorId, AllocatedPurchaseCostFilter filter, CancellationToken ct) =>
        runner.ReadSnapshotAsync(token => ReadInSnapshotAsync(actorId, filter, token), ct);

    public async Task<AllocatedPurchaseCostReport> ReadInSnapshotAsync(Guid actorId, AllocatedPurchaseCostFilter filter, CancellationToken token)
    {
        if (environment.EnvironmentName != DatabaseOptionsValidator.TestingEnvironment) throw Denied();
        if (db.Database.CurrentTransaction?.GetDbTransaction().IsolationLevel != System.Data.IsolationLevel.RepeatableRead)
            throw new InvalidOperationException("The allocation report requires a runner snapshot.");
        if (!await Viewers(db).AnyAsync(u => u.Id == actorId, token)) throw Denied();

        if (filter.PageSize is < 1 or > 100)
            throw RequestException.Validation("pageSize", "Choose a page size from 1 to 100.");
        var offset = ((long)filter.Page - 1) * filter.PageSize;
        if (offset is < 0 or > int.MaxValue)
            throw RequestException.Validation("page", "Choose a positive page within the supported range.");
        if (filter.PurchasedFrom > filter.PurchasedTo)
            throw RequestException.Validation("purchasedTo", "The end date cannot be earlier than the start date.");

        var facts = allocations.Query().Where(c => c.TargetKind == AllocationTargets.Order || c.TargetKind == AllocationTargets.Project);
        if (filter.OrderId.HasValue) facts = facts.Where(c => c.OrderId == filter.OrderId);
        if (filter.SupplierId.HasValue) facts = facts.Where(c => c.SupplierId == filter.SupplierId);
        if (filter.PurchasedFrom.HasValue) facts = facts.Where(c => c.PurchasedOn >= filter.PurchasedFrom);
        if (filter.PurchasedTo.HasValue) facts = facts.Where(c => c.PurchasedOn <= filter.PurchasedTo);

        // Join only towards a single target and its parent; never expand a project to its children.
        var rows = from cost in facts
                   join o in db.WorkOrders on cost.OrderId equals (Guid?)o.Id into orders
                   from order in orders.DefaultIfEmpty()
                   join p in db.Projects on (cost.ProjectId ?? order.ProjectId) equals (Guid?)p.Id into projects
                   from project in projects.DefaultIfEmpty()
                   select new
                   {
                       Cost = cost,
                       ProjectId = (Guid?)project.Id,
                       TargetReference = cost.TargetKind == AllocationTargets.Project ? project.ReferenceNumber : order.ReferenceNumber,
                       ProjectReference = cost.TargetKind == AllocationTargets.Order ? project.ReferenceNumber : null
                   };
        if (filter.ProjectId.HasValue) rows = rows.Where(r => r.ProjectId == filter.ProjectId);

        if (await rows.AnyAsync(r => r.Cost.Currency != PurchaseRules.Currency, token))
            throw RequestException.Validation("currency", "Allocated purchase cost can only be totaled in AMD.");
        var count = await rows.CountAsync(token);
        var total = await rows.SumAsync(r => r.Cost.Amount, token);
        var page = await rows.OrderByDescending(r => r.Cost.PurchasedOn).ThenBy(r => r.Cost.AllocationId)
            .Skip((int)offset).Take(filter.PageSize)
            .Select(r => new AllocatedPurchaseCostRow(r.Cost.AllocationId, r.Cost.PurchaseId, r.Cost.PurchasedOn,
                r.Cost.SupplierId, r.Cost.SupplierName, r.Cost.TargetKind, r.TargetReference, r.ProjectReference,
                PurchaseValidation.FormatWhole(r.Cost.Amount), r.Cost.Currency))
            .ToArrayAsync(token);
        return new AllocatedPurchaseCostReport(count, PurchaseValidation.FormatWhole(total), PurchaseRules.Currency,
            filter.Page, filter.PageSize, page);
    }

    private static RequestException Denied() => new(ErrorCodes.Forbidden, "You do not have permission for this action.", 403);
}
