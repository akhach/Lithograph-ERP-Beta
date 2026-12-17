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
/// Creates one order and, in the same transaction, its team, folders, checklist,
/// and image attachment rows. Files moves those images from temporary to attached.
/// A failure leaves no order and does not delete the uploaded bytes.
/// </summary>
public sealed class CreateOrderWorkflow(
    ICommandRunner runner,
    IWorkAdministration work,
    IWorkImageFiles imageFiles,
    IStoredFileFault faults,
    ICompanyProfile company,
    OrderView views,
    WorkTrackingPilot pilot)
{
    public async Task<OrderResponse> CreateAsync(Caller caller, OrderWrite request, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        if (!caller.Permissions.Contains(PermissionCatalog.CreateWorkCode))
        {
            throw Forbidden();
        }

        pilot.RejectIf(request.Kind != WorkKinds.Standalone || request.ProjectId is not null);
        await company.EnsureAsync(cancellationToken);
        var scope = new IdempotencyScope(caller.UserId, WorkCommands.CreateOrder, idempotencyKey, work.FingerprintOrderCreate(request));
        return await runner.RunIdempotentAsync(
            scope,
            async (context, token) =>
            {
                var staged = await work.StageOrderCreateAsync(context, caller, request, token);
                if (staged.Images.ChangesLifecycle)
                {
                    await imageFiles.ApplyAsync(
                        context,
                        caller,
                        WorkImageOwners.Order,
                        staged.OrderId,
                        staged.Images.Removed,
                        staged.Images.Added,
                        token);
                }

                faults.BeforeLifecycleCommit();
                return new IdempotencyOutcome(WorkResources.Order, staged.OrderId);
            },
            (orderId, token) => views.ReadAsync(caller, orderId, token),
            cancellationToken);
    }

    public async Task<OrderCreationMatch> ResolveCreatedOrderAsync(Caller caller, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        if (!caller.Permissions.Contains(PermissionCatalog.ViewWorkCode))
        {
            throw Forbidden();
        }

        var committed = await runner.ReadCommittedResourceAsync(caller.UserId, WorkCommands.CreateOrder, idempotencyKey, cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != WorkResources.Order)
        {
            throw NotMatched();
        }

        OrderResponse order;
        try
        {
            order = await views.ReadAsync(caller, resource.ResourceId, cancellationToken);
        }
        catch (RequestException exception) when (exception.Code == ErrorCodes.NotFound)
        {
            throw NotMatched();
        }

        return new OrderCreationMatch(order.Id, order.ReferenceNumber, order.Version);
    }

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission for this action.", 403);

    private static RequestException NotMatched() =>
        new(ErrorCodes.NotFound, "This save could not be matched to an order.", 404);
}
