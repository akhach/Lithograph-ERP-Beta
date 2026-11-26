using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplierRefunds : Migration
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
                name: "supplier_refund_correction_id",
                schema: "finance",
                table: "movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "supplier_refund_id",
                schema: "finance",
                table: "movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "supplier_refunds",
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
                    table.PrimaryKey("PK_supplier_refunds", x => x.id);
                    table.CheckConstraint("finance_supplier_refunds_amount_ck", "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("finance_supplier_refunds_currency_ck", "currency = 'AMD'");
                    table.ForeignKey(
                        name: "finance_supplier_refunds_account_id_fkey",
                        column: x => x.account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_supplier_refunds_advance_id_fkey",
                        column: x => x.advance_id,
                        principalSchema: "finance",
                        principalTable: "supplier_advances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_refund_corrections",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_refund_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("PK_supplier_refund_corrections", x => x.id);
                    table.CheckConstraint("finance_supplier_refund_corrections_action_ck", "action IN ('void', 'replace')");
                    table.CheckConstraint("finance_supplier_refund_corrections_declaration_ck", "declaration = 'This corrects a recording mistake. It does not mean the money moved again.'");
                    table.CheckConstraint("finance_supplier_refund_corrections_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
                    table.CheckConstraint("finance_supplier_refund_corrections_replacement_ck", "(action = 'void' AND replacement_account_id IS NULL AND replacement_amount IS NULL AND replacement_currency IS NULL AND replacement_business_on IS NULL)\nOR (action = 'replace' AND replacement_account_id IS NOT NULL AND replacement_currency = 'AMD' AND replacement_business_on IS NOT NULL AND replacement_amount = trunc(replacement_amount) AND replacement_amount BETWEEN 1 AND 999999999999)");
                    table.CheckConstraint("finance_supplier_refund_corrections_target_ck", "(target_refund_id IS NOT NULL AND target_correction_id IS NULL) OR (target_refund_id IS NULL AND target_correction_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "finance_supplier_refund_corrections_replacement_account_id_fkey",
                        column: x => x.replacement_account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_supplier_refund_corrections_target_correction_id_fkey",
                        column: x => x.target_correction_id,
                        principalSchema: "finance",
                        principalTable: "supplier_refund_corrections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_supplier_refund_corrections_target_refund_id_fkey",
                        column: x => x.target_refund_id,
                        principalSchema: "finance",
                        principalTable: "supplier_refunds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "finance_movements_supplier_refund_correction_role_uq",
                schema: "finance",
                table: "movements",
                columns: new[] { "supplier_refund_correction_id", "leg_role" },
                unique: true,
                filter: "supplier_refund_correction_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "finance_movements_supplier_refund_uq",
                schema: "finance",
                table: "movements",
                column: "supplier_refund_id",
                unique: true,
                filter: "supplier_refund_id IS NOT NULL");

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

            migrationBuilder.CreateIndex(
                name: "finance_supplier_refund_corrections_actor_key_uq",
                schema: "finance",
                table: "supplier_refund_corrections",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_supplier_refund_corrections_target_correction_uq",
                schema: "finance",
                table: "supplier_refund_corrections",
                column: "target_correction_id",
                unique: true,
                filter: "target_correction_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "finance_supplier_refund_corrections_target_refund_uq",
                schema: "finance",
                table: "supplier_refund_corrections",
                column: "target_refund_id",
                unique: true,
                filter: "target_refund_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_refund_corrections_replacement_account_id",
                schema: "finance",
                table: "supplier_refund_corrections",
                column: "replacement_account_id");

            migrationBuilder.CreateIndex(
                name: "finance_supplier_refunds_actor_key_uq",
                schema: "finance",
                table: "supplier_refunds",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_supplier_refunds_advance_idx",
                schema: "finance",
                table: "supplier_refunds",
                column: "advance_id");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_refunds_account_id",
                schema: "finance",
                table: "supplier_refunds",
                column: "account_id");

            migrationBuilder.AddForeignKey(
                name: "finance_movements_supplier_refund_correction_id_fkey",
                schema: "finance",
                table: "movements",
                column: "supplier_refund_correction_id",
                principalSchema: "finance",
                principalTable: "supplier_refund_corrections",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "finance_movements_supplier_refund_id_fkey",
                schema: "finance",
                table: "movements",
                column: "supplier_refund_id",
                principalSchema: "finance",
                principalTable: "supplier_refunds",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(
                """
                CREATE FUNCTION finance.reject_supplier_refund_change()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'A supplier refund cannot be changed.' USING ERRCODE = '23514';
                END;
                $$;

                CREATE TRIGGER finance_supplier_refunds_seal
                BEFORE UPDATE OR DELETE ON finance.supplier_refunds
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_refund_change();

                CREATE TRIGGER finance_supplier_refund_corrections_seal
                BEFORE UPDATE OR DELETE ON finance.supplier_refund_corrections
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_refund_change();

                CREATE FUNCTION finance.reject_supplier_refund_mismatch()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_id uuid;
                    v_count integer;
                BEGIN
                    IF TG_TABLE_NAME = 'movements' THEN
                        v_id := NEW.supplier_refund_id;
                    ELSE
                        v_id := NEW.id;
                    END IF;

                    SELECT COUNT(*) INTO v_count
                    FROM finance.movements AS movement
                    JOIN finance.supplier_refunds AS refund ON refund.id = movement.supplier_refund_id
                    WHERE movement.supplier_refund_id = v_id
                      AND movement.account_id = refund.account_id
                      AND movement.amount = refund.amount
                      AND movement.currency = refund.currency
                      AND movement.business_on = refund.business_on
                      AND movement.direction = 'in'
                      AND movement.purpose = 'supplier_refund'
                      AND movement.leg_role IS NULL;

                    IF v_count <> 1 THEN
                        RAISE EXCEPTION 'A supplier refund does not match its movement.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER finance_supplier_refunds_shape_ck
                AFTER INSERT ON finance.supplier_refunds
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_refund_mismatch();

                CREATE CONSTRAINT TRIGGER finance_movements_supplier_refund_shape_ck
                AFTER INSERT ON finance.movements
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                WHEN (NEW.supplier_refund_id IS NOT NULL)
                EXECUTE FUNCTION finance.reject_supplier_refund_mismatch();

                CREATE FUNCTION finance.reject_supplier_refund_correction_mismatch()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_id uuid;
                    v_correction finance.supplier_refund_corrections%ROWTYPE;
                    v_account uuid;
                    v_amount numeric;
                    v_date date;
                    v_offset integer;
                    v_replacement integer;
                    v_rows integer;
                BEGIN
                    IF TG_TABLE_NAME = 'movements' THEN
                        v_id := NEW.supplier_refund_correction_id;
                    ELSE
                        v_id := NEW.id;
                    END IF;

                    SELECT * INTO v_correction FROM finance.supplier_refund_corrections WHERE id = v_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'A supplier-refund correction does not match its movements.' USING ERRCODE = '23514';
                    END IF;

                    IF v_correction.target_refund_id IS NOT NULL THEN
                        SELECT account_id, amount, business_on INTO v_account, v_amount, v_date
                        FROM finance.supplier_refunds WHERE id = v_correction.target_refund_id;
                    ELSE
                        SELECT replacement_account_id, replacement_amount, replacement_business_on
                        INTO v_account, v_amount, v_date
                        FROM finance.supplier_refund_corrections WHERE id = v_correction.target_correction_id;
                    END IF;

                    SELECT COUNT(*) INTO v_offset
                    FROM finance.movements
                    WHERE supplier_refund_correction_id = v_id
                      AND leg_role = 'offset'
                      AND direction = 'out'
                      AND purpose = 'supplier_refund_correction'
                      AND account_id = v_account
                      AND amount = v_amount
                      AND business_on = v_date
                      AND currency = 'AMD';

                    SELECT COUNT(*) INTO v_replacement
                    FROM finance.movements
                    WHERE supplier_refund_correction_id = v_id
                      AND leg_role = 'replacement'
                      AND direction = 'in'
                      AND purpose = 'supplier_refund_correction'
                      AND account_id = v_correction.replacement_account_id
                      AND amount = v_correction.replacement_amount
                      AND business_on = v_correction.replacement_business_on
                      AND currency = 'AMD';

                    SELECT COUNT(*) INTO v_rows
                    FROM finance.movements
                    WHERE supplier_refund_correction_id = v_id;

                    IF v_correction.action = 'void' THEN
                        IF v_offset <> 1 OR v_replacement <> 0 OR v_rows <> 1 THEN
                            RAISE EXCEPTION 'A supplier-refund correction does not match its movements.' USING ERRCODE = '23514';
                        END IF;
                    ELSIF v_offset <> 1 OR v_replacement <> 1 OR v_rows <> 2 THEN
                        RAISE EXCEPTION 'A supplier-refund correction does not match its movements.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER finance_supplier_refund_corrections_shape_ck
                AFTER INSERT ON finance.supplier_refund_corrections
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_refund_correction_mismatch();

                CREATE CONSTRAINT TRIGGER finance_movements_supplier_refund_correction_shape_ck
                AFTER INSERT ON finance.movements
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                WHEN (NEW.supplier_refund_correction_id IS NOT NULL)
                EXECUTE FUNCTION finance.reject_supplier_refund_correction_mismatch();

                CREATE FUNCTION finance.effective_supplier_refunds(p_advance uuid)
                RETURNS numeric
                LANGUAGE plpgsql
                STABLE
                AS $$
                DECLARE
                    v_refund record;
                    v_amount numeric;
                    v_target uuid;
                    v_from_refund boolean;
                    v_void boolean;
                    v_guard integer;
                    v_correction finance.supplier_refund_corrections%ROWTYPE;
                    v_total numeric := 0;
                BEGIN
                    FOR v_refund IN
                        SELECT id, amount FROM finance.supplier_refunds WHERE advance_id = p_advance
                    LOOP
                        v_amount := v_refund.amount;
                        v_target := v_refund.id;
                        v_from_refund := true;
                        v_void := false;
                        v_guard := 0;
                        LOOP
                            IF v_from_refund THEN
                                SELECT * INTO v_correction
                                FROM finance.supplier_refund_corrections
                                WHERE target_refund_id = v_target;
                            ELSE
                                SELECT * INTO v_correction
                                FROM finance.supplier_refund_corrections
                                WHERE target_correction_id = v_target;
                            END IF;
                            EXIT WHEN NOT FOUND;
                            v_guard := v_guard + 1;
                            IF v_guard > 64 THEN
                                RAISE EXCEPTION 'A supplier-refund correction chain cannot cycle.' USING ERRCODE = '23514';
                            END IF;
                            IF v_correction.action = 'void' THEN
                                v_void := true;
                                EXIT;
                            END IF;
                            v_amount := v_correction.replacement_amount;
                            v_target := v_correction.id;
                            v_from_refund := false;
                        END LOOP;
                        IF NOT v_void THEN
                            v_total := v_total + COALESCE(v_amount, 0);
                        END IF;
                    END LOOP;
                    RETURN v_total;
                END;
                $$;

                CREATE FUNCTION finance.reject_supplier_refund_capacity()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    UPDATE finance.supplier_advance_epochs
                    SET epoch = epoch + 1
                    WHERE advance_id = NEW.advance_id;

                    IF finance.unreleased_supplier_advance(NEW.advance_id) + finance.effective_supplier_refunds(NEW.advance_id)
                        > finance.effective_supplier_advance(NEW.advance_id) THEN
                        RAISE EXCEPTION 'This refund is more than the advance still available.';
                    END IF;
                    RETURN NULL;
                END;
                $$;

                CREATE TRIGGER finance_supplier_refunds_capacity
                AFTER INSERT ON finance.supplier_refunds
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_refund_capacity();

                CREATE FUNCTION finance.reject_supplier_refund_correction_capacity()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_refund uuid;
                    v_advance uuid;
                    v_cursor uuid;
                    v_guard integer := 0;
                    v_parent finance.supplier_refund_corrections%ROWTYPE;
                BEGIN
                    IF NEW.target_refund_id IS NOT NULL THEN
                        v_refund := NEW.target_refund_id;
                    ELSE
                        v_cursor := NEW.target_correction_id;
                        LOOP
                            SELECT * INTO v_parent FROM finance.supplier_refund_corrections WHERE id = v_cursor;
                            IF NOT FOUND THEN
                                RAISE EXCEPTION 'A supplier-refund correction is missing its record.' USING ERRCODE = '23514';
                            END IF;
                            IF v_parent.target_refund_id IS NOT NULL THEN
                                v_refund := v_parent.target_refund_id;
                                EXIT;
                            END IF;
                            v_cursor := v_parent.target_correction_id;
                            v_guard := v_guard + 1;
                            IF v_guard > 64 THEN
                                RAISE EXCEPTION 'A supplier-refund correction chain cannot cycle.' USING ERRCODE = '23514';
                            END IF;
                        END LOOP;
                    END IF;

                    SELECT advance_id INTO v_advance FROM finance.supplier_refunds WHERE id = v_refund;
                    UPDATE finance.supplier_advance_epochs
                    SET epoch = epoch + 1
                    WHERE advance_id = v_advance;

                    IF finance.unreleased_supplier_advance(v_advance) + finance.effective_supplier_refunds(v_advance)
                        > finance.effective_supplier_advance(v_advance) THEN
                        RAISE EXCEPTION 'This replacement is more than the advance still available.';
                    END IF;
                    RETURN NULL;
                END;
                $$;

                CREATE TRIGGER finance_supplier_refund_corrections_capacity
                AFTER INSERT ON finance.supplier_refund_corrections
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_refund_correction_capacity();

                CREATE OR REPLACE FUNCTION finance.reject_supplier_advance_overapplication()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_applied numeric;
                    v_effective numeric;
                    v_refunded numeric;
                BEGIN
                    UPDATE finance.supplier_advance_epochs
                    SET epoch = epoch + 1
                    WHERE advance_id = NEW.advance_id;

                    v_effective := finance.effective_supplier_advance(NEW.advance_id);
                    v_applied := finance.unreleased_supplier_advance(NEW.advance_id);
                    v_refunded := finance.effective_supplier_refunds(NEW.advance_id);
                    IF v_applied + v_refunded > v_effective THEN
                        RAISE EXCEPTION 'Supplier advance applications exceed the advance.';
                    END IF;
                    RETURN NULL;
                END;
                $$;

                CREATE OR REPLACE FUNCTION finance.reject_supplier_advance_correction_capacity()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_advance uuid;
                    v_cursor uuid;
                    v_guard integer := 0;
                    v_parent finance.supplier_advance_corrections%ROWTYPE;
                    v_applied numeric;
                    v_refunded numeric;
                    v_effective numeric;
                BEGIN
                    IF NEW.target_advance_id IS NOT NULL THEN
                        v_advance := NEW.target_advance_id;
                    ELSE
                        v_cursor := NEW.target_correction_id;
                        LOOP
                            SELECT * INTO v_parent FROM finance.supplier_advance_corrections WHERE id = v_cursor;
                            IF NOT FOUND THEN
                                RAISE EXCEPTION 'A supplier-advance correction is missing its record.' USING ERRCODE = '23514';
                            END IF;
                            IF v_parent.target_advance_id IS NOT NULL THEN
                                v_advance := v_parent.target_advance_id;
                                EXIT;
                            END IF;
                            v_cursor := v_parent.target_correction_id;
                            v_guard := v_guard + 1;
                            IF v_guard > 64 THEN
                                RAISE EXCEPTION 'A supplier-advance correction chain cannot cycle.' USING ERRCODE = '23514';
                            END IF;
                        END LOOP;
                    END IF;

                    UPDATE finance.supplier_advance_epochs
                    SET epoch = epoch + 1
                    WHERE advance_id = v_advance;

                    v_applied := finance.unreleased_supplier_advance(v_advance);
                    v_refunded := finance.effective_supplier_refunds(v_advance);
                    v_effective := finance.effective_supplier_advance(v_advance);
                    IF v_applied + v_refunded > v_effective THEN
                        IF v_refunded > 0 THEN
                            RAISE EXCEPTION 'This correction would reduce the advance below the amount still applied and already refunded.';
                        ELSE
                            RAISE EXCEPTION 'This correction would reduce the advance below the amount still applied.';
                        END IF;
                    END IF;
                    RETURN NULL;
                END;
                $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_supplier_refunds_seal ON finance.supplier_refunds;
                DROP TRIGGER IF EXISTS finance_supplier_refunds_shape_ck ON finance.supplier_refunds;
                DROP TRIGGER IF EXISTS finance_supplier_refunds_capacity ON finance.supplier_refunds;
                DROP TRIGGER IF EXISTS finance_supplier_refund_corrections_seal ON finance.supplier_refund_corrections;
                DROP TRIGGER IF EXISTS finance_supplier_refund_corrections_shape_ck ON finance.supplier_refund_corrections;
                DROP TRIGGER IF EXISTS finance_supplier_refund_corrections_capacity ON finance.supplier_refund_corrections;
                DROP TRIGGER IF EXISTS finance_movements_supplier_refund_shape_ck ON finance.movements;
                DROP TRIGGER IF EXISTS finance_movements_supplier_refund_correction_shape_ck ON finance.movements;

                CREATE OR REPLACE FUNCTION finance.reject_supplier_advance_overapplication()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_applied numeric;
                    v_effective numeric;
                BEGIN
                    UPDATE finance.supplier_advance_epochs
                    SET epoch = epoch + 1
                    WHERE advance_id = NEW.advance_id;

                    v_effective := finance.effective_supplier_advance(NEW.advance_id);
                    v_applied := finance.unreleased_supplier_advance(NEW.advance_id);
                    IF v_applied > v_effective THEN
                        RAISE EXCEPTION 'Supplier advance applications exceed the advance.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END;
                $$;

                CREATE OR REPLACE FUNCTION finance.reject_supplier_advance_correction_capacity()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_advance uuid;
                    v_cursor uuid;
                    v_guard integer := 0;
                    v_parent finance.supplier_advance_corrections%ROWTYPE;
                BEGIN
                    IF NEW.target_advance_id IS NOT NULL THEN
                        v_advance := NEW.target_advance_id;
                    ELSE
                        v_cursor := NEW.target_correction_id;
                        LOOP
                            SELECT * INTO v_parent FROM finance.supplier_advance_corrections WHERE id = v_cursor;
                            IF NOT FOUND THEN
                                RAISE EXCEPTION 'A supplier-advance correction is missing its record.' USING ERRCODE = '23514';
                            END IF;
                            IF v_parent.target_advance_id IS NOT NULL THEN
                                v_advance := v_parent.target_advance_id;
                                EXIT;
                            END IF;
                            v_cursor := v_parent.target_correction_id;
                            v_guard := v_guard + 1;
                            IF v_guard > 64 THEN
                                RAISE EXCEPTION 'A supplier-advance correction chain cannot cycle.' USING ERRCODE = '23514';
                            END IF;
                        END LOOP;
                    END IF;

                    UPDATE finance.supplier_advance_epochs
                    SET epoch = epoch + 1
                    WHERE advance_id = v_advance;

                    IF finance.unreleased_supplier_advance(v_advance) > finance.effective_supplier_advance(v_advance) THEN
                        RAISE EXCEPTION 'This correction would reduce the advance below the amount still applied.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END;
                $$;

                DROP FUNCTION IF EXISTS finance.reject_supplier_refund_correction_capacity();
                DROP FUNCTION IF EXISTS finance.reject_supplier_refund_capacity();
                DROP FUNCTION IF EXISTS finance.effective_supplier_refunds(uuid);
                DROP FUNCTION IF EXISTS finance.reject_supplier_refund_correction_mismatch();
                DROP FUNCTION IF EXISTS finance.reject_supplier_refund_mismatch();
                DROP FUNCTION IF EXISTS finance.reject_supplier_refund_change();
                """);

            migrationBuilder.DropForeignKey(
                name: "finance_movements_supplier_refund_correction_id_fkey",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropForeignKey(
                name: "finance_movements_supplier_refund_id_fkey",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropTable(
                name: "supplier_refund_corrections",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "supplier_refunds",
                schema: "finance");

            migrationBuilder.DropIndex(
                name: "finance_movements_supplier_refund_correction_role_uq",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropIndex(
                name: "finance_movements_supplier_refund_uq",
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
                name: "supplier_refund_correction_id",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropColumn(
                name: "supplier_refund_id",
                schema: "finance",
                table: "movements");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements",
                sql: "(transfer_id IS NOT NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND purpose = 'internal_transfer' AND leg_role IS NULL)\nOR (correction_id IS NOT NULL AND transfer_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND purpose = 'transfer_correction' AND leg_role IN ('offset_source', 'offset_destination', 'replacement_source', 'replacement_destination'))\nOR (receipt_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND purpose = 'customer_receipt' AND leg_role IS NULL AND direction = 'in')\nOR (receipt_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND purpose = 'receipt_correction' AND leg_role = 'offset' AND direction = 'out')\nOR (supplier_payment_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND purpose = 'supplier_payment' AND leg_role IS NULL AND direction = 'out')\nOR (supplier_payment_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND purpose = 'supplier_payment_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\nOR (supplier_advance_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_correction_id IS NULL AND purpose = 'supplier_advance' AND leg_role IS NULL AND direction = 'out')\nOR (supplier_advance_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND purpose = 'supplier_advance_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements",
                sql: "purpose IN ('internal_transfer', 'transfer_correction', 'customer_receipt', 'receipt_correction', 'supplier_payment', 'supplier_payment_correction', 'supplier_advance', 'supplier_advance_correction')");
        }
    }
}
