namespace Lithograph.Application.Modules.Work;

/// <summary>
/// Reads finished marks without taking a work lock.
/// Finance uses it after its own locks. It does not match a customer.
/// </summary>
public interface IFinishedWorkLookup
{
    Task<IReadOnlySet<Guid>> FinishedOwnersAsync(IReadOnlyCollection<Guid> ownerIds, CancellationToken cancellationToken = default);
}
