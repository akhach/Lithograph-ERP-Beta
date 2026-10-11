using Lithograph.Domain.Modules.Partners;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class PartnerCompanyConfiguration : IEntityTypeConfiguration<PartnerCompany>
{
    public void Configure(EntityTypeBuilder<PartnerCompany> entity)
    {
        entity.ToTable("companies", LithographSchema.Partners, table =>
        {
            table.HasCheckConstraint("partners_companies_name_ck", "char_length(name) BETWEEN 1 AND 200");
            table.HasCheckConstraint("partners_companies_phone_ck", "phone IS NULL OR char_length(phone) BETWEEN 1 AND 80");
            table.HasCheckConstraint("partners_companies_email_ck", "email IS NULL OR char_length(email) BETWEEN 1 AND 200");
            table.HasCheckConstraint("partners_companies_stage_ck", "stage IN ('potential', 'established')");
            table.HasCheckConstraint("partners_companies_version_ck", "version > 0");
        });
        entity.HasKey(company => company.Id);
        entity.Property(company => company.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(company => company.Name).HasColumnName("name").HasMaxLength(PartnerText.NameMax).IsRequired();
        entity.Property(company => company.Phone).HasColumnName("phone").HasMaxLength(PartnerText.PhoneMax);
        entity.Property(company => company.Email).HasColumnName("email").HasMaxLength(PartnerText.EmailMax);
        entity.Property(company => company.IsClient).HasColumnName("is_client").IsRequired();
        entity.Property(company => company.IsSupplier).HasColumnName("is_supplier").IsRequired();
        entity.Property(company => company.Stage).HasColumnName("stage").HasMaxLength(20).IsRequired();
        entity.Property(company => company.IsActive).HasColumnName("is_active").IsRequired();
        entity.Property(company => company.Version).HasColumnName("version").IsRequired().IsConcurrencyToken();
        entity.Property(company => company.CreatedAt).HasColumnName("created_at").IsRequired();
        entity.Property(company => company.UpdatedAt).HasColumnName("updated_at");
        entity.HasIndex(company => new { company.Name, company.Id }).HasDatabaseName("partners_companies_name_id_idx");
    }
}
