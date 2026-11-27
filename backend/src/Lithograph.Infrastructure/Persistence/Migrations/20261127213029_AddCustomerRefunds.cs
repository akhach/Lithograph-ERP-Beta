using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerRefunds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements");

            migrationBuilder.AddColumn<Guid>(
                name: "customer_refund_id",
                schema: "finance",
                table: "movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "customer_refunds",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    business_on = table.Column<DateOnly>(type: "date", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_refunds", x => x.id);
                    table.CheckConstraint("finance_customer_refunds_amount_ck", "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("finance_customer_refunds_currency_ck", "currency = 'AMD'");
                    table.ForeignKey(
                        name: "finance_customer_refunds_account_id_fkey",
                        column: x => x.account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_customer_refunds_decision_id_fkey",
                        column: x => x.decision_id,
                        principalSchema: "finance",
                        principalTable: "cancellation_decisions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "finance_movements_customer_refund_uq",
                schema: "finance",
                table: "movements",
                column: "customer_refund_id",
                unique: true,
                filter: "customer_refund_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements",
                sql: "(transfer_id IS NOT NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'internal_transfer' AND leg_role IS NULL)\nOR (correction_id IS NOT NULL AND transfer_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'transfer_correction' AND leg_role IN ('offset_source', 'offset_destination', 'replacement_source', 'replacement_destination'))\nOR (receipt_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'customer_receipt' AND leg_role IS NULL AND direction = 'in')\nOR (receipt_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'receipt_correction' AND leg_role = 'offset' AND direction = 'out')\nOR (supplier_payment_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'supplier_payment' AND leg_role IS NULL AND direction = 'out')\nOR (supplier_payment_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'supplier_payment_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\nOR (supplier_advance_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'supplier_advance' AND leg_role IS NULL AND direction = 'out')\nOR (supplier_advance_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'supplier_advance_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\nOR (supplier_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'supplier_refund' AND leg_role IS NULL AND direction = 'in')\nOR (supplier_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND customer_refund_id IS NULL AND purpose = 'supplier_refund_correction' AND ((leg_role = 'offset' AND direction = 'out') OR (leg_role = 'replacement' AND direction = 'in')))\nOR (customer_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND purpose = 'customer_refund' AND leg_role IS NULL AND direction = 'out')");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements",
                sql: "purpose IN ('internal_transfer', 'transfer_correction', 'customer_receipt', 'receipt_correction', 'supplier_payment', 'supplier_payment_correction', 'supplier_advance', 'supplier_advance_correction', 'supplier_refund', 'supplier_refund_correction', 'customer_refund')");

            migrationBuilder.CreateIndex(
                name: "finance_customer_refunds_actor_key_uq",
                schema: "finance",
                table: "customer_refunds",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_customer_refunds_decision_idx",
                schema: "finance",
                table: "customer_refunds",
                column: "decision_id");

            migrationBuilder.CreateIndex(
                name: "IX_customer_refunds_account_id",
                schema: "finance",
                table: "customer_refunds",
                column: "account_id");

            migrationBuilder.AddForeignKey(
                name: "finance_movements_customer_refund_id_fkey",
                schema: "finance",
                table: "movements",
                column: "customer_refund_id",
                principalSchema: "finance",
                principalTable: "customer_refunds",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(
                """
                CREATE FUNCTION finance.reject_customer_refund_change()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'A customer refund cannot be changed.' USING ERRCODE = '23514';
                END;
                $$;

                CREATE TRIGGER finance_customer_refunds_seal
                BEFORE UPDATE OR DELETE ON finance.customer_refunds
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_customer_refund_change();

                CREATE FUNCTION finance.reject_customer_refund_mismatch()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_id uuid;
                    v_count integer;
                BEGIN
                    IF TG_TABLE_NAME = 'movements' THEN
                        v_id := NEW.customer_refund_id;
                    ELSE
                        v_id := NEW.id;
                    END IF;

                    SELECT COUNT(*) INTO v_count
                    FROM finance.movements AS movement
                    JOIN finance.customer_refunds AS refund ON refund.id = movement.customer_refund_id
                    WHERE movement.customer_refund_id = v_id
                      AND movement.account_id = refund.account_id
                      AND movement.amount = refund.amount
                      AND movement.currency = refund.currency
                      AND movement.business_on = refund.business_on
                      AND movement.direction = 'out'
                      AND movement.purpose = 'customer_refund'
                      AND movement.leg_role IS NULL;

                    IF v_count <> 1 THEN
                        RAISE EXCEPTION 'A customer refund does not match its movement.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER finance_customer_refunds_shape_ck
                AFTER INSERT ON finance.customer_refunds
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_customer_refund_mismatch();

                CREATE CONSTRAINT TRIGGER finance_movements_customer_refund_shape_ck
                AFTER INSERT ON finance.movements
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                WHEN (NEW.customer_refund_id IS NOT NULL)
                EXECUTE FUNCTION finance.reject_customer_refund_mismatch();

                CREATE FUNCTION finance.reject_customer_refund_capacity()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_due numeric;
                    v_obligation uuid;
                    v_actor uuid;
                    v_key uuid;
                    v_reserved numeric;
                    v_paid numeric;
                BEGIN
                    SELECT refund_due, obligation_id, actor_user_id, idempotency_key
                    INTO v_due, v_obligation, v_actor, v_key
                    FROM finance.cancellation_decisions
                    WHERE id = NEW.decision_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'A customer refund must belong to a cancellation decision.' USING ERRCODE = '23514';
                    END IF;

                    SELECT COALESCE(-SUM(delta), 0) INTO v_reserved
                    FROM finance.receipt_allocations
                    WHERE kind = 'refund_commitment'
                      AND obligation_id = v_obligation
                      AND actor_user_id = v_actor
                      AND idempotency_key = v_key;

                    IF v_reserved <> v_due THEN
                        RAISE EXCEPTION 'A customer refund must be backed by the committed receipts.' USING ERRCODE = '23514';
                    END IF;

                    SELECT COALESCE(SUM(amount), 0) INTO v_paid
                    FROM finance.customer_refunds
                    WHERE decision_id = NEW.decision_id;

                    IF v_paid > v_reserved THEN
                        RAISE EXCEPTION 'A customer refund cannot exceed the amount still to refund.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END;
                $$;

                CREATE TRIGGER finance_customer_refunds_capacity
                AFTER INSERT ON finance.customer_refunds
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_customer_refund_capacity();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_customer_refunds_capacity ON finance.customer_refunds;
                DROP FUNCTION IF EXISTS finance.reject_customer_refund_capacity();
                DROP TRIGGER IF EXISTS finance_movements_customer_refund_shape_ck ON finance.movements;
                DROP TRIGGER IF EXISTS finance_customer_refunds_shape_ck ON finance.customer_refunds;
                DROP FUNCTION IF EXISTS finance.reject_customer_refund_mismatch();
                DROP TRIGGER IF EXISTS finance_customer_refunds_seal ON finance.customer_refunds;
                DROP FUNCTION IF EXISTS finance.reject_customer_refund_change();
                """);

            migrationBuilder.DropForeignKey(
                name: "finance_movements_customer_refund_id_fkey",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropTable(
                name: "customer_refunds",
                schema: "finance");

            migrationBuilder.DropIndex(
                name: "finance_movements_customer_refund_uq",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropColumn(
                name: "customer_refund_id",
                schema: "finance",
                table: "movements");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements",
                sql: "(transfer_id IS NOT NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND purpose = 'internal_transfer' AND leg_role IS NULL)\nOR (correction_id IS NOT NULL AND transfer_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND purpose = 'transfer_correction' AND leg_role IN ('offset_source', 'offset_destination', 'replacement_source', 'replacement_destination'))\nOR (receipt_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND purpose = 'customer_receipt' AND leg_role IS NULL AND direction = 'in')\nOR (receipt_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND purpose = 'receipt_correction' AND leg_role = 'offset' AND direction = 'out')\nOR (supplier_payment_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND purpose = 'supplier_payment' AND leg_role IS NULL AND direction = 'out')\nOR (supplier_payment_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND purpose = 'supplier_payment_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\nOR (supplier_advance_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND purpose = 'supplier_advance' AND leg_role IS NULL AND direction = 'out')\nOR (supplier_advance_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND purpose = 'supplier_advance_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\nOR (supplier_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_correction_id IS NULL AND purpose = 'supplier_refund' AND leg_role IS NULL AND direction = 'in')\nOR (supplier_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND purpose = 'supplier_refund_correction' AND ((leg_role = 'offset' AND direction = 'out') OR (leg_role = 'replacement' AND direction = 'in')))");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements",
                sql: "purpose IN ('internal_transfer', 'transfer_correction', 'customer_receipt', 'receipt_correction', 'supplier_payment', 'supplier_payment_correction', 'supplier_advance', 'supplier_advance_correction', 'supplier_refund', 'supplier_refund_correction')");
        }
    }
}
