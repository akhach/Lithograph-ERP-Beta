using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkChecklist : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "checklist_items",
                schema: "work",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    completed = table.Column<bool>(type: "boolean", nullable: false),
                    notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    folder_path = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    file_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_checklist_items", x => x.id);
                    table.CheckConstraint("work_checklist_items_file_name_ck", "file_name IS NULL OR (char_length(file_name) BETWEEN 1 AND 200 AND file_name !~ '[[:cntrl:]]' AND strpos(file_name, chr(92)) = 0 AND strpos(file_name, '/') = 0)");
                    table.CheckConstraint("work_checklist_items_notes_ck", "notes IS NULL OR char_length(notes) BETWEEN 1 AND 2000");
                    table.CheckConstraint("work_checklist_items_parent_ck", "parent_id IS NULL OR parent_id <> id");
                    table.CheckConstraint("work_checklist_items_path_ck", "folder_path IS NULL OR (char_length(folder_path) BETWEEN 1 AND 500 AND folder_path !~ '[[:cntrl:]]')");
                    table.CheckConstraint("work_checklist_items_sort_ck", "sort_order >= 0");
                    table.CheckConstraint("work_checklist_items_text_ck", "char_length(text) BETWEEN 1 AND 200 AND text !~ '[[:cntrl:]]'");
                    table.ForeignKey(
                        name: "FK_checklist_items_checklist_items_parent_id",
                        column: x => x.parent_id,
                        principalSchema: "work",
                        principalTable: "checklist_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_checklist_items_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "work",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "checklist_assignments",
                schema: "work",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    checklist_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_checklist_assignments", x => x.id);
                    table.ForeignKey(
                        name: "FK_checklist_assignments_checklist_items_checklist_item_id",
                        column: x => x.checklist_item_id,
                        principalSchema: "work",
                        principalTable: "checklist_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "checklist_assignments_employee_id_fkey",
                        column: x => x.employee_id,
                        principalSchema: "people",
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_checklist_assignments_employee_id",
                schema: "work",
                table: "checklist_assignments",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "work_checklist_assignments_item_employee_uq",
                schema: "work",
                table: "checklist_assignments",
                columns: new[] { "checklist_item_id", "employee_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_checklist_items_parent_id",
                schema: "work",
                table: "checklist_items",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "work_checklist_items_order_idx",
                schema: "work",
                table: "checklist_items",
                columns: new[] { "order_id", "parent_id", "sort_order" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "checklist_assignments",
                schema: "work");

            migrationBuilder.DropTable(
                name: "checklist_items",
                schema: "work");
        }
    }
}
