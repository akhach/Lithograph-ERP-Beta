namespace Lithograph.Domain.Modules.Access;

/// <summary>
/// Single installation row. Once <see cref="InitializedAt"/> is set, first-run setup stays closed
/// even if the director user row is later removed.
/// </summary>
public sealed class InstallationState
{
    public const short SingletonId = 1;

    public short Id { get; set; } = SingletonId;

    public DateTimeOffset? InitializedAt { get; set; }

    // Pinned by private maintenance, never inferred from a username or current role membership.
    public Guid? InitialLocalDirectorId { get; set; }

    public Guid? LocalFinanceEmployeeId { get; private set; }

    public bool BindLocalFinance(Guid userId, Guid employeeId)
    {
        if (InitializedAt is null || userId == Guid.Empty || employeeId == Guid.Empty
            || InitialLocalDirectorId != userId || (LocalFinanceEmployeeId.HasValue && LocalFinanceEmployeeId != employeeId))
            throw new InvalidOperationException("Invalid local finance binding.");

        if (LocalFinanceEmployeeId.HasValue) return false;
        LocalFinanceEmployeeId = employeeId;
        return true;
    }
}
