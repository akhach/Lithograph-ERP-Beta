using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUnallocatedCustomerReceipts : Migration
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
                name: "receipt_correction_id",
                schema: "finance",
                table: "movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "receipt_id",
                schema: "finance",
                table: "movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "receipts",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_company_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    business_on = table.Column<DateOnly>(type: "date", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    declaration = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receipts", x => x.id);
                    table.CheckConstraint("finance_receipts_amount_ck", "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("finance_receipts_currency_ck", "currency = 'AMD'");
                    table.CheckConstraint("finance_receipts_customer_ck", "(customer_company_id IS NOT NULL AND customer_contact_id IS NULL) OR (customer_company_id IS NULL AND customer_contact_id IS NOT NULL)");
                    table.CheckConstraint("finance_receipts_declaration_ck", "declaration = 'The money was received into this account on this date.'");
                    table.CheckConstraint("finance_receipts_note_ck", "note IS NULL OR char_length(note) BETWEEN 1 AND 500");
                    table.ForeignKey(
                        name: "finance_receipts_account_id_fkey",
                        column: x => x.account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_receipts_actor_user_id_fkey",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_receipts_customer_company_id_fkey",
                        column: x => x.customer_company_id,
                        principalSchema: "partners",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_receipts_customer_contact_id_fkey",
                        column: x => x.customer_contact_id,
                        principalSchema: "partners",
                        principalTable: "contacts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "receipt_corrections",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    declaration = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    replacement_receipt_id = table.Column<Guid>(type: "uuid", nullable: true),
                    replacement_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    replacement_customer_company_id = table.Column<Guid>(type: "uuid", nullable: true),
                    replacement_customer_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    replacement_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    replacement_business_on = table.Column<DateOnly>(type: "date", nullable: true),
                    replacement_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receipt_corrections", x => x.id);
                    table.CheckConstraint("finance_receipt_corrections_action_ck", "action IN ('void', 'replace')");
                    table.CheckConstraint("finance_receipt_corrections_declaration_ck", "declaration = 'This corrects a recording mistake. It does not mean the money moved again.'");
                    table.CheckConstraint("finance_receipt_corrections_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
                    table.CheckConstraint("finance_receipt_corrections_replacement_ck", "(action = 'void' AND replacement_receipt_id IS NULL AND replacement_account_id IS NULL AND replacement_customer_company_id IS NULL AND replacement_customer_contact_id IS NULL AND replacement_amount IS NULL AND replacement_business_on IS NULL AND replacement_note IS NULL)\nOR (action = 'replace' AND replacement_receipt_id IS NOT NULL AND replacement_account_id IS NOT NULL AND replacement_amount = trunc(replacement_amount) AND replacement_amount BETWEEN 1 AND 999999999999 AND replacement_business_on IS NOT NULL AND ((replacement_customer_company_id IS NOT NULL AND replacement_customer_contact_id IS NULL) OR (replacement_customer_company_id IS NULL AND replacement_customer_contact_id IS NOT NULL)) AND (replacement_note IS NULL OR char_length(replacement_note) BETWEEN 1 AND 500))");
                    table.ForeignKey(
                        name: "finance_receipt_corrections_actor_user_id_fkey",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_receipt_corrections_replacement_account_id_fkey",
                        column: x => x.replacement_account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_receipt_corrections_replacement_customer_company_id_fkey",
                        column: x => x.replacement_customer_company_id,
                        principalSchema: "partners",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_receipt_corrections_replacement_customer_contact_id_fkey",
                        column: x => x.replacement_customer_contact_id,
                        principalSchema: "partners",
                        principalTable: "contacts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_receipt_corrections_replacement_receipt_id_fkey",
                        column: x => x.replacement_receipt_id,
                        principalSchema: "finance",
                        principalTable: "receipts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_receipt_corrections_target_receipt_id_fkey",
                        column: x => x.target_receipt_id,
                        principalSchema: "finance",
                        principalTable: "receipts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "finance_movements_receipt_correction_uq",
                schema: "finance",
                table: "movements",
                column: "receipt_correction_id",
                unique: true,
                filter: "receipt_correction_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "finance_movements_receipt_uq",
                schema: "finance",
                table: "movements",
                column: "receipt_id",
                unique: true,
                filter: "receipt_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements",
                sql: "(transfer_id IS NOT NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND purpose = 'internal_transfer' AND leg_role IS NULL)\nOR (correction_id IS NOT NULL AND transfer_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND purpose = 'transfer_correction' AND leg_role IN ('offset_source', 'offset_destination', 'replacement_source', 'replacement_destination'))\nOR (receipt_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_correction_id IS NULL AND purpose = 'customer_receipt' AND leg_role IS NULL AND direction = 'in')\nOR (receipt_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND purpose = 'receipt_correction' AND leg_role = 'offset' AND direction = 'out')");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements",
                sql: "purpose IN ('internal_transfer', 'transfer_correction', 'customer_receipt', 'receipt_correction')");

            migrationBuilder.CreateIndex(
                name: "finance_receipt_corrections_actor_key_uq",
                schema: "finance",
                table: "receipt_corrections",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_receipt_corrections_replacement_receipt_uq",
                schema: "finance",
                table: "receipt_corrections",
                column: "replacement_receipt_id",
                unique: true,
                filter: "replacement_receipt_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "finance_receipt_corrections_target_receipt_uq",
                schema: "finance",
                table: "receipt_corrections",
                column: "target_receipt_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_receipt_corrections_replacement_account_id",
                schema: "finance",
                table: "receipt_corrections",
                column: "replacement_account_id");

            migrationBuilder.CreateIndex(
                name: "IX_receipt_corrections_replacement_customer_company_id",
                schema: "finance",
                table: "receipt_corrections",
                column: "replacement_customer_company_id");

            migrationBuilder.CreateIndex(
                name: "IX_receipt_corrections_replacement_customer_contact_id",
                schema: "finance",
                table: "receipt_corrections",
                column: "replacement_customer_contact_id");

            migrationBuilder.CreateIndex(
                name: "finance_receipts_actor_key_uq",
                schema: "finance",
                table: "receipts",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_receipts_business_id_idx",
                schema: "finance",
                table: "receipts",
                columns: new[] { "business_on", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_receipts_account_id",
                schema: "finance",
                table: "receipts",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "IX_receipts_customer_company_id",
                schema: "finance",
                table: "receipts",
                column: "customer_company_id");

            migrationBuilder.CreateIndex(
                name: "IX_receipts_customer_contact_id",
                schema: "finance",
                table: "receipts",
                column: "customer_contact_id");

            migrationBuilder.AddForeignKey(
                name: "finance_movements_receipt_correction_id_fkey",
                schema: "finance",
                table: "movements",
                column: "receipt_correction_id",
                principalSchema: "finance",
                principalTable: "receipt_corrections",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "finance_movements_receipt_id_fkey",
                schema: "finance",
                table: "movements",
                column: "receipt_id",
                principalSchema: "finance",
                principalTable: "receipts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(
                """
                CREATE FUNCTION finance.reject_receipt_mutation()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'A posted customer receipt cannot be changed or deleted.';
                END;
                $$;

                CREATE TRIGGER finance_receipts_seal
                BEFORE UPDATE OR DELETE ON finance.receipts
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_receipt_mutation();

                CREATE FUNCTION finance.reject_receipt_correction_mutation()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'A posted receipt correction cannot be changed or deleted.';
                END;
                $$;

                CREATE TRIGGER finance_receipt_corrections_seal
                BEFORE UPDATE OR DELETE ON finance.receipt_corrections
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_receipt_correction_mutation();

                CREATE FUNCTION finance.reject_incomplete_receipt()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_receipt uuid;
                    v_count integer;
                    v_mismatch integer;
                BEGIN
                    IF TG_TABLE_NAME = 'movements' THEN
                        v_receipt := NEW.receipt_id;
                    ELSE
                        v_receipt := NEW.id;
                    END IF;

                    SELECT COUNT(*) INTO v_count
                    FROM finance.movements AS posted
                    WHERE posted.receipt_id = v_receipt
                      AND posted.purpose = 'customer_receipt'
                      AND posted.direction = 'in'
                      AND posted.transfer_id IS NULL
                      AND posted.correction_id IS NULL
                      AND posted.receipt_correction_id IS NULL
                      AND posted.leg_role IS NULL;

                    SELECT COUNT(*) INTO v_mismatch
                    FROM finance.movements AS posted
                    INNER JOIN finance.receipts AS receipt ON receipt.id = posted.receipt_id
                    WHERE posted.receipt_id = v_receipt
                      AND (
                          posted.account_id IS DISTINCT FROM receipt.account_id
                          OR posted.amount IS DISTINCT FROM receipt.amount
                          OR posted.business_on IS DISTINCT FROM receipt.business_on
                          OR posted.currency IS DISTINCT FROM receipt.currency
                          OR posted.direction IS DISTINCT FROM 'in'
                          OR posted.purpose IS DISTINCT FROM 'customer_receipt'
                      );

                    IF v_count <> 1 OR v_mismatch <> 0 THEN
                        RAISE EXCEPTION 'A customer receipt must have exactly one matching incoming movement.';
                    END IF;

                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER finance_receipts_shape_ck
                AFTER INSERT ON finance.receipts
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_incomplete_receipt();

                CREATE CONSTRAINT TRIGGER finance_movements_receipt_shape_ck
                AFTER INSERT ON finance.movements
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                WHEN (NEW.purpose = 'customer_receipt')
                EXECUTE FUNCTION finance.reject_incomplete_receipt();

                CREATE FUNCTION finance.reject_incomplete_receipt_correction()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_posted uuid;
                    v_action text;
                    v_target uuid;
                    v_replacement uuid;
                    v_account uuid;
                    v_company uuid;
                    v_contact uuid;
                    v_amount numeric(18,2);
                    v_business_on date;
                    v_note text;
                    v_recorded timestamptz;
                    v_target_account uuid;
                    v_target_amount numeric(18,2);
                    v_target_business_on date;
                    v_offset_count integer;
                    v_movement_count integer;
                    v_walked uuid;
                    v_steps integer := 0;
                BEGIN
                    IF TG_TABLE_NAME = 'movements' THEN
                        v_posted := NEW.receipt_correction_id;
                    ELSE
                        v_posted := NEW.id;
                    END IF;

                    SELECT
                        posted.action,
                        posted.target_receipt_id,
                        posted.replacement_receipt_id,
                        posted.replacement_account_id,
                        posted.replacement_customer_company_id,
                        posted.replacement_customer_contact_id,
                        posted.replacement_amount,
                        posted.replacement_business_on,
                        posted.replacement_note,
                        posted.recorded_at
                    INTO
                        v_action,
                        v_target,
                        v_replacement,
                        v_account,
                        v_company,
                        v_contact,
                        v_amount,
                        v_business_on,
                        v_note,
                        v_recorded
                    FROM finance.receipt_corrections AS posted
                    WHERE posted.id = v_posted;

                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'A receipt correction movement requires its correction.';
                    END IF;

                    SELECT receipt.account_id, receipt.amount, receipt.business_on
                    INTO v_target_account, v_target_amount, v_target_business_on
                    FROM finance.receipts AS receipt
                    WHERE receipt.id = v_target;

                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'A receipt correction must target an existing receipt.';
                    END IF;

                    SELECT COUNT(*) INTO v_offset_count
                    FROM finance.movements AS posted
                    WHERE posted.receipt_correction_id = v_posted
                      AND posted.purpose = 'receipt_correction'
                      AND posted.leg_role = 'offset'
                      AND posted.direction = 'out'
                      AND posted.account_id = v_target_account
                      AND posted.amount = v_target_amount
                      AND posted.business_on = v_target_business_on
                      AND posted.currency = 'AMD'
                      AND posted.transfer_id IS NULL
                      AND posted.correction_id IS NULL
                      AND posted.receipt_id IS NULL;

                    SELECT COUNT(*) INTO v_movement_count
                    FROM finance.movements AS posted
                    WHERE posted.receipt_correction_id = v_posted;

                    IF v_offset_count <> 1 OR v_movement_count <> 1 THEN
                        RAISE EXCEPTION 'A receipt correction must have exactly one matching offset.';
                    END IF;

                    IF v_action = 'void' THEN
                        RETURN NULL;
                    END IF;

                    IF v_replacement IS NULL OR v_replacement = v_target THEN
                        RAISE EXCEPTION 'A receipt replacement must be a new receipt.';
                    END IF;

                    IF NOT EXISTS (
                        SELECT 1
                        FROM finance.receipts AS receipt
                        WHERE receipt.id = v_replacement
                          AND receipt.account_id = v_account
                          AND receipt.amount = v_amount
                          AND receipt.business_on = v_business_on
                          AND receipt.customer_company_id IS NOT DISTINCT FROM v_company
                          AND receipt.customer_contact_id IS NOT DISTINCT FROM v_contact
                          AND receipt.note IS NOT DISTINCT FROM v_note
                          AND receipt.recorded_at = v_recorded
                    ) THEN
                        RAISE EXCEPTION 'A receipt replacement must match its correction.';
                    END IF;

                    v_walked := v_target;
                    LOOP
                        v_steps := v_steps + 1;
                        IF v_steps > 1000 THEN
                            RAISE EXCEPTION 'A receipt correction chain cannot cycle.';
                        END IF;

                        SELECT posted.replacement_receipt_id
                        INTO v_walked
                        FROM finance.receipt_corrections AS posted
                        WHERE posted.target_receipt_id = v_walked;

                        IF NOT FOUND OR v_walked IS NULL THEN
                            EXIT;
                        END IF;

                        IF v_walked = v_target THEN
                            RAISE EXCEPTION 'A receipt correction chain cannot cycle.';
                        END IF;
                    END LOOP;

                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER finance_receipt_corrections_shape_ck
                AFTER INSERT ON finance.receipt_corrections
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_incomplete_receipt_correction();

                CREATE CONSTRAINT TRIGGER finance_movements_receipt_correction_shape_ck
                AFTER INSERT ON finance.movements
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                WHEN (NEW.purpose = 'receipt_correction')
                EXECUTE FUNCTION finance.reject_incomplete_receipt_correction();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_movements_receipt_correction_shape_ck ON finance.movements;
                DROP TRIGGER IF EXISTS finance_receipt_corrections_shape_ck ON finance.receipt_corrections;
                DROP FUNCTION IF EXISTS finance.reject_incomplete_receipt_correction();
                DROP TRIGGER IF EXISTS finance_movements_receipt_shape_ck ON finance.movements;
                DROP TRIGGER IF EXISTS finance_receipts_shape_ck ON finance.receipts;
                DROP FUNCTION IF EXISTS finance.reject_incomplete_receipt();
                DROP TRIGGER IF EXISTS finance_receipt_corrections_seal ON finance.receipt_corrections;
                DROP FUNCTION IF EXISTS finance.reject_receipt_correction_mutation();
                DROP TRIGGER IF EXISTS finance_receipts_seal ON finance.receipts;
                DROP FUNCTION IF EXISTS finance.reject_receipt_mutation();
                """);

            migrationBuilder.DropForeignKey(
                name: "finance_movements_receipt_correction_id_fkey",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropForeignKey(
                name: "finance_movements_receipt_id_fkey",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropTable(
                name: "receipt_corrections",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "receipts",
                schema: "finance");

            migrationBuilder.DropIndex(
                name: "finance_movements_receipt_correction_uq",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropIndex(
                name: "finance_movements_receipt_uq",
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
                name: "receipt_correction_id",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropColumn(
                name: "receipt_id",
                schema: "finance",
                table: "movements");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements",
                sql: "(transfer_id IS NOT NULL AND correction_id IS NULL AND purpose = 'internal_transfer' AND leg_role IS NULL)\nOR (correction_id IS NOT NULL AND transfer_id IS NULL AND purpose = 'transfer_correction' AND leg_role IN ('offset_source', 'offset_destination', 'replacement_source', 'replacement_destination'))");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements",
                sql: "purpose IN ('internal_transfer', 'transfer_correction')");
        }
    }
}
