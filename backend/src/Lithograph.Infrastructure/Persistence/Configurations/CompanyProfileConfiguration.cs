using Lithograph.Domain.Modules.Company;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class CompanyProfileConfiguration : IEntityTypeConfiguration<CompanyProfile>
{
    public void Configure(EntityTypeBuilder<CompanyProfile> entity)
    {
        entity.ToTable("profile", LithographSchema.Company, table =>
        {
            table.HasCheckConstraint("company_profile_singleton_ck", "singleton");
            table.HasCheckConstraint("company_profile_name_ck", "char_length(name) BETWEEN 1 AND 200");
            table.HasCheckConstraint("company_profile_primary_color_ck", "primary_color ~ '^#[0-9A-F]{6}$'");
            table.HasCheckConstraint("company_profile_accent_color_ck", "accent_color ~ '^#[0-9A-F]{6}$'");
            table.HasCheckConstraint("company_profile_time_zone_ck", "char_length(time_zone) BETWEEN 1 AND 64");
            table.HasCheckConstraint("company_profile_version_ck", "version > 0");
        });
        entity.HasKey(profile => profile.Id);
        entity.Property(profile => profile.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(profile => profile.Singleton).HasColumnName("singleton").IsRequired();
        entity.Property(profile => profile.Name).HasColumnName("name").HasMaxLength(CompanyRules.MaxNameLength).IsRequired();
        entity.Property(profile => profile.PrimaryColor).HasColumnName("primary_color").HasMaxLength(7).IsRequired();
        entity.Property(profile => profile.AccentColor).HasColumnName("accent_color").HasMaxLength(7).IsRequired();
        entity.Property(profile => profile.TimeZone).HasColumnName("time_zone").HasMaxLength(CompanyRules.MaxTimeZoneLength).IsRequired();
        entity.Property(profile => profile.DefaultDeadline).HasColumnName("default_deadline").HasColumnType("time without time zone").IsRequired();
        entity.Property(profile => profile.LogoFileId).HasColumnName("logo_file_id");
        entity.Property(profile => profile.Version).HasColumnName("version").IsRequired();
        entity.Property(profile => profile.UpdatedAt).HasColumnName("updated_at").IsRequired();
        entity.HasIndex(profile => profile.Singleton).IsUnique().HasDatabaseName("company_profile_singleton_uq");
        entity.HasIndex(profile => profile.LogoFileId).HasDatabaseName("company_profile_logo_file_id_idx");
    }
}
