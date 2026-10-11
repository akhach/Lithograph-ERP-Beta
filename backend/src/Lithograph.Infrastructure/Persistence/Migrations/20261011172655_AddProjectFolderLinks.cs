using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProjectFolderLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "order_id",
                schema: "work",
                table: "folder_links",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "project_id",
                schema: "work",
                table: "folder_links",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "work_folder_links_project_idx",
                schema: "work",
                table: "folder_links",
                columns: new[] { "project_id", "sort_order" });

            migrationBuilder.AddCheckConstraint(
                name: "work_folder_links_owner_ck",
                schema: "work",
                table: "folder_links",
                sql: "(order_id IS NOT NULL AND project_id IS NULL) OR (order_id IS NULL AND project_id IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_folder_links_projects_project_id",
                schema: "work",
                table: "folder_links",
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
                name: "FK_folder_links_projects_project_id",
                schema: "work",
                table: "folder_links");

            migrationBuilder.DropIndex(
                name: "work_folder_links_project_idx",
                schema: "work",
                table: "folder_links");

            migrationBuilder.DropCheckConstraint(
                name: "work_folder_links_owner_ck",
                schema: "work",
                table: "folder_links");

            migrationBuilder.DropColumn(
                name: "project_id",
                schema: "work",
                table: "folder_links");

            migrationBuilder.AlterColumn<Guid>(
                name: "order_id",
                schema: "work",
                table: "folder_links",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
