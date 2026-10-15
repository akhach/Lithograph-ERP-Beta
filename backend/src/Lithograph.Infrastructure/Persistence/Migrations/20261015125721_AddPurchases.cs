using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "finance_obligations_kind_ck",
                schema: "finance",
                table: "obligations");

            migrationBuilder.CreateTable(
                name: "purchases",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchased_on = table.Column<DateOnly>(type: "date", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    supplier_total = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    tax_state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    recoverable_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    actual_cost = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchases", x => x.id);
                    table.CheckConstraint("purchasing_purchases_actual_cost_ck", "actual_cost = trunc(actual_cost) AND actual_cost BETWEEN 0 AND supplier_total");
                    table.CheckConstraint("purchasing_purchases_currency_ck", "currency = 'AMD'");
                    table.CheckConstraint("purchasing_purchases_supplier_total_ck", "supplier_total = trunc(supplier_total) AND supplier_total BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("purchasing_purchases_tax_ck", "(tax_state = 'unconfirmed' AND recoverable_amount IS NULL AND actual_cost = supplier_total) OR (tax_state = 'confirmed' AND recoverable_amount IS NOT NULL AND recoverable_amount = trunc(recoverable_amount) AND recoverable_amount BETWEEN 0 AND supplier_total AND actual_cost = supplier_total - recoverable_amount)");
                    table.ForeignKey(
                        name: "purchasing_purchases_supplier_id_fkey",
                        column: x => x.supplier_id,
                        principalSchema: "partners",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_lines",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    specifications = table.Column<string>(type: "text", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric", nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric", nullable: false),
                    reference_amount = table.Column<decimal>(type: "numeric", nullable: false),
                    line_total = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    discrepancy_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_lines", x => x.id);
                    table.CheckConstraint("purchasing_purchase_lines_difference_ck", "(discrepancy_reason IS NULL AND line_total = reference_amount) OR (discrepancy_reason IS NOT NULL AND char_length(discrepancy_reason) BETWEEN 1 AND 500 AND line_total <> reference_amount)");
                    table.CheckConstraint("purchasing_purchase_lines_quantity_ck", "quantity >= 0.000001 AND quantity <= 999999999999 AND scale(quantity) <= 6");
                    table.CheckConstraint("purchasing_purchase_lines_reference_ck", "reference_amount > 0 AND scale(reference_amount) <= 12");
                    table.CheckConstraint("purchasing_purchase_lines_sort_ck", "sort_order > 0");
                    table.CheckConstraint("purchasing_purchase_lines_text_ck", "specifications IS NULL OR char_length(specifications) BETWEEN 1 AND 2000");
                    table.CheckConstraint("purchasing_purchase_lines_total_ck", "line_total = trunc(line_total) AND line_total BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("purchasing_purchase_lines_unit_price_ck", "unit_price > 0 AND unit_price <= 999999999999.999999 AND scale(unit_price) <= 6");
                    table.ForeignKey(
                        name: "purchasing_purchase_lines_purchase_id_fkey",
                        column: x => x.purchase_id,
                        principalSchema: "purchasing",
                        principalTable: "purchases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "finance_obligations_kind_ck",
                schema: "finance",
                table: "obligations",
                sql: "kind IN ('customer_receivable', 'supplier_payable')");

            migrationBuilder.CreateIndex(
                name: "purchasing_purchase_lines_order_uq",
                schema: "purchasing",
                table: "purchase_lines",
                columns: new[] { "purchase_id", "sort_order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchases_supplier_id",
                schema: "purchasing",
                table: "purchases",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "purchasing_purchases_actor_key_uq",
                schema: "purchasing",
                table: "purchases",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "purchase_lines",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "purchases",
                schema: "purchasing");

            migrationBuilder.DropCheckConstraint(
                name: "finance_obligations_kind_ck",
                schema: "finance",
                table: "obligations");

            migrationBuilder.AddCheckConstraint(
                name: "finance_obligations_kind_ck",
                schema: "finance",
                table: "obligations",
                sql: "kind = 'customer_receivable'");
        }
    }
}
