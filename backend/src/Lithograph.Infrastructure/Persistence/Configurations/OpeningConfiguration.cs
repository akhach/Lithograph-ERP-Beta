using Lithograph.Domain.Modules.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class OpeningConfiguration : IEntityTypeConfiguration<OpeningRevision>, IEntityTypeConfiguration<OpeningFact>
{
    public void Configure(EntityTypeBuilder<OpeningRevision> e)
    {
        e.ToTable("opening_revisions", "finance", t =>
        {
            t.HasCheckConstraint("opening_action", "action IN ('draft','confirm','correct') AND (action = 'correct') = (reason IS NOT NULL) AND length(trim(reason)) >= 3");
            t.HasCheckConstraint("opening_revision", "revision > 0 AND (revision = 1) = (previous_id IS NULL)");
        });
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.Revision).HasColumnName("revision");
        e.Property(x => x.PreviousId).HasColumnName("previous_id");
        e.Property(x => x.Action).HasColumnName("action");
        e.Property(x => x.StartingOn).HasColumnName("starting_on");
        e.Property(x => x.Draft).HasColumnName("draft").HasColumnType("jsonb");
        e.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(500);
        e.Property(x => x.ActorUserId).HasColumnName("actor_user_id");
        e.Property(x => x.IdempotencyKey).HasColumnName("idempotency_key");
        e.Property(x => x.RecordedAt).HasColumnName("recorded_at");
        e.HasIndex(x => x.Revision).IsUnique();
        e.HasIndex(x => x.Action).IsUnique().HasFilter("action = 'confirm'");
        e.HasIndex(x => x.PreviousId).IsUnique();
        e.HasOne<OpeningRevision>().WithMany().HasForeignKey(x => x.PreviousId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<OpeningFact> e)
    {
        e.ToTable("opening_facts", "finance", t =>
        {
            t.HasCheckConstraint("opening_amount", "amount = trunc(amount) AND amount BETWEEN 0 AND 999999999999 AND length(trim(reference)) >= 3");
            t.HasCheckConstraint("opening_kind", """
                kind IN ('account','customerPayment','customerAdvance','supplierPayment','supplierAdvance','customerDebt','supplierDebt',
                         'expenseAdvance','reimbursement','salaryAdvance','salaryArrears','loanPrincipal')
                AND (kind='loanPrincipal') = (lender IS NOT NULL)
                AND (lender IS NULL OR length(trim(lender)) > 0)
                AND (kind IN ('supplierPayment','supplierAdvance','supplierDebt')) = (supplier_id IS NOT NULL)
                AND (kind IN ('customerPayment','supplierPayment','customerDebt','supplierDebt')) = (obligation_id IS NOT NULL)
                """);
        });
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.RevisionId).HasColumnName("revision_id");
        e.Property(x => x.PreviousId).HasColumnName("previous_id");
        e.Property(x => x.SourceId).HasColumnName("source_id");
        e.Property(x => x.Kind).HasColumnName("kind");
        e.Property(x => x.Reference).HasColumnName("reference").HasMaxLength(150);
        e.Property(x => x.BusinessOn).HasColumnName("business_on");
        e.Property(x => x.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        e.Property(x => x.ObligationId).HasColumnName("obligation_id");
        e.Property(x => x.SupplierId).HasColumnName("supplier_id");
        e.Property(x => x.Lender).HasColumnName("lender").HasMaxLength(200);
        e.HasIndex(x => x.SourceId).IsUnique().HasFilter("previous_id IS NULL");
        e.HasIndex(x => x.Reference).IsUnique().HasFilter("previous_id IS NULL");
        e.HasIndex(x => x.PreviousId).IsUnique();
        e.HasOne<OpeningFact>().WithMany().HasForeignKey(x => x.PreviousId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<OpeningRevision>().WithMany().HasForeignKey(x => x.RevisionId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Obligation>().WithMany().HasForeignKey(x => x.ObligationId).OnDelete(DeleteBehavior.Restrict);
    }
}
