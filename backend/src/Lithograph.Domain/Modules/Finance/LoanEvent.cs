namespace Lithograph.Domain.Modules.Finance;

// Testing capabilities, deliberately outside the catalog synchronized to Director.
public static class LoanAccess
{
    public const string View = "finance.view_loan_details";
    public const string Record = "finance.record_loan_event";
}

public sealed class LoanEvent : IImmutablePosting
{
    public const string Purpose = "loan_event";
    public Guid Id { get; init; }
    public Guid MovementId { get; init; }
    public Guid? LoanId { get; init; }
    public required string Lender { get; init; }
    // Payment classifications only. A missing portion is not a zero-valued posting.
    public decimal? PrincipalPaid { get; init; }
    public decimal? InterestPaid { get; init; }
}
