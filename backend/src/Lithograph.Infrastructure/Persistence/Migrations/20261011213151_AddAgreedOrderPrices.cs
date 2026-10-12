using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAgreedOrderPrices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "work_activity_action_ck",
                schema: "work",
                table: "activity");

            migrationBuilder.EnsureSchema(
                name: "finance");

            migrationBuilder.CreateTable(
                name: "agreed_price_versions",
                schema: "work",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    tax_treatment = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    source_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    agreed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_agreed_price_versions", x => x.id);
                    table.CheckConstraint("work_agreed_price_versions_amount_ck", "amount >= 1 AND amount <= 999999999999 AND amount = trunc(amount)");
                    table.CheckConstraint("work_agreed_price_versions_currency_ck", "currency = 'AMD'");
                    table.CheckConstraint("work_agreed_price_versions_reason_ck", "(sequence = 1 AND (reason IS NULL OR char_length(reason) BETWEEN 1 AND 500)) OR (sequence > 1 AND char_length(reason) BETWEEN 1 AND 500)");
                    table.CheckConstraint("work_agreed_price_versions_sequence_ck", "sequence > 0");
                    table.CheckConstraint("work_agreed_price_versions_source_ck", "source_kind = 'manual'");
                    table.CheckConstraint("work_agreed_price_versions_tax_ck", "tax_treatment IN ('includes_tax', 'no_tax', 'not_recorded')");
                    table.ForeignKey(
                        name: "work_agreed_price_versions_actor_user_id_fkey",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "work_agreed_price_versions_order_id_fkey",
                        column: x => x.order_id,
                        principalSchema: "work",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "obligations",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    cancellation_treatment = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    cancellation_marked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_obligations", x => x.id);
                    table.CheckConstraint("finance_obligations_cancellation_ck", "(cancellation_treatment = 'none' AND cancellation_marked_at IS NULL) OR (cancellation_treatment = 'pending' AND cancellation_marked_at IS NOT NULL)");
                    table.CheckConstraint("finance_obligations_currency_ck", "currency = 'AMD'");
                    table.CheckConstraint("finance_obligations_kind_ck", "kind = 'customer_receivable'");
                });

            migrationBuilder.CreateTable(
                name: "obligation_adjustments",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    obligation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    delta = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    price_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    adjusted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_obligation_adjustments", x => x.id);
                    table.CheckConstraint("finance_obligation_adjustments_delta_ck", "delta <> 0 AND delta = trunc(delta) AND delta BETWEEN -999999999999 AND 999999999999");
                    table.CheckConstraint("finance_obligation_adjustments_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
                    table.ForeignKey(
                        name: "finance_obligation_adjustments_actor_user_id_fkey",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_obligation_adjustments_obligation_id_fkey",
                        column: x => x.obligation_id,
                        principalSchema: "finance",
                        principalTable: "obligations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_obligation_adjustments_price_version_id_fkey",
                        column: x => x.price_version_id,
                        principalSchema: "work",
                        principalTable: "agreed_price_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "work_activity_action_ck",
                schema: "work",
                table: "activity",
                sql: "action IN ('created', 'updated', 'finished', 'reopened', 'cancelled', 'price_approved')");

            migrationBuilder.CreateIndex(
                name: "work_agreed_price_versions_actor_key_uq",
                schema: "work",
                table: "agreed_price_versions",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "work_agreed_price_versions_order_sequence_uq",
                schema: "work",
                table: "agreed_price_versions",
                columns: new[] { "order_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_obligation_adjustments_actor_key_uq",
                schema: "finance",
                table: "obligation_adjustments",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_obligation_adjustments_price_version_uq",
                schema: "finance",
                table: "obligation_adjustments",
                column: "price_version_id",
                unique: true,
                filter: "price_version_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_obligation_adjustments_obligation_id",
                schema: "finance",
                table: "obligation_adjustments",
                column: "obligation_id");

            migrationBuilder.CreateIndex(
                name: "finance_obligations_kind_owner_uq",
                schema: "finance",
                table: "obligations",
                columns: new[] { "kind", "owner_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "obligation_adjustments",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "obligations",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "agreed_price_versions",
                schema: "work");

            migrationBuilder.DropCheckConstraint(
                name: "work_activity_action_ck",
                schema: "work",
                table: "activity");

            migrationBuilder.AddCheckConstraint(
                name: "work_activity_action_ck",
                schema: "work",
                table: "activity",
                sql: "action IN ('created', 'updated', 'finished', 'reopened', 'cancelled')");
        }
    }
}
