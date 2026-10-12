using Lithograph.Domain.Modules.Catalog;
using Lithograph.Domain.Modules.Partners;
using Lithograph.Domain.Modules.Purchasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class SupplierQuotationConfiguration : IEntityTypeConfiguration<SupplierQuotation>
{
    public void Configure(EntityTypeBuilder<SupplierQuotation> entity)
    {
        entity.ToTable("supplier_quotations", LithographSchema.Purchasing, table =>
        {
            table.HasCheckConstraint("purchasing_supplier_quotations_version_ck", "version > 0");
        });
        entity.HasKey(quotation => quotation.Id);
        entity.Property(quotation => quotation.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(quotation => quotation.SupplierId).HasColumnName("supplier_id");
        entity.Property(quotation => quotation.CatalogItemId).HasColumnName("catalog_item_id");
        entity.Property(quotation => quotation.Version).HasColumnName("version");
        entity.Property(quotation => quotation.CreatedAt).HasColumnName("created_at");
        entity.Property(quotation => quotation.UpdatedAt).HasColumnName("updated_at");
        entity.HasIndex(quotation => new { quotation.SupplierId, quotation.CatalogItemId }).HasDatabaseName("purchasing_supplier_quotations_supplier_item_ix");
        entity.HasOne<PartnerCompany>()
            .WithMany()
            .HasForeignKey(quotation => quotation.SupplierId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_supplier_quotations_supplier_id_fkey");
        entity.HasOne<CatalogItem>()
            .WithMany()
            .HasForeignKey(quotation => quotation.CatalogItemId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_supplier_quotations_catalog_item_id_fkey");
    }
}

public sealed class SupplierQuotationVersionConfiguration : IEntityTypeConfiguration<SupplierQuotationVersion>
{
    public void Configure(EntityTypeBuilder<SupplierQuotationVersion> entity)
    {
        entity.ToTable("supplier_quotation_versions", LithographSchema.Purchasing, table =>
        {
            table.HasCheckConstraint("purchasing_supplier_quotation_versions_sequence_ck", "sequence > 0");
            table.HasCheckConstraint("purchasing_supplier_quotation_versions_source_ck", "source_kind = 'quotation'");
            table.HasCheckConstraint("purchasing_supplier_quotation_versions_basis_ck", "char_length(price_basis) BETWEEN 1 AND 80");
            table.HasCheckConstraint(
                "purchasing_supplier_quotation_versions_amount_ck",
                "amount > 0 AND amount <= 999999999999.999999 AND scale(amount) <= 6");
            table.HasCheckConstraint(
                "purchasing_supplier_quotation_versions_currency_ck",
                "currency IN ('AMD', 'USD', 'EUR', 'RUB', 'GBP', 'CNY')");
            table.HasCheckConstraint(
                "purchasing_supplier_quotation_versions_tax_ck",
                "tax_treatment IN ('included', 'excluded', 'unknown')");
            table.HasCheckConstraint(
                "purchasing_supplier_quotation_versions_batch_ck",
                "quoted_batch_quantity IS NULL OR (quoted_batch_quantity >= 0.000001 AND quoted_batch_quantity <= 999999999999 AND scale(quoted_batch_quantity) <= 6)");
            table.HasCheckConstraint(
                "purchasing_supplier_quotation_versions_range_from_ck",
                "quantity_from IS NULL OR (quantity_from >= 0.000001 AND quantity_from <= 999999999999 AND scale(quantity_from) <= 6)");
            table.HasCheckConstraint(
                "purchasing_supplier_quotation_versions_range_to_ck",
                "quantity_to IS NULL OR (quantity_to >= 0.000001 AND quantity_to <= 999999999999 AND scale(quantity_to) <= 6)");
            table.HasCheckConstraint(
                "purchasing_supplier_quotation_versions_range_order_ck",
                "quantity_from IS NULL OR quantity_to IS NULL OR quantity_to >= quantity_from");
            table.HasCheckConstraint(
                "purchasing_supplier_quotation_versions_validity_ck",
                "valid_from IS NULL OR valid_to IS NULL OR valid_to >= valid_from");
            table.HasCheckConstraint(
                "purchasing_supplier_quotation_versions_text_ck",
                "(specifications IS NULL OR char_length(specifications) BETWEEN 1 AND 2000) AND (inclusions IS NULL OR char_length(inclusions) BETWEEN 1 AND 2000) AND (exclusions IS NULL OR char_length(exclusions) BETWEEN 1 AND 2000) AND (notes IS NULL OR char_length(notes) BETWEEN 1 AND 2000)");
        });
        entity.HasKey(version => version.Id);
        entity.Property(version => version.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(version => version.QuotationId).HasColumnName("quotation_id");
        entity.Property(version => version.Sequence).HasColumnName("sequence");
        entity.Property(version => version.Specifications).HasColumnName("specifications");
        entity.Property(version => version.SourceKind).HasColumnName("source_kind").HasMaxLength(20).IsRequired();
        entity.Property(version => version.PriceBasis).HasColumnName("price_basis").HasMaxLength(80).IsRequired();
        entity.Property(version => version.QuotedBatchQuantity).HasColumnName("quoted_batch_quantity").HasColumnType("numeric");
        entity.Property(version => version.QuantityFrom).HasColumnName("quantity_from").HasColumnType("numeric");
        entity.Property(version => version.QuantityTo).HasColumnName("quantity_to").HasColumnType("numeric");
        entity.Property(version => version.Amount).HasColumnName("amount").HasColumnType("numeric");
        entity.Property(version => version.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(version => version.TaxTreatment).HasColumnName("tax_treatment").HasMaxLength(20).IsRequired();
        entity.Property(version => version.QuotedOn).HasColumnName("quoted_on").HasColumnType("date");
        entity.Property(version => version.ValidFrom).HasColumnName("valid_from").HasColumnType("date");
        entity.Property(version => version.ValidTo).HasColumnName("valid_to").HasColumnType("date");
        entity.Property(version => version.Inclusions).HasColumnName("inclusions");
        entity.Property(version => version.Exclusions).HasColumnName("exclusions");
        entity.Property(version => version.Notes).HasColumnName("notes");
        entity.Property(version => version.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(version => new { version.QuotationId, version.Sequence }).IsUnique().HasDatabaseName("purchasing_supplier_quotation_versions_sequence_uq");
        entity.HasOne<SupplierQuotation>()
            .WithMany()
            .HasForeignKey(version => version.QuotationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_supplier_quotation_versions_quotation_id_fkey");
    }
}

public sealed class InternalRateConfiguration : IEntityTypeConfiguration<InternalRate>
{
    public void Configure(EntityTypeBuilder<InternalRate> entity)
    {
        entity.ToTable("internal_rates", LithographSchema.Purchasing, table =>
        {
            table.HasCheckConstraint("purchasing_internal_rates_version_ck", "version > 0");
            table.HasCheckConstraint("purchasing_internal_rates_kind_ck", "kind IN ('machine', 'labor')");
        });
        entity.HasKey(rate => rate.Id);
        entity.Property(rate => rate.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(rate => rate.Kind).HasColumnName("kind").HasMaxLength(20).IsRequired();
        entity.Property(rate => rate.Version).HasColumnName("version");
        entity.Property(rate => rate.CreatedAt).HasColumnName("created_at");
        entity.Property(rate => rate.UpdatedAt).HasColumnName("updated_at");
    }
}

public sealed class InternalRateVersionConfiguration : IEntityTypeConfiguration<InternalRateVersion>
{
    public void Configure(EntityTypeBuilder<InternalRateVersion> entity)
    {
        entity.ToTable("internal_rate_versions", LithographSchema.Purchasing, table =>
        {
            table.HasCheckConstraint("purchasing_internal_rate_versions_sequence_ck", "sequence > 0");
            table.HasCheckConstraint("purchasing_internal_rate_versions_name_ck", "char_length(name) BETWEEN 1 AND 200");
            table.HasCheckConstraint("purchasing_internal_rate_versions_basis_ck", "char_length(price_basis) BETWEEN 1 AND 80");
            table.HasCheckConstraint(
                "purchasing_internal_rate_versions_amount_ck",
                "amount > 0 AND amount <= 999999999999.999999 AND scale(amount) <= 6");
            table.HasCheckConstraint(
                "purchasing_internal_rate_versions_currency_ck",
                "currency IN ('AMD', 'USD', 'EUR', 'RUB', 'GBP', 'CNY')");
            table.HasCheckConstraint(
                "purchasing_internal_rate_versions_validity_ck",
                "valid_from IS NULL OR valid_to IS NULL OR valid_to >= valid_from");
            table.HasCheckConstraint(
                "purchasing_internal_rate_versions_notes_ck",
                "notes IS NULL OR char_length(notes) BETWEEN 1 AND 2000");
        });
        entity.HasKey(version => version.Id);
        entity.Property(version => version.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(version => version.RateId).HasColumnName("rate_id");
        entity.Property(version => version.Sequence).HasColumnName("sequence");
        entity.Property(version => version.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        entity.Property(version => version.PriceBasis).HasColumnName("price_basis").HasMaxLength(80).IsRequired();
        entity.Property(version => version.Amount).HasColumnName("amount").HasColumnType("numeric");
        entity.Property(version => version.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(version => version.RecordedOn).HasColumnName("recorded_on").HasColumnType("date");
        entity.Property(version => version.ValidFrom).HasColumnName("valid_from").HasColumnType("date");
        entity.Property(version => version.ValidTo).HasColumnName("valid_to").HasColumnType("date");
        entity.Property(version => version.Notes).HasColumnName("notes");
        entity.Property(version => version.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(version => new { version.RateId, version.Sequence }).IsUnique().HasDatabaseName("purchasing_internal_rate_versions_sequence_uq");
        entity.HasOne<InternalRate>()
            .WithMany()
            .HasForeignKey(version => version.RateId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_internal_rate_versions_rate_id_fkey");
    }
}
