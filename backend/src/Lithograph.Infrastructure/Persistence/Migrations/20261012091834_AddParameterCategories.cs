using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddParameterCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "catalog");

            migrationBuilder.CreateTable(
                name: "parameter_categories",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_parameter_categories", x => x.id);
                    table.CheckConstraint("catalog_categories_kind_ck", "kind IN ('material', 'service')");
                    table.CheckConstraint("catalog_categories_name_ck", "char_length(name) BETWEEN 1 AND 200");
                    table.CheckConstraint("catalog_categories_normalized_ck", "char_length(normalized_name) BETWEEN 1 AND 200");
                    table.CheckConstraint("catalog_categories_sort_ck", "sort_order >= 0");
                    table.CheckConstraint("catalog_categories_version_ck", "version > 0");
                });

            migrationBuilder.CreateTable(
                name: "field_choices",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_field_choices", x => x.id);
                    table.CheckConstraint("catalog_field_choices_label_ck", "char_length(label) BETWEEN 1 AND 200");
                    table.CheckConstraint("catalog_field_choices_sort_ck", "sort_order >= 0");
                });

            migrationBuilder.CreateTable(
                name: "field_definitions",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    is_required = table.Column<bool>(type: "boolean", nullable: false),
                    default_text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    default_number = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    default_boolean = table.Column<bool>(type: "boolean", nullable: true),
                    default_width = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    default_height = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    default_choice_id = table.Column<Guid>(type: "uuid", nullable: true),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_field_definitions", x => x.id);
                    table.CheckConstraint("catalog_fields_default_number_ck", "default_number IS NULL OR (default_number > -1000000000000 AND default_number < 1000000000000)");
                    table.CheckConstraint("catalog_fields_default_size_ck", "(default_width IS NULL AND default_height IS NULL) OR (default_width > 0 AND default_height > 0 AND default_width < 1000000000000 AND default_height < 1000000000000)");
                    table.CheckConstraint("catalog_fields_default_text_ck", "default_text IS NULL OR char_length(default_text) BETWEEN 1 AND 2000");
                    table.CheckConstraint("catalog_fields_label_ck", "char_length(label) BETWEEN 1 AND 200");
                    table.CheckConstraint("catalog_fields_sort_ck", "sort_order >= 0");
                    table.ForeignKey(
                        name: "catalog_fields_category_id_fkey",
                        column: x => x.category_id,
                        principalSchema: "catalog",
                        principalTable: "parameter_categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "catalog_fields_default_choice_id_fkey",
                        column: x => x.default_choice_id,
                        principalSchema: "catalog",
                        principalTable: "field_choices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "field_definition_versions",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    field_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    unit = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    is_current = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_field_definition_versions", x => x.id);
                    table.CheckConstraint("catalog_field_versions_sequence_ck", "sequence > 0");
                    table.CheckConstraint("catalog_field_versions_type_ck", "field_type IN ('text', 'number', 'choice', 'dimensions', 'yes_no')");
                    table.CheckConstraint("catalog_field_versions_unit_ck", "(field_type IN ('number', 'dimensions') AND char_length(unit) BETWEEN 1 AND 40) OR (field_type NOT IN ('number', 'dimensions') AND unit IS NULL)");
                    table.ForeignKey(
                        name: "catalog_field_versions_field_id_fkey",
                        column: x => x.field_id,
                        principalSchema: "catalog",
                        principalTable: "field_definitions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "field_values",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text_value = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    number_value = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    boolean_value = table.Column<bool>(type: "boolean", nullable: true),
                    width_value = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    height_value = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    choice_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_field_values", x => x.id);
                    table.CheckConstraint("catalog_field_values_number_ck", "number_value IS NULL OR (number_value > -1000000000000 AND number_value < 1000000000000)");
                    table.CheckConstraint("catalog_field_values_shape_ck", "(CASE WHEN text_value IS NOT NULL THEN 1 ELSE 0 END)\n+ (CASE WHEN number_value IS NOT NULL THEN 1 ELSE 0 END)\n+ (CASE WHEN boolean_value IS NOT NULL THEN 1 ELSE 0 END)\n+ (CASE WHEN width_value IS NOT NULL AND height_value IS NOT NULL THEN 1 ELSE 0 END)\n+ (CASE WHEN choice_id IS NOT NULL THEN 1 ELSE 0 END) = 1");
                    table.CheckConstraint("catalog_field_values_size_ck", "(width_value IS NULL AND height_value IS NULL) OR (width_value > 0 AND height_value > 0 AND width_value < 1000000000000 AND height_value < 1000000000000)");
                    table.CheckConstraint("catalog_field_values_text_ck", "text_value IS NULL OR char_length(text_value) BETWEEN 1 AND 2000");
                    table.ForeignKey(
                        name: "catalog_field_values_choice_id_fkey",
                        column: x => x.choice_id,
                        principalSchema: "catalog",
                        principalTable: "field_choices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "catalog_field_values_version_id_fkey",
                        column: x => x.version_id,
                        principalSchema: "catalog",
                        principalTable: "field_definition_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_field_choices_version_id",
                schema: "catalog",
                table: "field_choices",
                column: "version_id");

            migrationBuilder.CreateIndex(
                name: "catalog_field_versions_current_uq",
                schema: "catalog",
                table: "field_definition_versions",
                column: "field_id",
                unique: true,
                filter: "is_current");

            migrationBuilder.CreateIndex(
                name: "catalog_field_versions_sequence_uq",
                schema: "catalog",
                table: "field_definition_versions",
                columns: new[] { "field_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "catalog_fields_category_sort_ix",
                schema: "catalog",
                table: "field_definitions",
                columns: new[] { "category_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "IX_field_definitions_default_choice_id",
                schema: "catalog",
                table: "field_definitions",
                column: "default_choice_id");

            migrationBuilder.CreateIndex(
                name: "IX_field_values_choice_id",
                schema: "catalog",
                table: "field_values",
                column: "choice_id");

            migrationBuilder.CreateIndex(
                name: "IX_field_values_version_id",
                schema: "catalog",
                table: "field_values",
                column: "version_id");

            migrationBuilder.CreateIndex(
                name: "catalog_categories_kind_name_uq",
                schema: "catalog",
                table: "parameter_categories",
                columns: new[] { "kind", "normalized_name" },
                unique: true,
                filter: "archived_at IS NULL");

            migrationBuilder.AddForeignKey(
                name: "catalog_field_choices_version_id_fkey",
                schema: "catalog",
                table: "field_choices",
                column: "version_id",
                principalSchema: "catalog",
                principalTable: "field_definition_versions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "catalog_field_choices_version_id_fkey",
                schema: "catalog",
                table: "field_choices");

            migrationBuilder.DropTable(
                name: "field_values",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "field_definition_versions",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "field_definitions",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "parameter_categories",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "field_choices",
                schema: "catalog");
        }
    }
}
