using Lithograph.Domain.Modules.Partners;
using Lithograph.Domain.Modules.Purchasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class PurchaseConfiguration : IEntityTypeConfiguration<Purchase>
{
    public void Configure(EntityTypeBuilder<Purchase> entity)
    {
        entity.ToTable("purchases", LithographSchema.Purchasing, table =>
        {
            table.HasCheckConstraint("purchasing_purchases_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "purchasing_purchases_supplier_total_ck",
                "supplier_total = trunc(supplier_total) AND supplier_total BETWEEN 1 AND 999999999999");
            table.HasCheckConstraint(
                "purchasing_purchases_actual_cost_ck",
                "actual_cost = trunc(actual_cost) AND actual_cost BETWEEN 0 AND supplier_total");
            table.HasCheckConstraint(
                "purchasing_purchases_tax_ck",
                "(tax_state = 'unconfirmed' AND recoverable_amount IS NULL AND actual_cost = supplier_total) OR (tax_state = 'confirmed' AND recoverable_amount IS NOT NULL AND recoverable_amount = trunc(recoverable_amount) AND recoverable_amount BETWEEN 0 AND supplier_total AND actual_cost = supplier_total - recoverable_amount)");
        });
        entity.HasKey(purchase => purchase.Id);
        entity.Property(purchase => purchase.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(purchase => purchase.SupplierId).HasColumnName("supplier_id");
        entity.Property(purchase => purchase.PurchasedOn).HasColumnName("purchased_on").HasColumnType("date");
        entity.Property(purchase => purchase.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(purchase => purchase.SupplierTotal).HasColumnName("supplier_total").HasColumnType("numeric(18,2)");
        entity.Property(purchase => purchase.TaxState).HasColumnName("tax_state").HasMaxLength(20).IsRequired();
        entity.Property(purchase => purchase.RecoverableAmount).HasColumnName("recoverable_amount").HasColumnType("numeric(18,2)");
        entity.Property(purchase => purchase.ActualCost).HasColumnName("actual_cost").HasColumnType("numeric(18,2)");
        entity.Property(purchase => purchase.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(purchase => purchase.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(purchase => purchase.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(purchase => new { purchase.ActorUserId, purchase.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("purchasing_purchases_actor_key_uq");
        entity.HasOne<PartnerCompany>()
            .WithMany()
            .HasForeignKey(purchase => purchase.SupplierId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_purchases_supplier_id_fkey");
    }
}

public sealed class PurchaseLineConfiguration : IEntityTypeConfiguration<PurchaseLine>
{
    public void Configure(EntityTypeBuilder<PurchaseLine> entity)
    {
        entity.ToTable("purchase_lines", LithographSchema.Purchasing, table =>
        {
            table.HasCheckConstraint("purchasing_purchase_lines_sort_ck", "sort_order > 0");
            table.HasCheckConstraint(
                "purchasing_purchase_lines_quantity_ck",
                "quantity >= 0.000001 AND quantity <= 999999999999 AND scale(quantity) <= 6");
            table.HasCheckConstraint(
                "purchasing_purchase_lines_unit_price_ck",
                "unit_price > 0 AND unit_price <= 999999999999.999999 AND scale(unit_price) <= 6");
            table.HasCheckConstraint(
                "purchasing_purchase_lines_reference_ck",
                "reference_amount ~ '^(0|[1-9][0-9]*)(\\.[0-9]{1,12})?$' AND reference_amount::numeric > 0");
            table.HasCheckConstraint(
                "purchasing_purchase_lines_total_ck",
                "line_total = trunc(line_total) AND line_total BETWEEN 1 AND 999999999999");
            table.HasCheckConstraint(
                "purchasing_purchase_lines_text_ck",
                "specifications IS NULL OR char_length(specifications) BETWEEN 1 AND 2000");
            table.HasCheckConstraint(
                "purchasing_purchase_lines_basis_ck",
                "(quantity_unit IS NULL AND price_basis IS NULL) OR (char_length(quantity_unit) BETWEEN 1 AND 80 AND char_length(price_basis) BETWEEN 1 AND 80)");
            table.HasCheckConstraint(
                "purchasing_purchase_lines_difference_ck",
                "(discrepancy_reason IS NULL AND line_total = reference_amount::numeric) OR (discrepancy_reason IS NOT NULL AND char_length(discrepancy_reason) BETWEEN 1 AND 500 AND line_total <> reference_amount::numeric)");
        });
        entity.HasKey(line => line.Id);
        entity.Property(line => line.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(line => line.PurchaseId).HasColumnName("purchase_id");
        entity.Property(line => line.SortOrder).HasColumnName("sort_order");
        entity.Property(line => line.Specifications).HasColumnName("specifications");
        entity.Property(line => line.QuantityUnit).HasColumnName("quantity_unit").HasMaxLength(80);
        entity.Property(line => line.PriceBasis).HasColumnName("price_basis").HasMaxLength(80);
        entity.Property(line => line.Quantity).HasColumnName("quantity").HasColumnType("numeric");
        entity.Property(line => line.UnitPrice).HasColumnName("unit_price").HasColumnType("numeric");
        entity.Property(line => line.ReferenceAmount).HasColumnName("reference_amount").HasColumnType("text").IsRequired();
        entity.Property(line => line.LineTotal).HasColumnName("line_total").HasColumnType("numeric(18,2)");
        entity.Property(line => line.DiscrepancyReason).HasColumnName("discrepancy_reason").HasMaxLength(500);
        entity.HasIndex(line => new { line.PurchaseId, line.SortOrder })
            .IsUnique()
            .HasDatabaseName("purchasing_purchase_lines_order_uq");
        entity.HasOne<Purchase>()
            .WithMany()
            .HasForeignKey(line => line.PurchaseId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_purchase_lines_purchase_id_fkey");
    }
}

public sealed class PurchaseCorrectionConfiguration : IEntityTypeConfiguration<PurchaseCorrection>
{
    public void Configure(EntityTypeBuilder<PurchaseCorrection> entity)
    {
        entity.ToTable("purchase_corrections", LithographSchema.Purchasing, table =>
        {
            table.HasCheckConstraint("purchasing_purchase_corrections_sequence_ck", "sequence > 0");
            table.HasCheckConstraint(
                "purchasing_purchase_corrections_supplier_total_ck",
                "supplier_total = trunc(supplier_total) AND supplier_total BETWEEN 1 AND 999999999999");
            table.HasCheckConstraint(
                "purchasing_purchase_corrections_actual_cost_ck",
                "actual_cost = trunc(actual_cost) AND actual_cost BETWEEN 0 AND supplier_total");
            table.HasCheckConstraint(
                "purchasing_purchase_corrections_tax_ck",
                "(tax_state = 'unconfirmed' AND recoverable_amount IS NULL AND actual_cost = supplier_total) OR (tax_state = 'confirmed' AND recoverable_amount IS NOT NULL AND recoverable_amount = trunc(recoverable_amount) AND recoverable_amount BETWEEN 0 AND supplier_total AND actual_cost = supplier_total - recoverable_amount)");
            table.HasCheckConstraint("purchasing_purchase_corrections_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
        });
        entity.HasKey(correction => correction.Id);
        entity.Property(correction => correction.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(correction => correction.PurchaseId).HasColumnName("purchase_id");
        entity.Property(correction => correction.Sequence).HasColumnName("sequence");
        entity.Property(correction => correction.SupplierTotal).HasColumnName("supplier_total").HasColumnType("numeric(18,2)");
        entity.Property(correction => correction.TaxState).HasColumnName("tax_state").HasMaxLength(20).IsRequired();
        entity.Property(correction => correction.RecoverableAmount).HasColumnName("recoverable_amount").HasColumnType("numeric(18,2)");
        entity.Property(correction => correction.ActualCost).HasColumnName("actual_cost").HasColumnType("numeric(18,2)");
        entity.Property(correction => correction.Reason).HasColumnName("reason").HasMaxLength(500).IsRequired();
        entity.Property(correction => correction.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(correction => correction.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(correction => correction.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(correction => new { correction.PurchaseId, correction.Sequence })
            .IsUnique()
            .HasDatabaseName("purchasing_purchase_corrections_purchase_sequence_uq");
        entity.HasIndex(correction => new { correction.ActorUserId, correction.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("purchasing_purchase_corrections_actor_key_uq");
        entity.HasOne<Purchase>()
            .WithMany()
            .HasForeignKey(correction => correction.PurchaseId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_purchase_corrections_purchase_id_fkey");
    }
}
