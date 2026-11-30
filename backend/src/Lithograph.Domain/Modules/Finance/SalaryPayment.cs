namespace Lithograph.Domain.Modules.Finance;

// The movement owns the amount, date, account and actor. This one-to-one extension
// holds only the salary-specific facts, including the identity verified at recording.
public sealed class SalaryPayment : IImmutablePosting
{
    public const string Purpose = "salary_payment";
    public Guid MovementId { get; init; }
    public Guid EmployeeId { get; init; }
    public Guid RecorderEmployeeId { get; init; }
}

public sealed class SalaryPaymentAllocation : IImmutablePosting
{
    public Guid MovementId { get; init; }
    public Guid PeriodId { get; init; }
    public decimal Amount { get; init; }
}
