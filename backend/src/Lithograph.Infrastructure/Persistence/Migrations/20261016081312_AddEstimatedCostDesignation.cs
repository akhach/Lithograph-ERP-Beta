using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEstimatedCostDesignation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "for_estimated_total",
                schema: "calculation",
                table: "template_elements",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "calculation_elements_estimated_total_uq",
                schema: "calculation",
                table: "template_elements",
                column: "version_id",
                unique: true,
                filter: "for_estimated_total");

            migrationBuilder.AddCheckConstraint(
                name: "calculation_elements_estimated_total_ck",
                schema: "calculation",
                table: "template_elements",
                sql: "for_estimated_total = false OR (role = 'calculated' AND kind = 'number')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "calculation_elements_estimated_total_uq",
                schema: "calculation",
                table: "template_elements");

            migrationBuilder.DropCheckConstraint(
                name: "calculation_elements_estimated_total_ck",
                schema: "calculation",
                table: "template_elements");

            migrationBuilder.DropColumn(
                name: "for_estimated_total",
                schema: "calculation",
                table: "template_elements");
        }
    }
}
