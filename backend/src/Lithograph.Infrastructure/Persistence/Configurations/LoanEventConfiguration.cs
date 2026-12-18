using Lithograph.Domain.Modules.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class LoanEventConfiguration : IEntityTypeConfiguration<LoanEvent>
{
    public void Configure(EntityTypeBuilder<LoanEvent> e)
    {
        e.ToTable("loan_events", LithographSchema.Finance, t =>
        {
            t.HasTrigger("loan_event_guard");
            t.HasCheckConstraint("loan_lender_ck", "length(trim(lender)) > 0");
            t.HasCheckConstraint("loan_principal_ck", "principal_paid = trunc(principal_paid) AND principal_paid BETWEEN 1 AND 999999999999");
            t.HasCheckConstraint("loan_interest_ck", "interest_paid = trunc(interest_paid) AND interest_paid BETWEEN 1 AND 999999999999");
        });
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.MovementId).HasColumnName("movement_id");
        e.Property(x => x.LoanId).HasColumnName("loan_id");
        e.HasOne<OpeningFact>().WithMany().HasForeignKey(x => x.LoanId).OnDelete(DeleteBehavior.Restrict);
        e.Property(x => x.Lender).HasColumnName("lender").HasMaxLength(200);
        e.Property(x => x.PrincipalPaid).HasColumnName("principal_paid");
        e.Property(x => x.InterestPaid).HasColumnName("interest_paid");
        e.HasOne<AccountMovement>().WithOne().HasForeignKey<LoanEvent>(x => x.MovementId).OnDelete(DeleteBehavior.Restrict);
    }
}
