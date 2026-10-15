using Lithograph.Domain.Modules.Work;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class AgreedPriceVersionConfiguration : IEntityTypeConfiguration<AgreedPriceVersion>
{
    public void Configure(EntityTypeBuilder<AgreedPriceVersion> entity)
    {
        entity.ToTable("agreed_price_versions", LithographSchema.Work, table =>
        {
            table.HasCheckConstraint("work_agreed_price_versions_sequence_ck", "sequence > 0");
            table.HasCheckConstraint(
                "work_agreed_price_versions_amount_ck",
                "amount >= 1 AND amount <= 999999999999 AND amount = trunc(amount)");
            table.HasCheckConstraint("work_agreed_price_versions_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "work_agreed_price_versions_tax_ck",
                "tax_treatment IN ('includes_tax', 'no_tax', 'not_recorded')");
            table.HasCheckConstraint(
                "work_agreed_price_versions_source_ck",
                "(source_kind = 'manual' AND calculation_result_id IS NULL AND output_field_id IS NULL) OR (source_kind = 'calculation' AND calculation_result_id IS NOT NULL AND output_field_id IS NOT NULL AND char_length(output_field_id) BETWEEN 1 AND 64)");
            table.HasCheckConstraint(
                "work_agreed_price_versions_reason_ck",
                "(sequence = 1 AND (reason IS NULL OR char_length(reason) BETWEEN 1 AND 500)) OR (sequence > 1 AND char_length(reason) BETWEEN 1 AND 500)");
            table.HasCheckConstraint(
                "work_agreed_price_versions_owner_ck",
                "(order_id IS NOT NULL AND project_id IS NULL) OR (order_id IS NULL AND project_id IS NOT NULL)");
        });
        entity.HasKey(version => version.Id);
        entity.Property(version => version.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(version => version.OrderId).HasColumnName("order_id");
        entity.Property(version => version.ProjectId).HasColumnName("project_id");
        entity.Property(version => version.Sequence).HasColumnName("sequence");
        entity.Property(version => version.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        entity.Property(version => version.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(version => version.TaxTreatment).HasColumnName("tax_treatment").HasMaxLength(40).IsRequired();
        entity.Property(version => version.SourceKind).HasColumnName("source_kind").HasMaxLength(20).IsRequired();
        entity.Property(version => version.CalculationResultId).HasColumnName("calculation_result_id");
        entity.Property(version => version.OutputFieldId).HasColumnName("output_field_id").HasMaxLength(64);
        entity.Property(version => version.Reason).HasColumnName("reason").HasMaxLength(500);
        entity.Property(version => version.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(version => version.AgreedAt).HasColumnName("agreed_at");
        entity.Property(version => version.IdempotencyKey).HasColumnName("idempotency_key");
        entity.HasIndex(version => new { version.OrderId, version.Sequence })
            .IsUnique()
            .HasFilter("order_id IS NOT NULL")
            .HasDatabaseName("work_agreed_price_versions_order_sequence_uq");
        entity.HasIndex(version => new { version.ProjectId, version.Sequence })
            .IsUnique()
            .HasFilter("project_id IS NOT NULL")
            .HasDatabaseName("work_agreed_price_versions_project_sequence_uq");
        entity.HasIndex(version => new { version.ActorUserId, version.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("work_agreed_price_versions_actor_key_uq");
        entity.HasOne<WorkOrder>()
            .WithMany()
            .HasForeignKey(version => version.OrderId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("work_agreed_price_versions_order_id_fkey");
        entity.HasOne<Project>()
            .WithMany()
            .HasForeignKey(version => version.ProjectId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("work_agreed_price_versions_project_id_fkey");
    }
}
