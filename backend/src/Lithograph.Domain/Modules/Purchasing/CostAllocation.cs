using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Purchasing;

public static class AllocationTargets
{
    public const string Order = "order";

    public const string Project = "project";

    public const string Overhead = "overhead";
}

/// <summary>One saved allocation set for a purchase. Earlier revisions stay (A-PUR-25, A-PRC-07).</summary>
public sealed class CostAllocationRevision : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid PurchaseId { get; set; }

    public int Sequence { get; set; }

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}

/// <summary>Stable allocation identity. Its target does not change.</summary>
public sealed class CostAllocation : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid PurchaseId { get; set; }

    public string TargetKind { get; set; } = string.Empty;

    public Guid? OrderId { get; set; }

    public Guid? ProjectId { get; set; }
}

/// <summary>One appended amount. A removed version stays and no longer counts toward actual cost.</summary>
public sealed class CostAllocationVersion : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid AllocationId { get; set; }

    public Guid RevisionId { get; set; }

    public Guid? PurchaseLineId { get; set; }

    public decimal Amount { get; set; }

    public bool Removed { get; set; }
}
