using Lithograph.Domain.Modules.Calculation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class CalculationResultConfiguration : IEntityTypeConfiguration<CalculationResult>
{
    public void Configure(EntityTypeBuilder<CalculationResult> entity)
    {
        entity.ToTable("results", LithographSchema.Calculation, table =>
        {
            table.HasCheckConstraint("calculation_results_sequence_ck", "sequence > 0");
            table.HasCheckConstraint("calculation_results_type_name_ck", "char_length(order_type_name) BETWEEN 1 AND 80");
            table.HasCheckConstraint("calculation_results_engine_ck", "engine_major > 0 AND engine_minor >= 0");
            table.HasTrigger("calculation_results_seal");
        });
        entity.HasKey(result => result.Id);
        entity.Property(result => result.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(result => result.OrderId).HasColumnName("order_id");
        entity.Property(result => result.Sequence).HasColumnName("sequence");
        entity.Property(result => result.OrderTypeId).HasColumnName("order_type_id");
        entity.Property(result => result.OrderTypeName).HasColumnName("order_type_name").HasMaxLength(80).IsRequired();
        entity.Property(result => result.TemplateVersionId).HasColumnName("template_version_id");
        entity.Property(result => result.EngineMajor).HasColumnName("engine_major");
        entity.Property(result => result.EngineMinor).HasColumnName("engine_minor");
        entity.Property(result => result.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(result => result.CalculatedAt).HasColumnName("calculated_at");
        entity.Property(result => result.IdempotencyKey).HasColumnName("idempotency_key");
        entity.HasIndex(result => new { result.OrderId, result.Sequence }).IsUnique().HasDatabaseName("calculation_results_order_sequence_uq");
        entity.HasIndex(result => new { result.ActorUserId, result.IdempotencyKey }).IsUnique().HasDatabaseName("calculation_results_actor_key_uq");
        entity.HasOne<CalculatorTemplateVersion>()
            .WithMany()
            .HasForeignKey(result => result.TemplateVersionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_results_template_version_id_fkey");
    }
}

public sealed class CalculationResultInputConfiguration : IEntityTypeConfiguration<CalculationResultInput>
{
    public void Configure(EntityTypeBuilder<CalculationResultInput> entity)
    {
        entity.ToTable("result_inputs", LithographSchema.Calculation, table =>
        {
            table.HasCheckConstraint("calculation_result_inputs_field_ck", "char_length(field_id) BETWEEN 1 AND 64");
            table.HasCheckConstraint("calculation_result_inputs_sort_ck", "sort_order >= 0");
            table.HasCheckConstraint("calculation_result_inputs_kind_ck", "value_kind IN ('number', 'boolean')");
            table.HasCheckConstraint("calculation_result_inputs_provenance_ck", "provenance IN ('entered', 'default', 'catalog', 'rate')");
            table.HasCheckConstraint("calculation_result_inputs_value_ck", "char_length(value_text) BETWEEN 1 AND 80");
            table.HasCheckConstraint(
                "calculation_result_inputs_catalog_ck",
                """
                (provenance = 'catalog' AND catalog_item_id IS NOT NULL AND catalog_field_version_id IS NOT NULL AND rate_version_id IS NULL)
                OR (provenance = 'rate' AND rate_version_id IS NOT NULL AND catalog_item_id IS NULL AND catalog_field_version_id IS NULL)
                OR (provenance IN ('entered', 'default') AND catalog_item_id IS NULL AND catalog_field_version_id IS NULL AND rate_version_id IS NULL)
                """);
            table.HasTrigger("calculation_result_inputs_seal");
            table.HasTrigger("calculation_result_inputs_insert_seal");
        });
        entity.HasKey(input => input.Id);
        entity.Property(input => input.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(input => input.ResultId).HasColumnName("result_id");
        entity.Property(input => input.FieldId).HasColumnName("field_id").HasMaxLength(64).IsRequired();
        entity.Property(input => input.SortOrder).HasColumnName("sort_order");
        entity.Property(input => input.ValueKind).HasColumnName("value_kind").HasMaxLength(20).IsRequired();
        entity.Property(input => input.ValueText).HasColumnName("value_text").HasMaxLength(80).IsRequired();
        entity.Property(input => input.Provenance).HasColumnName("provenance").HasMaxLength(20).IsRequired();
        entity.Property(input => input.CatalogItemId).HasColumnName("catalog_item_id");
        entity.Property(input => input.CatalogFieldVersionId).HasColumnName("catalog_field_version_id");
        entity.Property(input => input.RateVersionId).HasColumnName("rate_version_id");
        entity.HasIndex(input => new { input.ResultId, input.FieldId }).IsUnique().HasDatabaseName("calculation_result_inputs_field_uq");
        entity.HasOne<CalculationResult>()
            .WithMany()
            .HasForeignKey(input => input.ResultId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_result_inputs_result_id_fkey");
    }
}

public sealed class CalculationResultRateConfiguration : IEntityTypeConfiguration<CalculationResultRate>
{
    public void Configure(EntityTypeBuilder<CalculationResultRate> entity)
    {
        entity.ToTable("result_rates", LithographSchema.Calculation, table =>
        {
            table.HasCheckConstraint("calculation_result_rates_field_ck", "char_length(field_id) BETWEEN 1 AND 64");
            table.HasCheckConstraint("calculation_result_rates_sequence_ck", "version_sequence > 0");
            table.HasCheckConstraint(
                "calculation_result_rates_source_ck",
                """
                (source_kind = 'supplier_quotation' AND quotation_version_id IS NOT NULL AND internal_rate_version_id IS NULL AND purchase_price_version_id IS NULL AND supplier_id IS NOT NULL AND supplier_name IS NOT NULL AND char_length(supplier_name) BETWEEN 1 AND 200 AND supplier_active IS NOT NULL AND rate_name IS NULL)
                OR (source_kind = 'internal_rate' AND internal_rate_version_id IS NOT NULL AND quotation_version_id IS NULL AND purchase_price_version_id IS NULL AND supplier_id IS NULL AND supplier_name IS NULL AND supplier_active IS NULL AND item_id IS NULL AND item_name IS NULL AND rate_name IS NOT NULL AND char_length(rate_name) BETWEEN 1 AND 200)
                OR (source_kind = 'purchase' AND purchase_price_version_id IS NOT NULL AND quotation_version_id IS NULL AND internal_rate_version_id IS NULL AND supplier_id IS NOT NULL AND supplier_name IS NOT NULL AND char_length(supplier_name) BETWEEN 1 AND 200 AND supplier_active IS NOT NULL AND rate_name IS NULL AND item_id IS NULL AND item_name IS NULL)
                """);
            table.HasCheckConstraint(
                "calculation_result_rates_amount_ck",
                "amount > 0 AND amount <= 999999999999.999999 AND scale(amount) <= 6");
            table.HasCheckConstraint("calculation_result_rates_currency_ck", "currency IN ('AMD', 'USD', 'EUR', 'RUB', 'GBP', 'CNY')");
            table.HasCheckConstraint("calculation_result_rates_basis_ck", "char_length(price_basis) BETWEEN 1 AND 80");
            table.HasCheckConstraint(
                "calculation_result_rates_tax_ck",
                "tax_treatment IS NULL OR tax_treatment IN ('included', 'excluded', 'unknown')");
            table.HasCheckConstraint(
                "calculation_result_rates_batch_ck",
                "quoted_batch_quantity IS NULL OR (quoted_batch_quantity >= 0.000001 AND quoted_batch_quantity <= 999999999999 AND scale(quoted_batch_quantity) <= 6)");
            table.HasCheckConstraint(
                "calculation_result_rates_range_from_ck",
                "quantity_from IS NULL OR (quantity_from >= 0.000001 AND quantity_from <= 999999999999 AND scale(quantity_from) <= 6)");
            table.HasCheckConstraint(
                "calculation_result_rates_range_to_ck",
                "quantity_to IS NULL OR (quantity_to >= 0.000001 AND quantity_to <= 999999999999 AND scale(quantity_to) <= 6)");
            table.HasCheckConstraint(
                "calculation_result_rates_range_order_ck",
                "quantity_from IS NULL OR quantity_to IS NULL OR quantity_to >= quantity_from");
            table.HasCheckConstraint(
                "calculation_result_rates_validity_ck",
                "valid_from IS NULL OR valid_to IS NULL OR valid_to >= valid_from");
            table.HasCheckConstraint(
                "calculation_result_rates_item_ck",
                "(item_id IS NULL AND item_name IS NULL) OR (item_id IS NOT NULL AND item_name IS NOT NULL AND char_length(item_name) BETWEEN 1 AND 200)");
            table.HasTrigger("calculation_result_rates_seal");
            table.HasTrigger("calculation_result_rates_insert_seal");
        });
        entity.HasKey(rate => rate.Id);
        entity.Property(rate => rate.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(rate => rate.ResultId).HasColumnName("result_id");
        entity.Property(rate => rate.FieldId).HasColumnName("field_id").HasMaxLength(64).IsRequired();
        entity.Property(rate => rate.SourceKind).HasColumnName("source_kind").HasMaxLength(40).IsRequired();
        entity.Property(rate => rate.QuotationVersionId).HasColumnName("quotation_version_id");
        entity.Property(rate => rate.InternalRateVersionId).HasColumnName("internal_rate_version_id");
        entity.Property(rate => rate.PurchasePriceVersionId).HasColumnName("purchase_price_version_id");
        entity.Property(rate => rate.VersionSequence).HasColumnName("version_sequence");
        entity.Property(rate => rate.Amount).HasColumnName("amount").HasColumnType("numeric");
        entity.Property(rate => rate.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(rate => rate.PriceBasis).HasColumnName("price_basis").HasMaxLength(80).IsRequired();
        entity.Property(rate => rate.QuotedBatchQuantity).HasColumnName("quoted_batch_quantity").HasColumnType("numeric");
        entity.Property(rate => rate.QuantityFrom).HasColumnName("quantity_from").HasColumnType("numeric");
        entity.Property(rate => rate.QuantityTo).HasColumnName("quantity_to").HasColumnType("numeric");
        entity.Property(rate => rate.TaxTreatment).HasColumnName("tax_treatment").HasMaxLength(20);
        entity.Property(rate => rate.ValidFrom).HasColumnName("valid_from").HasColumnType("date");
        entity.Property(rate => rate.ValidTo).HasColumnName("valid_to").HasColumnType("date");
        entity.Property(rate => rate.QuantityUnitConfirmed).HasColumnName("quantity_unit_confirmed");
        entity.Property(rate => rate.CostBasisConfirmed).HasColumnName("cost_basis_confirmed");
        entity.Property(rate => rate.SupplierId).HasColumnName("supplier_id");
        entity.Property(rate => rate.SupplierName).HasColumnName("supplier_name").HasMaxLength(200);
        entity.Property(rate => rate.SupplierActive).HasColumnName("supplier_active");
        entity.Property(rate => rate.ItemId).HasColumnName("item_id");
        entity.Property(rate => rate.ItemName).HasColumnName("item_name").HasMaxLength(200);
        entity.Property(rate => rate.RateName).HasColumnName("rate_name").HasMaxLength(200);
        entity.Property(rate => rate.AuthorizedByUserId).HasColumnName("authorized_by_user_id");
        entity.Property(rate => rate.AuthorizedAt).HasColumnName("authorized_at");
        entity.Property(rate => rate.ReusedFromResultId).HasColumnName("reused_from_result_id");
        entity.HasIndex(rate => new { rate.ResultId, rate.FieldId }).IsUnique().HasDatabaseName("calculation_result_rates_field_uq");
        entity.HasOne<CalculationResult>()
            .WithMany()
            .HasForeignKey(rate => rate.ResultId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_result_rates_result_id_fkey");
        entity.HasOne<CalculationResult>()
            .WithMany()
            .HasForeignKey(rate => rate.ReusedFromResultId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_result_rates_reused_from_result_id_fkey");
    }
}

public sealed class CalculationResultOutputConfiguration : IEntityTypeConfiguration<CalculationResultOutput>
{
    public void Configure(EntityTypeBuilder<CalculationResultOutput> entity)
    {
        entity.ToTable("result_outputs", LithographSchema.Calculation, table =>
        {
            table.HasCheckConstraint("calculation_result_outputs_field_ck", "char_length(field_id) BETWEEN 1 AND 64");
            table.HasCheckConstraint("calculation_result_outputs_sort_ck", "sort_order >= 0");
            table.HasCheckConstraint("calculation_result_outputs_state_ck", "state IN ('value', 'missing', 'error')");
            table.HasCheckConstraint(
                "calculation_result_outputs_value_ck",
                "value_text IS NULL OR char_length(value_text) BETWEEN 1 AND 80");
            table.HasCheckConstraint(
                "calculation_result_outputs_message_ck",
                "message IS NULL OR char_length(message) BETWEEN 1 AND 500");
            table.HasCheckConstraint(
                "calculation_result_outputs_missing_ck",
                "missing_field_ids IS NULL OR char_length(missing_field_ids) BETWEEN 1 AND 4000");
            table.HasTrigger("calculation_result_outputs_seal");
            table.HasTrigger("calculation_result_outputs_insert_seal");
        });
        entity.HasKey(output => output.Id);
        entity.Property(output => output.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(output => output.ResultId).HasColumnName("result_id");
        entity.Property(output => output.FieldId).HasColumnName("field_id").HasMaxLength(64).IsRequired();
        entity.Property(output => output.Role).HasColumnName("role").HasMaxLength(40).IsRequired();
        entity.Property(output => output.SortOrder).HasColumnName("sort_order");
        entity.Property(output => output.State).HasColumnName("state").HasMaxLength(20).IsRequired();
        entity.Property(output => output.ValueText).HasColumnName("value_text").HasMaxLength(80);
        entity.Property(output => output.Code).HasColumnName("code").HasMaxLength(80);
        entity.Property(output => output.Message).HasColumnName("message").HasMaxLength(500);
        entity.Property(output => output.OriginFieldId).HasColumnName("origin_field_id").HasMaxLength(64);
        entity.Property(output => output.MissingFieldIds).HasColumnName("missing_field_ids").HasMaxLength(4000);
        entity.Property(output => output.Provenance).HasColumnName("provenance").HasMaxLength(20);
        entity.Property(output => output.Released).HasColumnName("released");
        entity.HasIndex(output => new { output.ResultId, output.FieldId }).IsUnique().HasDatabaseName("calculation_result_outputs_field_uq");
        entity.HasOne<CalculationResult>()
            .WithMany()
            .HasForeignKey(output => output.ResultId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_result_outputs_result_id_fkey");
    }
}
