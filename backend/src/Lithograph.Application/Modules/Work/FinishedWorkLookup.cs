namespace Lithograph.Application.Modules.Work;

/// <summary>
/// Reads work rows for finance. It does not take locks and it does not match a customer.
/// Project ids are locked before order ids.
/// </summary>
public interface IFinishedWorkLookup
{
    Task<IReadOnlySet<Guid>> FinishedOwnersAsync(IReadOnlyCollection<Guid> ownerIds, CancellationToken cancellationToken = default);

    Task<WorkOwnerLocks> OwnersToLockAsync(IReadOnlyCollection<Guid> ownerIds, CancellationToken cancellationToken = default);
}

/// <summary>Work rows a receipt correction must lock before it locks finance.</summary>
public sealed record WorkOwnerLocks(IReadOnlyList<Guid> ProjectIds, IReadOnlyList<Guid> OrderIds);
