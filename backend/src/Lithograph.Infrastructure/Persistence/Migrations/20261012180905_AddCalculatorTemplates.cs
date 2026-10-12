using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCalculatorTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "calculation");

            migrationBuilder.CreateTable(
                name: "templates",
                schema: "calculation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_templates", x => x.id);
                    table.CheckConstraint("calculation_templates_name_ck", "char_length(name) BETWEEN 1 AND 200");
                });

            migrationBuilder.CreateTable(
                name: "unit_codes",
                schema: "calculation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    label = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    retired_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_unit_codes", x => x.id);
                    table.CheckConstraint("calculation_unit_codes_code_ck", "char_length(code) BETWEEN 1 AND 32");
                    table.CheckConstraint("calculation_unit_codes_label_ck", "char_length(label) BETWEEN 1 AND 80");
                    table.CheckConstraint("calculation_unit_codes_version_ck", "version > 0");
                });

            migrationBuilder.CreateTable(
                name: "template_versions",
                schema: "calculation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    token = table.Column<int>(type: "integer", nullable: false),
                    engine_major = table.Column<int>(type: "integer", nullable: false),
                    engine_minor = table.Column<int>(type: "integer", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    published_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    retired_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_template_versions", x => x.id);
                    table.CheckConstraint("calculation_versions_engine_ck", "engine_major > 0 AND engine_minor >= 0");
                    table.CheckConstraint("calculation_versions_sequence_ck", "sequence > 0");
                    table.CheckConstraint("calculation_versions_status_ck", "status IN ('draft', 'published', 'retired')");
                    table.CheckConstraint("calculation_versions_token_ck", "token > 0");
                    table.ForeignKey(
                        name: "calculation_versions_created_by_user_id_fkey",
                        column: x => x.created_by_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "calculation_versions_published_by_user_id_fkey",
                        column: x => x.published_by_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "calculation_versions_template_id_fkey",
                        column: x => x.template_id,
                        principalSchema: "calculation",
                        principalTable: "templates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "release_authorizations",
                schema: "calculation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    authorized_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    authorized_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    configuration_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_release_authorizations", x => x.id);
                    table.CheckConstraint("calculation_releases_field_ck", "char_length(field_id) BETWEEN 1 AND 64");
                    table.CheckConstraint("calculation_releases_hash_ck", "char_length(configuration_hash) = 64");
                    table.ForeignKey(
                        name: "calculation_releases_authorized_by_user_id_fkey",
                        column: x => x.authorized_by_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "calculation_releases_version_id_fkey",
                        column: x => x.version_id,
                        principalSchema: "calculation",
                        principalTable: "template_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "template_elements",
                schema: "calculation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    unit = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    formula = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    input_decimal_places = table.Column<int>(type: "integer", nullable: true),
                    constant_number = table.Column<decimal>(type: "numeric", nullable: true),
                    constant_boolean = table.Column<bool>(type: "boolean", nullable: true),
                    default_number = table.Column<decimal>(type: "numeric", nullable: true),
                    default_boolean = table.Column<bool>(type: "boolean", nullable: true),
                    pinned_number = table.Column<decimal>(type: "numeric", nullable: true),
                    sensitivity_class = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    rounding_mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    rounding_digits = table.Column<int>(type: "integer", nullable: true),
                    for_customer_price = table.Column<bool>(type: "boolean", nullable: false),
                    catalog_field_id = table.Column<Guid>(type: "uuid", nullable: true),
                    catalog_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    binding_reviewed = table.Column<bool>(type: "boolean", nullable: false),
                    rate_source_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    rate_basis = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    parent_field_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_template_elements", x => x.id);
                    table.CheckConstraint("calculation_elements_catalog_ck", "(catalog_field_id IS NULL AND catalog_version_id IS NULL) OR (catalog_field_id IS NOT NULL AND catalog_version_id IS NOT NULL)");
                    table.CheckConstraint("calculation_elements_class_ck", "sensitivity_class IS NULL OR sensitivity_class IN ('selling_price', 'estimated_cost', 'supplier_price')");
                    table.CheckConstraint("calculation_elements_field_ck", "char_length(field_id) BETWEEN 1 AND 64");
                    table.CheckConstraint("calculation_elements_formula_ck", "formula IS NULL OR char_length(formula) <= 4000");
                    table.CheckConstraint("calculation_elements_key_ck", "key IS NULL OR char_length(key) BETWEEN 1 AND 64");
                    table.CheckConstraint("calculation_elements_kind_ck", "kind IS NULL OR kind IN ('number', 'boolean')");
                    table.CheckConstraint("calculation_elements_label_ck", "char_length(label) BETWEEN 1 AND 200");
                    table.CheckConstraint("calculation_elements_places_ck", "input_decimal_places IS NULL OR input_decimal_places BETWEEN 0 AND 8");
                    table.CheckConstraint("calculation_elements_rate_ck", "(rate_source_kind IS NULL AND rate_basis IS NULL) OR (rate_source_kind IN ('supplier_quotation', 'internal_rate') AND rate_basis IN ('unit', 'batch'))");
                    table.CheckConstraint("calculation_elements_role_ck", "role IN ('input', 'constant', 'calculated', 'catalog_value', 'rate_value', 'label', 'section', 'table', 'table_column')");
                    table.CheckConstraint("calculation_elements_rounding_ck", "(rounding_mode IS NULL AND rounding_digits IS NULL) OR (rounding_mode IN ('midpoint_away_from_zero', 'away_from_zero', 'toward_zero') AND rounding_digits BETWEEN -28 AND 28)");
                    table.CheckConstraint("calculation_elements_sort_ck", "sort_order >= 0");
                    table.ForeignKey(
                        name: "calculation_elements_catalog_field_id_fkey",
                        column: x => x.catalog_field_id,
                        principalSchema: "catalog",
                        principalTable: "field_definitions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "calculation_elements_catalog_version_id_fkey",
                        column: x => x.catalog_version_id,
                        principalSchema: "catalog",
                        principalTable: "field_definition_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "calculation_elements_version_id_fkey",
                        column: x => x.version_id,
                        principalSchema: "calculation",
                        principalTable: "template_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_order_types_calculator_template_id",
                schema: "work",
                table: "order_types",
                column: "calculator_template_id");

            migrationBuilder.CreateIndex(
                name: "calculation_releases_field_uq",
                schema: "calculation",
                table: "release_authorizations",
                columns: new[] { "version_id", "field_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_release_authorizations_authorized_by_user_id",
                schema: "calculation",
                table: "release_authorizations",
                column: "authorized_by_user_id");

            migrationBuilder.CreateIndex(
                name: "calculation_elements_field_uq",
                schema: "calculation",
                table: "template_elements",
                columns: new[] { "version_id", "field_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "calculation_elements_key_uq",
                schema: "calculation",
                table: "template_elements",
                columns: new[] { "version_id", "key" },
                unique: true,
                filter: "key IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_template_elements_catalog_field_id",
                schema: "calculation",
                table: "template_elements",
                column: "catalog_field_id");

            migrationBuilder.CreateIndex(
                name: "IX_template_elements_catalog_version_id",
                schema: "calculation",
                table: "template_elements",
                column: "catalog_version_id");

            migrationBuilder.CreateIndex(
                name: "calculation_versions_one_draft_uq",
                schema: "calculation",
                table: "template_versions",
                columns: new[] { "template_id", "status" },
                unique: true,
                filter: "status = 'draft'");

            migrationBuilder.CreateIndex(
                name: "calculation_versions_one_published_uq",
                schema: "calculation",
                table: "template_versions",
                column: "template_id",
                unique: true,
                filter: "status = 'published'");

            migrationBuilder.CreateIndex(
                name: "calculation_versions_sequence_uq",
                schema: "calculation",
                table: "template_versions",
                columns: new[] { "template_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_template_versions_created_by_user_id",
                schema: "calculation",
                table: "template_versions",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_template_versions_published_by_user_id",
                schema: "calculation",
                table: "template_versions",
                column: "published_by_user_id");

            migrationBuilder.CreateIndex(
                name: "calculation_unit_codes_code_uq",
                schema: "calculation",
                table: "unit_codes",
                column: "code",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "work_order_types_calculator_template_id_fkey",
                schema: "work",
                table: "order_types",
                column: "calculator_template_id",
                principalSchema: "calculation",
                principalTable: "templates",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(
                """
                CREATE FUNCTION calculation.reject_sealed_version_write()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        IF OLD.status IN ('published', 'retired') THEN
                            RAISE EXCEPTION 'sealed calculator version';
                        END IF;
                        RETURN OLD;
                    END IF;

                    IF OLD.status = 'retired' THEN
                        RAISE EXCEPTION 'sealed calculator version';
                    END IF;

                    IF OLD.status = 'published' THEN
                        IF NEW.status = 'retired'
                           AND NEW.retired_at IS NOT NULL
                           AND (to_jsonb(NEW) - 'status' - 'retired_at') = (to_jsonb(OLD) - 'status' - 'retired_at')
                        THEN
                            RETURN NEW;
                        END IF;
                        RAISE EXCEPTION 'sealed calculator version';
                    END IF;

                    RETURN NEW;
                END;
                $$;

                CREATE TRIGGER calculation_template_versions_seal
                BEFORE UPDATE OR DELETE ON calculation.template_versions
                FOR EACH ROW
                EXECUTE FUNCTION calculation.reject_sealed_version_write();

                CREATE FUNCTION calculation.reject_sealed_child_write()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    version_status text;
                    previous_status text;
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        SELECT status INTO version_status FROM calculation.template_versions WHERE id = OLD.version_id;
                        IF version_status IN ('published', 'retired') THEN
                            RAISE EXCEPTION 'sealed calculator version';
                        END IF;
                        RETURN OLD;
                    END IF;

                    SELECT status INTO version_status FROM calculation.template_versions WHERE id = NEW.version_id;
                    IF version_status IN ('published', 'retired') THEN
                        RAISE EXCEPTION 'sealed calculator version';
                    END IF;

                    IF TG_OP = 'UPDATE' AND OLD.version_id IS DISTINCT FROM NEW.version_id THEN
                        SELECT status INTO previous_status FROM calculation.template_versions WHERE id = OLD.version_id;
                        IF previous_status IN ('published', 'retired') THEN
                            RAISE EXCEPTION 'sealed calculator version';
                        END IF;
                    END IF;

                    RETURN NEW;
                END;
                $$;

                CREATE TRIGGER calculation_template_elements_seal
                BEFORE INSERT OR UPDATE OR DELETE ON calculation.template_elements
                FOR EACH ROW
                EXECUTE FUNCTION calculation.reject_sealed_child_write();

                CREATE TRIGGER calculation_release_authorizations_seal
                BEFORE INSERT OR UPDATE OR DELETE ON calculation.release_authorizations
                FOR EACH ROW
                EXECUTE FUNCTION calculation.reject_sealed_child_write();

                CREATE FUNCTION calculation.reject_unit_code_delete()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'unit codes are retired, not deleted';
                END;
                $$;

                CREATE TRIGGER calculation_unit_codes_no_delete
                BEFORE DELETE ON calculation.unit_codes
                FOR EACH ROW
                EXECUTE FUNCTION calculation.reject_unit_code_delete();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP FUNCTION IF EXISTS calculation.reject_sealed_version_write() CASCADE;
                DROP FUNCTION IF EXISTS calculation.reject_sealed_child_write() CASCADE;
                DROP FUNCTION IF EXISTS calculation.reject_unit_code_delete() CASCADE;
                """);

            migrationBuilder.DropForeignKey(
                name: "work_order_types_calculator_template_id_fkey",
                schema: "work",
                table: "order_types");

            migrationBuilder.DropTable(
                name: "release_authorizations",
                schema: "calculation");

            migrationBuilder.DropTable(
                name: "template_elements",
                schema: "calculation");

            migrationBuilder.DropTable(
                name: "unit_codes",
                schema: "calculation");

            migrationBuilder.DropTable(
                name: "template_versions",
                schema: "calculation");

            migrationBuilder.DropTable(
                name: "templates",
                schema: "calculation");

            migrationBuilder.DropIndex(
                name: "IX_order_types_calculator_template_id",
                schema: "work",
                table: "order_types");
        }
    }
}
