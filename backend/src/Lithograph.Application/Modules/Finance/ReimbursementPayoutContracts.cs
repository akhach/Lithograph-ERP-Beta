using System.Text.Json.Serialization;
using Lithograph.Application.Modules.Access;

namespace Lithograph.Application.Modules.Finance;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReimbursementPayoutInput(Guid IdempotencyKey, Guid ReimbursementId, Guid? AccountId, string? Amount, string? BusinessOn);

public sealed record ReimbursementOption(Guid ReimbursementId, Guid EmployeeId, string EmployeeName, DateTimeOffset ApprovedAt,
    string Approved, string Paid, string Remaining, string Currency);

public sealed record ReimbursementPage(IReadOnlyList<ReimbursementOption> Items, int Page, int PageSize, int Total);

public sealed record ReimbursementReceipt(Guid PayoutId, Guid AccountId, string Amount, DateOnly BusinessOn, ReimbursementOption Reimbursement);

public interface IReimbursementPayouts
{
    Task<ReimbursementReceipt> RecordAsync(Caller actor, ReimbursementPayoutInput input, CancellationToken token);
    Task<ReimbursementReceipt> RecoverAsync(Caller actor, Guid key, CancellationToken token);
    Task<ReimbursementPage> ListAsync(Caller actor, Guid? employeeId, string? search, bool outstandingOnly, int page, int pageSize, CancellationToken token);
}
