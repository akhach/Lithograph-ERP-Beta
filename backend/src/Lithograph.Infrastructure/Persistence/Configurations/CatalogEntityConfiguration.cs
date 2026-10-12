using Lithograph.Domain.Modules.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class ParameterCategoryConfiguration : IEntityTypeConfiguration<ParameterCategory>
{
    public void Configure(EntityTypeBuilder<ParameterCategory> entity)
    {
        entity.ToTable("parameter_categories", LithographSchema.Catalog, table =>
        {
            table.HasCheckConstraint("catalog_categories_name_ck", "char_length(name) BETWEEN 1 AND 200");
            table.HasCheckConstraint("catalog_categories_normalized_ck", "char_length(normalized_name) BETWEEN 1 AND 200");
            table.HasCheckConstraint("catalog_categories_kind_ck", "kind IN ('material', 'service')");
            table.HasCheckConstraint("catalog_categories_sort_ck", "sort_order >= 0");
            table.HasCheckConstraint("catalog_categories_version_ck", "version > 0");
        });
        entity.HasKey(category => category.Id);
        entity.Property(category => category.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(category => category.Name).HasColumnName("name").HasMaxLength(CatalogRules.NameMax).IsRequired();
        entity.Property(category => category.NormalizedName).HasColumnName("normalized_name").HasMaxLength(CatalogRules.NameMax).IsRequired();
        entity.Property(category => category.Kind).HasColumnName("kind").HasMaxLength(20).IsRequired();
        entity.Property(category => category.SortOrder).HasColumnName("sort_order");
        entity.Property(category => category.Version).HasColumnName("version");
        entity.Property(category => category.ArchivedAt).HasColumnName("archived_at");
        entity.Property(category => category.CreatedAt).HasColumnName("created_at");
        entity.Property(category => category.UpdatedAt).HasColumnName("updated_at");
        entity.HasIndex(category => new { category.Kind, category.NormalizedName })
            .IsUnique()
            .HasFilter("archived_at IS NULL")
            .HasDatabaseName("catalog_categories_kind_name_uq");
        entity.HasMany(category => category.Fields)
            .WithOne()
            .HasForeignKey(field => field.CategoryId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("catalog_fields_category_id_fkey");
    }
}

public sealed class FieldDefinitionConfiguration : IEntityTypeConfiguration<FieldDefinition>
{
    public void Configure(EntityTypeBuilder<FieldDefinition> entity)
    {
        entity.ToTable("field_definitions", LithographSchema.Catalog, table =>
        {
            table.HasCheckConstraint("catalog_fields_label_ck", "char_length(label) BETWEEN 1 AND 200");
            table.HasCheckConstraint("catalog_fields_sort_ck", "sort_order >= 0");
            table.HasCheckConstraint("catalog_fields_default_text_ck", "default_text IS NULL OR char_length(default_text) BETWEEN 1 AND 2000");
            table.HasCheckConstraint(
                "catalog_fields_default_number_ck",
                "default_number IS NULL OR (default_number > -1000000000000 AND default_number < 1000000000000)");
            table.HasCheckConstraint(
                "catalog_fields_default_size_ck",
                "(default_width IS NULL AND default_height IS NULL) OR (default_width > 0 AND default_height > 0 AND default_width < 1000000000000 AND default_height < 1000000000000)");
        });
        entity.HasKey(field => field.Id);
        entity.Property(field => field.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(field => field.CategoryId).HasColumnName("category_id");
        entity.Property(field => field.Label).HasColumnName("label").HasMaxLength(CatalogRules.NameMax).IsRequired();
        entity.Property(field => field.SortOrder).HasColumnName("sort_order");
        entity.Property(field => field.IsRequired).HasColumnName("is_required");
        entity.Property(field => field.DefaultText).HasColumnName("default_text").HasMaxLength(CatalogRules.TextMax);
        entity.Property(field => field.DefaultNumber).HasColumnName("default_number").HasColumnType("numeric(18,6)");
        entity.Property(field => field.DefaultBoolean).HasColumnName("default_boolean");
        entity.Property(field => field.DefaultWidth).HasColumnName("default_width").HasColumnType("numeric(18,6)");
        entity.Property(field => field.DefaultHeight).HasColumnName("default_height").HasColumnType("numeric(18,6)");
        entity.Property(field => field.DefaultChoiceId).HasColumnName("default_choice_id");
        entity.Property(field => field.ArchivedAt).HasColumnName("archived_at");
        entity.Property(field => field.CreatedAt).HasColumnName("created_at");
        entity.Property(field => field.UpdatedAt).HasColumnName("updated_at");
        entity.HasIndex(field => new { field.CategoryId, field.SortOrder }).HasDatabaseName("catalog_fields_category_sort_ix");
        entity.HasMany(field => field.Versions)
            .WithOne()
            .HasForeignKey(version => version.FieldId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("catalog_field_versions_field_id_fkey");
        entity.HasOne<FieldChoice>()
            .WithMany()
            .HasForeignKey(field => field.DefaultChoiceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("catalog_fields_default_choice_id_fkey");
    }
}

public sealed class FieldDefinitionVersionConfiguration : IEntityTypeConfiguration<FieldDefinitionVersion>
{
    public void Configure(EntityTypeBuilder<FieldDefinitionVersion> entity)
    {
        entity.ToTable("field_definition_versions", LithographSchema.Catalog, table =>
        {
            table.HasCheckConstraint("catalog_field_versions_sequence_ck", "sequence > 0");
            table.HasCheckConstraint(
                "catalog_field_versions_type_ck",
                "field_type IN ('text', 'number', 'choice', 'dimensions', 'yes_no')");
            table.HasCheckConstraint(
                "catalog_field_versions_unit_ck",
                "(field_type IN ('number', 'dimensions') AND char_length(unit) BETWEEN 1 AND 40) OR (field_type NOT IN ('number', 'dimensions') AND unit IS NULL)");
        });
        entity.HasKey(version => version.Id);
        entity.Property(version => version.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(version => version.FieldId).HasColumnName("field_id");
        entity.Property(version => version.Sequence).HasColumnName("sequence");
        entity.Property(version => version.FieldType).HasColumnName("field_type").HasMaxLength(20).IsRequired();
        entity.Property(version => version.Unit).HasColumnName("unit").HasMaxLength(CatalogRules.UnitMax);
        entity.Property(version => version.IsCurrent).HasColumnName("is_current");
        entity.Property(version => version.CreatedAt).HasColumnName("created_at");
        entity.HasIndex(version => new { version.FieldId, version.Sequence })
            .IsUnique()
            .HasDatabaseName("catalog_field_versions_sequence_uq");
        entity.HasIndex(version => version.FieldId)
            .IsUnique()
            .HasFilter("is_current")
            .HasDatabaseName("catalog_field_versions_current_uq");
        entity.HasMany(version => version.Choices)
            .WithOne()
            .HasForeignKey(choice => choice.VersionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("catalog_field_choices_version_id_fkey");
        entity.HasMany(version => version.Values)
            .WithOne()
            .HasForeignKey(value => value.VersionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("catalog_field_values_version_id_fkey");
    }
}

public sealed class FieldChoiceConfiguration : IEntityTypeConfiguration<FieldChoice>
{
    public void Configure(EntityTypeBuilder<FieldChoice> entity)
    {
        entity.ToTable("field_choices", LithographSchema.Catalog, table =>
        {
            table.HasCheckConstraint("catalog_field_choices_label_ck", "char_length(label) BETWEEN 1 AND 200");
            table.HasCheckConstraint("catalog_field_choices_sort_ck", "sort_order >= 0");
        });
        entity.HasKey(choice => choice.Id);
        entity.Property(choice => choice.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(choice => choice.VersionId).HasColumnName("version_id");
        entity.Property(choice => choice.Label).HasColumnName("label").HasMaxLength(CatalogRules.NameMax).IsRequired();
        entity.Property(choice => choice.SortOrder).HasColumnName("sort_order");
        entity.Property(choice => choice.ArchivedAt).HasColumnName("archived_at");
    }
}

public sealed class FieldValueConfiguration : IEntityTypeConfiguration<FieldValue>
{
    public void Configure(EntityTypeBuilder<FieldValue> entity)
    {
        entity.ToTable("field_values", LithographSchema.Catalog, table =>
        {
            table.HasCheckConstraint("catalog_field_values_text_ck", "text_value IS NULL OR char_length(text_value) BETWEEN 1 AND 2000");
            table.HasCheckConstraint(
                "catalog_field_values_number_ck",
                "number_value IS NULL OR (number_value > -1000000000000 AND number_value < 1000000000000)");
            table.HasCheckConstraint(
                "catalog_field_values_size_ck",
                "(width_value IS NULL AND height_value IS NULL) OR (width_value > 0 AND height_value > 0 AND width_value < 1000000000000 AND height_value < 1000000000000)");
            table.HasCheckConstraint(
                "catalog_field_values_shape_ck",
                """
                (CASE WHEN text_value IS NOT NULL THEN 1 ELSE 0 END)
                + (CASE WHEN number_value IS NOT NULL THEN 1 ELSE 0 END)
                + (CASE WHEN boolean_value IS NOT NULL THEN 1 ELSE 0 END)
                + (CASE WHEN width_value IS NOT NULL AND height_value IS NOT NULL THEN 1 ELSE 0 END)
                + (CASE WHEN choice_id IS NOT NULL THEN 1 ELSE 0 END) = 1
                """);
        });
        entity.HasKey(value => value.Id);
        entity.Property(value => value.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(value => value.VersionId).HasColumnName("version_id");
        entity.Property(value => value.ItemId).HasColumnName("item_id");
        entity.Property(value => value.TextValue).HasColumnName("text_value").HasMaxLength(CatalogRules.TextMax);
        entity.Property(value => value.NumberValue).HasColumnName("number_value").HasColumnType("numeric(18,6)");
        entity.Property(value => value.BooleanValue).HasColumnName("boolean_value");
        entity.Property(value => value.WidthValue).HasColumnName("width_value").HasColumnType("numeric(18,6)");
        entity.Property(value => value.HeightValue).HasColumnName("height_value").HasColumnType("numeric(18,6)");
        entity.Property(value => value.ChoiceId).HasColumnName("choice_id");
        entity.Property(value => value.CreatedAt).HasColumnName("created_at");
        entity.HasOne<FieldChoice>()
            .WithMany()
            .HasForeignKey(value => value.ChoiceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("catalog_field_values_choice_id_fkey");
        entity.HasOne<CatalogItem>()
            .WithMany()
            .HasForeignKey(value => value.ItemId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("catalog_field_values_item_id_fkey");
        entity.HasIndex(value => value.ItemId).HasDatabaseName("catalog_field_values_item_ix");
        entity.HasIndex(value => new { value.ItemId, value.VersionId })
            .IsUnique()
            .HasFilter("item_id IS NOT NULL")
            .HasDatabaseName("catalog_field_values_item_version_uq");
    }
}

public sealed class CatalogItemConfiguration : IEntityTypeConfiguration<CatalogItem>
{
    public void Configure(EntityTypeBuilder<CatalogItem> entity)
    {
        entity.ToTable("catalog_items", LithographSchema.Catalog, table =>
        {
            table.HasCheckConstraint("catalog_items_name_ck", "char_length(name) BETWEEN 1 AND 200");
            table.HasCheckConstraint("catalog_items_version_ck", "version > 0");
        });
        entity.HasKey(item => item.Id);
        entity.Property(item => item.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(item => item.CategoryId).HasColumnName("category_id");
        entity.Property(item => item.Name).HasColumnName("name").HasMaxLength(CatalogRules.NameMax).IsRequired();
        entity.Property(item => item.Version).HasColumnName("version");
        entity.Property(item => item.CreatedAt).HasColumnName("created_at");
        entity.Property(item => item.UpdatedAt).HasColumnName("updated_at");
        entity.HasIndex(item => new { item.CategoryId, item.Name, item.Id }).HasDatabaseName("catalog_items_category_name_ix");
        entity.HasOne<ParameterCategory>()
            .WithMany()
            .HasForeignKey(item => item.CategoryId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("catalog_items_category_id_fkey");
    }
}
