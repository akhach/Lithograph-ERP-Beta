using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchasePriceCalculatorSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "calculation_elements_rate_ck",
                schema: "calculation",
                table: "template_elements");

            migrationBuilder.DropCheckConstraint(
                name: "calculation_result_rates_source_ck",
                schema: "calculation",
                table: "result_rates");

            migrationBuilder.AddColumn<Guid>(
                name: "purchase_price_version_id",
                schema: "calculation",
                table: "result_rates",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "calculation_elements_rate_ck",
                schema: "calculation",
                table: "template_elements",
                sql: "(rate_source_kind IS NULL AND rate_basis IS NULL) OR (rate_source_kind IN ('supplier_quotation', 'internal_rate', 'purchase') AND rate_basis IN ('unit', 'batch'))");

            migrationBuilder.CreateIndex(
                name: "IX_result_rates_purchase_price_version_id",
                schema: "calculation",
                table: "result_rates",
                column: "purchase_price_version_id");

            migrationBuilder.AddCheckConstraint(
                name: "calculation_result_rates_source_ck",
                schema: "calculation",
                table: "result_rates",
                sql: "(source_kind = 'supplier_quotation' AND quotation_version_id IS NOT NULL AND internal_rate_version_id IS NULL AND purchase_price_version_id IS NULL AND supplier_id IS NOT NULL AND supplier_name IS NOT NULL AND char_length(supplier_name) BETWEEN 1 AND 200 AND supplier_active IS NOT NULL AND rate_name IS NULL)\nOR (source_kind = 'internal_rate' AND internal_rate_version_id IS NOT NULL AND quotation_version_id IS NULL AND purchase_price_version_id IS NULL AND supplier_id IS NULL AND supplier_name IS NULL AND supplier_active IS NULL AND item_id IS NULL AND item_name IS NULL AND rate_name IS NOT NULL AND char_length(rate_name) BETWEEN 1 AND 200)\nOR (source_kind = 'purchase' AND purchase_price_version_id IS NOT NULL AND quotation_version_id IS NULL AND internal_rate_version_id IS NULL AND supplier_id IS NOT NULL AND supplier_name IS NOT NULL AND char_length(supplier_name) BETWEEN 1 AND 200 AND supplier_active IS NOT NULL AND rate_name IS NULL AND item_id IS NULL AND item_name IS NULL)");

            migrationBuilder.AddForeignKey(
                name: "calculation_result_rates_purchase_price_version_id_fkey",
                schema: "calculation",
                table: "result_rates",
                column: "purchase_price_version_id",
                principalSchema: "purchasing",
                principalTable: "purchase_supplier_price_versions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "calculation_result_rates_purchase_price_version_id_fkey",
                schema: "calculation",
                table: "result_rates");

            migrationBuilder.DropCheckConstraint(
                name: "calculation_elements_rate_ck",
                schema: "calculation",
                table: "template_elements");

            migrationBuilder.DropIndex(
                name: "IX_result_rates_purchase_price_version_id",
                schema: "calculation",
                table: "result_rates");

            migrationBuilder.DropCheckConstraint(
                name: "calculation_result_rates_source_ck",
                schema: "calculation",
                table: "result_rates");

            migrationBuilder.DropColumn(
                name: "purchase_price_version_id",
                schema: "calculation",
                table: "result_rates");

            migrationBuilder.AddCheckConstraint(
                name: "calculation_elements_rate_ck",
                schema: "calculation",
                table: "template_elements",
                sql: "(rate_source_kind IS NULL AND rate_basis IS NULL) OR (rate_source_kind IN ('supplier_quotation', 'internal_rate') AND rate_basis IN ('unit', 'batch'))");

            migrationBuilder.AddCheckConstraint(
                name: "calculation_result_rates_source_ck",
                schema: "calculation",
                table: "result_rates",
                sql: "(source_kind = 'supplier_quotation' AND quotation_version_id IS NOT NULL AND internal_rate_version_id IS NULL AND supplier_id IS NOT NULL AND supplier_name IS NOT NULL AND char_length(supplier_name) BETWEEN 1 AND 200 AND supplier_active IS NOT NULL AND rate_name IS NULL)\nOR (source_kind = 'internal_rate' AND internal_rate_version_id IS NOT NULL AND quotation_version_id IS NULL AND supplier_id IS NULL AND supplier_name IS NULL AND supplier_active IS NULL AND item_id IS NULL AND item_name IS NULL AND rate_name IS NOT NULL AND char_length(rate_name) BETWEEN 1 AND 200)");
        }
    }
}
