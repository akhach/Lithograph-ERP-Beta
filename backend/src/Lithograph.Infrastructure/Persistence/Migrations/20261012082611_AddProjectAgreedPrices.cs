using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProjectAgreedPrices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "work_agreed_price_versions_order_sequence_uq",
                schema: "work",
                table: "agreed_price_versions");

            migrationBuilder.AlterColumn<Guid>(
                name: "order_id",
                schema: "work",
                table: "agreed_price_versions",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "project_id",
                schema: "work",
                table: "agreed_price_versions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "work_agreed_price_versions_order_sequence_uq",
                schema: "work",
                table: "agreed_price_versions",
                columns: new[] { "order_id", "sequence" },
                unique: true,
                filter: "order_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "work_agreed_price_versions_project_sequence_uq",
                schema: "work",
                table: "agreed_price_versions",
                columns: new[] { "project_id", "sequence" },
                unique: true,
                filter: "project_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "work_agreed_price_versions_owner_ck",
                schema: "work",
                table: "agreed_price_versions",
                sql: "(order_id IS NOT NULL AND project_id IS NULL) OR (order_id IS NULL AND project_id IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "work_agreed_price_versions_project_id_fkey",
                schema: "work",
                table: "agreed_price_versions",
                column: "project_id",
                principalSchema: "work",
                principalTable: "projects",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "work_agreed_price_versions_project_id_fkey",
                schema: "work",
                table: "agreed_price_versions");

            migrationBuilder.DropIndex(
                name: "work_agreed_price_versions_order_sequence_uq",
                schema: "work",
                table: "agreed_price_versions");

            migrationBuilder.DropIndex(
                name: "work_agreed_price_versions_project_sequence_uq",
                schema: "work",
                table: "agreed_price_versions");

            migrationBuilder.DropCheckConstraint(
                name: "work_agreed_price_versions_owner_ck",
                schema: "work",
                table: "agreed_price_versions");

            migrationBuilder.DropColumn(
                name: "project_id",
                schema: "work",
                table: "agreed_price_versions");

            migrationBuilder.AlterColumn<Guid>(
                name: "order_id",
                schema: "work",
                table: "agreed_price_versions",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "work_agreed_price_versions_order_sequence_uq",
                schema: "work",
                table: "agreed_price_versions",
                columns: new[] { "order_id", "sequence" },
                unique: true);
        }
    }
}
