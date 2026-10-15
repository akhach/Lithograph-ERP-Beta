using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchaseSupplierPrices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "purchase_supplier_prices",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_supplier_prices", x => x.id);
                    table.CheckConstraint("purchasing_purchase_supplier_prices_version_ck", "version > 0");
                    table.ForeignKey(
                        name: "purchasing_purchase_supplier_prices_purchase_id_fkey",
                        column: x => x.purchase_id,
                        principalSchema: "purchasing",
                        principalTable: "purchases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "purchasing_purchase_supplier_prices_purchase_line_id_fkey",
                        column: x => x.purchase_line_id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "purchasing_purchase_supplier_prices_supplier_id_fkey",
                        column: x => x.supplier_id,
                        principalSchema: "partners",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_supplier_price_versions",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    price_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    source_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amount = table.Column<decimal>(type: "numeric", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    price_basis = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    quantity_unit = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    quoted_batch_quantity = table.Column<decimal>(type: "numeric", nullable: true),
                    quantity_from = table.Column<decimal>(type: "numeric", nullable: true),
                    quantity_to = table.Column<decimal>(type: "numeric", nullable: true),
                    tax_treatment = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    source_line_sort_order = table.Column<int>(type: "integer", nullable: false),
                    source_quantity = table.Column<decimal>(type: "numeric", nullable: false),
                    source_quantity_unit = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    source_price_basis = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    source_unit_price = table.Column<decimal>(type: "numeric", nullable: false),
                    source_line_total = table.Column<decimal>(type: "numeric", nullable: false),
                    source_specifications = table.Column<string>(type: "text", nullable: true),
                    purchased_on = table.Column<DateOnly>(type: "date", nullable: false),
                    purchase_had_correction = table.Column<bool>(type: "boolean", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_supplier_price_versions", x => x.id);
                    table.CheckConstraint("purchasing_purchase_supplier_price_versions_amount_ck", "amount > 0 AND amount <= 999999999999.999999 AND scale(amount) <= 6");
                    table.CheckConstraint("purchasing_purchase_supplier_price_versions_basis_ck", "char_length(price_basis) BETWEEN 1 AND 80");
                    table.CheckConstraint("purchasing_purchase_supplier_price_versions_batch_ck", "quoted_batch_quantity IS NULL OR (quoted_batch_quantity >= 0.000001 AND quoted_batch_quantity <= 999999999999 AND scale(quoted_batch_quantity) <= 6)");
                    table.CheckConstraint("purchasing_purchase_supplier_price_versions_currency_ck", "currency = 'AMD'");
                    table.CheckConstraint("purchasing_purchase_supplier_price_versions_range_from_ck", "quantity_from IS NULL OR (quantity_from >= 0.000001 AND quantity_from <= 999999999999 AND scale(quantity_from) <= 6)");
                    table.CheckConstraint("purchasing_purchase_supplier_price_versions_range_order_ck", "quantity_from IS NULL OR quantity_to IS NULL OR quantity_to >= quantity_from");
                    table.CheckConstraint("purchasing_purchase_supplier_price_versions_range_to_ck", "quantity_to IS NULL OR (quantity_to >= 0.000001 AND quantity_to <= 999999999999 AND scale(quantity_to) <= 6)");
                    table.CheckConstraint("purchasing_purchase_supplier_price_versions_sequence_ck", "sequence > 0");
                    table.CheckConstraint("purchasing_purchase_supplier_price_versions_sort_ck", "source_line_sort_order > 0");
                    table.CheckConstraint("purchasing_purchase_supplier_price_versions_source_ck", "source_kind = 'purchase'");
                    table.CheckConstraint("purchasing_purchase_supplier_price_versions_source_price_ck", "source_unit_price > 0 AND source_unit_price <= 999999999999.999999 AND scale(source_unit_price) <= 6");
                    table.CheckConstraint("purchasing_purchase_supplier_price_versions_source_quantity_ck", "source_quantity >= 0.000001 AND source_quantity <= 999999999999 AND scale(source_quantity) <= 6");
                    table.CheckConstraint("purchasing_purchase_supplier_price_versions_source_text_ck", "(source_quantity_unit IS NULL OR char_length(source_quantity_unit) BETWEEN 1 AND 80) AND (source_price_basis IS NULL OR char_length(source_price_basis) BETWEEN 1 AND 80) AND (source_specifications IS NULL OR char_length(source_specifications) BETWEEN 1 AND 2000)");
                    table.CheckConstraint("purchasing_purchase_supplier_price_versions_source_total_ck", "source_line_total = trunc(source_line_total) AND source_line_total BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("purchasing_purchase_supplier_price_versions_tax_ck", "tax_treatment IN ('included', 'excluded', 'unknown')");
                    table.CheckConstraint("purchasing_purchase_supplier_price_versions_unit_ck", "char_length(quantity_unit) BETWEEN 1 AND 80");
                    table.ForeignKey(
                        name: "purchasing_purchase_supplier_price_versions_actor_user_id_fkey",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "purchasing_purchase_supplier_price_versions_price_id_fkey",
                        column: x => x.price_id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_supplier_prices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "purchasing_purchase_supplier_price_versions_actor_key_uq",
                schema: "purchasing",
                table: "purchase_supplier_price_versions",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "purchasing_purchase_supplier_price_versions_sequence_uq",
                schema: "purchasing",
                table: "purchase_supplier_price_versions",
                columns: new[] { "price_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_supplier_prices_purchase_id",
                schema: "purchasing",
                table: "purchase_supplier_prices",
                column: "purchase_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_supplier_prices_supplier_id",
                schema: "purchasing",
                table: "purchase_supplier_prices",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "purchasing_purchase_supplier_prices_line_uq",
                schema: "purchasing",
                table: "purchase_supplier_prices",
                column: "purchase_line_id",
                unique: true);

            migrationBuilder.Sql(
                """
                CREATE FUNCTION purchasing.reject_purchase_supplier_price_version_mutation()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'A recorded supplier-price version cannot be changed.';
                END;
                $$;

                CREATE TRIGGER purchasing_purchase_supplier_price_versions_seal
                BEFORE UPDATE OR DELETE ON purchasing.purchase_supplier_price_versions
                FOR EACH ROW
                EXECUTE FUNCTION purchasing.reject_purchase_supplier_price_version_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS purchasing_purchase_supplier_price_versions_seal ON purchasing.purchase_supplier_price_versions;
                DROP FUNCTION IF EXISTS purchasing.reject_purchase_supplier_price_version_mutation();
                """);

            migrationBuilder.DropTable(
                name: "purchase_supplier_price_versions",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "purchase_supplier_prices",
                schema: "purchasing");
        }
    }
}
