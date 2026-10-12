using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AllowFractionalSupplierQuantities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "purchasing_supplier_quotation_versions_batch_ck",
                schema: "purchasing",
                table: "supplier_quotation_versions");

            migrationBuilder.DropCheckConstraint(
                name: "purchasing_supplier_quotation_versions_range_from_ck",
                schema: "purchasing",
                table: "supplier_quotation_versions");

            migrationBuilder.DropCheckConstraint(
                name: "purchasing_supplier_quotation_versions_range_to_ck",
                schema: "purchasing",
                table: "supplier_quotation_versions");

            migrationBuilder.AddCheckConstraint(
                name: "purchasing_supplier_quotation_versions_batch_ck",
                schema: "purchasing",
                table: "supplier_quotation_versions",
                sql: "quoted_batch_quantity IS NULL OR (quoted_batch_quantity >= 0.000001 AND quoted_batch_quantity <= 999999999999 AND scale(quoted_batch_quantity) <= 6)");

            migrationBuilder.AddCheckConstraint(
                name: "purchasing_supplier_quotation_versions_range_from_ck",
                schema: "purchasing",
                table: "supplier_quotation_versions",
                sql: "quantity_from IS NULL OR (quantity_from >= 0.000001 AND quantity_from <= 999999999999 AND scale(quantity_from) <= 6)");

            migrationBuilder.AddCheckConstraint(
                name: "purchasing_supplier_quotation_versions_range_to_ck",
                schema: "purchasing",
                table: "supplier_quotation_versions",
                sql: "quantity_to IS NULL OR (quantity_to >= 0.000001 AND quantity_to <= 999999999999 AND scale(quantity_to) <= 6)");
        }

        /// <summary>
        /// Restores the whole-quantity checks. This fails if any stored quantity has a fractional part.
        /// </summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "purchasing_supplier_quotation_versions_batch_ck",
                schema: "purchasing",
                table: "supplier_quotation_versions");

            migrationBuilder.DropCheckConstraint(
                name: "purchasing_supplier_quotation_versions_range_from_ck",
                schema: "purchasing",
                table: "supplier_quotation_versions");

            migrationBuilder.DropCheckConstraint(
                name: "purchasing_supplier_quotation_versions_range_to_ck",
                schema: "purchasing",
                table: "supplier_quotation_versions");

            migrationBuilder.AddCheckConstraint(
                name: "purchasing_supplier_quotation_versions_batch_ck",
                schema: "purchasing",
                table: "supplier_quotation_versions",
                sql: "quoted_batch_quantity IS NULL OR (quoted_batch_quantity >= 1 AND quoted_batch_quantity <= 999999999999 AND scale(quoted_batch_quantity) = 0)");

            migrationBuilder.AddCheckConstraint(
                name: "purchasing_supplier_quotation_versions_range_from_ck",
                schema: "purchasing",
                table: "supplier_quotation_versions",
                sql: "quantity_from IS NULL OR (quantity_from >= 1 AND quantity_from <= 999999999999 AND scale(quantity_from) = 0)");

            migrationBuilder.AddCheckConstraint(
                name: "purchasing_supplier_quotation_versions_range_to_ck",
                schema: "purchasing",
                table: "supplier_quotation_versions",
                sql: "quantity_to IS NULL OR (quantity_to >= 1 AND quantity_to <= 999999999999 AND scale(quantity_to) = 0)");
        }
    }
}
