using Lithograph.Domain.Modules.Partners;
using Lithograph.Domain.Modules.Purchasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class PurchaseSupplierPriceConfiguration : IEntityTypeConfiguration<PurchaseSupplierPrice>
{
    public void Configure(EntityTypeBuilder<PurchaseSupplierPrice> entity)
    {
        entity.ToTable("purchase_supplier_prices", LithographSchema.Purchasing, table =>
        {
            table.HasCheckConstraint("purchasing_purchase_supplier_prices_version_ck", "version > 0");
        });
        entity.HasKey(price => price.Id);
        entity.Property(price => price.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(price => price.PurchaseId).HasColumnName("purchase_id");
        entity.Property(price => price.PurchaseLineId).HasColumnName("purchase_line_id");
        entity.Property(price => price.SupplierId).HasColumnName("supplier_id");
        entity.Property(price => price.Version).HasColumnName("version");
        entity.Property(price => price.CreatedAt).HasColumnName("created_at");
        entity.Property(price => price.UpdatedAt).HasColumnName("updated_at");
        entity.HasIndex(price => price.PurchaseLineId).IsUnique().HasDatabaseName("purchasing_purchase_supplier_prices_line_uq");
        entity.HasOne<Purchase>()
            .WithMany()
            .HasForeignKey(price => price.PurchaseId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_purchase_supplier_prices_purchase_id_fkey");
        entity.HasOne<PurchaseLine>()
            .WithMany()
            .HasForeignKey(price => price.PurchaseLineId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_purchase_supplier_prices_purchase_line_id_fkey");
        entity.HasOne<PartnerCompany>()
            .WithMany()
            .HasForeignKey(price => price.SupplierId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_purchase_supplier_prices_supplier_id_fkey");
    }
}

public sealed class PurchaseSupplierPriceVersionConfiguration : IEntityTypeConfiguration<PurchaseSupplierPriceVersion>
{
    public void Configure(EntityTypeBuilder<PurchaseSupplierPriceVersion> entity)
    {
        entity.ToTable("purchase_supplier_price_versions", LithographSchema.Purchasing, table =>
        {
            table.HasCheckConstraint("purchasing_purchase_supplier_price_versions_sequence_ck", "sequence > 0");
            table.HasCheckConstraint("purchasing_purchase_supplier_price_versions_source_ck", "source_kind = 'purchase'");
            table.HasCheckConstraint("purchasing_purchase_supplier_price_versions_basis_ck", "char_length(price_basis) BETWEEN 1 AND 80");
            table.HasCheckConstraint("purchasing_purchase_supplier_price_versions_unit_ck", "char_length(quantity_unit) BETWEEN 1 AND 80");
            table.HasCheckConstraint(
                "purchasing_purchase_supplier_price_versions_amount_ck",
                "amount > 0 AND amount <= 999999999999.999999 AND scale(amount) <= 6");
            table.HasCheckConstraint("purchasing_purchase_supplier_price_versions_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "purchasing_purchase_supplier_price_versions_tax_ck",
                "tax_treatment IN ('included', 'excluded', 'unknown')");
            table.HasCheckConstraint(
                "purchasing_purchase_supplier_price_versions_batch_ck",
                "quoted_batch_quantity IS NULL OR (quoted_batch_quantity >= 0.000001 AND quoted_batch_quantity <= 999999999999 AND scale(quoted_batch_quantity) <= 6)");
            table.HasCheckConstraint(
                "purchasing_purchase_supplier_price_versions_range_from_ck",
                "quantity_from IS NULL OR (quantity_from >= 0.000001 AND quantity_from <= 999999999999 AND scale(quantity_from) <= 6)");
            table.HasCheckConstraint(
                "purchasing_purchase_supplier_price_versions_range_to_ck",
                "quantity_to IS NULL OR (quantity_to >= 0.000001 AND quantity_to <= 999999999999 AND scale(quantity_to) <= 6)");
            table.HasCheckConstraint(
                "purchasing_purchase_supplier_price_versions_range_order_ck",
                "quantity_from IS NULL OR quantity_to IS NULL OR quantity_to >= quantity_from");
            table.HasCheckConstraint(
                "purchasing_purchase_supplier_price_versions_source_quantity_ck",
                "source_quantity >= 0.000001 AND source_quantity <= 999999999999 AND scale(source_quantity) <= 6");
            table.HasCheckConstraint(
                "purchasing_purchase_supplier_price_versions_source_price_ck",
                "source_unit_price > 0 AND source_unit_price <= 999999999999.999999 AND scale(source_unit_price) <= 6");
            table.HasCheckConstraint(
                "purchasing_purchase_supplier_price_versions_source_total_ck",
                "source_line_total = trunc(source_line_total) AND source_line_total BETWEEN 1 AND 999999999999");
            table.HasCheckConstraint(
                "purchasing_purchase_supplier_price_versions_source_text_ck",
                "(source_quantity_unit IS NULL OR char_length(source_quantity_unit) BETWEEN 1 AND 80) AND (source_price_basis IS NULL OR char_length(source_price_basis) BETWEEN 1 AND 80) AND (source_specifications IS NULL OR char_length(source_specifications) BETWEEN 1 AND 2000)");
            table.HasCheckConstraint("purchasing_purchase_supplier_price_versions_sort_ck", "source_line_sort_order > 0");
        });
        entity.HasKey(version => version.Id);
        entity.Property(version => version.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(version => version.PriceId).HasColumnName("price_id");
        entity.Property(version => version.Sequence).HasColumnName("sequence");
        entity.Property(version => version.SourceKind).HasColumnName("source_kind").HasMaxLength(20).IsRequired();
        entity.Property(version => version.Amount).HasColumnName("amount").HasColumnType("numeric");
        entity.Property(version => version.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(version => version.PriceBasis).HasColumnName("price_basis").HasMaxLength(80).IsRequired();
        entity.Property(version => version.QuantityUnit).HasColumnName("quantity_unit").HasMaxLength(80).IsRequired();
        entity.Property(version => version.QuotedBatchQuantity).HasColumnName("quoted_batch_quantity").HasColumnType("numeric");
        entity.Property(version => version.QuantityFrom).HasColumnName("quantity_from").HasColumnType("numeric");
        entity.Property(version => version.QuantityTo).HasColumnName("quantity_to").HasColumnType("numeric");
        entity.Property(version => version.TaxTreatment).HasColumnName("tax_treatment").HasMaxLength(20).IsRequired();
        entity.Property(version => version.SourceLineSortOrder).HasColumnName("source_line_sort_order");
        entity.Property(version => version.SourceQuantity).HasColumnName("source_quantity").HasColumnType("numeric");
        entity.Property(version => version.SourceQuantityUnit).HasColumnName("source_quantity_unit").HasMaxLength(80);
        entity.Property(version => version.SourcePriceBasis).HasColumnName("source_price_basis").HasMaxLength(80);
        entity.Property(version => version.SourceUnitPrice).HasColumnName("source_unit_price").HasColumnType("numeric");
        entity.Property(version => version.SourceLineTotal).HasColumnName("source_line_total").HasColumnType("numeric");
        entity.Property(version => version.SourceSpecifications).HasColumnName("source_specifications");
        entity.Property(version => version.PurchasedOn).HasColumnName("purchased_on").HasColumnType("date");
        entity.Property(version => version.PurchaseHadCorrection).HasColumnName("purchase_had_correction");
        entity.Property(version => version.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(version => version.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(version => version.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(version => new { version.PriceId, version.Sequence }).IsUnique().HasDatabaseName("purchasing_purchase_supplier_price_versions_sequence_uq");
        entity.HasIndex(version => new { version.ActorUserId, version.IdempotencyKey }).IsUnique().HasDatabaseName("purchasing_purchase_supplier_price_versions_actor_key_uq");
        entity.HasOne<PurchaseSupplierPrice>()
            .WithMany()
            .HasForeignKey(version => version.PriceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_purchase_supplier_price_versions_price_id_fkey");
    }
}
