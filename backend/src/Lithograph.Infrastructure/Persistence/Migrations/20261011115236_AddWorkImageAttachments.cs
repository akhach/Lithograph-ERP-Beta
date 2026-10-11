using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkImageAttachments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "image_attachments",
                schema: "work",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_image_attachments", x => x.id);
                    table.CheckConstraint("work_image_attachments_owner_ck", "(order_id IS NOT NULL AND project_id IS NULL) OR (order_id IS NULL AND project_id IS NOT NULL)");
                    table.CheckConstraint("work_image_attachments_sort_ck", "sort_order >= 0");
                    table.ForeignKey(
                        name: "FK_image_attachments_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "work",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_image_attachments_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "work",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "image_attachments_file_id_fkey",
                        column: x => x.file_id,
                        principalSchema: "files",
                        principalTable: "stored_files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "work_image_attachments_file_uq",
                schema: "work",
                table: "image_attachments",
                column: "file_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "work_image_attachments_order_idx",
                schema: "work",
                table: "image_attachments",
                columns: new[] { "order_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "work_image_attachments_project_idx",
                schema: "work",
                table: "image_attachments",
                columns: new[] { "project_id", "sort_order" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "image_attachments",
                schema: "work");
        }
    }
}
