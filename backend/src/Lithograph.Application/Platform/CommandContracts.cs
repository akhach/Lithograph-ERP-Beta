namespace Lithograph.Application.Platform;

public interface ICommandContext
{
    DateTimeOffset UtcNow { get; }

    /// <summary>Records lock order, then acquires the lock. Must run before the command's first write.</summary>
    Task AcquireAsync(AdvisoryLock request, CancellationToken cancellationToken);

    /// <summary>Saves tracked changes for one module inside the runner's transaction.</summary>
    Task FlushAsync(string module, CancellationToken cancellationToken);
}

public interface ICommandRunner
{
    Task RunAsync(Func<ICommandContext, CancellationToken, Task> command, CancellationToken cancellationToken);

    Task<T> RunAsync<T>(Func<ICommandContext, CancellationToken, Task<T>> command, CancellationToken cancellationToken);

    /// <summary>
    /// Runs a create once for this actor, command type, and key.
    /// The response is rebuilt by <paramref name="replay"/> after commit and on a matching retry.
    /// </summary>
    Task<T> RunIdempotentAsync<T>(
        IdempotencyScope scope,
        Func<ICommandContext, CancellationToken, Task<IdempotencyOutcome>> command,
        Func<Guid, CancellationToken, Task<T>> replay,
        CancellationToken cancellationToken);

    /// <summary>
    /// True when this key already committed the same fingerprint and has not expired.
    /// Pending, mismatched, and expired keys return false and are left unchanged.
    /// </summary>
    Task<bool> HasReusableResultAsync(IdempotencyScope scope, CancellationToken cancellationToken);

    /// <summary>
    /// The resource this actor committed for this command and key, including a different fingerprint.
    /// Pending and missing keys return null. Another actor's key is not visible because the actor id is part of the lookup.
    /// </summary>
    Task<CommittedResource?> ReadCommittedResourceAsync(Guid actorUserId, string commandType, Guid key, CancellationToken cancellationToken);
}

/// <summary>A committed create's resource. No request body or response body is included.</summary>
public readonly record struct CommittedResource(string ResourceType, Guid ResourceId);

/// <summary>One caller's key for one command. The fingerprint is the exact bound payload.</summary>
public sealed record IdempotencyScope(Guid ActorUserId, string CommandType, Guid Key, string Fingerprint);

/// <summary>The resource a committed create should be read back from. No response body is stored.</summary>
public readonly record struct IdempotencyOutcome(string ResourceType, Guid ResourceId);

/// <summary>Transaction-scoped advisory lock. Rank and entity order are the deterministic acquisition key.</summary>
public sealed record AdvisoryLock(int ModuleRank, int EntityOrder, int Key1, int Key2);

/// <summary>Ranks from the architecture module table. Lock order is rank, then entity, then id.</summary>
public static class ModuleRank
{
    public const int Access = 1;
    public const int Company = 2;
    public const int People = 3;
    public const int Files = 4;
    public const int Partners = 5;
    public const int Catalog = 6;
    public const int Work = 7;
    public const int Calculation = 8;
    public const int Purchasing = 9;
    public const int Finance = 10;
    public const int Reporting = 11;
}

public static class AccessEntityOrder
{
    public const int Director = 1;
}

public static class CompanyEntityOrder
{
    public const int Profile = 1;
}

public static class CompanyAdvisoryLocks
{
    /// <summary>Keys 1002/1 are the single company profile. They are not derived from the row id.</summary>
    public static AdvisoryLock Profile { get; } = new(ModuleRank.Company, CompanyEntityOrder.Profile, 1002, 1);
}

public static class FilesEntityOrder
{
    public const int StoredFile = 1;
}

public static class FilesAdvisoryLocks
{
    public static AdvisoryLock StoredFile(Guid fileId)
    {
        Span<byte> bytes = stackalloc byte[16];
        if (!fileId.TryWriteBytes(bytes))
        {
            throw new InvalidOperationException("Could not read the file id.");
        }

        return new AdvisoryLock(
            ModuleRank.Files,
            FilesEntityOrder.StoredFile,
            BitConverter.ToInt32(bytes[..4]),
            BitConverter.ToInt32(bytes[4..8]));
    }
}

public static class WorkEntityOrder
{
    public const int Reference = 1;

    public const int Project = 2;
}

public static class WorkAdvisoryLocks
{
    /// <summary>One lock per reference kind and year. Keys 1007 and the year/kind stay in Work rank.</summary>
    public static AdvisoryLock Reference(string kind, int year)
    {
        var kindCode = kind == "project" ? 2 : 1;
        return new AdvisoryLock(ModuleRank.Work, WorkEntityOrder.Reference, 1007, (year * 10) + kindCode);
    }

    /// <summary>One lock per project so finish, reopen, cancel, and child creation agree on that project's finished mark.</summary>
    public static AdvisoryLock Project(Guid projectId)
    {
        Span<byte> bytes = stackalloc byte[16];
        if (!projectId.TryWriteBytes(bytes))
        {
            throw new InvalidOperationException("Could not read the project id.");
        }

        return new AdvisoryLock(
            ModuleRank.Work,
            WorkEntityOrder.Project,
            BitConverter.ToInt32(bytes[..4]),
            BitConverter.ToInt32(bytes[4..8]));
    }
}

public static class AccessAdvisoryLocks
{
    /// <summary>Keys 1001/1 are the installation director lock. They are not derived from a row id.</summary>
    public static AdvisoryLock Director { get; } = new(ModuleRank.Access, AccessEntityOrder.Director, 1001, 1);
}

public readonly record struct LockPosition(int ModuleRank, int EntityOrder) : IComparable<LockPosition>
{
    public int CompareTo(LockPosition other)
    {
        var byRank = ModuleRank.CompareTo(other.ModuleRank);
        return byRank != 0 ? byRank : EntityOrder.CompareTo(other.EntityOrder);
    }
}

/// <summary>Highest lock already taken in one command. A later lower position is a lock-order violation.</summary>
public sealed class LockPlan
{
    public LockPosition? Highest { get; private set; }

    public bool TryRecord(LockPosition next, out string? disorder)
    {
        if (Highest is LockPosition highest && next.CompareTo(highest) < 0)
        {
            disorder = $"Lock request {next.ModuleRank}:{next.EntityOrder} follows {highest.ModuleRank}:{highest.EntityOrder}.";
            return false;
        }

        Highest = next;
        disorder = null;
        return true;
    }
}

public sealed class LockOrderException(string message) : InvalidOperationException(message);

public sealed class TransactionOwnershipException(string message) : InvalidOperationException(message);

public sealed class ModuleWriteException(string message) : InvalidOperationException(message);
