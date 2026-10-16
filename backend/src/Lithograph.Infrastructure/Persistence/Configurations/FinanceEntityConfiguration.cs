using Lithograph.Domain.Modules.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class MoneyAccountConfiguration : IEntityTypeConfiguration<MoneyAccount>
{
    public void Configure(EntityTypeBuilder<MoneyAccount> entity)
    {
        entity.ToTable("accounts", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_accounts_seal");
            table.HasCheckConstraint("finance_accounts_kind_ck", "kind IN ('cash', 'bank')");
            table.HasCheckConstraint("finance_accounts_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "finance_accounts_opening_amount_ck",
                "opening_amount = trunc(opening_amount) AND opening_amount BETWEEN 0 AND 999999999999");
            table.HasCheckConstraint("finance_accounts_name_ck", "char_length(name) BETWEEN 1 AND 200");
        });
        entity.HasKey(account => account.Id);
        entity.Property(account => account.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(account => account.Name).HasColumnName("name").HasMaxLength(AccountRules.NameMax).IsRequired();
        entity.Property(account => account.Kind).HasColumnName("kind").HasMaxLength(20).IsRequired();
        entity.Property(account => account.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(account => account.OpeningAmount).HasColumnName("opening_amount").HasColumnType("numeric(18,2)");
        entity.Property(account => account.OpeningOn).HasColumnName("opening_on").HasColumnType("date");
        entity.Property(account => account.ResponsibleEmployeeId).HasColumnName("responsible_employee_id");
        entity.Property(account => account.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(account => account.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(account => account.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(account => new { account.ActorUserId, account.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_accounts_actor_key_uq");
        entity.HasIndex(account => account.ResponsibleEmployeeId)
            .HasDatabaseName("finance_accounts_responsible_employee_id_idx");
    }
}

public sealed class ObligationConfiguration : IEntityTypeConfiguration<Obligation>
{
    public void Configure(EntityTypeBuilder<Obligation> entity)
    {
        entity.ToTable("obligations", LithographSchema.Finance, table =>
        {
            table.HasCheckConstraint("finance_obligations_kind_ck", "kind IN ('customer_receivable', 'supplier_payable')");
            table.HasCheckConstraint("finance_obligations_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "finance_obligations_cancellation_ck",
                "(cancellation_treatment = 'none' AND cancellation_marked_at IS NULL) OR (cancellation_treatment = 'pending' AND cancellation_marked_at IS NOT NULL)");
        });
        entity.HasKey(obligation => obligation.Id);
        entity.Property(obligation => obligation.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(obligation => obligation.Kind).HasColumnName("kind").HasMaxLength(40).IsRequired();
        entity.Property(obligation => obligation.OwnerId).HasColumnName("owner_id");
        entity.Property(obligation => obligation.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(obligation => obligation.CancellationTreatment).HasColumnName("cancellation_treatment").HasMaxLength(20).IsRequired();
        entity.Property(obligation => obligation.CancellationMarkedAt).HasColumnName("cancellation_marked_at");
        entity.Property(obligation => obligation.CreatedAt).HasColumnName("created_at");
        entity.HasIndex(obligation => new { obligation.Kind, obligation.OwnerId })
            .IsUnique()
            .HasDatabaseName("finance_obligations_kind_owner_uq");
    }
}

public sealed class ObligationAdjustmentConfiguration : IEntityTypeConfiguration<ObligationAdjustment>
{
    public void Configure(EntityTypeBuilder<ObligationAdjustment> entity)
    {
        entity.ToTable("obligation_adjustments", LithographSchema.Finance, table =>
        {
            table.HasCheckConstraint(
                "finance_obligation_adjustments_delta_ck",
                "delta <> 0 AND delta = trunc(delta) AND delta BETWEEN -999999999999 AND 999999999999");
            table.HasCheckConstraint("finance_obligation_adjustments_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
        });
        entity.HasKey(adjustment => adjustment.Id);
        entity.Property(adjustment => adjustment.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(adjustment => adjustment.ObligationId).HasColumnName("obligation_id");
        entity.Property(adjustment => adjustment.Delta).HasColumnName("delta").HasColumnType("numeric(18,2)");
        entity.Property(adjustment => adjustment.Reason).HasColumnName("reason").HasMaxLength(500).IsRequired();
        entity.Property(adjustment => adjustment.PriceVersionId).HasColumnName("price_version_id");
        entity.Property(adjustment => adjustment.CorrectionId).HasColumnName("correction_id");
        entity.Property(adjustment => adjustment.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(adjustment => adjustment.AdjustedAt).HasColumnName("adjusted_at");
        entity.Property(adjustment => adjustment.IdempotencyKey).HasColumnName("idempotency_key");
        entity.HasIndex(adjustment => new { adjustment.ActorUserId, adjustment.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_obligation_adjustments_actor_key_uq");
        entity.HasIndex(adjustment => adjustment.PriceVersionId)
            .IsUnique()
            .HasFilter("price_version_id IS NOT NULL")
            .HasDatabaseName("finance_obligation_adjustments_price_version_uq");
        entity.HasIndex(adjustment => adjustment.CorrectionId)
            .IsUnique()
            .HasFilter("correction_id IS NOT NULL")
            .HasDatabaseName("finance_obligation_adjustments_correction_uq");
        entity.HasOne<Obligation>()
            .WithMany()
            .HasForeignKey(adjustment => adjustment.ObligationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_obligation_adjustments_obligation_id_fkey");
    }
}
