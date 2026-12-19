using System.Text.Json.Serialization;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;

namespace Lithograph.Application.Modules.Finance;

public sealed record OpeningAccount(string Reference, string Name, string Kind, [property: JsonRequired] decimal Amount);
public sealed record PriorPayment(string Reference, DateOnly BusinessOn, decimal Amount);
public sealed record OpeningSale(string Reference, DateOnly BusinessOn, Guid OwnerId, bool Project, int ExpectedVersion,
    string CustomerKind, Guid CustomerId, decimal Price, string TaxTreatment, PriorPayment[] Payments);
public sealed record OpeningPurchase(string Reference, PurchaseInput Purchase, AllocationLineInput[] Allocations, PriorPayment[] Payments);
public sealed record OpeningBalance(string Reference, DateOnly BusinessOn, string Kind, string PartyKind, Guid PartyId, decimal Amount);
public sealed record OpeningEmployee(string Reference, DateOnly BusinessOn, string Kind, Guid EmployeeId, decimal Amount,
    string? Month = null);
public sealed record OpeningLoan(string Reference, DateOnly BusinessOn, string Lender, decimal Principal);
public sealed record OpeningDraft(DateOnly StartingOn, OpeningAccount[] Accounts, OpeningSale[] Sales,
    OpeningPurchase[] Purchases, OpeningBalance[] Balances,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OpeningEmployee[]? Employees = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OpeningLoan[]? Loans = null);
public sealed record SaveOpening(Guid IdempotencyKey, int ExpectedRevision, OpeningDraft Draft);
public sealed record ConfirmOpening(Guid IdempotencyKey, int ExpectedRevision, bool Confirm);
public sealed record CorrectOpening(Guid IdempotencyKey, int ExpectedRevision, Guid FactId,
    [property: JsonRequired] decimal Amount, string Reason, bool Confirm);
public sealed record OpeningTotals(decimal Cash, decimal Bank, decimal Prices, decimal CustomerPaid, decimal Receivable,
    decimal CustomerAdvances, decimal SupplierTotal, decimal ActualCost, decimal AllocatedCost, decimal SupplierPaid,
    decimal Payable, decimal SupplierAdvances, decimal ExpenseAdvances = 0, decimal Reimbursements = 0,
    decimal SalaryAdvances = 0, decimal SalaryArrears = 0, decimal LoanPrincipal = 0);
public sealed record OpeningPosition(Guid FactId, Guid SourceId, Guid? ObligationId, string Kind, string Reference,
    decimal Amount, decimal? Remaining, Guid? PreviousId);
public sealed record OpeningDocument(string Reference, Guid OwnerId, Guid ObligationId, decimal Total, decimal Remaining);
public sealed record OpeningAudit(Guid Id, int Revision, Guid? PreviousId, string Action, Guid ActorUserId,
    DateTimeOffset RecordedAt, string? Reason, OpeningDraft Draft, OpeningPosition[] Entries);
public sealed record OpeningReview(int Revision, string Stage, OpeningDraft Draft, OpeningTotals Totals,
    OpeningDocument[] Documents, OpeningPosition[] Positions, OpeningAudit[] History)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? LocalConfirmationAllowed { get; init; }
}

public interface IFinancialOpening
{
    Task<OpeningReview> ReadAsync(Caller actor, CancellationToken ct);
    Task<OpeningReview> SaveAsync(Caller actor, SaveOpening request, CancellationToken ct);
    Task<OpeningReview> ConfirmAsync(Caller actor, ConfirmOpening request, CancellationToken ct);
    Task<OpeningReview> CorrectAsync(Caller actor, CorrectOpening request, CancellationToken ct);
}
