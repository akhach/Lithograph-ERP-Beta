using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCancellationDecisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "finance_receipt_allocations_delta_ck",
                schema: "finance",
                table: "receipt_allocations");

            migrationBuilder.DropCheckConstraint(
                name: "finance_receipt_allocations_kind_ck",
                schema: "finance",
                table: "receipt_allocations");

            migrationBuilder.DropCheckConstraint(
                name: "finance_obligations_cancellation_ck",
                schema: "finance",
                table: "obligations");

            migrationBuilder.CreateTable(
                name: "cancellation_decisions",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    obligation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    retained_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    receivable_before = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    allocated_before = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    refund_due = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cancellation_decisions", x => x.id);
                    table.CheckConstraint("finance_cancellation_decisions_amounts_ck", "retained_amount = trunc(retained_amount) AND retained_amount BETWEEN 0 AND 999999999999\nAND receivable_before = trunc(receivable_before) AND receivable_before BETWEEN 0 AND 999999999999\nAND allocated_before = trunc(allocated_before) AND allocated_before BETWEEN 0 AND 999999999999\nAND refund_due = trunc(refund_due) AND refund_due BETWEEN 0 AND 999999999999\nAND retained_amount <= receivable_before\nAND refund_due = CASE WHEN allocated_before > retained_amount THEN allocated_before - retained_amount ELSE 0 END");
                    table.ForeignKey(
                        name: "finance_cancellation_decisions_obligation_id_fkey",
                        column: x => x.obligation_id,
                        principalSchema: "finance",
                        principalTable: "obligations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "finance_receipt_allocations_delta_ck",
                schema: "finance",
                table: "receipt_allocations",
                sql: "delta <> 0 AND delta = trunc(delta) AND delta BETWEEN -999999999999 AND 999999999999\nAND ((kind = 'allocate' AND delta > 0) OR (kind = 'release' AND delta < 0) OR (kind = 'correction') OR (kind = 'price_change' AND delta < 0) OR (kind = 'refund_commitment' AND delta < 0))");

            migrationBuilder.AddCheckConstraint(
                name: "finance_receipt_allocations_kind_ck",
                schema: "finance",
                table: "receipt_allocations",
                sql: "kind IN ('allocate', 'release', 'correction', 'price_change', 'refund_commitment')");

            migrationBuilder.AddCheckConstraint(
                name: "finance_obligations_cancellation_ck",
                schema: "finance",
                table: "obligations",
                sql: "(cancellation_treatment = 'none' AND cancellation_marked_at IS NULL) OR (cancellation_treatment IN ('pending', 'resolved') AND cancellation_marked_at IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "finance_cancellation_decisions_actor_key_uq",
                schema: "finance",
                table: "cancellation_decisions",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_cancellation_decisions_obligation_uq",
                schema: "finance",
                table: "cancellation_decisions",
                column: "obligation_id",
                unique: true);

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION finance.reject_allocation_overflow()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_amount numeric;
                    v_net numeric;
                    v_commitment numeric;
                    v_pair numeric;
                    v_superseded boolean;
                    v_kind text;
                    v_cancellation text;
                    v_receipt_company uuid;
                    v_receipt_contact uuid;
                    v_obligation_company uuid;
                    v_obligation_contact uuid;
                    v_obligation_net numeric;
                    v_obligation_total numeric;
                BEGIN
                    SELECT kind INTO v_kind FROM finance.obligations WHERE id = NEW.obligation_id;
                    IF NOT FOUND OR v_kind IS NULL THEN
                        RAISE EXCEPTION 'An allocation has no obligation.';
                    END IF;
                    IF v_kind <> 'customer_receivable' THEN
                        RAISE EXCEPTION 'A supplier payable cannot receive a customer allocation.';
                    END IF;

                    UPDATE finance.allocation_serial
                    SET epoch = epoch + 1
                    WHERE subject_kind = 'receipt' AND subject_id = NEW.receipt_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'An allocation has no receipt serial.';
                    END IF;

                    UPDATE finance.obligations
                    SET allocation_epoch = allocation_epoch + 1
                    WHERE id = NEW.obligation_id
                    RETURNING cancellation_treatment, customer_company_id, customer_contact_id
                    INTO v_cancellation, v_obligation_company, v_obligation_contact;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'An allocation has no obligation.';
                    END IF;

                    SELECT amount, customer_company_id, customer_contact_id
                    INTO v_amount, v_receipt_company, v_receipt_contact
                    FROM finance.receipts
                    WHERE id = NEW.receipt_id;
                    IF NOT FOUND OR v_amount IS NULL THEN
                        RAISE EXCEPTION 'An allocation has no receipt.';
                    END IF;

                    IF NEW.delta > 0 AND v_cancellation = 'pending' THEN
                        RAISE EXCEPTION 'A cancellation-pending receivable accepts no new allocation.';
                    END IF;

                    IF v_receipt_company IS DISTINCT FROM v_obligation_company
                       OR v_receipt_contact IS DISTINCT FROM v_obligation_contact THEN
                        RAISE EXCEPTION 'An allocation must use the same customer.';
                    END IF;

                    SELECT EXISTS (
                        SELECT 1 FROM finance.receipt_corrections correction
                        WHERE correction.target_receipt_id = NEW.receipt_id)
                    INTO v_superseded;

                    SELECT COALESCE(SUM(delta), 0) INTO v_net
                    FROM finance.receipt_allocations
                    WHERE receipt_id = NEW.receipt_id;

                    SELECT COALESCE(-SUM(delta), 0) INTO v_commitment
                    FROM finance.receipt_allocations
                    WHERE receipt_id = NEW.receipt_id AND kind = 'refund_commitment';

                    IF v_superseded THEN
                        IF v_net <> 0 THEN
                            RAISE EXCEPTION 'A superseded receipt cannot keep an allocation.';
                        END IF;
                    ELSIF v_net < 0 OR v_net + v_commitment > v_amount THEN
                        RAISE EXCEPTION 'Receipt allocations exceed the receipt.';
                    END IF;

                    SELECT COALESCE(SUM(delta), 0) INTO v_pair
                    FROM finance.receipt_allocations
                    WHERE receipt_id = NEW.receipt_id AND obligation_id = NEW.obligation_id;
                    IF v_pair < 0 THEN
                        RAISE EXCEPTION 'A receipt cannot release more than it allocated to one receivable.';
                    END IF;

                    SELECT COALESCE(SUM(delta), 0) INTO v_obligation_net
                    FROM finance.receipt_allocations
                    WHERE obligation_id = NEW.obligation_id;

                    SELECT COALESCE(SUM(delta), 0) INTO v_obligation_total
                    FROM finance.obligation_adjustments
                    WHERE obligation_id = NEW.obligation_id;

                    IF v_obligation_net < 0 OR v_obligation_net > v_obligation_total THEN
                        RAISE EXCEPTION 'Receivable allocations exceed the obligation.';
                    END IF;

                    RETURN NULL;
                END;
                $$;

                CREATE OR REPLACE FUNCTION finance.reject_receipt_correction_with_allocation()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_net numeric;
                    v_commitment numeric;
                BEGIN
                    UPDATE finance.allocation_serial
                    SET epoch = epoch + 1
                    WHERE subject_kind = 'receipt' AND subject_id = NEW.target_receipt_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'A receipt correction has no allocation serial.';
                    END IF;

                    SELECT COALESCE(SUM(delta), 0) INTO v_net
                    FROM finance.receipt_allocations
                    WHERE receipt_id = NEW.target_receipt_id;

                    SELECT COALESCE(-SUM(delta), 0) INTO v_commitment
                    FROM finance.receipt_allocations
                    WHERE receipt_id = NEW.target_receipt_id AND kind = 'refund_commitment';

                    IF v_net <> 0 OR v_commitment <> 0 THEN
                        RAISE EXCEPTION 'A receipt correction cannot leave an allocation on the corrected receipt.';
                    END IF;

                    RETURN NULL;
                END;
                $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cancellation_decisions",
                schema: "finance");

            migrationBuilder.DropCheckConstraint(
                name: "finance_receipt_allocations_delta_ck",
                schema: "finance",
                table: "receipt_allocations");

            migrationBuilder.DropCheckConstraint(
                name: "finance_receipt_allocations_kind_ck",
                schema: "finance",
                table: "receipt_allocations");

            migrationBuilder.DropCheckConstraint(
                name: "finance_obligations_cancellation_ck",
                schema: "finance",
                table: "obligations");

            migrationBuilder.AddCheckConstraint(
                name: "finance_receipt_allocations_delta_ck",
                schema: "finance",
                table: "receipt_allocations",
                sql: "delta <> 0 AND delta = trunc(delta) AND delta BETWEEN -999999999999 AND 999999999999\nAND ((kind = 'allocate' AND delta > 0) OR (kind = 'release' AND delta < 0) OR (kind = 'correction') OR (kind = 'price_change' AND delta < 0))");

            migrationBuilder.AddCheckConstraint(
                name: "finance_receipt_allocations_kind_ck",
                schema: "finance",
                table: "receipt_allocations",
                sql: "kind IN ('allocate', 'release', 'correction', 'price_change')");

            migrationBuilder.AddCheckConstraint(
                name: "finance_obligations_cancellation_ck",
                schema: "finance",
                table: "obligations",
                sql: "(cancellation_treatment = 'none' AND cancellation_marked_at IS NULL) OR (cancellation_treatment = 'pending' AND cancellation_marked_at IS NOT NULL)");
        }
    }
}
