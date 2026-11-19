using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplierPaymentCorrections : Migration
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
                name: "supplier_payment_correction_id",
                schema: "finance",
                table: "movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "supplier_payment_corrections",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_payment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_correction_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    declaration = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    purchase_id = table.Column<Guid>(type: "uuid", nullable: false),
                    obligation_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_supplier_payment_corrections", x => x.id);
                    table.CheckConstraint("finance_supplier_payment_corrections_action_ck", "(action = 'void' AND replacement_account_id IS NULL AND replacement_amount IS NULL AND replacement_currency IS NULL AND replacement_business_on IS NULL)\nOR (action = 'replace' AND replacement_account_id IS NOT NULL AND replacement_currency = 'AMD' AND replacement_amount = trunc(replacement_amount) AND replacement_amount BETWEEN 1 AND 999999999999 AND replacement_business_on IS NOT NULL)");
                    table.CheckConstraint("finance_supplier_payment_corrections_declaration_ck", "declaration = 'This corrects a recording mistake. It does not mean the money moved again.'");
                    table.CheckConstraint("finance_supplier_payment_corrections_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
                    table.CheckConstraint("finance_supplier_payment_corrections_target_ck", "(target_payment_id IS NOT NULL AND target_correction_id IS NULL) OR (target_payment_id IS NULL AND target_correction_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "finance_supplier_payment_corrections_obligation_id_fkey",
                        column: x => x.obligation_id,
                        principalSchema: "finance",
                        principalTable: "obligations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_supplier_payment_corrections_replacement_account_id_fkey",
                        column: x => x.replacement_account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_supplier_payment_corrections_target_correction_id_fkey",
                        column: x => x.target_correction_id,
                        principalSchema: "finance",
                        principalTable: "supplier_payment_corrections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_supplier_payment_corrections_target_payment_id_fkey",
                        column: x => x.target_payment_id,
                        principalSchema: "finance",
                        principalTable: "supplier_payments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "finance_movements_supplier_payment_correction_role_uq",
                schema: "finance",
                table: "movements",
                columns: new[] { "supplier_payment_correction_id", "leg_role" },
                unique: true,
                filter: "supplier_payment_correction_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements",
                sql: "(transfer_id IS NOT NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND purpose = 'internal_transfer' AND leg_role IS NULL)\nOR (correction_id IS NOT NULL AND transfer_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND purpose = 'transfer_correction' AND leg_role IN ('offset_source', 'offset_destination', 'replacement_source', 'replacement_destination'))\nOR (receipt_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND purpose = 'customer_receipt' AND leg_role IS NULL AND direction = 'in')\nOR (receipt_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND purpose = 'receipt_correction' AND leg_role = 'offset' AND direction = 'out')\nOR (supplier_payment_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_correction_id IS NULL AND purpose = 'supplier_payment' AND leg_role IS NULL AND direction = 'out')\nOR (supplier_payment_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND purpose = 'supplier_payment_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements",
                sql: "purpose IN ('internal_transfer', 'transfer_correction', 'customer_receipt', 'receipt_correction', 'supplier_payment', 'supplier_payment_correction')");

            migrationBuilder.CreateIndex(
                name: "finance_supplier_payment_corrections_actor_key_uq",
                schema: "finance",
                table: "supplier_payment_corrections",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_supplier_payment_corrections_target_correction_uq",
                schema: "finance",
                table: "supplier_payment_corrections",
                column: "target_correction_id",
                unique: true,
                filter: "target_correction_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "finance_supplier_payment_corrections_target_payment_uq",
                schema: "finance",
                table: "supplier_payment_corrections",
                column: "target_payment_id",
                unique: true,
                filter: "target_payment_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payment_corrections_obligation_id",
                schema: "finance",
                table: "supplier_payment_corrections",
                column: "obligation_id");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payment_corrections_replacement_account_id",
                schema: "finance",
                table: "supplier_payment_corrections",
                column: "replacement_account_id");

            migrationBuilder.AddForeignKey(
                name: "finance_movements_supplier_payment_correction_id_fkey",
                schema: "finance",
                table: "movements",
                column: "supplier_payment_correction_id",
                principalSchema: "finance",
                principalTable: "supplier_payment_corrections",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(
                """
                CREATE FUNCTION finance.effective_supplier_applied(p_obligation uuid)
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
                    RETURN v_total;
                END;
                $$;

                CREATE OR REPLACE FUNCTION finance.reject_supplier_payable_overpayment()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_kind text;
                    v_payable numeric;
                    v_applied numeric;
                BEGIN
                    SELECT kind INTO v_kind FROM finance.obligations WHERE id = NEW.obligation_id;
                    IF v_kind IS DISTINCT FROM 'supplier_payable' THEN
                        RETURN NULL;
                    END IF;

                    UPDATE finance.obligations
                    SET payment_epoch = payment_epoch + 1
                    WHERE id = NEW.obligation_id;

                    SELECT COALESCE(SUM(delta), 0) INTO v_payable
                    FROM finance.obligation_adjustments
                    WHERE obligation_id = NEW.obligation_id;

                    SELECT finance.effective_supplier_applied(NEW.obligation_id) INTO v_applied;

                    IF v_applied < 0 OR v_payable < v_applied THEN
                        RAISE EXCEPTION 'Supplier payments exceed the payable.' USING ERRCODE = '23514';
                    END IF;

                    RETURN NULL;
                END;
                $$;

                CREATE FUNCTION finance.reject_supplier_payment_correction_change()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'A supplier-payment correction cannot be changed.' USING ERRCODE = '23514';
                END;
                $$;

                CREATE TRIGGER finance_supplier_payment_corrections_seal
                BEFORE UPDATE OR DELETE ON finance.supplier_payment_corrections
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_payment_correction_change();

                CREATE TRIGGER finance_supplier_payment_corrections_capacity
                AFTER INSERT ON finance.supplier_payment_corrections
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_payable_overpayment();

                CREATE OR REPLACE FUNCTION finance.reject_supplier_payment_mismatch()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_row jsonb;
                    v_payment_id uuid;
                    v_payment finance.supplier_payments%ROWTYPE;
                    v_applications integer;
                    v_movements integer;
                BEGIN
                    v_row := to_jsonb(NEW);
                    v_payment_id := CASE TG_TABLE_NAME
                        WHEN 'supplier_payments' THEN (v_row->>'id')::uuid
                        WHEN 'supplier_payment_applications' THEN (v_row->>'payment_id')::uuid
                        WHEN 'movements' THEN (v_row->>'supplier_payment_id')::uuid
                        ELSE NULL
                    END;
                    IF v_payment_id IS NULL THEN
                        RETURN NULL;
                    END IF;

                    SELECT * INTO v_payment FROM finance.supplier_payments WHERE id = v_payment_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'A supplier payment, its application and its movement must agree.' USING ERRCODE = '23514';
                    END IF;

                    SELECT COUNT(*) INTO v_applications
                    FROM finance.supplier_payment_applications
                    WHERE payment_id = v_payment.id;
                    SELECT COUNT(*) INTO v_movements
                    FROM finance.movements
                    WHERE supplier_payment_id = v_payment.id;
                    IF v_applications <> 1 OR v_movements <> 1 THEN
                        RAISE EXCEPTION 'A supplier payment, its application and its movement must agree.' USING ERRCODE = '23514';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM finance.supplier_payment_applications application
                        JOIN finance.obligations obligation ON obligation.id = application.obligation_id
                        WHERE application.payment_id = v_payment.id
                          AND (
                              application.obligation_id IS DISTINCT FROM v_payment.obligation_id
                              OR application.amount IS DISTINCT FROM v_payment.amount
                              OR application.currency IS DISTINCT FROM v_payment.currency
                              OR obligation.kind IS DISTINCT FROM 'supplier_payable'
                              OR obligation.owner_id IS DISTINCT FROM v_payment.purchase_id
                          )
                    ) THEN
                        RAISE EXCEPTION 'A supplier payment, its application and its movement must agree.' USING ERRCODE = '23514';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM finance.movements movement
                        WHERE movement.supplier_payment_id = v_payment.id
                          AND (
                              movement.account_id IS DISTINCT FROM v_payment.account_id
                              OR movement.amount IS DISTINCT FROM v_payment.amount
                              OR movement.currency IS DISTINCT FROM v_payment.currency
                              OR movement.business_on IS DISTINCT FROM v_payment.business_on
                              OR movement.direction IS DISTINCT FROM 'out'
                              OR movement.purpose IS DISTINCT FROM 'supplier_payment'
                              OR movement.transfer_id IS NOT NULL
                              OR movement.correction_id IS NOT NULL
                              OR movement.receipt_id IS NOT NULL
                              OR movement.receipt_correction_id IS NOT NULL
                              OR movement.supplier_payment_correction_id IS NOT NULL
                              OR movement.leg_role IS NOT NULL
                          )
                    ) THEN
                        RAISE EXCEPTION 'A supplier payment, its application and its movement must agree.' USING ERRCODE = '23514';
                    END IF;

                    RETURN NULL;
                END;
                $$;

                CREATE FUNCTION finance.reject_supplier_payment_correction_mismatch()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_row jsonb;
                    v_id uuid;
                    v_correction finance.supplier_payment_corrections%ROWTYPE;
                    v_root finance.supplier_payments%ROWTYPE;
                    v_parent finance.supplier_payment_corrections%ROWTYPE;
                    v_account uuid;
                    v_amount numeric;
                    v_date date;
                    v_offsets integer;
                    v_replacements integer;
                BEGIN
                    v_row := to_jsonb(NEW);
                    v_id := CASE TG_TABLE_NAME
                        WHEN 'supplier_payment_corrections' THEN (v_row->>'id')::uuid
                        WHEN 'movements' THEN (v_row->>'supplier_payment_correction_id')::uuid
                        ELSE NULL
                    END;
                    IF v_id IS NULL THEN
                        RETURN NULL;
                    END IF;

                    SELECT * INTO v_correction FROM finance.supplier_payment_corrections WHERE id = v_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'A supplier-payment correction does not match its movements.' USING ERRCODE = '23514';
                    END IF;

                    IF v_correction.target_correction_id IS NOT NULL AND v_correction.target_correction_id = v_correction.id THEN
                        RAISE EXCEPTION 'A supplier-payment correction does not match its movements.' USING ERRCODE = '23514';
                    END IF;

                    IF v_correction.target_payment_id IS NOT NULL THEN
                        SELECT * INTO v_root FROM finance.supplier_payments WHERE id = v_correction.target_payment_id;
                        IF NOT FOUND
                           OR v_root.obligation_id IS DISTINCT FROM v_correction.obligation_id
                           OR v_root.purchase_id IS DISTINCT FROM v_correction.purchase_id THEN
                            RAISE EXCEPTION 'A supplier-payment correction does not match its movements.' USING ERRCODE = '23514';
                        END IF;
                        v_account := v_root.account_id;
                        v_amount := v_root.amount;
                        v_date := v_root.business_on;
                    ELSE
                        SELECT * INTO v_parent FROM finance.supplier_payment_corrections WHERE id = v_correction.target_correction_id;
                        IF NOT FOUND
                           OR v_parent.action IS DISTINCT FROM 'replace'
                           OR v_parent.obligation_id IS DISTINCT FROM v_correction.obligation_id
                           OR v_parent.purchase_id IS DISTINCT FROM v_correction.purchase_id THEN
                            RAISE EXCEPTION 'A supplier-payment correction does not match its movements.' USING ERRCODE = '23514';
                        END IF;
                        v_account := v_parent.replacement_account_id;
                        v_amount := v_parent.replacement_amount;
                        v_date := v_parent.replacement_business_on;
                    END IF;

                    SELECT COUNT(*) INTO v_offsets
                    FROM finance.movements
                    WHERE supplier_payment_correction_id = v_correction.id AND leg_role = 'offset';
                    SELECT COUNT(*) INTO v_replacements
                    FROM finance.movements
                    WHERE supplier_payment_correction_id = v_correction.id AND leg_role = 'replacement';

                    IF v_correction.action = 'void' THEN
                        IF v_offsets <> 1 OR v_replacements <> 0 THEN
                            RAISE EXCEPTION 'A supplier-payment correction does not match its movements.' USING ERRCODE = '23514';
                        END IF;
                    ELSIF v_correction.action = 'replace' THEN
                        IF v_offsets <> 1 OR v_replacements <> 1 THEN
                            RAISE EXCEPTION 'A supplier-payment correction does not match its movements.' USING ERRCODE = '23514';
                        END IF;
                    ELSE
                        RAISE EXCEPTION 'A supplier-payment correction does not match its movements.' USING ERRCODE = '23514';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM finance.movements movement
                        WHERE movement.supplier_payment_correction_id = v_correction.id
                          AND movement.leg_role = 'offset'
                          AND (
                              movement.account_id IS DISTINCT FROM v_account
                              OR movement.amount IS DISTINCT FROM v_amount
                              OR movement.business_on IS DISTINCT FROM v_date
                              OR movement.currency IS DISTINCT FROM 'AMD'
                              OR movement.direction IS DISTINCT FROM 'in'
                              OR movement.purpose IS DISTINCT FROM 'supplier_payment_correction'
                          )
                    ) THEN
                        RAISE EXCEPTION 'A supplier-payment correction does not match its movements.' USING ERRCODE = '23514';
                    END IF;

                    IF v_correction.action = 'replace' AND EXISTS (
                        SELECT 1
                        FROM finance.movements movement
                        WHERE movement.supplier_payment_correction_id = v_correction.id
                          AND movement.leg_role = 'replacement'
                          AND (
                              movement.account_id IS DISTINCT FROM v_correction.replacement_account_id
                              OR movement.amount IS DISTINCT FROM v_correction.replacement_amount
                              OR movement.business_on IS DISTINCT FROM v_correction.replacement_business_on
                              OR movement.currency IS DISTINCT FROM 'AMD'
                              OR movement.direction IS DISTINCT FROM 'out'
                              OR movement.purpose IS DISTINCT FROM 'supplier_payment_correction'
                          )
                    ) THEN
                        RAISE EXCEPTION 'A supplier-payment correction does not match its movements.' USING ERRCODE = '23514';
                    END IF;

                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER finance_supplier_payment_corrections_shape_ck
                AFTER INSERT ON finance.supplier_payment_corrections
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_payment_correction_mismatch();

                CREATE CONSTRAINT TRIGGER finance_movements_supplier_payment_correction_shape_ck
                AFTER INSERT ON finance.movements
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                WHEN (NEW.supplier_payment_correction_id IS NOT NULL)
                EXECUTE FUNCTION finance.reject_supplier_payment_correction_mismatch();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_movements_supplier_payment_correction_shape_ck ON finance.movements;
                DROP TRIGGER IF EXISTS finance_supplier_payment_corrections_capacity ON finance.supplier_payment_corrections;
                DROP TRIGGER IF EXISTS finance_supplier_payment_corrections_shape_ck ON finance.supplier_payment_corrections;
                DROP TRIGGER IF EXISTS finance_supplier_payment_corrections_seal ON finance.supplier_payment_corrections;

                CREATE OR REPLACE FUNCTION finance.reject_supplier_payable_overpayment()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_kind text;
                    v_payable numeric;
                    v_applied numeric;
                BEGIN
                    SELECT kind INTO v_kind FROM finance.obligations WHERE id = NEW.obligation_id;
                    IF v_kind IS DISTINCT FROM 'supplier_payable' THEN
                        RETURN NULL;
                    END IF;

                    UPDATE finance.obligations
                    SET payment_epoch = payment_epoch + 1
                    WHERE id = NEW.obligation_id;

                    SELECT COALESCE(SUM(delta), 0) INTO v_payable
                    FROM finance.obligation_adjustments
                    WHERE obligation_id = NEW.obligation_id;

                    SELECT COALESCE(SUM(amount), 0) INTO v_applied
                    FROM finance.supplier_payment_applications
                    WHERE obligation_id = NEW.obligation_id;

                    IF v_applied < 0 OR v_payable < v_applied THEN
                        RAISE EXCEPTION 'Supplier payments exceed the payable.' USING ERRCODE = '23514';
                    END IF;

                    RETURN NULL;
                END;
                $$;

                CREATE OR REPLACE FUNCTION finance.reject_supplier_payment_mismatch()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_row jsonb;
                    v_payment_id uuid;
                    v_payment finance.supplier_payments%ROWTYPE;
                    v_applications integer;
                    v_movements integer;
                BEGIN
                    v_row := to_jsonb(NEW);
                    v_payment_id := CASE TG_TABLE_NAME
                        WHEN 'supplier_payments' THEN (v_row->>'id')::uuid
                        WHEN 'supplier_payment_applications' THEN (v_row->>'payment_id')::uuid
                        WHEN 'movements' THEN (v_row->>'supplier_payment_id')::uuid
                        ELSE NULL
                    END;
                    IF v_payment_id IS NULL THEN
                        RETURN NULL;
                    END IF;

                    SELECT * INTO v_payment FROM finance.supplier_payments WHERE id = v_payment_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'A supplier payment, its application and its movement must agree.' USING ERRCODE = '23514';
                    END IF;

                    SELECT COUNT(*) INTO v_applications
                    FROM finance.supplier_payment_applications
                    WHERE payment_id = v_payment.id;
                    SELECT COUNT(*) INTO v_movements
                    FROM finance.movements
                    WHERE supplier_payment_id = v_payment.id;
                    IF v_applications <> 1 OR v_movements <> 1 THEN
                        RAISE EXCEPTION 'A supplier payment, its application and its movement must agree.' USING ERRCODE = '23514';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM finance.supplier_payment_applications application
                        JOIN finance.obligations obligation ON obligation.id = application.obligation_id
                        WHERE application.payment_id = v_payment.id
                          AND (
                              application.obligation_id IS DISTINCT FROM v_payment.obligation_id
                              OR application.amount IS DISTINCT FROM v_payment.amount
                              OR application.currency IS DISTINCT FROM v_payment.currency
                              OR obligation.kind IS DISTINCT FROM 'supplier_payable'
                              OR obligation.owner_id IS DISTINCT FROM v_payment.purchase_id
                          )
                    ) THEN
                        RAISE EXCEPTION 'A supplier payment, its application and its movement must agree.' USING ERRCODE = '23514';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM finance.movements movement
                        WHERE movement.supplier_payment_id = v_payment.id
                          AND (
                              movement.account_id IS DISTINCT FROM v_payment.account_id
                              OR movement.amount IS DISTINCT FROM v_payment.amount
                              OR movement.currency IS DISTINCT FROM v_payment.currency
                              OR movement.business_on IS DISTINCT FROM v_payment.business_on
                              OR movement.direction IS DISTINCT FROM 'out'
                              OR movement.purpose IS DISTINCT FROM 'supplier_payment'
                              OR movement.transfer_id IS NOT NULL
                              OR movement.correction_id IS NOT NULL
                              OR movement.receipt_id IS NOT NULL
                              OR movement.receipt_correction_id IS NOT NULL
                              OR movement.leg_role IS NOT NULL
                          )
                    ) THEN
                        RAISE EXCEPTION 'A supplier payment, its application and its movement must agree.' USING ERRCODE = '23514';
                    END IF;

                    RETURN NULL;
                END;
                $$;

                DROP FUNCTION IF EXISTS finance.effective_supplier_applied(uuid);
                DROP FUNCTION IF EXISTS finance.reject_supplier_payment_correction_mismatch();
                DROP FUNCTION IF EXISTS finance.reject_supplier_payment_correction_change();
                """);

            migrationBuilder.DropForeignKey(
                name: "finance_movements_supplier_payment_correction_id_fkey",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropTable(
                name: "supplier_payment_corrections",
                schema: "finance");

            migrationBuilder.DropIndex(
                name: "finance_movements_supplier_payment_correction_role_uq",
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
                name: "supplier_payment_correction_id",
                schema: "finance",
                table: "movements");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements",
                sql: "(transfer_id IS NOT NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND purpose = 'internal_transfer' AND leg_role IS NULL)\nOR (correction_id IS NOT NULL AND transfer_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND purpose = 'transfer_correction' AND leg_role IN ('offset_source', 'offset_destination', 'replacement_source', 'replacement_destination'))\nOR (receipt_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND purpose = 'customer_receipt' AND leg_role IS NULL AND direction = 'in')\nOR (receipt_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND supplier_payment_id IS NULL AND purpose = 'receipt_correction' AND leg_role = 'offset' AND direction = 'out')\nOR (supplier_payment_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND purpose = 'supplier_payment' AND leg_role IS NULL AND direction = 'out')");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements",
                sql: "purpose IN ('internal_transfer', 'transfer_correction', 'customer_receipt', 'receipt_correction', 'supplier_payment')");
        }
    }
}
