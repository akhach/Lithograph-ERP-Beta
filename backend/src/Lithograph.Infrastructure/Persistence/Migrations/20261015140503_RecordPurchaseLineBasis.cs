using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RecordPurchaseLineBasis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "purchasing_purchase_lines_difference_ck",
                schema: "purchasing",
                table: "purchase_lines");

            migrationBuilder.DropCheckConstraint(
                name: "purchasing_purchase_lines_reference_ck",
                schema: "purchasing",
                table: "purchase_lines");

            migrationBuilder.Sql(
                """
                ALTER TABLE purchasing.purchase_lines
                    ALTER COLUMN reference_amount TYPE text
                    USING reference_amount::text;
                """);

            migrationBuilder.AddColumn<string>(
                name: "price_basis",
                schema: "purchasing",
                table: "purchase_lines",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "quantity_unit",
                schema: "purchasing",
                table: "purchase_lines",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "purchasing_purchase_lines_basis_ck",
                schema: "purchasing",
                table: "purchase_lines",
                sql: "(quantity_unit IS NULL AND price_basis IS NULL) OR (char_length(quantity_unit) BETWEEN 1 AND 80 AND char_length(price_basis) BETWEEN 1 AND 80)");

            migrationBuilder.AddCheckConstraint(
                name: "purchasing_purchase_lines_difference_ck",
                schema: "purchasing",
                table: "purchase_lines",
                sql: "(discrepancy_reason IS NULL AND line_total = reference_amount::numeric) OR (discrepancy_reason IS NOT NULL AND char_length(discrepancy_reason) BETWEEN 1 AND 500 AND line_total <> reference_amount::numeric)");

            migrationBuilder.AddCheckConstraint(
                name: "purchasing_purchase_lines_reference_ck",
                schema: "purchasing",
                table: "purchase_lines",
                sql: "reference_amount ~ '^(0|[1-9][0-9]*)(\\.[0-9]{1,12})?$' AND reference_amount::numeric > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "purchasing_purchase_lines_basis_ck",
                schema: "purchasing",
                table: "purchase_lines");

            migrationBuilder.DropCheckConstraint(
                name: "purchasing_purchase_lines_difference_ck",
                schema: "purchasing",
                table: "purchase_lines");

            migrationBuilder.DropCheckConstraint(
                name: "purchasing_purchase_lines_reference_ck",
                schema: "purchasing",
                table: "purchase_lines");

            migrationBuilder.DropColumn(
                name: "price_basis",
                schema: "purchasing",
                table: "purchase_lines");

            migrationBuilder.DropColumn(
                name: "quantity_unit",
                schema: "purchasing",
                table: "purchase_lines");

            migrationBuilder.Sql(
                """
                ALTER TABLE purchasing.purchase_lines
                    ALTER COLUMN reference_amount TYPE numeric
                    USING reference_amount::numeric;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "purchasing_purchase_lines_difference_ck",
                schema: "purchasing",
                table: "purchase_lines",
                sql: "(discrepancy_reason IS NULL AND line_total = reference_amount) OR (discrepancy_reason IS NOT NULL AND char_length(discrepancy_reason) BETWEEN 1 AND 500 AND line_total <> reference_amount)");

            migrationBuilder.AddCheckConstraint(
                name: "purchasing_purchase_lines_reference_ck",
                schema: "purchasing",
                table: "purchase_lines",
                sql: "reference_amount > 0 AND scale(reference_amount) <= 12");
        }
    }
}
