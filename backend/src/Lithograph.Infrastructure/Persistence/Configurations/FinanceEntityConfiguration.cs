using Lithograph.Domain.Modules.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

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
