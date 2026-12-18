using System.Text.Json.Serialization;
using Lithograph.Application.Modules.Access;

namespace Lithograph.Application.Modules.Finance;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecordLoanEvent(Guid IdempotencyKey, Guid AccountId, string Kind, string Lender, string Amount,
    [property: JsonRequired] DateOnly BusinessOn, bool Completed, [property: JsonRequired] bool RecordedElsewhere,
    string? PrincipalPaid = null, string? InterestPaid = null, Guid? LoanId = null);

public sealed record LoanReceipt(Guid Id);
public sealed record LoanDetail(Guid Id, string Kind, string Lender, DateOnly BusinessOn, string Currency,
    string Amount, string? PrincipalPaid, string? InterestPaid,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? LoanId = null);

public sealed record LoanBalance(Guid LoanId, string Reference, string Lender, DateOnly BusinessOn,
    string Currency, string OpeningPrincipal, string PrincipalPaid, string RemainingPrincipal);

public interface ILoanEvents
{
    Task<LoanReceipt> RecordAsync(Caller actor, RecordLoanEvent input, CancellationToken ct);
    Task<LoanReceipt> RecoverAsync(Caller actor, Guid key, CancellationToken ct);
    Task<LoanDetail> DetailAsync(Caller actor, Guid id, CancellationToken ct);
    Task<LoanBalance[]> LoansAsync(Caller actor, CancellationToken ct);
}
