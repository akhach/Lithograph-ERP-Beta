namespace Lithograph.Domain.Modules.Finance;

// Like SalaryAccess, these policies are not entries in the auto-granted permission catalog.
public static class BalanceCheckAccess
{
    public const string View = "finance.view_balance_checks";
    public const string Save = "finance.save_balance_checks";
}

public sealed class BalanceCheck : IImmutablePosting
{
    public Guid Id { get; init; }
    public Guid AccountId { get; init; }
    public DateOnly Cutoff { get; init; }
    public decimal Observed { get; init; }
    public decimal ReviewedLedger { get; init; }
    public decimal Difference { get; init; }
    public Guid ActorUserId { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
    public Guid IdempotencyKey { get; init; }
}
