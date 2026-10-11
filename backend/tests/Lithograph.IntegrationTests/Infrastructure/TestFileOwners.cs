using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Files;

namespace Lithograph.IntegrationTests.Infrastructure;

public sealed class TestFileOwners : IFileOwnerPolicy
{
    private readonly object gate = new();
    private readonly Dictionary<Guid, HashSet<Guid>> attach = [];
    private readonly Dictionary<Guid, HashSet<Guid>> read = [];
    private readonly Dictionary<Guid, HashSet<Guid>> detach = [];

    public string OwnerType => "test";

    public void Add(Guid ownerId, IEnumerable<Guid> attachUserIds, IEnumerable<Guid> readUserIds, IEnumerable<Guid> detachUserIds)
    {
        lock (gate)
        {
            attach[ownerId] = attachUserIds.ToHashSet();
            read[ownerId] = readUserIds.ToHashSet();
            detach[ownerId] = detachUserIds.ToHashSet();
        }
    }

    public void Remove(Guid ownerId)
    {
        lock (gate)
        {
            attach.Remove(ownerId);
            read.Remove(ownerId);
            detach.Remove(ownerId);
        }
    }

    public void Clear()
    {
        lock (gate)
        {
            attach.Clear();
            read.Clear();
            detach.Clear();
        }
    }

    public Task<FileOwnerAnswer> EvaluateAsync(
        Caller caller,
        Guid ownerId,
        Guid fileId,
        FileOwnerAction action,
        CancellationToken cancellationToken)
    {
        _ = fileId;
        lock (gate)
        {
            var set = action switch
            {
                FileOwnerAction.Attach => attach,
                FileOwnerAction.Read => read,
                FileOwnerAction.Detach => detach,
                _ => throw new ArgumentOutOfRangeException(nameof(action)),
            };
            if (!set.TryGetValue(ownerId, out var users))
            {
                return Task.FromResult(FileOwnerAnswer.Missing);
            }

            return Task.FromResult(users.Contains(caller.UserId) ? FileOwnerAnswer.Allow : FileOwnerAnswer.Deny);
        }
    }
}

public sealed class StoredFileFaultGate : IStoredFileFault
{
    private TaskCompletionSource? pendingEntry;
    private Task? release;

    public int Remaining { get; set; }

    public int LifecycleFaults { get; set; }

    public void ArmLock(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void Clear()
    {
        Remaining = 0;
        LifecycleFaults = 0;
        release = null;
        Interlocked.Exchange(ref pendingEntry, null);
    }

    public void BeforeMetadataSave()
    {
        if (Remaining <= 0)
        {
            return;
        }

        Remaining--;
        throw new InvalidOperationException("Injected file metadata failure.");
    }

    public void BeforeLifecycleCommit()
    {
        if (LifecycleFaults <= 0)
        {
            return;
        }

        LifecycleFaults--;
        throw new InvalidOperationException("Injected lifecycle failure.");
    }

    public async Task WaitAfterLockAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }
}
