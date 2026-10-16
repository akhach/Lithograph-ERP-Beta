using Lithograph.Application.Modules.Work;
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
}
