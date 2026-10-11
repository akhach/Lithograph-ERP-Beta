using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Files;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Files;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Files;

/// <summary>
/// Moves order and project images between temporary and attached or retained.
/// The public attach and detach endpoints cannot do this: those policies deny the action
/// so a file cannot become attached without its ordering row.
/// </summary>
public sealed class WorkImageFiles(LithographDbContext db) : IWorkImageFiles
{
    public async Task ApplyAsync(
        ICommandContext context,
        Caller caller,
        string ownerType,
        Guid ownerId,
        IReadOnlyList<Guid> removed,
        IReadOnlyList<Guid> added,
        CancellationToken cancellationToken)
    {
        if (ownerType is not (WorkImageOwners.Order or WorkImageOwners.Project))
        {
            throw UnsupportedOwner();
        }

        if (!caller.Permissions.Contains(PermissionCatalog.EditWorkCode)
            && !caller.Permissions.Contains(PermissionCatalog.CreateWorkCode))
        {
            throw Forbidden();
        }

        if (added.Count > 0 && !caller.Permissions.Contains(PermissionCatalog.UploadFilesCode))
        {
            throw Forbidden();
        }

        foreach (var fileId in removed)
        {
            var file = await db.StoredFiles.SingleOrDefaultAsync(candidate => candidate.Id == fileId, cancellationToken) ?? throw NotFound();
            if (file.Lifecycle != FileLifecycle.Attached || file.OwnerType != ownerType || file.OwnerId != ownerId)
            {
                throw Forbidden();
            }

            file.Lifecycle = FileLifecycle.Retained;
            file.OwnerType = null;
            file.OwnerId = null;
            file.AttachedAt = null;
            file.DetachedAt = context.UtcNow;
        }

        foreach (var fileId in added)
        {
            var file = await db.StoredFiles.SingleOrDefaultAsync(candidate => candidate.Id == fileId, cancellationToken) ?? throw NotFound();
            if (file.Lifecycle == FileLifecycle.DeletionPending)
            {
                throw NotFound();
            }

            if (file.UploadedByUserId != caller.UserId || file.Lifecycle != FileLifecycle.Temporary || file.OwnerType is not null)
            {
                throw Forbidden();
            }

            file.Lifecycle = FileLifecycle.Attached;
            file.OwnerType = ownerType;
            file.OwnerId = ownerId;
            file.AttachedAt = context.UtcNow;
            file.DetachedAt = null;
        }

        if (removed.Count > 0 || added.Count > 0)
        {
            await context.FlushAsync(ModuleNames.Files, cancellationToken);
        }
    }

    private static RequestException NotFound() =>
        new(ErrorCodes.NotFound, "The image was not found.", StatusCodes.Status404NotFound);

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission for this action.", StatusCodes.Status403Forbidden);

    private static RequestException UnsupportedOwner() =>
        new(ErrorCodes.UnsupportedOwner, "This image cannot be attached to that kind of record.", StatusCodes.Status422UnprocessableEntity);
}
