using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class SalaryPeriodConfiguration : IEntityTypeConfiguration<SalaryPeriod>
{
    public void Configure(EntityTypeBuilder<SalaryPeriod> e)
    {
        e.ToTable("salary_periods", LithographSchema.Finance, t =>
        {
            t.HasCheckConstraint("salary_period_month_ck", "extract(day from month) = 1");
            t.HasCheckConstraint("salary_period_version_ck", "version > 0");
            t.HasCheckConstraint("salary_period_components_ck",
                "least(base_pay, overtime_hours, overtime_rate, job_pay, bonus, deductions) >= 0");
            t.HasCheckConstraint("salary_period_net_ck",
                """
                net = trunc(net) AND net > 0 AND CASE WHEN opening_arrears
                  THEN greatest(base_pay, overtime_hours, overtime_rate, job_pay, bonus, deductions) = 0
                  ELSE net = base_pay + overtime_hours * overtime_rate + job_pay + bonus - deductions END
                """);
            t.HasTrigger("salary_period_seal");
        });
        e.HasKey(p => p.Id);
        e.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(p => p.EmployeeId).HasColumnName("employee_id");
        e.Property(p => p.Month).HasColumnName("month");
        e.Property(p => p.OpeningArrears).HasColumnName("opening_arrears").HasDefaultValue(false);
        e.Property(p => p.Version).HasColumnName("version").IsConcurrencyToken();
        e.Property(p => p.BasePay).HasColumnName("base_pay");
        e.Property(p => p.OvertimeHours).HasColumnName("overtime_hours");
        e.Property(p => p.OvertimeRate).HasColumnName("overtime_rate");
        e.Property(p => p.JobPay).HasColumnName("job_pay");
        e.Property(p => p.Bonus).HasColumnName("bonus");
        e.Property(p => p.Deductions).HasColumnName("deductions");
        e.Property(p => p.Net).HasColumnName("net");
        e.HasIndex(p => new { p.EmployeeId, p.Month }).IsUnique();
        e.HasOne<Employee>().WithMany().HasForeignKey(p => p.EmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SalaryObligationConfiguration : IEntityTypeConfiguration<SalaryObligation>
{
    public void Configure(EntityTypeBuilder<SalaryObligation> e)
    {
        e.ToTable("salary_obligations", LithographSchema.Finance, t => t.HasTrigger("salary_obligation_seal"));
        e.HasKey(o => o.PeriodId);
        e.Property(o => o.PeriodId).HasColumnName("period_id").ValueGeneratedNever();
        e.Property(o => o.ReviewedVersion).HasColumnName("reviewed_version");
        e.Property(o => o.Amount).HasColumnName("amount");
        e.Property(o => o.ActorUserId).HasColumnName("actor_user_id");
        e.Property(o => o.ApproverEmployeeId).HasColumnName("approver_employee_id");
        e.Property(o => o.ApprovedAt).HasColumnName("approved_at");
        e.Property(o => o.IdempotencyKey).HasColumnName("idempotency_key");
        e.HasIndex(o => new { o.ActorUserId, o.IdempotencyKey }).IsUnique();
        e.HasOne<SalaryPeriod>().WithOne().HasForeignKey<SalaryObligation>(o => o.PeriodId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<UserAccount>().WithMany().HasForeignKey(o => o.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Employee>().WithMany().HasForeignKey(o => o.ApproverEmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}
