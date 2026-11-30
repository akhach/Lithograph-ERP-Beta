using System.Text.Json.Serialization;
using Lithograph.Application.Modules.Access;

namespace Lithograph.Application.Modules.Finance;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SalarySplit(Guid PeriodId, string Amount);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecordSalaryPayment(Guid EmployeeId, Guid AccountId, string Amount, string BusinessOn,
    Guid IdempotencyKey, IReadOnlyList<SalarySplit>? Allocations = null);

public sealed record SettledAllocation(Guid PeriodId, string Amount, string Remaining);
public sealed record SalaryPaymentReceipt(Guid PaymentId, Guid EmployeeId, Guid AccountId, string Amount,
    DateOnly BusinessOn, IReadOnlyList<SettledAllocation> Allocations);

// Salary projection deliberately has no account or movement identifiers.
public sealed record SalaryPaymentLine(DateOnly BusinessOn, string PaymentAmount, string Allocated);
public sealed record SalaryPeriodSettlement(Guid PeriodId, string Month, string Approved, string Remaining,
    IReadOnlyList<SalaryPaymentLine> Payments);
public sealed record SalarySettlement(Guid EmployeeId, IReadOnlyList<SalaryPeriodSettlement> Periods);

public interface ISalaryPayments
{
    Task<SalarySettlement> SettlementAsync(Caller actor, Guid employeeId, CancellationToken ct);
    Task<SalaryPaymentReceipt> RecordAsync(Caller actor, RecordSalaryPayment input, CancellationToken ct);
    Task<SalaryPaymentReceipt> RecoverPaymentAsync(Caller actor, Guid key, CancellationToken ct);
}
