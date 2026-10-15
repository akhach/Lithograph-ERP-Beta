using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchaseCostAllocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cost_allocation_revisions",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cost_allocation_revisions", x => x.id);
                    table.CheckConstraint("purchasing_cost_allocation_revisions_sequence_ck", "sequence > 0");
                    table.ForeignKey(
                        name: "purchasing_cost_allocation_revisions_actor_user_id_fkey",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "purchasing_cost_allocation_revisions_purchase_id_fkey",
                        column: x => x.purchase_id,
                        principalSchema: "purchasing",
                        principalTable: "purchases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cost_allocations",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cost_allocations", x => x.id);
                    table.CheckConstraint("purchasing_cost_allocations_target_ck", "(target_kind = 'order' AND order_id IS NOT NULL AND project_id IS NULL) OR (target_kind = 'project' AND project_id IS NOT NULL AND order_id IS NULL) OR (target_kind = 'overhead' AND order_id IS NULL AND project_id IS NULL)");
                    table.ForeignKey(
                        name: "purchasing_cost_allocations_order_id_fkey",
                        column: x => x.order_id,
                        principalSchema: "work",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "purchasing_cost_allocations_project_id_fkey",
                        column: x => x.project_id,
                        principalSchema: "work",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "purchasing_cost_allocations_purchase_id_fkey",
                        column: x => x.purchase_id,
                        principalSchema: "purchasing",
                        principalTable: "purchases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cost_allocation_versions",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    allocation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    removed = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cost_allocation_versions", x => x.id);
                    table.CheckConstraint("purchasing_cost_allocation_versions_amount_ck", "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
                    table.ForeignKey(
                        name: "purchasing_cost_allocation_versions_allocation_id_fkey",
                        column: x => x.allocation_id,
                        principalSchema: "purchasing",
                        principalTable: "cost_allocations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "purchasing_cost_allocation_versions_purchase_line_id_fkey",
                        column: x => x.purchase_line_id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "purchasing_cost_allocation_versions_revision_id_fkey",
                        column: x => x.revision_id,
                        principalSchema: "purchasing",
                        principalTable: "cost_allocation_revisions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "purchasing_cost_allocation_revisions_actor_key_uq",
                schema: "purchasing",
                table: "cost_allocation_revisions",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "purchasing_cost_allocation_revisions_sequence_uq",
                schema: "purchasing",
                table: "cost_allocation_revisions",
                columns: new[] { "purchase_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cost_allocation_versions_purchase_line_id",
                schema: "purchasing",
                table: "cost_allocation_versions",
                column: "purchase_line_id");

            migrationBuilder.CreateIndex(
                name: "IX_cost_allocation_versions_revision_id",
                schema: "purchasing",
                table: "cost_allocation_versions",
                column: "revision_id");

            migrationBuilder.CreateIndex(
                name: "purchasing_cost_allocation_versions_revision_uq",
                schema: "purchasing",
                table: "cost_allocation_versions",
                columns: new[] { "allocation_id", "revision_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "purchasing_cost_allocations_order_id_idx",
                schema: "purchasing",
                table: "cost_allocations",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "purchasing_cost_allocations_project_id_idx",
                schema: "purchasing",
                table: "cost_allocations",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "purchasing_cost_allocations_purchase_id_idx",
                schema: "purchasing",
                table: "cost_allocations",
                column: "purchase_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cost_allocation_versions",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "cost_allocations",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "cost_allocation_revisions",
                schema: "purchasing");
        }
    }
}
