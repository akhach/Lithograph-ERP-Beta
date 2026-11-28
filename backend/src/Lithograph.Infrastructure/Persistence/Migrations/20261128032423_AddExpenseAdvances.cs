using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddExpenseAdvances : Migration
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
                name: "expense_advance_id",
                schema: "finance",
                table: "movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "expense_advance_return_id",
                schema: "finance",
                table: "movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "expense_advances",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_expense_advances", x => x.id);
                    table.CheckConstraint("finance_expense_advances_amount_ck", "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("finance_expense_advances_currency_ck", "currency = 'AMD'");
                    table.ForeignKey(
                        name: "finance_expense_advances_account_id_fkey",
                        column: x => x.account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_expense_advances_employee_id_fkey",
                        column: x => x.employee_id,
                        principalSchema: "people",
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "expense_advance_applications",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    advance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_id = table.Column<Guid>(type: "uuid", nullable: false),
                    obligation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_expense_advance_applications", x => x.id);
                    table.CheckConstraint("finance_expense_advance_applications_amount_ck", "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("finance_expense_advance_applications_currency_ck", "currency = 'AMD'");
                    table.ForeignKey(
                        name: "finance_expense_advance_applications_advance_id_fkey",
                        column: x => x.advance_id,
                        principalSchema: "finance",
                        principalTable: "expense_advances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_expense_advance_applications_obligation_id_fkey",
                        column: x => x.obligation_id,
                        principalSchema: "finance",
                        principalTable: "obligations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "expense_advance_epochs",
                schema: "finance",
                columns: table => new
                {
                    advance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    epoch = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_expense_advance_epochs", x => x.advance_id);
                    table.CheckConstraint("finance_expense_advance_epochs_epoch_ck", "epoch >= 0");
                    table.ForeignKey(
                        name: "finance_expense_advance_epochs_advance_id_fkey",
                        column: x => x.advance_id,
                        principalSchema: "finance",
                        principalTable: "expense_advances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "expense_advance_returns",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    advance_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_expense_advance_returns", x => x.id);
                    table.CheckConstraint("finance_expense_advance_returns_amount_ck", "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("finance_expense_advance_returns_currency_ck", "currency = 'AMD'");
                    table.ForeignKey(
                        name: "finance_expense_advance_returns_account_id_fkey",
                        column: x => x.account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_expense_advance_returns_advance_id_fkey",
                        column: x => x.advance_id,
                        principalSchema: "finance",
                        principalTable: "expense_advances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "finance_movements_expense_advance_return_uq",
                schema: "finance",
                table: "movements",
                column: "expense_advance_return_id",
                unique: true,
                filter: "expense_advance_return_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "finance_movements_expense_advance_uq",
                schema: "finance",
                table: "movements",
                column: "expense_advance_id",
                unique: true,
                filter: "expense_advance_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements",
                sql: "(transfer_id IS NOT NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'internal_transfer' AND leg_role IS NULL)\nOR (correction_id IS NOT NULL AND transfer_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'transfer_correction' AND leg_role IN ('offset_source', 'offset_destination', 'replacement_source', 'replacement_destination'))\nOR (receipt_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_receipt' AND leg_role IS NULL AND direction = 'in')\nOR (receipt_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'receipt_correction' AND leg_role = 'offset' AND direction = 'out')\nOR (supplier_payment_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_payment' AND leg_role IS NULL AND direction = 'out')\nOR (supplier_payment_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_payment_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\nOR (supplier_advance_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_advance' AND leg_role IS NULL AND direction = 'out')\nOR (supplier_advance_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_advance_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\nOR (supplier_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_refund' AND leg_role IS NULL AND direction = 'in')\nOR (supplier_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_refund_correction' AND ((leg_role = 'offset' AND direction = 'out') OR (leg_role = 'replacement' AND direction = 'in')))\nOR (customer_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_refund' AND leg_role IS NULL AND direction = 'out')\nOR (customer_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_refund_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\nOR (expense_advance_id IS NOT NULL AND expense_advance_return_id IS NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND purpose = 'expense_advance' AND leg_role IS NULL AND direction = 'out')\nOR (expense_advance_return_id IS NOT NULL AND expense_advance_id IS NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND purpose = 'expense_advance_return' AND leg_role IS NULL AND direction = 'in')");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements",
                sql: "purpose IN ('internal_transfer', 'transfer_correction', 'customer_receipt', 'receipt_correction', 'supplier_payment', 'supplier_payment_correction', 'supplier_advance', 'supplier_advance_correction', 'supplier_refund', 'supplier_refund_correction', 'customer_refund', 'customer_refund_correction', 'expense_advance', 'expense_advance_return')");

            migrationBuilder.CreateIndex(
                name: "finance_expense_advance_applications_actor_key_uq",
                schema: "finance",
                table: "expense_advance_applications",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_expense_advance_applications_advance_idx",
                schema: "finance",
                table: "expense_advance_applications",
                column: "advance_id");

            migrationBuilder.CreateIndex(
                name: "finance_expense_advance_applications_obligation_idx",
                schema: "finance",
                table: "expense_advance_applications",
                column: "obligation_id");

            migrationBuilder.CreateIndex(
                name: "finance_expense_advance_returns_actor_key_uq",
                schema: "finance",
                table: "expense_advance_returns",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_expense_advance_returns_advance_idx",
                schema: "finance",
                table: "expense_advance_returns",
                column: "advance_id");

            migrationBuilder.CreateIndex(
                name: "IX_expense_advance_returns_account_id",
                schema: "finance",
                table: "expense_advance_returns",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "finance_expense_advances_actor_key_uq",
                schema: "finance",
                table: "expense_advances",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_expense_advances_employee_idx",
                schema: "finance",
                table: "expense_advances",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "IX_expense_advances_account_id",
                schema: "finance",
                table: "expense_advances",
                column: "account_id");

            migrationBuilder.AddForeignKey(
                name: "finance_movements_expense_advance_id_fkey",
                schema: "finance",
                table: "movements",
                column: "expense_advance_id",
                principalSchema: "finance",
                principalTable: "expense_advances",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "finance_movements_expense_advance_return_id_fkey",
                schema: "finance",
                table: "movements",
                column: "expense_advance_return_id",
                principalSchema: "finance",
                principalTable: "expense_advance_returns",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(
                """
                CREATE FUNCTION finance.reject_expense_advance_change()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'An expense advance cannot be changed.' USING ERRCODE = '23514';
                END;
                $$;

                CREATE TRIGGER finance_expense_advances_seal
                BEFORE UPDATE OR DELETE ON finance.expense_advances
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_expense_advance_change();

                CREATE TRIGGER finance_expense_advance_applications_seal
                BEFORE UPDATE OR DELETE ON finance.expense_advance_applications
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_expense_advance_change();

                CREATE TRIGGER finance_expense_advance_returns_seal
                BEFORE UPDATE OR DELETE ON finance.expense_advance_returns
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_expense_advance_change();

                CREATE FUNCTION finance.ensure_expense_advance_epoch()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    INSERT INTO finance.expense_advance_epochs (advance_id, epoch)
                    VALUES (NEW.id, 0);
                    RETURN NULL;
                END;
                $$;

                CREATE TRIGGER finance_expense_advances_epoch
                AFTER INSERT ON finance.expense_advances
                FOR EACH ROW
                EXECUTE FUNCTION finance.ensure_expense_advance_epoch();

                CREATE FUNCTION finance.reject_expense_advance_capacity()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_issued numeric;
                    v_applied numeric;
                    v_returned numeric;
                BEGIN
                    UPDATE finance.expense_advance_epochs
                    SET epoch = epoch + 1
                    WHERE advance_id = NEW.advance_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'An expense advance has no serial.' USING ERRCODE = '23514';
                    END IF;

                    SELECT amount INTO v_issued
                    FROM finance.expense_advances
                    WHERE id = NEW.advance_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'An expense advance application or return must name an advance.' USING ERRCODE = '23514';
                    END IF;

                    IF TG_TABLE_NAME = 'expense_advance_applications' THEN
                        IF NEW.purchase_id IS DISTINCT FROM (
                            SELECT owner_id FROM finance.obligations WHERE id = NEW.obligation_id AND kind = 'supplier_payable') THEN
                            RAISE EXCEPTION 'An expense advance application must name that purchase payable.' USING ERRCODE = '23514';
                        END IF;
                    END IF;

                    SELECT COALESCE(SUM(amount), 0) INTO v_applied
                    FROM finance.expense_advance_applications
                    WHERE advance_id = NEW.advance_id;

                    SELECT COALESCE(SUM(amount), 0) INTO v_returned
                    FROM finance.expense_advance_returns
                    WHERE advance_id = NEW.advance_id;

                    IF v_applied + v_returned > v_issued THEN
                        RAISE EXCEPTION 'An expense advance application or return exceeds the amount still held.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END;
                $$;

                CREATE TRIGGER finance_expense_advance_applications_capacity
                AFTER INSERT ON finance.expense_advance_applications
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_expense_advance_capacity();

                CREATE TRIGGER finance_expense_advance_returns_capacity
                AFTER INSERT ON finance.expense_advance_returns
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_expense_advance_capacity();

                CREATE TRIGGER finance_expense_advance_applications_payable
                AFTER INSERT ON finance.expense_advance_applications
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_payable_overpayment();

                CREATE FUNCTION finance.reject_expense_advance_mismatch()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_id uuid;
                    v_count integer;
                BEGIN
                    IF TG_TABLE_NAME = 'movements' THEN
                        v_id := NEW.expense_advance_id;
                    ELSE
                        v_id := NEW.id;
                    END IF;

                    SELECT COUNT(*) INTO v_count
                    FROM finance.movements AS movement
                    JOIN finance.expense_advances AS advance ON advance.id = movement.expense_advance_id
                    WHERE movement.expense_advance_id = v_id
                      AND movement.account_id = advance.account_id
                      AND movement.amount = advance.amount
                      AND movement.currency = advance.currency
                      AND movement.business_on = advance.business_on
                      AND movement.direction = 'out'
                      AND movement.purpose = 'expense_advance'
                      AND movement.leg_role IS NULL;

                    IF v_count <> 1 THEN
                        RAISE EXCEPTION 'An expense advance does not match its movement.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER finance_expense_advances_shape_ck
                AFTER INSERT ON finance.expense_advances
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_expense_advance_mismatch();

                CREATE CONSTRAINT TRIGGER finance_movements_expense_advance_shape_ck
                AFTER INSERT ON finance.movements
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                WHEN (NEW.expense_advance_id IS NOT NULL)
                EXECUTE FUNCTION finance.reject_expense_advance_mismatch();

                CREATE FUNCTION finance.reject_expense_advance_return_mismatch()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_id uuid;
                    v_count integer;
                BEGIN
                    IF TG_TABLE_NAME = 'movements' THEN
                        v_id := NEW.expense_advance_return_id;
                    ELSE
                        v_id := NEW.id;
                    END IF;

                    SELECT COUNT(*) INTO v_count
                    FROM finance.movements AS movement
                    JOIN finance.expense_advance_returns AS returned ON returned.id = movement.expense_advance_return_id
                    WHERE movement.expense_advance_return_id = v_id
                      AND movement.account_id = returned.account_id
                      AND movement.amount = returned.amount
                      AND movement.currency = returned.currency
                      AND movement.business_on = returned.business_on
                      AND movement.direction = 'in'
                      AND movement.purpose = 'expense_advance_return'
                      AND movement.leg_role IS NULL;

                    IF v_count <> 1 THEN
                        RAISE EXCEPTION 'An expense-advance return does not match its movement.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER finance_expense_advance_returns_shape_ck
                AFTER INSERT ON finance.expense_advance_returns
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_expense_advance_return_mismatch();

                CREATE CONSTRAINT TRIGGER finance_movements_expense_advance_return_shape_ck
                AFTER INSERT ON finance.movements
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                WHEN (NEW.expense_advance_return_id IS NOT NULL)
                EXECUTE FUNCTION finance.reject_expense_advance_return_mismatch();

                CREATE OR REPLACE FUNCTION finance.effective_supplier_applied(p_obligation uuid)
                RETURNS numeric
                LANGUAGE plpgsql
                STABLE
                AS $$
                DECLARE
                    v_payment record;
                    v_correction finance.supplier_payment_corrections%ROWTYPE;
                    v_amount numeric;
                    v_target uuid;
                    v_from_payment boolean;
                    v_void boolean;
                    v_total numeric := 0;
                    v_guard integer;
                    v_advances numeric;
                    v_employee numeric;
                BEGIN
                    FOR v_payment IN
                        SELECT id, amount
                        FROM finance.supplier_payments
                        WHERE obligation_id = p_obligation
                    LOOP
                        v_amount := v_payment.amount;
                        v_target := v_payment.id;
                        v_from_payment := true;
                        v_void := false;
                        v_guard := 0;
                        LOOP
                            IF v_from_payment THEN
                                SELECT * INTO v_correction
                                FROM finance.supplier_payment_corrections
                                WHERE target_payment_id = v_target;
                            ELSE
                                SELECT * INTO v_correction
                                FROM finance.supplier_payment_corrections
                                WHERE target_correction_id = v_target;
                            END IF;
                            EXIT WHEN NOT FOUND;
                            v_guard := v_guard + 1;
                            IF v_guard > 64 THEN
                                RAISE EXCEPTION 'A supplier-payment correction chain cannot cycle.' USING ERRCODE = '23514';
                            END IF;
                            IF v_correction.action = 'void' THEN
                                v_void := true;
                                EXIT;
                            END IF;
                            v_amount := v_correction.replacement_amount;
                            v_target := v_correction.id;
                            v_from_payment := false;
                        END LOOP;
                        IF NOT v_void THEN
                            v_total := v_total + v_amount;
                        END IF;
                    END LOOP;

                    SELECT COALESCE((
                        SELECT SUM(application.amount)
                        FROM finance.supplier_advance_applications AS application
                        WHERE application.obligation_id = p_obligation
                    ), 0) - COALESCE((
                        SELECT SUM(rel.amount)
                        FROM finance.supplier_advance_releases AS rel
                        WHERE rel.obligation_id = p_obligation
                    ), 0)
                    INTO v_advances;

                    SELECT COALESCE(SUM(application.amount), 0) INTO v_employee
                    FROM finance.expense_advance_applications AS application
                    WHERE application.obligation_id = p_obligation;

                    RETURN v_total + v_advances + v_employee;
                END;
                $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_movements_expense_advance_return_shape_ck ON finance.movements;
                DROP TRIGGER IF EXISTS finance_expense_advance_returns_shape_ck ON finance.expense_advance_returns;
                DROP TRIGGER IF EXISTS finance_movements_expense_advance_shape_ck ON finance.movements;
                DROP TRIGGER IF EXISTS finance_expense_advances_shape_ck ON finance.expense_advances;
                DROP TRIGGER IF EXISTS finance_expense_advance_applications_payable ON finance.expense_advance_applications;
                DROP TRIGGER IF EXISTS finance_expense_advance_returns_capacity ON finance.expense_advance_returns;
                DROP TRIGGER IF EXISTS finance_expense_advance_applications_capacity ON finance.expense_advance_applications;
                DROP TRIGGER IF EXISTS finance_expense_advances_epoch ON finance.expense_advances;
                DROP TRIGGER IF EXISTS finance_expense_advance_returns_seal ON finance.expense_advance_returns;
                DROP TRIGGER IF EXISTS finance_expense_advance_applications_seal ON finance.expense_advance_applications;
                DROP TRIGGER IF EXISTS finance_expense_advances_seal ON finance.expense_advances;
                DROP FUNCTION IF EXISTS finance.reject_expense_advance_return_mismatch();
                DROP FUNCTION IF EXISTS finance.reject_expense_advance_mismatch();
                DROP FUNCTION IF EXISTS finance.reject_expense_advance_capacity();
                DROP FUNCTION IF EXISTS finance.ensure_expense_advance_epoch();
                DROP FUNCTION IF EXISTS finance.reject_expense_advance_change();

                CREATE OR REPLACE FUNCTION finance.effective_supplier_applied(p_obligation uuid)
                RETURNS numeric
                LANGUAGE plpgsql
                STABLE
                AS $$
                DECLARE
                    v_payment record;
                    v_correction finance.supplier_payment_corrections%ROWTYPE;
                    v_amount numeric;
                    v_target uuid;
                    v_from_payment boolean;
                    v_void boolean;
                    v_total numeric := 0;
                    v_guard integer;
                    v_advances numeric;
                BEGIN
                    FOR v_payment IN
                        SELECT id, amount
                        FROM finance.supplier_payments
                        WHERE obligation_id = p_obligation
                    LOOP
                        v_amount := v_payment.amount;
                        v_target := v_payment.id;
                        v_from_payment := true;
                        v_void := false;
                        v_guard := 0;
                        LOOP
                            IF v_from_payment THEN
                                SELECT * INTO v_correction
                                FROM finance.supplier_payment_corrections
                                WHERE target_payment_id = v_target;
                            ELSE
                                SELECT * INTO v_correction
                                FROM finance.supplier_payment_corrections
                                WHERE target_correction_id = v_target;
                            END IF;
                            EXIT WHEN NOT FOUND;
                            v_guard := v_guard + 1;
                            IF v_guard > 64 THEN
                                RAISE EXCEPTION 'A supplier-payment correction chain cannot cycle.' USING ERRCODE = '23514';
                            END IF;
                            IF v_correction.action = 'void' THEN
                                v_void := true;
                                EXIT;
                            END IF;
                            v_amount := v_correction.replacement_amount;
                            v_target := v_correction.id;
                            v_from_payment := false;
                        END LOOP;
                        IF NOT v_void THEN
                            v_total := v_total + v_amount;
                        END IF;
                    END LOOP;

                    SELECT COALESCE((
                        SELECT SUM(application.amount)
                        FROM finance.supplier_advance_applications AS application
                        WHERE application.obligation_id = p_obligation
                    ), 0) - COALESCE((
                        SELECT SUM(rel.amount)
                        FROM finance.supplier_advance_releases AS rel
                        WHERE rel.obligation_id = p_obligation
                    ), 0)
                    INTO v_advances;
                    RETURN v_total + v_advances;
                END;
                $$;
                """);

            migrationBuilder.DropForeignKey(
                name: "finance_movements_expense_advance_id_fkey",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropForeignKey(
                name: "finance_movements_expense_advance_return_id_fkey",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropTable(
                name: "expense_advance_applications",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "expense_advance_epochs",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "expense_advance_returns",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "expense_advances",
                schema: "finance");

            migrationBuilder.DropIndex(
                name: "finance_movements_expense_advance_return_uq",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropIndex(
                name: "finance_movements_expense_advance_uq",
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
                name: "expense_advance_id",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropColumn(
                name: "expense_advance_return_id",
                schema: "finance",
                table: "movements");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements",
                sql: "(transfer_id IS NOT NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'internal_transfer' AND leg_role IS NULL)\nOR (correction_id IS NOT NULL AND transfer_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'transfer_correction' AND leg_role IN ('offset_source', 'offset_destination', 'replacement_source', 'replacement_destination'))\nOR (receipt_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'customer_receipt' AND leg_role IS NULL AND direction = 'in')\nOR (receipt_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'receipt_correction' AND leg_role = 'offset' AND direction = 'out')\nOR (supplier_payment_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'supplier_payment' AND leg_role IS NULL AND direction = 'out')\nOR (supplier_payment_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'supplier_payment_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\nOR (supplier_advance_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'supplier_advance' AND leg_role IS NULL AND direction = 'out')\nOR (supplier_advance_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'supplier_advance_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\nOR (supplier_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'supplier_refund' AND leg_role IS NULL AND direction = 'in')\nOR (supplier_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND customer_refund_id IS NULL AND purpose = 'supplier_refund_correction' AND ((leg_role = 'offset' AND direction = 'out') OR (leg_role = 'replacement' AND direction = 'in')))\nOR (customer_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND purpose = 'customer_refund' AND leg_role IS NULL AND direction = 'out')\nOR (customer_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND purpose = 'customer_refund_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements",
                sql: "purpose IN ('internal_transfer', 'transfer_correction', 'customer_receipt', 'receipt_correction', 'supplier_payment', 'supplier_payment_correction', 'supplier_advance', 'supplier_advance_correction', 'supplier_refund', 'supplier_refund_correction', 'customer_refund', 'customer_refund_correction')");
        }
    }
}
