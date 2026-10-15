using Lithograph.Domain.Modules.Purchasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class CostAllocationRevisionConfiguration : IEntityTypeConfiguration<CostAllocationRevision>
{
    public void Configure(EntityTypeBuilder<CostAllocationRevision> entity)
    {
        entity.ToTable("cost_allocation_revisions", LithographSchema.Purchasing, table =>
        {
            table.HasCheckConstraint("purchasing_cost_allocation_revisions_sequence_ck", "sequence > 0");
        });
        entity.HasKey(revision => revision.Id);
        entity.Property(revision => revision.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(revision => revision.PurchaseId).HasColumnName("purchase_id");
        entity.Property(revision => revision.Sequence).HasColumnName("sequence");
        entity.Property(revision => revision.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(revision => revision.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(revision => revision.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(revision => new { revision.PurchaseId, revision.Sequence })
            .IsUnique()
            .HasDatabaseName("purchasing_cost_allocation_revisions_sequence_uq");
        entity.HasIndex(revision => new { revision.ActorUserId, revision.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("purchasing_cost_allocation_revisions_actor_key_uq");
        entity.HasOne<Purchase>()
            .WithMany()
            .HasForeignKey(revision => revision.PurchaseId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_cost_allocation_revisions_purchase_id_fkey");
    }
}

public sealed class CostAllocationConfiguration : IEntityTypeConfiguration<CostAllocation>
{
    public void Configure(EntityTypeBuilder<CostAllocation> entity)
    {
        entity.ToTable("cost_allocations", LithographSchema.Purchasing, table =>
        {
            table.HasCheckConstraint(
                "purchasing_cost_allocations_target_ck",
                "(target_kind = 'order' AND order_id IS NOT NULL AND project_id IS NULL) OR (target_kind = 'project' AND project_id IS NOT NULL AND order_id IS NULL) OR (target_kind = 'overhead' AND order_id IS NULL AND project_id IS NULL)");
        });
        entity.HasKey(allocation => allocation.Id);
        entity.Property(allocation => allocation.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(allocation => allocation.PurchaseId).HasColumnName("purchase_id");
        entity.Property(allocation => allocation.TargetKind).HasColumnName("target_kind").HasMaxLength(20).IsRequired();
        entity.Property(allocation => allocation.OrderId).HasColumnName("order_id");
        entity.Property(allocation => allocation.ProjectId).HasColumnName("project_id");
        entity.HasIndex(allocation => allocation.PurchaseId).HasDatabaseName("purchasing_cost_allocations_purchase_id_idx");
        entity.HasIndex(allocation => allocation.OrderId).HasDatabaseName("purchasing_cost_allocations_order_id_idx");
        entity.HasIndex(allocation => allocation.ProjectId).HasDatabaseName("purchasing_cost_allocations_project_id_idx");
        entity.HasOne<Purchase>()
            .WithMany()
            .HasForeignKey(allocation => allocation.PurchaseId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_cost_allocations_purchase_id_fkey");
    }
}

public sealed class CostAllocationVersionConfiguration : IEntityTypeConfiguration<CostAllocationVersion>
{
    public void Configure(EntityTypeBuilder<CostAllocationVersion> entity)
    {
        entity.ToTable("cost_allocation_versions", LithographSchema.Purchasing, table =>
        {
            table.HasCheckConstraint(
                "purchasing_cost_allocation_versions_amount_ck",
                "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
        });
        entity.HasKey(version => version.Id);
        entity.Property(version => version.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(version => version.AllocationId).HasColumnName("allocation_id");
        entity.Property(version => version.RevisionId).HasColumnName("revision_id");
        entity.Property(version => version.PurchaseLineId).HasColumnName("purchase_line_id");
        entity.Property(version => version.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        entity.Property(version => version.Removed).HasColumnName("removed");
        entity.HasIndex(version => new { version.AllocationId, version.RevisionId })
            .IsUnique()
            .HasDatabaseName("purchasing_cost_allocation_versions_revision_uq");
        entity.HasOne<CostAllocation>()
            .WithMany()
            .HasForeignKey(version => version.AllocationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_cost_allocation_versions_allocation_id_fkey");
        entity.HasOne<CostAllocationRevision>()
            .WithMany()
            .HasForeignKey(version => version.RevisionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_cost_allocation_versions_revision_id_fkey");
        entity.HasOne<PurchaseLine>()
            .WithMany()
            .HasForeignKey(version => version.PurchaseLineId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_cost_allocation_versions_purchase_line_id_fkey");
    }
}
