using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Files;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Work;

/// <summary>
/// Reading an order or project image requires permission to view that record and a matching attachment row.
/// The generic file attach and detach endpoints stay denied. Ordering and lifecycle change together
/// when the order or project is saved.
/// </summary>
public sealed class OrderImageOwnerPolicy(LithographDbContext db, WorkTrackingPilot pilot) : IFileOwnerPolicy
{
    public string OwnerType => WorkImageOwners.Order;

    public Task<FileOwnerAnswer> EvaluateAsync(
        Caller caller,
        Guid ownerId,
        Guid fileId,
        FileOwnerAction action,
        CancellationToken cancellationToken) =>
        WorkImageAccess.EvaluateAsync(db, pilot, caller, ownerId, fileId, action, project: false, cancellationToken);
}

public sealed class ProjectImageOwnerPolicy(LithographDbContext db, WorkTrackingPilot pilot) : IFileOwnerPolicy
{
    public string OwnerType => WorkImageOwners.Project;

    public Task<FileOwnerAnswer> EvaluateAsync(
        Caller caller,
        Guid ownerId,
        Guid fileId,
        FileOwnerAction action,
        CancellationToken cancellationToken) =>
        WorkImageAccess.EvaluateAsync(db, pilot, caller, ownerId, fileId, action, project: true, cancellationToken);
}

internal static class WorkImageAccess
{
    public static async Task<FileOwnerAnswer> EvaluateAsync(
        LithographDbContext db,
        WorkTrackingPilot pilot,
        Caller caller,
        Guid ownerId,
        Guid fileId,
        FileOwnerAction action,
        bool project,
        CancellationToken cancellationToken)
    {
        if (pilot.Enabled && (project || !await pilot.Orders(db.WorkOrders).AnyAsync(order => order.Id == ownerId, cancellationToken)))
        {
            return FileOwnerAnswer.Missing;
        }

        if (action != FileOwnerAction.Read || !caller.Permissions.Contains(PermissionCatalog.ViewWorkCode))
        {
            var exists = project
                ? await db.Projects.AsNoTracking().AnyAsync(row => row.Id == ownerId, cancellationToken)
                : await db.WorkOrders.AsNoTracking().AnyAsync(row => row.Id == ownerId, cancellationToken);
            return exists ? FileOwnerAnswer.Deny : FileOwnerAnswer.Missing;
        }

        var linked = await db.ImageAttachments.AsNoTracking().AnyAsync(
            row => row.FileId == fileId && (project ? row.ProjectId == ownerId : row.OrderId == ownerId),
            cancellationToken);
        if (linked)
        {
            return FileOwnerAnswer.Allow;
        }

        var ownerExists = project
            ? await db.Projects.AsNoTracking().AnyAsync(row => row.Id == ownerId, cancellationToken)
            : await db.WorkOrders.AsNoTracking().AnyAsync(row => row.Id == ownerId, cancellationToken);
        return ownerExists ? FileOwnerAnswer.Deny : FileOwnerAnswer.Missing;
    }
}
