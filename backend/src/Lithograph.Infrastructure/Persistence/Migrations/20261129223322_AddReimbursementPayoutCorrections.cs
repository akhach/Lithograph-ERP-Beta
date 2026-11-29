using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReimbursementPayoutCorrections : Migration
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
                name: "reimbursement_payout_correction_id",
                schema: "finance",
                table: "movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "reimbursement_payout_corrections",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_payout_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_correction_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    declaration = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    replacement_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    replacement_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    replacement_currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    replacement_business_on = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reimbursement_payout_corrections", x => x.id);
                    table.CheckConstraint("finance_reimbursement_payout_corrections_action_ck", "action IN ('void', 'replace')");
                    table.CheckConstraint("finance_reimbursement_payout_corrections_declaration_ck", "declaration = 'This corrects a recording mistake. It does not mean the money moved again.'");
                    table.CheckConstraint("finance_reimbursement_payout_corrections_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
                    table.CheckConstraint("finance_reimbursement_payout_corrections_replacement_ck", "(action = 'void' AND replacement_account_id IS NULL AND replacement_amount IS NULL AND replacement_currency IS NULL AND replacement_business_on IS NULL)\r\nOR (action = 'replace' AND replacement_account_id IS NOT NULL AND replacement_currency = 'AMD' AND replacement_business_on IS NOT NULL AND replacement_amount = trunc(replacement_amount) AND replacement_amount BETWEEN 1 AND 999999999999)");
                    table.CheckConstraint("finance_reimbursement_payout_corrections_target_ck", "(target_payout_id IS NOT NULL AND target_correction_id IS NULL) OR (target_payout_id IS NULL AND target_correction_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "finance_reimbursement_payout_corrections_replacement_account_id_fkey",
                        column: x => x.replacement_account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_reimbursement_payout_corrections_target_correction_id_fkey",
                        column: x => x.target_correction_id,
                        principalSchema: "finance",
                        principalTable: "reimbursement_payout_corrections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_reimbursement_payout_corrections_target_payout_id_fkey",
                        column: x => x.target_payout_id,
                        principalSchema: "finance",
                        principalTable: "movements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "finance_movements_reimbursement_payout_correction_role_uq",
                schema: "finance",
                table: "movements",
                columns: new[] { "reimbursement_payout_correction_id", "leg_role" },
                unique: true,
                filter: "reimbursement_payout_correction_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements",
                sql: "(transfer_id IS NOT NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'internal_transfer' AND leg_role IS NULL)\r\nOR (correction_id IS NOT NULL AND transfer_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'transfer_correction' AND leg_role IN ('offset_source', 'offset_destination', 'replacement_source', 'replacement_destination'))\r\nOR (receipt_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_receipt' AND leg_role IS NULL AND direction = 'in')\r\nOR (receipt_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'receipt_correction' AND leg_role = 'offset' AND direction = 'out')\r\nOR (supplier_payment_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_payment' AND leg_role IS NULL AND direction = 'out')\r\nOR (supplier_payment_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_payment_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\r\nOR (supplier_advance_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_advance' AND leg_role IS NULL AND direction = 'out')\r\nOR (supplier_advance_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_advance_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\r\nOR (supplier_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_refund' AND leg_role IS NULL AND direction = 'in')\r\nOR (supplier_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_refund_correction' AND ((leg_role = 'offset' AND direction = 'out') OR (leg_role = 'replacement' AND direction = 'in')))\r\nOR (customer_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_refund' AND leg_role IS NULL AND direction = 'out')\r\nOR (customer_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_refund_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\r\nOR (expense_advance_id IS NOT NULL AND expense_advance_return_id IS NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND purpose = 'expense_advance' AND leg_role IS NULL AND direction = 'out')\r\nOR (expense_advance_return_id IS NOT NULL AND expense_advance_id IS NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND purpose = 'expense_advance_return' AND leg_role IS NULL AND direction = 'in')\r\nOR (purpose = 'reimbursement_payout' AND direction = 'out' AND leg_role IS NULL\r\n    AND num_nonnulls(transfer_id, correction_id, receipt_id, receipt_correction_id, supplier_payment_id,\r\n        supplier_payment_correction_id, supplier_advance_id, supplier_advance_correction_id, supplier_refund_id,\r\n        supplier_refund_correction_id, customer_refund_id, customer_refund_correction_id, expense_advance_id, expense_advance_return_id, reimbursement_payout_correction_id) = 0)\r\nOR (reimbursement_payout_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND reimbursement_id IS NULL AND purpose = 'reimbursement_payout_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements",
                sql: "purpose IN ('internal_transfer', 'transfer_correction', 'customer_receipt', 'receipt_correction', 'supplier_payment', 'supplier_payment_correction', 'supplier_advance', 'supplier_advance_correction', 'supplier_refund', 'supplier_refund_correction', 'customer_refund', 'customer_refund_correction', 'expense_advance', 'expense_advance_return', 'reimbursement_payout', 'reimbursement_payout_correction')");

            migrationBuilder.CreateIndex(
                name: "finance_reimbursement_payout_corrections_actor_key_uq",
                schema: "finance",
                table: "reimbursement_payout_corrections",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_reimbursement_payout_corrections_target_correction_uq",
                schema: "finance",
                table: "reimbursement_payout_corrections",
                column: "target_correction_id",
                unique: true,
                filter: "target_correction_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "finance_reimbursement_payout_corrections_target_payout_uq",
                schema: "finance",
                table: "reimbursement_payout_corrections",
                column: "target_payout_id",
                unique: true,
                filter: "target_payout_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_reimbursement_payout_corrections_replacement_account_id",
                schema: "finance",
                table: "reimbursement_payout_corrections",
                column: "replacement_account_id");

            migrationBuilder.AddForeignKey(
                name: "finance_movements_reimbursement_payout_correction_id_fkey",
                schema: "finance",
                table: "movements",
                column: "reimbursement_payout_correction_id",
                principalSchema: "finance",
                principalTable: "reimbursement_payout_corrections",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                CREATE FUNCTION finance.effective_reimbursement_paid(reimbursement_id uuid) RETURNS numeric
                LANGUAGE sql STABLE AS $$
                    WITH RECURSIVE walk AS (
                        SELECT movement.id AS root_id,
                               NULL::uuid AS correction_id,
                               NULL::text AS action,
                               movement.amount::numeric(18,2) AS amount,
                               0 AS depth
                        FROM finance.movements AS movement
                        WHERE movement.reimbursement_id = effective_reimbursement_paid.reimbursement_id
                          AND movement.purpose = 'reimbursement_payout'
                        UNION ALL
                        SELECT walk.root_id,
                               correction.id,
                               correction.action,
                               CASE
                                   WHEN correction.action = 'void' THEN 0::numeric(18,2)
                                   ELSE correction.replacement_amount
                               END,
                               walk.depth + 1
                        FROM walk
                        JOIN finance.reimbursement_payout_corrections AS correction
                          ON (walk.correction_id IS NULL AND correction.target_payout_id = walk.root_id)
                          OR (walk.correction_id IS NOT NULL AND correction.target_correction_id = walk.correction_id)
                    ),
                    tips AS (
                        SELECT DISTINCT ON (root_id) action, amount
                        FROM walk
                        ORDER BY root_id, depth DESC
                    )
                    SELECT COALESCE(SUM(CASE WHEN action = 'void' THEN 0 ELSE amount END), 0)
                    FROM tips;
                $$;

                CREATE OR REPLACE FUNCTION finance.check_reimbursement_payout() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    INSERT INTO finance.reimbursement_payout_epochs AS e VALUES (NEW.reimbursement_id, 1)
                    ON CONFLICT (reimbursement_id) DO UPDATE SET epoch = e.epoch + 1;
                    IF finance.effective_reimbursement_paid(NEW.reimbursement_id)
                        > (SELECT amount FROM finance.approved_reimbursements WHERE id = NEW.reimbursement_id) THEN
                        RAISE EXCEPTION 'This payout exceeds the unpaid reimbursement.';
                    END IF;
                    RETURN NEW;
                END $$;

                CREATE FUNCTION finance.reject_reimbursement_payout_correction_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'A recorded reimbursement-payout correction cannot be changed.';
                END $$;

                CREATE TRIGGER finance_reimbursement_payout_corrections_seal
                BEFORE UPDATE OR DELETE ON finance.reimbursement_payout_corrections
                FOR EACH ROW EXECUTE FUNCTION finance.reject_reimbursement_payout_correction_change();

                CREATE FUNCTION finance.reject_reimbursement_payout_correction_mismatch() RETURNS trigger
                LANGUAGE plpgsql AS $$
                DECLARE
                    posted_id uuid;
                    correction finance.reimbursement_payout_corrections%ROWTYPE;
                    posted_account uuid;
                    posted_amount numeric;
                    posted_on date;
                    offsets integer;
                    replacements integer;
                BEGIN
                    IF TG_TABLE_NAME = 'movements' THEN
                        posted_id := NEW.reimbursement_payout_correction_id;
                    ELSE
                        posted_id := NEW.id;
                    END IF;
                    SELECT * INTO correction FROM finance.reimbursement_payout_corrections WHERE id = posted_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'A reimbursement-payout correction does not match its movements.';
                    END IF;
                    IF correction.target_payout_id IS NOT NULL THEN
                        SELECT account_id, amount, business_on
                          INTO posted_account, posted_amount, posted_on
                        FROM finance.movements WHERE id = correction.target_payout_id;
                    ELSE
                        SELECT replacement_account_id, replacement_amount, replacement_business_on
                          INTO posted_account, posted_amount, posted_on
                        FROM finance.reimbursement_payout_corrections WHERE id = correction.target_correction_id;
                    END IF;
                    IF posted_account IS NULL THEN
                        RAISE EXCEPTION 'A reimbursement-payout correction does not match its movements.';
                    END IF;
                    SELECT COUNT(*) INTO offsets FROM finance.movements
                    WHERE reimbursement_payout_correction_id = posted_id AND leg_role = 'offset';
                    SELECT COUNT(*) INTO replacements FROM finance.movements
                    WHERE reimbursement_payout_correction_id = posted_id AND leg_role = 'replacement';
                    IF offsets <> 1 OR (correction.action = 'void' AND replacements <> 0) OR (correction.action = 'replace' AND replacements <> 1) THEN
                        RAISE EXCEPTION 'A reimbursement-payout correction does not match its movements.';
                    END IF;
                    IF NOT EXISTS (
                        SELECT 1 FROM finance.movements
                        WHERE reimbursement_payout_correction_id = posted_id
                          AND leg_role = 'offset' AND direction = 'in'
                          AND account_id = posted_account AND amount = posted_amount
                          AND currency = 'AMD' AND business_on = posted_on
                    ) THEN
                        RAISE EXCEPTION 'A reimbursement-payout correction does not match its movements.';
                    END IF;
                    IF correction.action = 'replace' AND NOT EXISTS (
                        SELECT 1 FROM finance.movements
                        WHERE reimbursement_payout_correction_id = posted_id
                          AND leg_role = 'replacement' AND direction = 'out'
                          AND account_id = correction.replacement_account_id
                          AND amount = correction.replacement_amount
                          AND currency = correction.replacement_currency
                          AND business_on = correction.replacement_business_on
                    ) THEN
                        RAISE EXCEPTION 'A reimbursement-payout correction does not match its movements.';
                    END IF;
                    RETURN NULL;
                END $$;

                CREATE CONSTRAINT TRIGGER finance_movements_reimbursement_payout_correction_shape_ck
                AFTER INSERT OR UPDATE ON finance.movements
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                WHEN (NEW.reimbursement_payout_correction_id IS NOT NULL)
                EXECUTE FUNCTION finance.reject_reimbursement_payout_correction_mismatch();

                CREATE CONSTRAINT TRIGGER finance_reimbursement_payout_corrections_shape_ck
                AFTER INSERT ON finance.reimbursement_payout_corrections
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW EXECUTE FUNCTION finance.reject_reimbursement_payout_correction_mismatch();

                CREATE FUNCTION finance.reject_reimbursement_payout_correction_capacity() RETURNS trigger
                LANGUAGE plpgsql AS $$
                DECLARE
                    root_payout_id uuid;
                    target_reimbursement_id uuid;
                    approved_amount numeric;
                    paid numeric;
                BEGIN
                    IF NEW.target_payout_id IS NOT NULL THEN
                        root_payout_id := NEW.target_payout_id;
                    ELSE
                        WITH RECURSIVE chain AS (
                            SELECT target_payout_id, target_correction_id, 0 AS depth
                            FROM finance.reimbursement_payout_corrections WHERE id = NEW.id
                            UNION ALL
                            SELECT parent.target_payout_id, parent.target_correction_id, chain.depth + 1
                            FROM chain
                            JOIN finance.reimbursement_payout_corrections AS parent ON parent.id = chain.target_correction_id
                            WHERE chain.target_payout_id IS NULL AND chain.depth < 64
                        )
                        SELECT target_payout_id INTO root_payout_id FROM chain WHERE target_payout_id IS NOT NULL LIMIT 1;
                    END IF;
                    SELECT m.reimbursement_id INTO target_reimbursement_id FROM finance.movements m WHERE m.id = root_payout_id;
                    IF target_reimbursement_id IS NULL THEN
                        RAISE EXCEPTION 'A reimbursement-payout correction does not match its movements.';
                    END IF;
                    UPDATE finance.reimbursement_payout_epochs SET epoch = epoch + 1 WHERE reimbursement_payout_epochs.reimbursement_id = target_reimbursement_id;
                    SELECT amount INTO approved_amount FROM finance.approved_reimbursements WHERE id = target_reimbursement_id;
                    paid := finance.effective_reimbursement_paid(target_reimbursement_id);
                    IF paid > approved_amount THEN
                        RAISE EXCEPTION 'This replacement is more than the unpaid reimbursement.';
                    END IF;
                    RETURN NULL;
                END $$;

                CREATE TRIGGER finance_reimbursement_payout_corrections_capacity
                AFTER INSERT ON finance.reimbursement_payout_corrections
                FOR EACH ROW EXECUTE FUNCTION finance.reject_reimbursement_payout_correction_capacity();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER finance_reimbursement_payout_corrections_capacity ON finance.reimbursement_payout_corrections;
                DROP FUNCTION finance.reject_reimbursement_payout_correction_capacity();
                DROP TRIGGER finance_reimbursement_payout_corrections_shape_ck ON finance.reimbursement_payout_corrections;
                DROP TRIGGER finance_movements_reimbursement_payout_correction_shape_ck ON finance.movements;
                DROP FUNCTION finance.reject_reimbursement_payout_correction_mismatch();
                DROP TRIGGER finance_reimbursement_payout_corrections_seal ON finance.reimbursement_payout_corrections;
                DROP FUNCTION finance.reject_reimbursement_payout_correction_change();

                CREATE OR REPLACE FUNCTION finance.check_reimbursement_payout() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    INSERT INTO finance.reimbursement_payout_epochs AS e VALUES (NEW.reimbursement_id, 1)
                    ON CONFLICT (reimbursement_id) DO UPDATE SET epoch = e.epoch + 1;
                    IF (SELECT sum(amount) FROM finance.movements WHERE reimbursement_id = NEW.reimbursement_id)
                        > (SELECT amount FROM finance.approved_reimbursements WHERE id = NEW.reimbursement_id) THEN
                        RAISE EXCEPTION 'This payout exceeds the unpaid reimbursement.';
                    END IF;
                    RETURN NEW;
                END $$;

                DROP FUNCTION finance.effective_reimbursement_paid(uuid);
                """);

            migrationBuilder.DropForeignKey(
                name: "finance_movements_reimbursement_payout_correction_id_fkey",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropTable(
                name: "reimbursement_payout_corrections",
                schema: "finance");

            migrationBuilder.DropIndex(
                name: "finance_movements_reimbursement_payout_correction_role_uq",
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
                name: "reimbursement_payout_correction_id",
                schema: "finance",
                table: "movements");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements",
                sql: "(transfer_id IS NOT NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'internal_transfer' AND leg_role IS NULL)\nOR (correction_id IS NOT NULL AND transfer_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'transfer_correction' AND leg_role IN ('offset_source', 'offset_destination', 'replacement_source', 'replacement_destination'))\nOR (receipt_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_receipt' AND leg_role IS NULL AND direction = 'in')\nOR (receipt_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'receipt_correction' AND leg_role = 'offset' AND direction = 'out')\nOR (supplier_payment_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_payment' AND leg_role IS NULL AND direction = 'out')\nOR (supplier_payment_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_payment_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\nOR (supplier_advance_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_advance' AND leg_role IS NULL AND direction = 'out')\nOR (supplier_advance_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_advance_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\nOR (supplier_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_refund' AND leg_role IS NULL AND direction = 'in')\nOR (supplier_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_refund_correction' AND ((leg_role = 'offset' AND direction = 'out') OR (leg_role = 'replacement' AND direction = 'in')))\nOR (customer_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_refund' AND leg_role IS NULL AND direction = 'out')\nOR (customer_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_refund_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\nOR (expense_advance_id IS NOT NULL AND expense_advance_return_id IS NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND purpose = 'expense_advance' AND leg_role IS NULL AND direction = 'out')\nOR (expense_advance_return_id IS NOT NULL AND expense_advance_id IS NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND purpose = 'expense_advance_return' AND leg_role IS NULL AND direction = 'in')\nOR (purpose = 'reimbursement_payout' AND direction = 'out' AND leg_role IS NULL\n    AND num_nonnulls(transfer_id, correction_id, receipt_id, receipt_correction_id, supplier_payment_id,\n        supplier_payment_correction_id, supplier_advance_id, supplier_advance_correction_id, supplier_refund_id,\n        supplier_refund_correction_id, customer_refund_id, customer_refund_correction_id, expense_advance_id, expense_advance_return_id) = 0)");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements",
                sql: "purpose IN ('internal_transfer', 'transfer_correction', 'customer_receipt', 'receipt_correction', 'supplier_payment', 'supplier_payment_correction', 'supplier_advance', 'supplier_advance_correction', 'supplier_refund', 'supplier_refund_correction', 'customer_refund', 'customer_refund_correction', 'expense_advance', 'expense_advance_return', 'reimbursement_payout')");
        }
    }
}
