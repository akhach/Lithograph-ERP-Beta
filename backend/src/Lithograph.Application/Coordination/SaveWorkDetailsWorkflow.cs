using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Files;
using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Work;

namespace Lithograph.Application.Coordination;

/// <summary>
/// Saves an order or project and, in the same transaction, attaches newly referenced images
/// and retains images that left the sequence. Work owns the order. Files owns the bytes.
/// A failed save rolls both back. Bytes referenced by a saved record are not deleted.
/// </summary>
public sealed class SaveWorkDetailsWorkflow(
    ICommandRunner runner,
    IWorkAdministration work,
    IWorkImageFiles imageFiles,
    IStoredFileFault faults,
    OrderView views)
{
    public async Task<OrderResponse> SaveOrderAsync(Caller caller, Guid orderId, OrderWrite request, CancellationToken cancellationToken = default)
    {
        if (!caller.Permissions.Contains(PermissionCatalog.EditWorkCode))
        {
            throw Forbidden();
        }

        await runner.RunAsync(async (context, token) =>
        {
            var commit = await work.ApplyOrderUpdateAsync(context, caller, orderId, request, token);
            if (!commit.ChangesLifecycle)
            {
                return;
            }

            await imageFiles.ApplyAsync(context, caller, WorkImageOwners.Order, orderId, commit.Removed, commit.Added, token);
            faults.BeforeLifecycleCommit();
        }, cancellationToken);
        return await views.ReadAsync(caller, orderId, cancellationToken);
    }

    public async Task<ProjectResponse> SaveProjectAsync(Caller caller, Guid projectId, ProjectWrite request, CancellationToken cancellationToken = default)
    {
        if (!caller.Permissions.Contains(PermissionCatalog.EditWorkCode))
        {
            throw Forbidden();
        }

        await runner.RunAsync(async (context, token) =>
        {
            var commit = await work.ApplyProjectUpdateAsync(context, caller, projectId, request, token);
            if (!commit.ChangesLifecycle)
            {
                return;
            }

            await imageFiles.ApplyAsync(context, caller, WorkImageOwners.Project, projectId, commit.Removed, commit.Added, token);
            faults.BeforeLifecycleCommit();
        }, cancellationToken);
        return await work.GetProjectAsync(projectId, cancellationToken);
    }

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission for this action.", 403);
}
