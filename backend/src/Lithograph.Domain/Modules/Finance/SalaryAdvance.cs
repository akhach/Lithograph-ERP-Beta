namespace Lithograph.Domain.Modules.Finance;

public sealed class SalaryAdvance : IImmutablePosting
{
    public const string Purpose = "salary_advance";
    public Guid Id { get; init; }
    public Guid? MovementId { get; init; }
    public Guid EmployeeId { get; init; }
    public Guid RecorderEmployeeId { get; init; }
}

public sealed class SalaryAdvanceApplication : IImmutablePosting
{
    public Guid Id { get; init; }
    public Guid AdvanceId { get; init; }
    public Guid PeriodId { get; init; }
    public decimal Amount { get; init; }
    public Guid ActorUserId { get; init; }
    public Guid ApplicatorEmployeeId { get; init; }
    public DateTimeOffset AppliedAt { get; init; }
}
