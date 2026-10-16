using Lithograph.Application.Modules.Access;

namespace Lithograph.Application.Modules.Purchasing;

public interface IJobCosts
{
    Task<OrderActualCostResponse> ReadOrderAsync(Caller actor, Guid orderId, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<ProjectActualCostResponse> ReadProjectAsync(Caller actor, Guid projectId, int page, int pageSize, CancellationToken cancellationToken = default);
}

public sealed record OrderActualCostResponse(
    string Currency,
    string Total,
    int Page,
    int PageSize,
    int TotalCount,
    IReadOnlyList<JobCostLineResponse> Lines);

public sealed record ProjectActualCostResponse(
    string Currency,
    string DirectTotal,
    string ChildTotal,
    string Total,
    int Page,
    int PageSize,
    int TotalCount,
    IReadOnlyList<JobCostLineResponse> Lines);

public sealed record JobCostLineResponse(
    Guid AllocationId,
    Guid PurchaseId,
    string SupplierName,
    DateOnly PurchasedOn,
    string Amount,
    string Scope,
    Guid? OrderId,
    string? OrderReference,
    string? OrderTitle);
