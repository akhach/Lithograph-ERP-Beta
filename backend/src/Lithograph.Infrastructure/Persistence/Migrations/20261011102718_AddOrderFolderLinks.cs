using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderFolderLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "folder_links",
                schema: "work",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    label = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    folder_path = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    file_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_folder_links", x => x.id);
                    table.CheckConstraint("work_folder_links_file_name_ck", "file_name IS NULL OR (char_length(file_name) BETWEEN 1 AND 200 AND file_name !~ '[[:cntrl:]]' AND strpos(file_name, chr(92)) = 0 AND strpos(file_name, '/') = 0)");
                    table.CheckConstraint("work_folder_links_label_ck", "char_length(label) BETWEEN 1 AND 80 AND label !~ '[[:cntrl:]]'");
                    table.CheckConstraint("work_folder_links_path_ck", "char_length(folder_path) BETWEEN 1 AND 500 AND folder_path !~ '[[:cntrl:]]'");
                    table.CheckConstraint("work_folder_links_sort_ck", "sort_order >= 0");
                    table.ForeignKey(
                        name: "FK_folder_links_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "work",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "work_folder_links_order_idx",
                schema: "work",
                table: "folder_links",
                columns: new[] { "order_id", "sort_order" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "folder_links",
                schema: "work");
        }
    }
}
