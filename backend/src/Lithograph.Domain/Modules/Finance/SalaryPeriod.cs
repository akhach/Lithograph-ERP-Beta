namespace Lithograph.Domain.Modules.Finance;

// Deliberately outside PermissionCatalog.All: catalog sync grants that entire set to Director.
// A-DEP-75 provisions the initial local Director separately from Testing fixture roles.
public static class SalaryAccess
{
    public const string View = "finance.view_salary";
    public const string Prepare = "finance.prepare_salary";
    public const string Approve = "finance.approve_salary";
    public const string RecordPayment = "finance.record_salary_payment";
    public const string RecordAdvance = "finance.record_salary_advance";
    public const string ApplyAdvance = "finance.apply_salary_advance";
    public static IReadOnlyList<string> Capabilities { get; } = [View, Prepare, Approve, RecordPayment, RecordAdvance, ApplyAdvance];
}

public sealed class SalaryPeriod
{
    public Guid Id { get; init; }
    public Guid EmployeeId { get; init; }
    public DateOnly Month { get; init; }
    public bool OpeningArrears { get; init; }
    public int Version { get; set; }
    public decimal BasePay { get; set; }
    public decimal OvertimeHours { get; set; }
    public decimal OvertimeRate { get; set; }
    public decimal JobPay { get; set; }
    public decimal Bonus { get; set; }
    public decimal Deductions { get; set; }
    public decimal Net { get; set; }
}

// The sealed approval is the salary obligation, not a payment or an M7 reimbursement.
public sealed class SalaryObligation : IImmutablePosting
{
    public Guid PeriodId { get; init; }
    public int ReviewedVersion { get; init; }
    public decimal Amount { get; init; }
    public Guid ActorUserId { get; init; }
    public Guid ApproverEmployeeId { get; init; }
    public DateTimeOffset ApprovedAt { get; init; }
    public Guid IdempotencyKey { get; init; }
}
