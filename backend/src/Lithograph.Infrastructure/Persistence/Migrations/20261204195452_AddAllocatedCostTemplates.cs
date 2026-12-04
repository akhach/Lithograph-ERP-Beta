using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAllocatedCostTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "reporting");

            migrationBuilder.CreateTable(
                name: "allocated_cost_templates",
                schema: "reporting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    draft = table.Column<string>(type: "jsonb", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    published_version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_allocated_cost_templates", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "allocated_cost_shares",
                schema: "reporting",
                columns: table => new
                {
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_allocated_cost_shares", x => new { x.template_id, x.user_id });
                    table.ForeignKey(
                        name: "FK_allocated_cost_shares_allocated_cost_templates_template_id",
                        column: x => x.template_id,
                        principalSchema: "reporting",
                        principalTable: "allocated_cost_templates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_allocated_cost_shares_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "allocated_cost_versions",
                schema: "reporting",
                columns: table => new
                {
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    definition = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_allocated_cost_versions", x => new { x.template_id, x.version });
                    table.ForeignKey(
                        name: "FK_allocated_cost_versions_allocated_cost_templates_template_id",
                        column: x => x.template_id,
                        principalSchema: "reporting",
                        principalTable: "allocated_cost_templates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_allocated_cost_shares_user_id",
                schema: "reporting",
                table: "allocated_cost_shares",
                column: "user_id");

            migrationBuilder.Sql("""
                CREATE FUNCTION reporting.reject_version_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Published allocated cost definitions are immutable';
                END $$;
                CREATE TRIGGER immutable_version BEFORE UPDATE OR DELETE ON reporting.allocated_cost_versions
                    FOR EACH ROW EXECUTE FUNCTION reporting.reject_version_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "allocated_cost_shares",
                schema: "reporting");

            migrationBuilder.DropTable(
                name: "allocated_cost_versions",
                schema: "reporting");

            migrationBuilder.DropTable(
                name: "allocated_cost_templates",
                schema: "reporting");

            migrationBuilder.Sql("DROP FUNCTION reporting.reject_version_change()");
        }
    }
}
