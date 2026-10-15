using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCalculationPriceSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "work_agreed_price_versions_source_ck",
                schema: "work",
                table: "agreed_price_versions");

            migrationBuilder.AddColumn<Guid>(
                name: "calculation_result_id",
                schema: "work",
                table: "agreed_price_versions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "output_field_id",
                schema: "work",
                table: "agreed_price_versions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_agreed_price_versions_calculation_result_id",
                schema: "work",
                table: "agreed_price_versions",
                column: "calculation_result_id");

            migrationBuilder.AddCheckConstraint(
                name: "work_agreed_price_versions_source_ck",
                schema: "work",
                table: "agreed_price_versions",
                sql: "(source_kind = 'manual' AND calculation_result_id IS NULL AND output_field_id IS NULL) OR (source_kind = 'calculation' AND calculation_result_id IS NOT NULL AND output_field_id IS NOT NULL AND char_length(output_field_id) BETWEEN 1 AND 64)");

            migrationBuilder.AddForeignKey(
                name: "work_agreed_price_versions_calculation_result_id_fkey",
                schema: "work",
                table: "agreed_price_versions",
                column: "calculation_result_id",
                principalSchema: "calculation",
                principalTable: "results",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "work_agreed_price_versions_calculation_result_id_fkey",
                schema: "work",
                table: "agreed_price_versions");

            migrationBuilder.DropIndex(
                name: "IX_agreed_price_versions_calculation_result_id",
                schema: "work",
                table: "agreed_price_versions");

            migrationBuilder.DropCheckConstraint(
                name: "work_agreed_price_versions_source_ck",
                schema: "work",
                table: "agreed_price_versions");

            migrationBuilder.DropColumn(
                name: "calculation_result_id",
                schema: "work",
                table: "agreed_price_versions");

            migrationBuilder.DropColumn(
                name: "output_field_id",
                schema: "work",
                table: "agreed_price_versions");

            migrationBuilder.AddCheckConstraint(
                name: "work_agreed_price_versions_source_ck",
                schema: "work",
                table: "agreed_price_versions",
                sql: "source_kind = 'manual'");
        }
    }
}
