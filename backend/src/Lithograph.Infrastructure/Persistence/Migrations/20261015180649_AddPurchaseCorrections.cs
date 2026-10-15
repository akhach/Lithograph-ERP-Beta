using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchaseCorrections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "correction_id",
                schema: "finance",
                table: "obligation_adjustments",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "purchase_corrections",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    supplier_total = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    tax_state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    recoverable_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    actual_cost = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_corrections", x => x.id);
                    table.CheckConstraint("purchasing_purchase_corrections_actual_cost_ck", "actual_cost = trunc(actual_cost) AND actual_cost BETWEEN 0 AND supplier_total");
                    table.CheckConstraint("purchasing_purchase_corrections_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
                    table.CheckConstraint("purchasing_purchase_corrections_sequence_ck", "sequence > 0");
                    table.CheckConstraint("purchasing_purchase_corrections_supplier_total_ck", "supplier_total = trunc(supplier_total) AND supplier_total BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("purchasing_purchase_corrections_tax_ck", "(tax_state = 'unconfirmed' AND recoverable_amount IS NULL AND actual_cost = supplier_total) OR (tax_state = 'confirmed' AND recoverable_amount IS NOT NULL AND recoverable_amount = trunc(recoverable_amount) AND recoverable_amount BETWEEN 0 AND supplier_total AND actual_cost = supplier_total - recoverable_amount)");
                    table.ForeignKey(
                        name: "purchasing_purchase_corrections_actor_user_id_fkey",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "purchasing_purchase_corrections_purchase_id_fkey",
                        column: x => x.purchase_id,
                        principalSchema: "purchasing",
                        principalTable: "purchases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "finance_obligation_adjustments_correction_uq",
                schema: "finance",
                table: "obligation_adjustments",
                column: "correction_id",
                unique: true,
                filter: "correction_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "purchasing_purchase_corrections_actor_key_uq",
                schema: "purchasing",
                table: "purchase_corrections",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "purchasing_purchase_corrections_purchase_sequence_uq",
                schema: "purchasing",
                table: "purchase_corrections",
                columns: new[] { "purchase_id", "sequence" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "finance_obligation_adjustments_correction_id_fkey",
                schema: "finance",
                table: "obligation_adjustments",
                column: "correction_id",
                principalSchema: "purchasing",
                principalTable: "purchase_corrections",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(
                """
                CREATE FUNCTION purchasing.reject_posted_purchase_mutation()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'A posted purchase record cannot be changed.';
                END;
                $$;

                CREATE TRIGGER purchasing_purchases_seal
                BEFORE UPDATE OR DELETE ON purchasing.purchases
                FOR EACH ROW
                EXECUTE FUNCTION purchasing.reject_posted_purchase_mutation();

                CREATE TRIGGER purchasing_purchase_lines_seal
                BEFORE UPDATE OR DELETE ON purchasing.purchase_lines
                FOR EACH ROW
                EXECUTE FUNCTION purchasing.reject_posted_purchase_mutation();

                CREATE TRIGGER purchasing_purchase_corrections_seal
                BEFORE UPDATE OR DELETE ON purchasing.purchase_corrections
                FOR EACH ROW
                EXECUTE FUNCTION purchasing.reject_posted_purchase_mutation();

                CREATE FUNCTION finance.reject_obligation_adjustment_mutation()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'A posted payable adjustment cannot be changed.';
                END;
                $$;

                CREATE TRIGGER finance_obligation_adjustments_seal
                BEFORE UPDATE OR DELETE ON finance.obligation_adjustments
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_obligation_adjustment_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_obligation_adjustments_seal ON finance.obligation_adjustments;
                DROP FUNCTION IF EXISTS finance.reject_obligation_adjustment_mutation();
                DROP TRIGGER IF EXISTS purchasing_purchase_corrections_seal ON purchasing.purchase_corrections;
                DROP TRIGGER IF EXISTS purchasing_purchase_lines_seal ON purchasing.purchase_lines;
                DROP TRIGGER IF EXISTS purchasing_purchases_seal ON purchasing.purchases;
                DROP FUNCTION IF EXISTS purchasing.reject_posted_purchase_mutation();
                """);

            migrationBuilder.DropForeignKey(
                name: "finance_obligation_adjustments_correction_id_fkey",
                schema: "finance",
                table: "obligation_adjustments");

            migrationBuilder.DropTable(
                name: "purchase_corrections",
                schema: "purchasing");

            migrationBuilder.DropIndex(
                name: "finance_obligation_adjustments_correction_uq",
                schema: "finance",
                table: "obligation_adjustments");

            migrationBuilder.DropColumn(
                name: "correction_id",
                schema: "finance",
                table: "obligation_adjustments");
        }
    }
}
