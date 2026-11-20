using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplierAdvances : Migration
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
                name: "supplier_advance_correction_id",
                schema: "finance",
                table: "movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "supplier_advance_id",
                schema: "finance",
                table: "movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "supplier_advances",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_supplier_advances", x => x.id);
                    table.CheckConstraint("finance_supplier_advances_amount_ck", "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("finance_supplier_advances_currency_ck", "currency = 'AMD'");
                    table.ForeignKey(
                        name: "finance_supplier_advances_account_id_fkey",
                        column: x => x.account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_advance_applications",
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
                    table.PrimaryKey("PK_supplier_advance_applications", x => x.id);
                    table.CheckConstraint("finance_supplier_advance_applications_amount_ck", "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("finance_supplier_advance_applications_currency_ck", "currency = 'AMD'");
                    table.ForeignKey(
                        name: "finance_supplier_advance_applications_advance_id_fkey",
                        column: x => x.advance_id,
                        principalSchema: "finance",
                        principalTable: "supplier_advances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_supplier_advance_applications_obligation_id_fkey",
                        column: x => x.obligation_id,
                        principalSchema: "finance",
                        principalTable: "obligations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_advance_corrections",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_advance_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("PK_supplier_advance_corrections", x => x.id);
                    table.CheckConstraint("finance_supplier_advance_corrections_action_ck", "action IN ('void', 'replace')");
                    table.CheckConstraint("finance_supplier_advance_corrections_declaration_ck", "declaration = 'This corrects a recording mistake. It does not mean the money moved again.'");
                    table.CheckConstraint("finance_supplier_advance_corrections_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
                    table.CheckConstraint("finance_supplier_advance_corrections_replacement_ck", "(action = 'void' AND replacement_account_id IS NULL AND replacement_amount IS NULL AND replacement_currency IS NULL AND replacement_business_on IS NULL)\nOR (action = 'replace' AND replacement_account_id IS NOT NULL AND replacement_currency = 'AMD' AND replacement_business_on IS NOT NULL AND replacement_amount = trunc(replacement_amount) AND replacement_amount BETWEEN 1 AND 999999999999)");
                    table.CheckConstraint("finance_supplier_advance_corrections_target_ck", "(target_advance_id IS NOT NULL AND target_correction_id IS NULL) OR (target_advance_id IS NULL AND target_correction_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "finance_supplier_advance_corrections_replacement_account_id_fkey",
                        column: x => x.replacement_account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_supplier_advance_corrections_target_advance_id_fkey",
                        column: x => x.target_advance_id,
                        principalSchema: "finance",
                        principalTable: "supplier_advances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_supplier_advance_corrections_target_correction_id_fkey",
                        column: x => x.target_correction_id,
                        principalSchema: "finance",
                        principalTable: "supplier_advance_corrections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_advance_epochs",
                schema: "finance",
                columns: table => new
                {
                    advance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    epoch = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_advance_epochs", x => x.advance_id);
                    table.CheckConstraint("finance_supplier_advance_epochs_epoch_ck", "epoch >= 0");
                    table.ForeignKey(
                        name: "finance_supplier_advance_epochs_advance_id_fkey",
                        column: x => x.advance_id,
                        principalSchema: "finance",
                        principalTable: "supplier_advances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_advance_releases",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    advance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    obligation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    declaration = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_advance_releases", x => x.id);
                    table.CheckConstraint("finance_supplier_advance_releases_declaration_ck", "declaration = 'This corrects a recording mistake. It does not mean the money moved again.'");
                    table.CheckConstraint("finance_supplier_advance_releases_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
                    table.ForeignKey(
                        name: "finance_supplier_advance_releases_advance_id_fkey",
                        column: x => x.advance_id,
                        principalSchema: "finance",
                        principalTable: "supplier_advances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_supplier_advance_releases_application_id_fkey",
                        column: x => x.application_id,
                        principalSchema: "finance",
                        principalTable: "supplier_advance_applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_supplier_advance_releases_obligation_id_fkey",
                        column: x => x.obligation_id,
                        principalSchema: "finance",
                        principalTable: "obligations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "finance_movements_supplier_advance_correction_role_uq",
                schema: "finance",
                table: "movements",
                columns: new[] { "supplier_advance_correction_id", "leg_role" },
                unique: true,
                filter: "supplier_advance_correction_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "finance_movements_supplier_advance_uq",
                schema: "finance",
                table: "movements",
                column: "supplier_advance_id",
                unique: true,
                filter: "supplier_advance_id IS NOT NULL");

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

            migrationBuilder.CreateIndex(
                name: "finance_supplier_advance_applications_actor_key_uq",
                schema: "finance",
                table: "supplier_advance_applications",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_supplier_advance_applications_advance_idx",
                schema: "finance",
                table: "supplier_advance_applications",
                column: "advance_id");

            migrationBuilder.CreateIndex(
                name: "finance_supplier_advance_applications_obligation_idx",
                schema: "finance",
                table: "supplier_advance_applications",
                column: "obligation_id");

            migrationBuilder.CreateIndex(
                name: "finance_supplier_advance_corrections_actor_key_uq",
                schema: "finance",
                table: "supplier_advance_corrections",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_supplier_advance_corrections_target_advance_uq",
                schema: "finance",
                table: "supplier_advance_corrections",
                column: "target_advance_id",
                unique: true,
                filter: "target_advance_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "finance_supplier_advance_corrections_target_correction_uq",
                schema: "finance",
                table: "supplier_advance_corrections",
                column: "target_correction_id",
                unique: true,
                filter: "target_correction_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_advance_corrections_replacement_account_id",
                schema: "finance",
                table: "supplier_advance_corrections",
                column: "replacement_account_id");

            migrationBuilder.CreateIndex(
                name: "finance_supplier_advance_releases_actor_key_uq",
                schema: "finance",
                table: "supplier_advance_releases",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_supplier_advance_releases_application_uq",
                schema: "finance",
                table: "supplier_advance_releases",
                column: "application_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_supplier_advance_releases_advance_id",
                schema: "finance",
                table: "supplier_advance_releases",
                column: "advance_id");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_advance_releases_obligation_id",
                schema: "finance",
                table: "supplier_advance_releases",
                column: "obligation_id");

            migrationBuilder.CreateIndex(
                name: "finance_supplier_advances_actor_key_uq",
                schema: "finance",
                table: "supplier_advances",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_supplier_advances_supplier_idx",
                schema: "finance",
                table: "supplier_advances",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_advances_account_id",
                schema: "finance",
                table: "supplier_advances",
                column: "account_id");

            migrationBuilder.AddForeignKey(
                name: "finance_movements_supplier_advance_correction_id_fkey",
                schema: "finance",
                table: "movements",
                column: "supplier_advance_correction_id",
                principalSchema: "finance",
                principalTable: "supplier_advance_corrections",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "finance_movements_supplier_advance_id_fkey",
                schema: "finance",
                table: "movements",
                column: "supplier_advance_id",
                principalSchema: "finance",
                principalTable: "supplier_advances",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(
                """
                CREATE FUNCTION finance.reject_supplier_advance_change()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'A supplier advance cannot be changed.' USING ERRCODE = '23514';
                END;
                $$;

                CREATE TRIGGER finance_supplier_advances_seal
                BEFORE UPDATE OR DELETE ON finance.supplier_advances
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_advance_change();

                CREATE TRIGGER finance_supplier_advance_applications_seal
                BEFORE UPDATE OR DELETE ON finance.supplier_advance_applications
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_advance_change();

                CREATE TRIGGER finance_supplier_advance_releases_seal
                BEFORE UPDATE OR DELETE ON finance.supplier_advance_releases
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_advance_change();

                CREATE TRIGGER finance_supplier_advance_corrections_seal
                BEFORE UPDATE OR DELETE ON finance.supplier_advance_corrections
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_advance_change();

                CREATE FUNCTION finance.reject_supplier_advance_mismatch()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_id uuid;
                    v_count integer;
                BEGIN
                    IF TG_TABLE_NAME = 'movements' THEN
                        v_id := NEW.supplier_advance_id;
                    ELSE
                        v_id := NEW.id;
                    END IF;

                    SELECT COUNT(*) INTO v_count
                    FROM finance.movements AS movement
                    JOIN finance.supplier_advances AS advance ON advance.id = movement.supplier_advance_id
                    WHERE movement.supplier_advance_id = v_id
                      AND movement.account_id = advance.account_id
                      AND movement.amount = advance.amount
                      AND movement.currency = advance.currency
                      AND movement.business_on = advance.business_on
                      AND movement.direction = 'out'
                      AND movement.purpose = 'supplier_advance'
                      AND movement.leg_role IS NULL;

                    IF v_count <> 1 THEN
                        RAISE EXCEPTION 'A supplier advance does not match its movement.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER finance_supplier_advances_shape_ck
                AFTER INSERT ON finance.supplier_advances
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_advance_mismatch();

                CREATE CONSTRAINT TRIGGER finance_movements_supplier_advance_shape_ck
                AFTER INSERT ON finance.movements
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                WHEN (NEW.supplier_advance_id IS NOT NULL)
                EXECUTE FUNCTION finance.reject_supplier_advance_mismatch();

                CREATE FUNCTION finance.reject_supplier_advance_correction_mismatch()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_id uuid;
                    v_correction finance.supplier_advance_corrections%ROWTYPE;
                    v_account uuid;
                    v_amount numeric;
                    v_date date;
                    v_offset integer;
                    v_replacement integer;
                    v_rows integer;
                BEGIN
                    IF TG_TABLE_NAME = 'movements' THEN
                        v_id := NEW.supplier_advance_correction_id;
                    ELSE
                        v_id := NEW.id;
                    END IF;

                    SELECT * INTO v_correction FROM finance.supplier_advance_corrections WHERE id = v_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'A supplier-advance correction does not match its movements.' USING ERRCODE = '23514';
                    END IF;

                    IF v_correction.target_advance_id IS NOT NULL THEN
                        SELECT account_id, amount, business_on INTO v_account, v_amount, v_date
                        FROM finance.supplier_advances WHERE id = v_correction.target_advance_id;
                    ELSE
                        SELECT replacement_account_id, replacement_amount, replacement_business_on
                        INTO v_account, v_amount, v_date
                        FROM finance.supplier_advance_corrections WHERE id = v_correction.target_correction_id;
                    END IF;

                    SELECT COUNT(*) INTO v_offset
                    FROM finance.movements
                    WHERE supplier_advance_correction_id = v_id
                      AND leg_role = 'offset'
                      AND direction = 'in'
                      AND purpose = 'supplier_advance_correction'
                      AND account_id = v_account
                      AND amount = v_amount
                      AND business_on = v_date
                      AND currency = 'AMD';

                    SELECT COUNT(*) INTO v_replacement
                    FROM finance.movements
                    WHERE supplier_advance_correction_id = v_id
                      AND leg_role = 'replacement'
                      AND direction = 'out'
                      AND purpose = 'supplier_advance_correction'
                      AND account_id = v_correction.replacement_account_id
                      AND amount = v_correction.replacement_amount
                      AND business_on = v_correction.replacement_business_on
                      AND currency = 'AMD';

                    SELECT COUNT(*) INTO v_rows
                    FROM finance.movements
                    WHERE supplier_advance_correction_id = v_id;

                    IF v_correction.action = 'void' THEN
                        IF v_offset <> 1 OR v_replacement <> 0 OR v_rows <> 1 THEN
                            RAISE EXCEPTION 'A supplier-advance correction does not match its movements.' USING ERRCODE = '23514';
                        END IF;
                    ELSIF v_offset <> 1 OR v_replacement <> 1 OR v_rows <> 2 THEN
                        RAISE EXCEPTION 'A supplier-advance correction does not match its movements.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER finance_supplier_advance_corrections_shape_ck
                AFTER INSERT ON finance.supplier_advance_corrections
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_advance_correction_mismatch();

                CREATE CONSTRAINT TRIGGER finance_movements_supplier_advance_correction_shape_ck
                AFTER INSERT ON finance.movements
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                WHEN (NEW.supplier_advance_correction_id IS NOT NULL)
                EXECUTE FUNCTION finance.reject_supplier_advance_correction_mismatch();

                CREATE FUNCTION finance.effective_supplier_advance(p_advance uuid)
                RETURNS numeric
                LANGUAGE plpgsql
                STABLE
                AS $$
                DECLARE
                    v_amount numeric;
                    v_target uuid;
                    v_from_advance boolean;
                    v_void boolean;
                    v_guard integer;
                    v_correction finance.supplier_advance_corrections%ROWTYPE;
                BEGIN
                    SELECT amount INTO v_amount FROM finance.supplier_advances WHERE id = p_advance;
                    IF NOT FOUND THEN
                        RETURN 0;
                    END IF;
                    v_target := p_advance;
                    v_from_advance := true;
                    v_void := false;
                    v_guard := 0;
                    LOOP
                        IF v_from_advance THEN
                            SELECT * INTO v_correction
                            FROM finance.supplier_advance_corrections
                            WHERE target_advance_id = v_target;
                        ELSE
                            SELECT * INTO v_correction
                            FROM finance.supplier_advance_corrections
                            WHERE target_correction_id = v_target;
                        END IF;
                        EXIT WHEN NOT FOUND;
                        v_guard := v_guard + 1;
                        IF v_guard > 64 THEN
                            RAISE EXCEPTION 'A supplier-advance correction chain cannot cycle.' USING ERRCODE = '23514';
                        END IF;
                        IF v_correction.action = 'void' THEN
                            v_void := true;
                            EXIT;
                        END IF;
                        v_amount := v_correction.replacement_amount;
                        v_target := v_correction.id;
                        v_from_advance := false;
                    END LOOP;
                    IF v_void THEN
                        RETURN 0;
                    END IF;
                    RETURN v_amount;
                END;
                $$;

                CREATE FUNCTION finance.unreleased_supplier_advance(p_advance uuid)
                RETURNS numeric
                LANGUAGE sql
                STABLE
                AS $$
                    SELECT COALESCE(SUM(application.amount), 0)
                    FROM finance.supplier_advance_applications AS application
                    WHERE application.advance_id = p_advance
                      AND NOT EXISTS (
                          SELECT 1
                          FROM finance.supplier_advance_releases AS rel
                          WHERE rel.application_id = application.id);
                $$;

                CREATE FUNCTION finance.reject_supplier_advance_overapplication()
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

                CREATE FUNCTION finance.reject_supplier_advance_correction_capacity()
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

                CREATE TRIGGER finance_supplier_advance_applications_capacity
                AFTER INSERT ON finance.supplier_advance_applications
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_advance_overapplication();

                CREATE TRIGGER finance_supplier_advance_releases_capacity
                AFTER INSERT ON finance.supplier_advance_releases
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_advance_overapplication();

                CREATE TRIGGER finance_supplier_advance_corrections_capacity
                AFTER INSERT ON finance.supplier_advance_corrections
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_advance_correction_capacity();

                CREATE TRIGGER finance_supplier_advance_applications_payable
                AFTER INSERT ON finance.supplier_advance_applications
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_payable_overpayment();

                CREATE TRIGGER finance_supplier_advance_releases_payable
                AFTER INSERT ON finance.supplier_advance_releases
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_payable_overpayment();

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

                    SELECT COALESCE(SUM(application.amount), 0) INTO v_advances
                    FROM finance.supplier_advance_applications AS application
                    WHERE application.obligation_id = p_obligation
                      AND NOT EXISTS (
                          SELECT 1
                          FROM finance.supplier_advance_releases AS rel
                          WHERE rel.application_id = application.id);
                    RETURN v_total + v_advances;
                END;
                $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_movements_supplier_advance_shape_ck ON finance.movements;
                DROP TRIGGER IF EXISTS finance_movements_supplier_advance_correction_shape_ck ON finance.movements;
                DROP TRIGGER IF EXISTS finance_supplier_advances_shape_ck ON finance.supplier_advances;
                DROP TRIGGER IF EXISTS finance_supplier_advances_seal ON finance.supplier_advances;
                DROP TRIGGER IF EXISTS finance_supplier_advance_applications_payable ON finance.supplier_advance_applications;
                DROP TRIGGER IF EXISTS finance_supplier_advance_applications_capacity ON finance.supplier_advance_applications;
                DROP TRIGGER IF EXISTS finance_supplier_advance_applications_seal ON finance.supplier_advance_applications;
                DROP TRIGGER IF EXISTS finance_supplier_advance_releases_payable ON finance.supplier_advance_releases;
                DROP TRIGGER IF EXISTS finance_supplier_advance_releases_capacity ON finance.supplier_advance_releases;
                DROP TRIGGER IF EXISTS finance_supplier_advance_releases_seal ON finance.supplier_advance_releases;
                DROP TRIGGER IF EXISTS finance_supplier_advance_corrections_capacity ON finance.supplier_advance_corrections;
                DROP TRIGGER IF EXISTS finance_supplier_advance_corrections_shape_ck ON finance.supplier_advance_corrections;
                DROP TRIGGER IF EXISTS finance_supplier_advance_corrections_seal ON finance.supplier_advance_corrections;
                DROP FUNCTION IF EXISTS finance.reject_supplier_advance_correction_capacity();
                DROP FUNCTION IF EXISTS finance.reject_supplier_advance_overapplication();
                DROP FUNCTION IF EXISTS finance.unreleased_supplier_advance(uuid);
                DROP FUNCTION IF EXISTS finance.effective_supplier_advance(uuid);
                DROP FUNCTION IF EXISTS finance.reject_supplier_advance_correction_mismatch();
                DROP FUNCTION IF EXISTS finance.reject_supplier_advance_mismatch();
                DROP FUNCTION IF EXISTS finance.reject_supplier_advance_change();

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
                """);

            migrationBuilder.DropForeignKey(
                name: "finance_movements_supplier_advance_correction_id_fkey",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropForeignKey(
                name: "finance_movements_supplier_advance_id_fkey",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropTable(
                name: "supplier_advance_corrections",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "supplier_advance_epochs",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "supplier_advance_releases",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "supplier_advance_applications",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "supplier_advances",
                schema: "finance");

            migrationBuilder.DropIndex(
                name: "finance_movements_supplier_advance_correction_role_uq",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropIndex(
                name: "finance_movements_supplier_advance_uq",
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
                name: "supplier_advance_correction_id",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropColumn(
                name: "supplier_advance_id",
                schema: "finance",
                table: "movements");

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
        }
    }
}
