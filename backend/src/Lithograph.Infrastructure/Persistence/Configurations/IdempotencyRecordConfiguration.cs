using Lithograph.Domain.Modules.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> entity)
    {
        entity.ToTable("idempotency_records", LithographSchema.Platform, table =>
        {
            table.HasCheckConstraint("idempotency_records_command_type_ck", "char_length(command_type) BETWEEN 1 AND 80");
            table.HasCheckConstraint("idempotency_records_fingerprint_ck", "fingerprint ~ '^[0-9a-f]{64}$'");
            table.HasCheckConstraint("idempotency_records_class_ck", "command_class IN ('financial', 'other')");
            table.HasCheckConstraint(
                "idempotency_records_expiry_ck",
                "(command_class = 'financial' AND expires_at IS NULL) OR (command_class = 'other' AND expires_at IS NOT NULL)");
            table.HasCheckConstraint("idempotency_records_resource_type_ck", "char_length(resource_type) BETWEEN 1 AND 40");
            table.HasCheckConstraint("idempotency_records_status_ck", "status_code BETWEEN 100 AND 599");
        });
        entity.HasKey(record => record.Id);
        entity.Property(record => record.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(record => record.ActorUserId).HasColumnName("actor_user_id").IsRequired();
        entity.Property(record => record.CommandType).HasColumnName("command_type").HasMaxLength(80).IsRequired();
        entity.Property(record => record.IdempotencyKey).HasColumnName("idempotency_key").IsRequired();
        entity.Property(record => record.Fingerprint).HasColumnName("fingerprint").HasMaxLength(64).IsFixedLength().IsRequired();
        entity.Property(record => record.CommandClass).HasColumnName("command_class").HasMaxLength(20).IsRequired();
        entity.Property(record => record.ResourceType).HasColumnName("resource_type").HasMaxLength(40).IsRequired();
        entity.Property(record => record.ResourceId).HasColumnName("resource_id").IsRequired();
        entity.Property(record => record.StatusCode).HasColumnName("status_code").IsRequired();
        entity.Property(record => record.CreatedAt).HasColumnName("created_at").IsRequired();
        entity.Property(record => record.ExpiresAt).HasColumnName("expires_at");
        entity.HasIndex(record => new { record.ActorUserId, record.CommandType, record.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("idempotency_records_scope_uq");
    }
}
