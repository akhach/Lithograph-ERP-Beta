using Lithograph.Domain.Modules.Platform;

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

    /// <summary>
    /// Runs a read in one repeatable-read snapshot. The runner begins and commits that transaction.
    /// </summary>
    Task<T> ReadSnapshotAsync<T>(Func<CancellationToken, Task<T>> read, CancellationToken cancellationToken);
}

/// <summary>A committed create's resource. No request body or response body is included.</summary>
public readonly record struct CommittedResource(string ResourceType, Guid ResourceId);

/// <summary>
/// One caller's key for one command. The fingerprint is the exact bound payload.
/// <see cref="CompatibleFingerprint"/> is an older hash of that same payload, accepted only when the caller proved the request did not change.
/// </summary>
public sealed record IdempotencyScope(
    Guid ActorUserId,
    string CommandType,
    Guid Key,
    string Fingerprint,
    string CommandClass = IdempotencyRecord.Other,
    string? CompatibleFingerprint = null);

/// <summary>The resource a committed create should be read back from. No response body is stored.</summary>
public readonly record struct IdempotencyOutcome(string ResourceType, Guid ResourceId);

/// <summary>
/// Transaction-scoped advisory lock. <see cref="LockPlan"/> checks module rank, then entity order.
/// Several locks of one entity are ordered by the caller. PostgreSQL waits on <see cref="Key1"/> and <see cref="Key2"/>.
/// </summary>
public sealed record AdvisoryLock(int ModuleRank, int EntityOrder, int Key1, int Key2);

/// <summary>Ranks from the architecture module table. LockPlan order is rank, then entity order.</summary>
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

public static class CatalogEntityOrder
{
    public const int Category = 1;
}

public static class PurchasingEntityOrder
{
    public const int Quotation = 1;

    public const int InternalRate = 2;

    public const int Purchase = 3;

    public const int PurchaseLine = 4;

    public const int CostAllocation = 5;
}

public static class PurchasingAdvisoryLocks
{
    /// <summary>One lock for supplier quotations. Keys 1009/1 stay in the Purchasing rank.</summary>
    public static AdvisoryLock Quotations { get; } = new(ModuleRank.Purchasing, PurchasingEntityOrder.Quotation, 1009, 1);

    /// <summary>One lock for internal rates. Keys 1009/2 stay in the Purchasing rank.</summary>
    public static AdvisoryLock InternalRates { get; } = new(ModuleRank.Purchasing, PurchasingEntityOrder.InternalRate, 1009, 2);

    public static AdvisoryLock Purchase(Guid purchaseId)
    {
        var keys = AdvisoryLockKeys.For(AdvisoryLockKeys.PurchasingPurchase, purchaseId);
        return new AdvisoryLock(ModuleRank.Purchasing, PurchasingEntityOrder.Purchase, keys.Key1, keys.Key2);
    }

    public static AdvisoryLock PurchaseLine(Guid lineId)
    {
        var keys = AdvisoryLockKeys.For(AdvisoryLockKeys.PurchasingPurchaseLine, lineId);
        return new AdvisoryLock(ModuleRank.Purchasing, PurchasingEntityOrder.PurchaseLine, keys.Key1, keys.Key2);
    }

    /// <summary>One lock per purchase line for its supplier-price versions. Entity order stays the supplier-price version.</summary>
    public static AdvisoryLock PurchasePrice(Guid lineId)
    {
        var keys = AdvisoryLockKeys.For(AdvisoryLockKeys.PurchasingPurchasePrice, lineId);
        return new AdvisoryLock(ModuleRank.Purchasing, PurchasingEntityOrder.Quotation, keys.Key1, keys.Key2);
    }

    /// <summary>One lock per purchase so concurrent allocation sets cannot pass the actual-cost cap.</summary>
    public static AdvisoryLock CostAllocation(Guid purchaseId)
    {
        var keys = AdvisoryLockKeys.For(AdvisoryLockKeys.PurchasingCostAllocation, purchaseId);
        return new AdvisoryLock(ModuleRank.Purchasing, PurchasingEntityOrder.CostAllocation, keys.Key1, keys.Key2);
    }
}

public static class CatalogAdvisoryLocks
{
    /// <summary>One lock for parameter categories and their fields. Keys 1006/1 stay in the Catalog rank.</summary>
    public static AdvisoryLock Categories { get; } = new(ModuleRank.Catalog, CatalogEntityOrder.Category, 1006, 1);
}

public static class AccessEntityOrder
{
    public const int Director = 1;
}

public static class CompanyEntityOrder
{
    public const int Profile = 1;
}

public static class PeopleAdvisoryLocks
{
    public static AdvisoryLock Employee(Guid id)
    {
        var keys = AdvisoryLockKeys.For(1_300_001, id);
        return new AdvisoryLock(ModuleRank.People, 1, keys.Key1, keys.Key2);
    }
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

    public const int Order = 3;

    public const int OrderType = 4;
}

public static class FinanceEntityOrder
{
    public const int Account = 1;

    public const int Receipt = 2;

    /// <summary>Same lock position as a receipt: after the account and before the obligation.</summary>
    public const int Advance = 2;

    public const int Obligation = 3;
}

/// <summary>
/// Advisory-lock key pairs. The first key is the entity namespace.
/// The second mixes every byte of the id. A hash collision only adds waiting.
/// </summary>
public static class AdvisoryLockKeys
{
    public const int WorkProject = 1_700_002;

    public const int WorkOrder = 1_700_003;

    public const int WorkOrderType = 1_700_004;

    public const int CalculationTemplate = 1_800_001;

    public const int ReportingTemplate = 2_100_001;

    public const int FinanceAccount = 2_000_001;

    public const int FinanceObligation = 2_000_002;

    public const int FinanceReceipt = 2_000_003;

    public const int FinanceAdvance = 2_000_004;

    public const int FinanceExpenseAdvance = 2_000_005;

    public const int FinanceReimbursement = 2_000_006;

    public const int FinanceLoan = 2_000_007;

    public const int PurchasingPurchase = 1_900_003;

    public const int PurchasingPurchaseLine = 1_900_004;

    public const int PurchasingCostAllocation = 1_900_005;

    public const int PurchasingPurchasePrice = 1_900_006;

    public static (int Key1, int Key2) For(int entityNamespace, Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        if (!id.TryWriteBytes(bytes))
        {
            throw new InvalidOperationException("Could not read the id.");
        }

        uint hash = 2166136261;
        for (var index = 0; index < bytes.Length; index++)
        {
            hash ^= bytes[index];
            hash *= 16777619;
        }

        return (entityNamespace, unchecked((int)hash));
    }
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
        var keys = AdvisoryLockKeys.For(AdvisoryLockKeys.WorkProject, projectId);
        return new AdvisoryLock(ModuleRank.Work, WorkEntityOrder.Project, keys.Key1, keys.Key2);
    }

    public static AdvisoryLock Order(Guid orderId)
    {
        var keys = AdvisoryLockKeys.For(AdvisoryLockKeys.WorkOrder, orderId);
        return new AdvisoryLock(ModuleRank.Work, WorkEntityOrder.Order, keys.Key1, keys.Key2);
    }

    public static AdvisoryLock OrderType(Guid orderTypeId)
    {
        var keys = AdvisoryLockKeys.For(AdvisoryLockKeys.WorkOrderType, orderTypeId);
        return new AdvisoryLock(ModuleRank.Work, WorkEntityOrder.OrderType, keys.Key1, keys.Key2);
    }
}

public static class CalculationEntityOrder
{
    public const int Template = 1;

    public const int UnitCode = 2;
}

public static class CalculationAdvisoryLocks
{
    public static AdvisoryLock Template(Guid templateId)
    {
        var keys = AdvisoryLockKeys.For(AdvisoryLockKeys.CalculationTemplate, templateId);
        return new AdvisoryLock(ModuleRank.Calculation, CalculationEntityOrder.Template, keys.Key1, keys.Key2);
    }

    /// <summary>One lock for the unit vocabulary. Keys 1800/1 stay in the Calculation rank.</summary>
    public static AdvisoryLock Units { get; } = new(ModuleRank.Calculation, CalculationEntityOrder.UnitCode, 1800, 1);
}

public static class FinanceAdvisoryLocks
{
    public static AdvisoryLock Account(Guid accountId)
    {
        var keys = AdvisoryLockKeys.For(AdvisoryLockKeys.FinanceAccount, accountId);
        return new AdvisoryLock(ModuleRank.Finance, FinanceEntityOrder.Account, keys.Key1, keys.Key2);
    }

    /// <summary>
    /// Account locks for one movement command, ordered by advisory key and then by account id.
    /// Duplicate ids and duplicate keys are acquired once. Other modules do not use this order.
    /// </summary>
    public static IReadOnlyList<AdvisoryLock> Accounts(params IEnumerable<Guid> accountIds)
    {
        var seen = new HashSet<(int Key1, int Key2)>();
        var locks = new List<AdvisoryLock>();
        foreach (var item in accountIds
            .Where(id => id != Guid.Empty)
            .Distinct()
            .Select(id => (Id: id, Lock: Account(id)))
            .OrderBy(item => item.Lock.Key1)
            .ThenBy(item => item.Lock.Key2)
            .ThenBy(item => item.Id))
        {
            if (seen.Add((item.Lock.Key1, item.Lock.Key2)))
            {
                locks.Add(item.Lock);
            }
        }

        return locks;
    }

    /// <summary>
    /// Receivable locks for one command, ordered by advisory key and then by owner id.
    /// The key is the work owner id, the same key a price change and a cancellation use.
    /// </summary>
    public static IReadOnlyList<AdvisoryLock> Receivables(IEnumerable<Guid> ownerIds)
    {
        var seen = new HashSet<(int Key1, int Key2)>();
        var locks = new List<AdvisoryLock>();
        foreach (var item in ownerIds
            .Where(id => id != Guid.Empty)
            .Distinct()
            .Select(id => (Id: id, Lock: Receivable(id)))
            .OrderBy(item => item.Lock.Key1)
            .ThenBy(item => item.Lock.Key2)
            .ThenBy(item => item.Id))
        {
            if (seen.Add((item.Lock.Key1, item.Lock.Key2)))
            {
                locks.Add(item.Lock);
            }
        }

        return locks;
    }

    public static AdvisoryLock Receipt(Guid receiptId)
    {
        var keys = AdvisoryLockKeys.For(AdvisoryLockKeys.FinanceReceipt, receiptId);
        return new AdvisoryLock(ModuleRank.Finance, FinanceEntityOrder.Receipt, keys.Key1, keys.Key2);
    }

    /// <summary>
    /// Receipt locks for one command, ordered by advisory key and then by receipt id.
    /// Duplicate ids are acquired once. A price reduction acquires these before the receivable.
    /// </summary>
    public static IReadOnlyList<AdvisoryLock> Receipts(IEnumerable<Guid> receiptIds)
    {
        var seen = new HashSet<(int Key1, int Key2)>();
        var locks = new List<AdvisoryLock>();
        foreach (var item in receiptIds
            .Where(id => id != Guid.Empty)
            .Distinct()
            .Select(id => (Id: id, Lock: Receipt(id)))
            .OrderBy(item => item.Lock.Key1)
            .ThenBy(item => item.Lock.Key2)
            .ThenBy(item => item.Id))
        {
            if (seen.Add((item.Lock.Key1, item.Lock.Key2)))
            {
                locks.Add(item.Lock);
            }
        }

        return locks;
    }

    public static AdvisoryLock Receivable(Guid orderId)
    {
        var keys = AdvisoryLockKeys.For(AdvisoryLockKeys.FinanceObligation, orderId);
        return new AdvisoryLock(ModuleRank.Finance, FinanceEntityOrder.Obligation, keys.Key1, keys.Key2);
    }

    public static AdvisoryLock Payable(Guid purchaseId)
    {
        var keys = AdvisoryLockKeys.For(AdvisoryLockKeys.FinanceObligation, purchaseId);
        return new AdvisoryLock(ModuleRank.Finance, FinanceEntityOrder.Obligation, keys.Key1, keys.Key2);
    }

    public static AdvisoryLock Advance(Guid advanceId)
    {
        var keys = AdvisoryLockKeys.For(AdvisoryLockKeys.FinanceAdvance, advanceId);
        return new AdvisoryLock(ModuleRank.Finance, FinanceEntityOrder.Advance, keys.Key1, keys.Key2);
    }

    public static AdvisoryLock ExpenseAdvance(Guid advanceId)
    {
        var keys = AdvisoryLockKeys.For(AdvisoryLockKeys.FinanceExpenseAdvance, advanceId);
        return new AdvisoryLock(ModuleRank.Finance, FinanceEntityOrder.Advance, keys.Key1, keys.Key2);
    }

    public static AdvisoryLock Reimbursement(Guid reimbursementId)
    {
        var keys = AdvisoryLockKeys.For(AdvisoryLockKeys.FinanceReimbursement, reimbursementId);
        return new AdvisoryLock(ModuleRank.Finance, FinanceEntityOrder.Obligation, keys.Key1, keys.Key2);
    }

    public static AdvisoryLock Loan(Guid loanId)
    {
        var keys = AdvisoryLockKeys.For(AdvisoryLockKeys.FinanceLoan, loanId);
        return new AdvisoryLock(ModuleRank.Finance, FinanceEntityOrder.Obligation, keys.Key1, keys.Key2);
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
