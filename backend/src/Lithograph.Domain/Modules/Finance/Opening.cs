namespace Lithograph.Domain.Modules.Finance;

// One installation, one append-only revision chain. Confirmation seals this section only.
public sealed class OpeningRevision : IImmutablePosting
{
    public Guid Id { get; init; }
    public int Revision { get; init; }
    public Guid? PreviousId { get; init; }
    public string Action { get; init; } = "";
    public DateOnly StartingOn { get; init; }
    public string Draft { get; init; } = "";
    public string? Reason { get; init; }
    public Guid ActorUserId { get; init; }
    public Guid IdempotencyKey { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
}

// SourceId identifies the account, receipt, advance, independent debt or historical supplier payment.
// Replacement facts retain the same source; native obligation/allocation history records deltas.
public sealed class OpeningFact : IImmutablePosting
{
    public Guid Id { get; init; }
    public Guid RevisionId { get; init; }
    public Guid? PreviousId { get; init; }
    public Guid SourceId { get; init; }
    public string Kind { get; init; } = "";
    public string Reference { get; init; } = "";
    public DateOnly BusinessOn { get; init; }
    public decimal Amount { get; init; }
    public Guid? ObligationId { get; init; }
    public Guid? SupplierId { get; init; }
    public string? Lender { get; init; }
}
