using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Purchasing;

namespace Lithograph.Application.Coordination;

/// <summary>A test seam. Production does nothing. It pauses a purchase-details read after the allocation rows are loaded.</summary>
public interface IPurchaseAllocationReadFault
{
    Task AfterAllocationsLoadedAsync(CancellationToken cancellationToken);
}

public sealed class NoPurchaseAllocationReadFault : IPurchaseAllocationReadFault
{
    public Task AfterAllocationsLoadedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>A test seam. Production does nothing. A throw leaves the allocation transaction uncommitted.</summary>
public interface IAllocatePurchaseFault
{
    void AfterAllocationFlush();

    Task AfterAllocationHeldAsync(CancellationToken cancellationToken);
}

public sealed class NoAllocatePurchaseFault : IAllocatePurchaseFault
{
    public void AfterAllocationFlush()
    {
    }

    public Task AfterAllocationHeldAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// Appends one allocation revision for a purchase (A-PUR-06, A-PUR-23, A-PUR-25, A-PUR-28, A-PRC-07).
/// It does not change the purchase, the payable, a payment, work status, an agreed price, or a warehouse quantity.
/// </summary>
public sealed class AllocatePurchaseWorkflow(
    ICommandRunner runner,
    ICostAllocations allocations,
    RecordPurchaseWorkflow records,
    IAllocatePurchaseFault faults)
{
    public async Task<PurchaseDetailResponse> AllocateAsync(
        Caller caller,
        AllocationDraft draft,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        RequireAllocate(caller);
        return await runner.RunIdempotentAsync(
            AllocationValidation.Scope(caller.UserId, idempotencyKey, draft),
            async (context, token) =>
            {
                RequireAllocate(caller);
                var revisionId = await allocations.ReplaceAsync(context, caller, draft, idempotencyKey, token);
                await faults.AfterAllocationHeldAsync(token);
                faults.AfterAllocationFlush();
                return new IdempotencyOutcome(PurchaseRules.AllocationResource, revisionId);
            },
            async (revisionId, token) => await ReadRevisionAsync(caller, revisionId, token),
            cancellationToken);
    }

    public async Task<PurchaseDetailResponse> ResolveAsync(Caller caller, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        RequireAllocate(caller);
        var committed = await runner.ReadCommittedResourceAsync(caller.UserId, PurchaseRules.AllocateCommand, idempotencyKey, cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != PurchaseRules.AllocationResource)
        {
            throw NotMatched();
        }

        return await ReadRevisionAsync(caller, resource.ResourceId, cancellationToken);
    }

    public Task<PurchasingPage<AllocationTargetOption>> SearchAsync(
        Caller caller,
        string? kind,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default) =>
        allocations.SearchTargetsAsync(caller, kind, search, page, pageSize, cancellationToken);

    private async Task<PurchaseDetailResponse> ReadRevisionAsync(Caller caller, Guid revisionId, CancellationToken cancellationToken)
    {
        RequireAllocate(caller);
        var purchaseId = await allocations.FindPurchaseIdAsync(revisionId, cancellationToken) ?? throw NotMatched();
        try
        {
            return await records.ComposeForCallerAsync(caller, purchaseId, cancellationToken);
        }
        catch (RequestException exception) when (exception.Code == ErrorCodes.NotFound)
        {
            throw NotMatched();
        }
    }

    private static void RequireAllocate(Caller caller)
    {
        if (!PurchaseValidation.CanAllocate(caller))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission to allocate purchase costs.", 403);
        }
    }

    private static RequestException NotMatched() =>
        new(ErrorCodes.NotFound, "This allocation could not be matched.", 404);
}
