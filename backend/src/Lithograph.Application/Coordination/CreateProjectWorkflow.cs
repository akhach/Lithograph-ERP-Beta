using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Company;
using Lithograph.Application.Modules.Files;
using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Work;

namespace Lithograph.Application.Coordination;

/// <summary>
/// Creates one project and, in the same transaction, its team, folder links,
/// and image attachment rows. Files moves those images from temporary to attached.
/// A failure leaves no project and does not delete the uploaded bytes.
/// </summary>
public sealed class CreateProjectWorkflow(
    ICommandRunner runner,
    IWorkAdministration work,
    IWorkImageFiles imageFiles,
    IStoredFileFault faults,
    ICompanyProfile company)
{
    public async Task<ProjectResponse> CreateAsync(Caller caller, ProjectWrite request, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        if (!caller.Permissions.Contains(PermissionCatalog.CreateWorkCode))
        {
            throw Forbidden();
        }

        await company.EnsureAsync(cancellationToken);
        var scope = new IdempotencyScope(caller.UserId, WorkCommands.CreateProject, idempotencyKey, work.FingerprintProjectCreate(request));
        return await runner.RunIdempotentAsync(
            scope,
            async (context, token) =>
            {
                var staged = await work.StageProjectCreateAsync(context, caller, request, token);
                if (staged.Images.ChangesLifecycle)
                {
                    await imageFiles.ApplyAsync(
                        context,
                        caller,
                        WorkImageOwners.Project,
                        staged.ProjectId,
                        staged.Images.Removed,
                        staged.Images.Added,
                        token);
                }

                faults.BeforeLifecycleCommit();
                return new IdempotencyOutcome(WorkResources.Project, staged.ProjectId);
            },
            work.GetProjectAsync,
            cancellationToken);
    }

    public async Task<OrderCreationMatch> ResolveCreatedProjectAsync(Caller caller, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        if (!caller.Permissions.Contains(PermissionCatalog.ViewWorkCode))
        {
            throw Forbidden();
        }

        var committed = await runner.ReadCommittedResourceAsync(caller.UserId, WorkCommands.CreateProject, idempotencyKey, cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != WorkResources.Project)
        {
            throw NotMatched();
        }

        ProjectResponse project;
        try
        {
            project = await work.GetProjectAsync(resource.ResourceId, cancellationToken);
        }
        catch (RequestException exception) when (exception.Code == ErrorCodes.NotFound)
        {
            throw NotMatched();
        }

        return new OrderCreationMatch(project.Id, project.ReferenceNumber, project.Version);
    }

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission for this action.", 403);

    private static RequestException NotMatched() =>
        new(ErrorCodes.NotFound, "This save could not be matched to a project.", 404);
}
