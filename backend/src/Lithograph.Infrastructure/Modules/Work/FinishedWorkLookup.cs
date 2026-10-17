using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Work;

public sealed class FinishedWorkLookup(LithographDbContext db) : IFinishedWorkLookup
{
    public async Task<IReadOnlySet<Guid>> FinishedOwnersAsync(IReadOnlyCollection<Guid> ownerIds, CancellationToken cancellationToken = default)
    {
        if (ownerIds.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var ids = ownerIds.Distinct().ToArray();
        var orders = await db.WorkOrders.AsNoTracking()
            .Where(order => ids.Contains(order.Id) && order.WorkFinishedAt != null)
            .Select(order => order.Id)
            .ToListAsync(cancellationToken);
        var projects = await db.Projects.AsNoTracking()
            .Where(project => ids.Contains(project.Id) && project.WorkFinishedAt != null)
            .Select(project => project.Id)
            .ToListAsync(cancellationToken);
        return orders.Concat(projects).ToHashSet();
    }

    public async Task<WorkOwnerLocks> OwnersToLockAsync(IReadOnlyCollection<Guid> ownerIds, CancellationToken cancellationToken = default)
    {
        if (ownerIds.Count == 0)
        {
            return new WorkOwnerLocks([], []);
        }

        var ids = ownerIds.Distinct().ToArray();
        var orders = await db.WorkOrders.AsNoTracking()
            .Where(order => ids.Contains(order.Id))
            .Select(order => new { order.Id, order.ProjectId })
            .ToListAsync(cancellationToken);
        var orderIds = orders.Select(order => order.Id).ToHashSet();
        var projectIds = ids.Where(id => !orderIds.Contains(id)).ToList();
        foreach (var parentId in orders.Select(order => order.ProjectId).OfType<Guid>())
        {
            projectIds.Add(parentId);
        }

        return new WorkOwnerLocks(
            Sort(projectIds, AdvisoryLockKeys.WorkProject),
            Sort(orderIds, AdvisoryLockKeys.WorkOrder));
    }

    private static Guid[] Sort(IEnumerable<Guid> ids, int entityNamespace) =>
        ids.Distinct()
            .OrderBy(id => AdvisoryLockKeys.For(entityNamespace, id).Key2)
            .ThenBy(id => id)
            .ToArray();
}
