using Lithograph.Domain.Modules.Calculation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class UnitCodeConfiguration : IEntityTypeConfiguration<UnitCode>
{
    public void Configure(EntityTypeBuilder<UnitCode> entity)
    {
        entity.ToTable("unit_codes", LithographSchema.Calculation, table =>
        {
            table.HasCheckConstraint("calculation_unit_codes_code_ck", "char_length(code) BETWEEN 1 AND 32");
            table.HasCheckConstraint("calculation_unit_codes_label_ck", "char_length(label) BETWEEN 1 AND 80");
            table.HasCheckConstraint("calculation_unit_codes_version_ck", "version > 0");
            table.HasTrigger("calculation_unit_codes_no_delete");
        });
        entity.HasKey(unit => unit.Id);
        entity.Property(unit => unit.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(unit => unit.Code).HasColumnName("code").HasMaxLength(32).IsRequired();
        entity.Property(unit => unit.Label).HasColumnName("label").HasMaxLength(80).IsRequired();
        entity.Property(unit => unit.RetiredAt).HasColumnName("retired_at");
        entity.Property(unit => unit.Version).HasColumnName("version");
        entity.Property(unit => unit.CreatedAt).HasColumnName("created_at");
        entity.Property(unit => unit.UpdatedAt).HasColumnName("updated_at");
        entity.HasIndex(unit => unit.Code).IsUnique().HasDatabaseName("calculation_unit_codes_code_uq");
    }
}

public sealed class CalculatorTemplateConfiguration : IEntityTypeConfiguration<CalculatorTemplate>
{
    public void Configure(EntityTypeBuilder<CalculatorTemplate> entity)
    {
        entity.ToTable("templates", LithographSchema.Calculation, table =>
        {
            table.HasCheckConstraint("calculation_templates_name_ck", "char_length(name) BETWEEN 1 AND 200");
        });
        entity.HasKey(template => template.Id);
        entity.Property(template => template.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(template => template.Name).HasColumnName("name").HasMaxLength(CalculationRules.NameMax).IsRequired();
        entity.Property(template => template.CreatedAt).HasColumnName("created_at");
        entity.Property(template => template.UpdatedAt).HasColumnName("updated_at");
    }
}

public sealed class CalculatorTemplateVersionConfiguration : IEntityTypeConfiguration<CalculatorTemplateVersion>
{
    public void Configure(EntityTypeBuilder<CalculatorTemplateVersion> entity)
    {
        entity.ToTable("template_versions", LithographSchema.Calculation, table =>
        {
            table.HasCheckConstraint("calculation_versions_status_ck", "status IN ('draft', 'published', 'retired')");
            table.HasCheckConstraint("calculation_versions_sequence_ck", "sequence > 0");
            table.HasCheckConstraint("calculation_versions_token_ck", "token > 0");
            table.HasCheckConstraint("calculation_versions_engine_ck", "engine_major > 0 AND engine_minor >= 0");
            table.HasTrigger("calculation_template_versions_seal");
        });
        entity.HasKey(version => version.Id);
        entity.Property(version => version.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(version => version.TemplateId).HasColumnName("template_id");
        entity.Property(version => version.Sequence).HasColumnName("sequence");
        entity.Property(version => version.Status).HasColumnName("status").HasMaxLength(20).IsRequired();
        entity.Property(version => version.Token).HasColumnName("token");
        entity.Property(version => version.EngineMajor).HasColumnName("engine_major");
        entity.Property(version => version.EngineMinor).HasColumnName("engine_minor");
        entity.Property(version => version.CreatedByUserId).HasColumnName("created_by_user_id");
        entity.Property(version => version.CreatedAt).HasColumnName("created_at");
        entity.Property(version => version.PublishedAt).HasColumnName("published_at");
        entity.Property(version => version.PublishedByUserId).HasColumnName("published_by_user_id");
        entity.Property(version => version.RetiredAt).HasColumnName("retired_at");
        entity.HasIndex(version => new { version.TemplateId, version.Sequence }).IsUnique().HasDatabaseName("calculation_versions_sequence_uq");
        entity.HasIndex(version => new { version.TemplateId, version.Status })
            .IsUnique()
            .HasFilter("status = 'draft'")
            .HasDatabaseName("calculation_versions_one_draft_uq");
        entity.HasIndex(version => version.TemplateId)
            .IsUnique()
            .HasFilter("status = 'published'")
            .HasDatabaseName("calculation_versions_one_published_uq");
        entity.HasOne<CalculatorTemplate>()
            .WithMany()
            .HasForeignKey(version => version.TemplateId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_versions_template_id_fkey");
    }
}

public sealed class TemplateElementConfiguration : IEntityTypeConfiguration<TemplateElement>
{
    public void Configure(EntityTypeBuilder<TemplateElement> entity)
    {
        entity.ToTable("template_elements", LithographSchema.Calculation, table =>
        {
            table.HasCheckConstraint("calculation_elements_field_ck", "char_length(field_id) BETWEEN 1 AND 64");
            table.HasCheckConstraint("calculation_elements_key_ck", "key IS NULL OR char_length(key) BETWEEN 1 AND 64");
            table.HasCheckConstraint("calculation_elements_label_ck", "char_length(label) BETWEEN 1 AND 200");
            table.HasCheckConstraint(
                "calculation_elements_role_ck",
                "role IN ('input', 'constant', 'calculated', 'catalog_value', 'rate_value', 'label', 'section', 'table', 'table_column')");
            table.HasCheckConstraint("calculation_elements_kind_ck", "kind IS NULL OR kind IN ('number', 'boolean')");
            table.HasCheckConstraint("calculation_elements_formula_ck", "formula IS NULL OR char_length(formula) <= 4000");
            table.HasCheckConstraint("calculation_elements_places_ck", "input_decimal_places IS NULL OR input_decimal_places BETWEEN 0 AND 8");
            table.HasCheckConstraint(
                "calculation_elements_class_ck",
                "sensitivity_class IS NULL OR sensitivity_class IN ('selling_price', 'estimated_cost', 'supplier_price')");
            table.HasCheckConstraint(
                "calculation_elements_rounding_ck",
                "(rounding_mode IS NULL AND rounding_digits IS NULL) OR (rounding_mode IN ('midpoint_away_from_zero', 'away_from_zero', 'toward_zero') AND rounding_digits BETWEEN -28 AND 28)");
            table.HasCheckConstraint(
                "calculation_elements_catalog_ck",
                "(catalog_field_id IS NULL AND catalog_version_id IS NULL) OR (catalog_field_id IS NOT NULL AND catalog_version_id IS NOT NULL)");
            table.HasCheckConstraint(
                "calculation_elements_rate_ck",
                "(rate_source_kind IS NULL AND rate_basis IS NULL) OR (rate_source_kind IN ('supplier_quotation', 'internal_rate', 'purchase') AND rate_basis IN ('unit', 'batch'))");
            table.HasCheckConstraint("calculation_elements_sort_ck", "sort_order >= 0");
            table.HasCheckConstraint(
                "calculation_elements_estimated_total_ck",
                "for_estimated_total = false OR (role = 'calculated' AND kind = 'number')");
            table.HasTrigger("calculation_template_elements_seal");
        });
        entity.HasKey(element => element.Id);
        entity.Property(element => element.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(element => element.VersionId).HasColumnName("version_id");
        entity.Property(element => element.FieldId).HasColumnName("field_id").HasMaxLength(64).IsRequired();
        entity.Property(element => element.Key).HasColumnName("key").HasMaxLength(64);
        entity.Property(element => element.Label).HasColumnName("label").HasMaxLength(CalculationRules.LabelMax).IsRequired();
        entity.Property(element => element.Role).HasColumnName("role").HasMaxLength(32).IsRequired();
        entity.Property(element => element.Kind).HasColumnName("kind").HasMaxLength(16);
        entity.Property(element => element.Unit).HasColumnName("unit").HasMaxLength(200);
        entity.Property(element => element.Formula).HasColumnName("formula").HasMaxLength(4000);
        entity.Property(element => element.InputDecimalPlaces).HasColumnName("input_decimal_places");
        entity.Property(element => element.ConstantNumber).HasColumnName("constant_number").HasColumnType("numeric");
        entity.Property(element => element.ConstantBoolean).HasColumnName("constant_boolean");
        entity.Property(element => element.DefaultNumber).HasColumnName("default_number").HasColumnType("numeric");
        entity.Property(element => element.DefaultBoolean).HasColumnName("default_boolean");
        entity.Property(element => element.PinnedNumber).HasColumnName("pinned_number").HasColumnType("numeric");
        entity.Property(element => element.SensitivityClass).HasColumnName("sensitivity_class").HasMaxLength(32);
        entity.Property(element => element.RoundingMode).HasColumnName("rounding_mode").HasMaxLength(32);
        entity.Property(element => element.RoundingDigits).HasColumnName("rounding_digits");
        entity.Property(element => element.ForCustomerPrice).HasColumnName("for_customer_price");
        entity.Property(element => element.ForEstimatedTotal).HasColumnName("for_estimated_total").HasDefaultValue(false);
        entity.Property(element => element.CatalogFieldId).HasColumnName("catalog_field_id");
        entity.Property(element => element.CatalogVersionId).HasColumnName("catalog_version_id");
        entity.Property(element => element.BindingReviewed).HasColumnName("binding_reviewed");
        entity.Property(element => element.RateSourceKind).HasColumnName("rate_source_kind").HasMaxLength(32);
        entity.Property(element => element.RateBasis).HasColumnName("rate_basis").HasMaxLength(16);
        entity.Property(element => element.ParentFieldId).HasColumnName("parent_field_id").HasMaxLength(64);
        entity.Property(element => element.SortOrder).HasColumnName("sort_order");
        entity.HasIndex(element => new { element.VersionId, element.FieldId }).IsUnique().HasDatabaseName("calculation_elements_field_uq");
        entity.HasIndex(element => element.VersionId)
            .IsUnique()
            .HasFilter("for_estimated_total")
            .HasDatabaseName("calculation_elements_estimated_total_uq");
        entity.HasIndex(element => new { element.VersionId, element.Key })
            .IsUnique()
            .HasFilter("key IS NOT NULL")
            .HasDatabaseName("calculation_elements_key_uq");
        entity.HasOne<CalculatorTemplateVersion>()
            .WithMany()
            .HasForeignKey(element => element.VersionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_elements_version_id_fkey");
    }
}

public sealed class ReleaseAuthorizationConfiguration : IEntityTypeConfiguration<ReleaseAuthorization>
{
    public void Configure(EntityTypeBuilder<ReleaseAuthorization> entity)
    {
        entity.ToTable("release_authorizations", LithographSchema.Calculation, table =>
        {
            table.HasCheckConstraint("calculation_releases_field_ck", "char_length(field_id) BETWEEN 1 AND 64");
            table.HasCheckConstraint("calculation_releases_hash_ck", "char_length(configuration_hash) = 64");
            table.HasTrigger("calculation_release_authorizations_seal");
        });
        entity.HasKey(release => release.Id);
        entity.Property(release => release.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(release => release.VersionId).HasColumnName("version_id");
        entity.Property(release => release.FieldId).HasColumnName("field_id").HasMaxLength(64).IsRequired();
        entity.Property(release => release.AuthorizedByUserId).HasColumnName("authorized_by_user_id");
        entity.Property(release => release.AuthorizedAt).HasColumnName("authorized_at");
        entity.Property(release => release.ConfigurationHash).HasColumnName("configuration_hash").HasMaxLength(64).IsRequired();
        entity.HasIndex(release => new { release.VersionId, release.FieldId }).IsUnique().HasDatabaseName("calculation_releases_field_uq");
        entity.HasOne<CalculatorTemplateVersion>()
            .WithMany()
            .HasForeignKey(release => release.VersionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_releases_version_id_fkey");
    }
}
