using Lithograph.Domain.Modules.Partners;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class ContactConfiguration : IEntityTypeConfiguration<Contact>
{
    public void Configure(EntityTypeBuilder<Contact> entity)
    {
        entity.ToTable("contacts", LithographSchema.Partners, table =>
        {
            table.HasCheckConstraint("partners_contacts_name_ck", "char_length(name) BETWEEN 1 AND 200");
            table.HasCheckConstraint("partners_contacts_phone_ck", "phone IS NULL OR char_length(phone) BETWEEN 1 AND 80");
            table.HasCheckConstraint("partners_contacts_email_ck", "email IS NULL OR char_length(email) BETWEEN 1 AND 200");
            table.HasCheckConstraint("partners_contacts_stage_ck", "stage IN ('potential', 'established')");
            table.HasCheckConstraint("partners_contacts_version_ck", "version > 0");
            table.HasCheckConstraint("partners_contacts_representative_ck", "is_representative = false OR company_id IS NOT NULL");
        });
        entity.HasKey(contact => contact.Id);
        entity.Property(contact => contact.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(contact => contact.Name).HasColumnName("name").HasMaxLength(PartnerText.NameMax).IsRequired();
        entity.Property(contact => contact.Phone).HasColumnName("phone").HasMaxLength(PartnerText.PhoneMax);
        entity.Property(contact => contact.Email).HasColumnName("email").HasMaxLength(PartnerText.EmailMax);
        entity.Property(contact => contact.CompanyId).HasColumnName("company_id");
        entity.Property(contact => contact.IsRepresentative).HasColumnName("is_representative").IsRequired();
        entity.Property(contact => contact.IsClient).HasColumnName("is_client").IsRequired();
        entity.Property(contact => contact.IsSupplier).HasColumnName("is_supplier").IsRequired();
        entity.Property(contact => contact.Stage).HasColumnName("stage").HasMaxLength(20).IsRequired();
        entity.Property(contact => contact.IsActive).HasColumnName("is_active").IsRequired();
        entity.Property(contact => contact.Version).HasColumnName("version").IsRequired().IsConcurrencyToken();
        entity.Property(contact => contact.CreatedAt).HasColumnName("created_at").IsRequired();
        entity.Property(contact => contact.UpdatedAt).HasColumnName("updated_at");
        entity.HasIndex(contact => new { contact.Name, contact.Id }).HasDatabaseName("partners_contacts_name_id_idx");
        entity.HasIndex(contact => contact.CompanyId).HasDatabaseName("partners_contacts_company_id_idx");
        entity.HasOne<PartnerCompany>()
            .WithMany()
            .HasForeignKey(contact => contact.CompanyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("partners_contacts_company_id_fkey");
    }
}
