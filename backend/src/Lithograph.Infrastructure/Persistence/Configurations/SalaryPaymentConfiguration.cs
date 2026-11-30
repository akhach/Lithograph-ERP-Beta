using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class SalaryPaymentConfiguration : IEntityTypeConfiguration<SalaryPayment>
{
    public void Configure(EntityTypeBuilder<SalaryPayment> e)
    {
        e.ToTable("salary_payments", LithographSchema.Finance, t =>
            t.HasCheckConstraint("salary_payment_nonself_ck", "employee_id <> recorder_employee_id"));
        e.HasKey(p => p.MovementId);
        e.Property(p => p.MovementId).HasColumnName("movement_id").ValueGeneratedNever();
        e.Property(p => p.EmployeeId).HasColumnName("employee_id");
        e.Property(p => p.RecorderEmployeeId).HasColumnName("recorder_employee_id");
        e.HasOne<AccountMovement>().WithOne().HasForeignKey<SalaryPayment>(p => p.MovementId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Employee>().WithMany().HasForeignKey(p => p.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Employee>().WithMany().HasForeignKey(p => p.RecorderEmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SalaryPaymentAllocationConfiguration : IEntityTypeConfiguration<SalaryPaymentAllocation>
{
    public void Configure(EntityTypeBuilder<SalaryPaymentAllocation> e)
    {
        e.ToTable("salary_payment_allocations", LithographSchema.Finance, t =>
            t.HasCheckConstraint("salary_allocation_amount_ck", "amount = trunc(amount) AND amount > 0"));
        e.HasKey(a => new { a.MovementId, a.PeriodId });
        e.Property(a => a.MovementId).HasColumnName("movement_id");
        e.Property(a => a.PeriodId).HasColumnName("period_id");
        e.Property(a => a.Amount).HasColumnName("amount");
        e.HasOne<SalaryPayment>().WithMany().HasForeignKey(a => a.MovementId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<SalaryObligation>().WithMany().HasForeignKey(a => a.PeriodId).OnDelete(DeleteBehavior.Restrict);
    }
}
