using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class SalaryAdvanceConfiguration : IEntityTypeConfiguration<SalaryAdvance>
{
    public void Configure(EntityTypeBuilder<SalaryAdvance> e)
    {
        e.ToTable("salary_advances", LithographSchema.Finance, t =>
            t.HasCheckConstraint("salary_advance_nonself_ck", "employee_id <> recorder_employee_id"));
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.EmployeeId).HasColumnName("employee_id");
        e.Property(x => x.MovementId).HasColumnName("movement_id");
        e.Property(x => x.RecorderEmployeeId).HasColumnName("recorder_employee_id");
        e.HasOne<AccountMovement>().WithOne().HasForeignKey<SalaryAdvance>(x => x.MovementId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Employee>().WithMany().HasForeignKey(x => x.RecorderEmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SalaryAdvanceApplicationConfiguration : IEntityTypeConfiguration<SalaryAdvanceApplication>
{
    public void Configure(EntityTypeBuilder<SalaryAdvanceApplication> e)
    {
        e.ToTable("salary_advance_applications", LithographSchema.Finance, t =>
            t.HasCheckConstraint("salary_application_amount_ck", "amount = trunc(amount) AND amount > 0"));
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.Amount).HasColumnName("amount");
        e.Property(x => x.AdvanceId).HasColumnName("advance_id");
        e.Property(x => x.PeriodId).HasColumnName("period_id");
        e.Property(x => x.ActorUserId).HasColumnName("actor_user_id");
        e.Property(x => x.ApplicatorEmployeeId).HasColumnName("applicator_employee_id");
        e.Property(x => x.AppliedAt).HasColumnName("applied_at");
        e.HasOne<SalaryAdvance>().WithMany().HasForeignKey(x => x.AdvanceId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<SalaryObligation>().WithMany().HasForeignKey(x => x.PeriodId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Employee>().WithMany().HasForeignKey(x => x.ApplicatorEmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}
