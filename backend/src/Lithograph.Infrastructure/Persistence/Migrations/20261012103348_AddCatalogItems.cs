using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCatalogItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "item_id",
                schema: "catalog",
                table: "field_values",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "catalog_items",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_items", x => x.id);
                    table.CheckConstraint("catalog_items_name_ck", "char_length(name) BETWEEN 1 AND 200");
                    table.CheckConstraint("catalog_items_version_ck", "version > 0");
                    table.ForeignKey(
                        name: "catalog_items_category_id_fkey",
                        column: x => x.category_id,
                        principalSchema: "catalog",
                        principalTable: "parameter_categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "catalog_field_values_item_ix",
                schema: "catalog",
                table: "field_values",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "catalog_field_values_item_version_uq",
                schema: "catalog",
                table: "field_values",
                columns: new[] { "item_id", "version_id" },
                unique: true,
                filter: "item_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "catalog_items_category_name_ix",
                schema: "catalog",
                table: "catalog_items",
                columns: new[] { "category_id", "name", "id" });

            migrationBuilder.AddForeignKey(
                name: "catalog_field_values_item_id_fkey",
                schema: "catalog",
                table: "field_values",
                column: "item_id",
                principalSchema: "catalog",
                principalTable: "catalog_items",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "catalog_field_values_item_id_fkey",
                schema: "catalog",
                table: "field_values");

            migrationBuilder.DropTable(
                name: "catalog_items",
                schema: "catalog");

            migrationBuilder.DropIndex(
                name: "catalog_field_values_item_ix",
                schema: "catalog",
                table: "field_values");

            migrationBuilder.DropIndex(
                name: "catalog_field_values_item_version_uq",
                schema: "catalog",
                table: "field_values");

            migrationBuilder.DropColumn(
                name: "item_id",
                schema: "catalog",
                table: "field_values");
        }
    }
}
