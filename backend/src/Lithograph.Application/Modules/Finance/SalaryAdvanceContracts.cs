using System.Text.Json.Serialization;
using Lithograph.Application.Modules.Access;

namespace Lithograph.Application.Modules.Finance;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecordSalaryAdvance(Guid EmployeeId, Guid AccountId, string Amount, string BusinessOn, Guid IdempotencyKey);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ApplySalaryAdvance(Guid PeriodId, string Amount, Guid IdempotencyKey,
    string? ExpectedUnapplied, string? ExpectedRemainingDue);

public sealed record AdvanceBalance(Guid AdvanceId, Guid EmployeeId, DateOnly BusinessOn, string Amount, string Unapplied);
public sealed record AdvanceReceipt(AdvanceBalance Advance, Guid AccountId, Guid MovementId);
public sealed record AdvanceApplicationLine(Guid ApplicationId, Guid AdvanceId, Guid PeriodId, string Amount);
public sealed record ApplicationReceipt(AdvanceApplicationLine Application, string Unapplied, string RemainingDue);
public sealed record EligibleSalaryPeriod(Guid PeriodId, string Month, string Approved, string Remaining);

public interface ISalaryAdvances
{
    Task<SalaryLookupPage<SalaryEmployeeOption>> RecipientsAsync(Caller actor, string? search, int page, int pageSize, CancellationToken ct);
    Task<SalaryLookupPage<AdvanceBalance>> AdvancesAsync(Caller actor, Guid? employeeId, int page, int pageSize, CancellationToken ct);
    Task<SalaryLookupPage<EligibleSalaryPeriod>> EligiblePeriodsAsync(Caller actor, Guid employeeId, int page, int pageSize, CancellationToken ct);
    Task<SalaryLookupPage<AdvanceApplicationLine>> ApplicationsAsync(Caller actor, Guid advanceId, int page, int pageSize, CancellationToken ct);
    Task<AdvanceReceipt> RecordAdvanceAsync(Caller actor, RecordSalaryAdvance input, CancellationToken ct);
    Task<ApplicationReceipt> ApplyAdvanceAsync(Caller actor, Guid advanceId, ApplySalaryAdvance input, CancellationToken ct);
    Task<AdvanceReceipt> RecoverAdvanceAsync(Caller actor, Guid key, CancellationToken ct);
    Task<ApplicationReceipt> RecoverApplicationAsync(Caller actor, Guid key, CancellationToken ct);
}
