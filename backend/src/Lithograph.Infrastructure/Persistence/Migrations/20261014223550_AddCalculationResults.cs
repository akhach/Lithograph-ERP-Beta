using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCalculationResults : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "results",
                schema: "calculation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    order_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_type_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    template_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    engine_major = table.Column<int>(type: "integer", nullable: false),
                    engine_minor = table.Column<int>(type: "integer", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    calculated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_results", x => x.id);
                    table.CheckConstraint("calculation_results_engine_ck", "engine_major > 0 AND engine_minor >= 0");
                    table.CheckConstraint("calculation_results_sequence_ck", "sequence > 0");
                    table.CheckConstraint("calculation_results_type_name_ck", "char_length(order_type_name) BETWEEN 1 AND 80");
                    table.ForeignKey(
                        name: "calculation_results_actor_user_id_fkey",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "calculation_results_order_id_fkey",
                        column: x => x.order_id,
                        principalSchema: "work",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "calculation_results_order_type_id_fkey",
                        column: x => x.order_type_id,
                        principalSchema: "work",
                        principalTable: "order_types",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "calculation_results_template_version_id_fkey",
                        column: x => x.template_version_id,
                        principalSchema: "calculation",
                        principalTable: "template_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "result_inputs",
                schema: "calculation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    result_id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    value_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    value_text = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    provenance = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    catalog_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    catalog_field_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rate_version_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_result_inputs", x => x.id);
                    table.CheckConstraint("calculation_result_inputs_catalog_ck", "(provenance = 'catalog' AND catalog_item_id IS NOT NULL AND catalog_field_version_id IS NOT NULL AND rate_version_id IS NULL)\nOR (provenance = 'rate' AND rate_version_id IS NOT NULL AND catalog_item_id IS NULL AND catalog_field_version_id IS NULL)\nOR (provenance IN ('entered', 'default') AND catalog_item_id IS NULL AND catalog_field_version_id IS NULL AND rate_version_id IS NULL)");
                    table.CheckConstraint("calculation_result_inputs_field_ck", "char_length(field_id) BETWEEN 1 AND 64");
                    table.CheckConstraint("calculation_result_inputs_kind_ck", "value_kind IN ('number', 'boolean')");
                    table.CheckConstraint("calculation_result_inputs_provenance_ck", "provenance IN ('entered', 'default', 'catalog', 'rate')");
                    table.CheckConstraint("calculation_result_inputs_sort_ck", "sort_order >= 0");
                    table.CheckConstraint("calculation_result_inputs_value_ck", "char_length(value_text) BETWEEN 1 AND 80");
                    table.ForeignKey(
                        name: "calculation_result_inputs_catalog_field_version_id_fkey",
                        column: x => x.catalog_field_version_id,
                        principalSchema: "catalog",
                        principalTable: "field_definition_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "calculation_result_inputs_catalog_item_id_fkey",
                        column: x => x.catalog_item_id,
                        principalSchema: "catalog",
                        principalTable: "catalog_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "calculation_result_inputs_result_id_fkey",
                        column: x => x.result_id,
                        principalSchema: "calculation",
                        principalTable: "results",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "result_outputs",
                schema: "calculation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    result_id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    role = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    value_text = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    code = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    origin_field_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    missing_field_ids = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    provenance = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    released = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_result_outputs", x => x.id);
                    table.CheckConstraint("calculation_result_outputs_field_ck", "char_length(field_id) BETWEEN 1 AND 64");
                    table.CheckConstraint("calculation_result_outputs_message_ck", "message IS NULL OR char_length(message) BETWEEN 1 AND 500");
                    table.CheckConstraint("calculation_result_outputs_missing_ck", "missing_field_ids IS NULL OR char_length(missing_field_ids) BETWEEN 1 AND 4000");
                    table.CheckConstraint("calculation_result_outputs_sort_ck", "sort_order >= 0");
                    table.CheckConstraint("calculation_result_outputs_state_ck", "state IN ('value', 'missing', 'error')");
                    table.CheckConstraint("calculation_result_outputs_value_ck", "value_text IS NULL OR char_length(value_text) BETWEEN 1 AND 80");
                    table.ForeignKey(
                        name: "calculation_result_outputs_result_id_fkey",
                        column: x => x.result_id,
                        principalSchema: "calculation",
                        principalTable: "results",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "result_rates",
                schema: "calculation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    result_id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    quotation_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    internal_rate_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    version_sequence = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    price_basis = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    quoted_batch_quantity = table.Column<decimal>(type: "numeric", nullable: true),
                    quantity_from = table.Column<decimal>(type: "numeric", nullable: true),
                    quantity_to = table.Column<decimal>(type: "numeric", nullable: true),
                    tax_treatment = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    valid_from = table.Column<DateOnly>(type: "date", nullable: true),
                    valid_to = table.Column<DateOnly>(type: "date", nullable: true),
                    quantity_unit_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    cost_basis_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    supplier_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    supplier_active = table.Column<bool>(type: "boolean", nullable: true),
                    item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    item_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    rate_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    authorized_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    authorized_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reused_from_result_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_result_rates", x => x.id);
                    table.CheckConstraint("calculation_result_rates_amount_ck", "amount > 0 AND amount <= 999999999999.999999 AND scale(amount) <= 6");
                    table.CheckConstraint("calculation_result_rates_basis_ck", "char_length(price_basis) BETWEEN 1 AND 80");
                    table.CheckConstraint("calculation_result_rates_batch_ck", "quoted_batch_quantity IS NULL OR (quoted_batch_quantity >= 0.000001 AND quoted_batch_quantity <= 999999999999 AND scale(quoted_batch_quantity) <= 6)");
                    table.CheckConstraint("calculation_result_rates_currency_ck", "currency IN ('AMD', 'USD', 'EUR', 'RUB', 'GBP', 'CNY')");
                    table.CheckConstraint("calculation_result_rates_field_ck", "char_length(field_id) BETWEEN 1 AND 64");
                    table.CheckConstraint("calculation_result_rates_item_ck", "(item_id IS NULL AND item_name IS NULL) OR (item_id IS NOT NULL AND item_name IS NOT NULL AND char_length(item_name) BETWEEN 1 AND 200)");
                    table.CheckConstraint("calculation_result_rates_range_from_ck", "quantity_from IS NULL OR (quantity_from >= 0.000001 AND quantity_from <= 999999999999 AND scale(quantity_from) <= 6)");
                    table.CheckConstraint("calculation_result_rates_range_order_ck", "quantity_from IS NULL OR quantity_to IS NULL OR quantity_to >= quantity_from");
                    table.CheckConstraint("calculation_result_rates_range_to_ck", "quantity_to IS NULL OR (quantity_to >= 0.000001 AND quantity_to <= 999999999999 AND scale(quantity_to) <= 6)");
                    table.CheckConstraint("calculation_result_rates_sequence_ck", "version_sequence > 0");
                    table.CheckConstraint("calculation_result_rates_source_ck", "(source_kind = 'supplier_quotation' AND quotation_version_id IS NOT NULL AND internal_rate_version_id IS NULL AND supplier_id IS NOT NULL AND supplier_name IS NOT NULL AND char_length(supplier_name) BETWEEN 1 AND 200 AND supplier_active IS NOT NULL AND rate_name IS NULL)\nOR (source_kind = 'internal_rate' AND internal_rate_version_id IS NOT NULL AND quotation_version_id IS NULL AND supplier_id IS NULL AND supplier_name IS NULL AND supplier_active IS NULL AND item_id IS NULL AND item_name IS NULL AND rate_name IS NOT NULL AND char_length(rate_name) BETWEEN 1 AND 200)");
                    table.CheckConstraint("calculation_result_rates_tax_ck", "tax_treatment IS NULL OR tax_treatment IN ('included', 'excluded', 'unknown')");
                    table.CheckConstraint("calculation_result_rates_validity_ck", "valid_from IS NULL OR valid_to IS NULL OR valid_to >= valid_from");
                    table.ForeignKey(
                        name: "calculation_result_rates_authorized_by_user_id_fkey",
                        column: x => x.authorized_by_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "calculation_result_rates_internal_rate_version_id_fkey",
                        column: x => x.internal_rate_version_id,
                        principalSchema: "purchasing",
                        principalTable: "internal_rate_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "calculation_result_rates_item_id_fkey",
                        column: x => x.item_id,
                        principalSchema: "catalog",
                        principalTable: "catalog_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "calculation_result_rates_quotation_version_id_fkey",
                        column: x => x.quotation_version_id,
                        principalSchema: "purchasing",
                        principalTable: "supplier_quotation_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "calculation_result_rates_result_id_fkey",
                        column: x => x.result_id,
                        principalSchema: "calculation",
                        principalTable: "results",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "calculation_result_rates_reused_from_result_id_fkey",
                        column: x => x.reused_from_result_id,
                        principalSchema: "calculation",
                        principalTable: "results",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "calculation_result_rates_supplier_id_fkey",
                        column: x => x.supplier_id,
                        principalSchema: "partners",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "calculation_result_inputs_field_uq",
                schema: "calculation",
                table: "result_inputs",
                columns: new[] { "result_id", "field_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_result_inputs_catalog_field_version_id",
                schema: "calculation",
                table: "result_inputs",
                column: "catalog_field_version_id");

            migrationBuilder.CreateIndex(
                name: "IX_result_inputs_catalog_item_id",
                schema: "calculation",
                table: "result_inputs",
                column: "catalog_item_id");

            migrationBuilder.CreateIndex(
                name: "calculation_result_outputs_field_uq",
                schema: "calculation",
                table: "result_outputs",
                columns: new[] { "result_id", "field_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "calculation_result_rates_field_uq",
                schema: "calculation",
                table: "result_rates",
                columns: new[] { "result_id", "field_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_result_rates_authorized_by_user_id",
                schema: "calculation",
                table: "result_rates",
                column: "authorized_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_result_rates_internal_rate_version_id",
                schema: "calculation",
                table: "result_rates",
                column: "internal_rate_version_id");

            migrationBuilder.CreateIndex(
                name: "IX_result_rates_item_id",
                schema: "calculation",
                table: "result_rates",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "IX_result_rates_quotation_version_id",
                schema: "calculation",
                table: "result_rates",
                column: "quotation_version_id");

            migrationBuilder.CreateIndex(
                name: "IX_result_rates_reused_from_result_id",
                schema: "calculation",
                table: "result_rates",
                column: "reused_from_result_id");

            migrationBuilder.CreateIndex(
                name: "IX_result_rates_supplier_id",
                schema: "calculation",
                table: "result_rates",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "calculation_results_actor_key_uq",
                schema: "calculation",
                table: "results",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "calculation_results_order_sequence_uq",
                schema: "calculation",
                table: "results",
                columns: new[] { "order_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_results_order_type_id",
                schema: "calculation",
                table: "results",
                column: "order_type_id");

            migrationBuilder.CreateIndex(
                name: "IX_results_template_version_id",
                schema: "calculation",
                table: "results",
                column: "template_version_id");

            migrationBuilder.Sql(
                """
                CREATE FUNCTION calculation.reject_result_mutation()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'sealed calculation result';
                END;
                $$;

                CREATE TRIGGER calculation_results_seal
                BEFORE UPDATE OR DELETE ON calculation.results
                FOR EACH ROW
                EXECUTE FUNCTION calculation.reject_result_mutation();

                CREATE TRIGGER calculation_result_inputs_seal
                BEFORE UPDATE OR DELETE ON calculation.result_inputs
                FOR EACH ROW
                EXECUTE FUNCTION calculation.reject_result_mutation();

                CREATE TRIGGER calculation_result_rates_seal
                BEFORE UPDATE OR DELETE ON calculation.result_rates
                FOR EACH ROW
                EXECUTE FUNCTION calculation.reject_result_mutation();

                CREATE TRIGGER calculation_result_outputs_seal
                BEFORE UPDATE OR DELETE ON calculation.result_outputs
                FOR EACH ROW
                EXECUTE FUNCTION calculation.reject_result_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS calculation_result_outputs_seal ON calculation.result_outputs;
                DROP TRIGGER IF EXISTS calculation_result_rates_seal ON calculation.result_rates;
                DROP TRIGGER IF EXISTS calculation_result_inputs_seal ON calculation.result_inputs;
                DROP TRIGGER IF EXISTS calculation_results_seal ON calculation.results;
                DROP FUNCTION IF EXISTS calculation.reject_result_mutation();
                """);

            migrationBuilder.DropTable(
                name: "result_inputs",
                schema: "calculation");

            migrationBuilder.DropTable(
                name: "result_outputs",
                schema: "calculation");

            migrationBuilder.DropTable(
                name: "result_rates",
                schema: "calculation");

            migrationBuilder.DropTable(
                name: "results",
                schema: "calculation");
        }
    }
}
