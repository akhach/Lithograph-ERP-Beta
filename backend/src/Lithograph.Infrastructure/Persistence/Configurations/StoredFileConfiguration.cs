using Lithograph.Domain.Modules.Files;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class StoredFileConfiguration : IEntityTypeConfiguration<StoredFile>
{
    public void Configure(EntityTypeBuilder<StoredFile> entity)
    {
        entity.ToTable("stored_files", LithographSchema.Files, table =>
        {
            table.HasCheckConstraint(
                "stored_files_lifecycle_ck",
                "lifecycle IN ('temporary', 'attached', 'retained', 'deletion_pending')");
            table.HasCheckConstraint(
                "stored_files_attachment_ck",
                "(lifecycle = 'attached' AND owner_type IS NOT NULL AND owner_id IS NOT NULL AND attached_at IS NOT NULL) OR (lifecycle <> 'attached' AND owner_type IS NULL AND owner_id IS NULL AND attached_at IS NULL)");
            table.HasCheckConstraint(
                "stored_files_detached_ck",
                "(lifecycle = 'retained' AND detached_at IS NOT NULL) OR (lifecycle = 'deletion_pending') OR (lifecycle IN ('temporary', 'attached') AND detached_at IS NULL)");
            table.HasCheckConstraint(
                "stored_files_bytes_ck",
                "byte_size > 0 AND byte_size <= 10485760");
            table.HasCheckConstraint(
                "stored_files_pixels_ck",
                "width > 0 AND height > 0 AND width <= 8192 AND height <= 8192 AND width::bigint * height::bigint <= 8388608");
            table.HasCheckConstraint(
                "stored_files_media_ck",
                "media_type IN ('image/jpeg', 'image/png', 'image/webp')");
            table.HasCheckConstraint(
                "stored_files_storage_name_ck",
                "storage_name ~ '^[0-9a-f]{32}\\.(jpg|png|webp)$'");
            table.HasCheckConstraint(
                "stored_files_checksum_ck",
                "checksum_sha256 ~ '^[0-9a-f]{64}$'");
            table.HasCheckConstraint(
                "stored_files_owner_type_ck",
                "owner_type IS NULL OR owner_type ~ '^[a-z][a-z0-9_]{0,39}$'");
        });
        entity.HasKey(file => file.Id);
        entity.Property(file => file.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(file => file.StorageName).HasColumnName("storage_name").HasMaxLength(40).IsRequired();
        entity.Property(file => file.DisplayName).HasColumnName("display_name").HasMaxLength(FileLimits.MaxDisplayNameLength).IsRequired();
        entity.Property(file => file.MediaType).HasColumnName("media_type").HasMaxLength(16).IsRequired();
        entity.Property(file => file.ByteSize).HasColumnName("byte_size").IsRequired();
        entity.Property(file => file.Width).HasColumnName("width").IsRequired();
        entity.Property(file => file.Height).HasColumnName("height").IsRequired();
        entity.Property(file => file.ChecksumSha256).HasColumnName("checksum_sha256").HasMaxLength(64).IsRequired();
        entity.Property(file => file.UploadedByUserId).HasColumnName("uploaded_by_user_id").IsRequired();
        entity.Property(file => file.UploadedAt).HasColumnName("uploaded_at").IsRequired();
        entity.Property(file => file.Lifecycle).HasColumnName("lifecycle").HasMaxLength(20).IsRequired();
        entity.Property(file => file.OwnerType).HasColumnName("owner_type").HasMaxLength(40);
        entity.Property(file => file.OwnerId).HasColumnName("owner_id");
        entity.Property(file => file.AttachedAt).HasColumnName("attached_at");
        entity.Property(file => file.DetachedAt).HasColumnName("detached_at");
        entity.HasIndex(file => file.StorageName).IsUnique().HasDatabaseName("stored_files_storage_name_uq");
        entity.HasIndex(file => file.UploadedByUserId).HasDatabaseName("stored_files_uploaded_by_idx");
        entity.HasIndex(file => file.UploadedAt)
            .HasDatabaseName("stored_files_temporary_uploaded_idx")
            .HasFilter("lifecycle = 'temporary'");
        entity.HasIndex(file => file.DetachedAt)
            .HasDatabaseName("stored_files_retained_detached_idx")
            .HasFilter("lifecycle = 'retained'");
        entity.HasIndex(file => file.Id)
            .HasDatabaseName("stored_files_pending_idx")
            .HasFilter("lifecycle = 'deletion_pending'");
    }
}
