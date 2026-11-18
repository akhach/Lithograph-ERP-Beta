using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplierPayments : Migration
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

            migrationBuilder.AddColumn<long>(
                name: "payment_epoch",
                schema: "finance",
                table: "obligations",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<Guid>(
                name: "supplier_payment_id",
                schema: "finance",
                table: "movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "supplier_payments",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_id = table.Column<Guid>(type: "uuid", nullable: false),
                    obligation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    business_on = table.Column<DateOnly>(type: "date", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_payments", x => x.id);
                    table.CheckConstraint("finance_supplier_payments_amount_ck", "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("finance_supplier_payments_currency_ck", "currency = 'AMD'");
                    table.ForeignKey(
                        name: "finance_supplier_payments_account_id_fkey",
                        column: x => x.account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_supplier_payments_actor_user_id_fkey",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_supplier_payments_obligation_id_fkey",
                        column: x => x.obligation_id,
                        principalSchema: "finance",
                        principalTable: "obligations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_supplier_payments_purchase_id_fkey",
                        column: x => x.purchase_id,
                        principalSchema: "purchasing",
                        principalTable: "purchases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_payment_applications",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    obligation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_payment_applications", x => x.id);
                    table.CheckConstraint("finance_supplier_payment_applications_amount_ck", "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("finance_supplier_payment_applications_currency_ck", "currency = 'AMD'");
                    table.ForeignKey(
                        name: "finance_supplier_payment_applications_actor_user_id_fkey",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_supplier_payment_applications_obligation_id_fkey",
                        column: x => x.obligation_id,
                        principalSchema: "finance",
                        principalTable: "obligations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_supplier_payment_applications_payment_id_fkey",
                        column: x => x.payment_id,
                        principalSchema: "finance",
                        principalTable: "supplier_payments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "finance_obligations_payment_epoch_ck",
                schema: "finance",
                table: "obligations",
                sql: "payment_epoch >= 0");

            migrationBuilder.CreateIndex(
                name: "finance_movements_supplier_payment_uq",
                schema: "finance",
                table: "movements",
                column: "supplier_payment_id",
                unique: true,
                filter: "supplier_payment_id IS NOT NULL");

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

            migrationBuilder.CreateIndex(
                name: "finance_supplier_payment_applications_actor_key_uq",
                schema: "finance",
                table: "supplier_payment_applications",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_supplier_payment_applications_obligation_idx",
                schema: "finance",
                table: "supplier_payment_applications",
                column: "obligation_id");

            migrationBuilder.CreateIndex(
                name: "finance_supplier_payment_applications_payment_uq",
                schema: "finance",
                table: "supplier_payment_applications",
                column: "payment_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_supplier_payments_actor_key_uq",
                schema: "finance",
                table: "supplier_payments",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_supplier_payments_purchase_idx",
                schema: "finance",
                table: "supplier_payments",
                column: "purchase_id");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payments_account_id",
                schema: "finance",
                table: "supplier_payments",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payments_obligation_id",
                schema: "finance",
                table: "supplier_payments",
                column: "obligation_id");

            migrationBuilder.AddForeignKey(
                name: "finance_movements_supplier_payment_id_fkey",
                schema: "finance",
                table: "movements",
                column: "supplier_payment_id",
                principalSchema: "finance",
                principalTable: "supplier_payments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(
                """
                CREATE FUNCTION finance.reject_supplier_payment_change()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'A supplier payment cannot be changed.' USING ERRCODE = '23514';
                END;
                $$;

                CREATE TRIGGER finance_supplier_payments_seal
                BEFORE UPDATE OR DELETE ON finance.supplier_payments
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_payment_change();

                CREATE TRIGGER finance_supplier_payment_applications_seal
                BEFORE UPDATE OR DELETE ON finance.supplier_payment_applications
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_payment_change();

                CREATE FUNCTION finance.reject_supplier_payable_overpayment()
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

                CREATE TRIGGER finance_supplier_payment_applications_capacity
                AFTER INSERT ON finance.supplier_payment_applications
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_payable_overpayment();

                CREATE TRIGGER finance_obligation_adjustments_supplier_payment_floor
                AFTER INSERT ON finance.obligation_adjustments
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_payable_overpayment();

                CREATE FUNCTION finance.reject_supplier_payment_mismatch()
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

                CREATE CONSTRAINT TRIGGER finance_supplier_payments_shape_ck
                AFTER INSERT ON finance.supplier_payments
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_payment_mismatch();

                CREATE CONSTRAINT TRIGGER finance_supplier_payment_applications_shape_ck
                AFTER INSERT ON finance.supplier_payment_applications
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_payment_mismatch();

                CREATE CONSTRAINT TRIGGER finance_movements_supplier_payment_shape_ck
                AFTER INSERT ON finance.movements
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                WHEN (NEW.supplier_payment_id IS NOT NULL)
                EXECUTE FUNCTION finance.reject_supplier_payment_mismatch();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_movements_supplier_payment_shape_ck ON finance.movements;
                DROP TRIGGER IF EXISTS finance_supplier_payment_applications_shape_ck ON finance.supplier_payment_applications;
                DROP TRIGGER IF EXISTS finance_supplier_payments_shape_ck ON finance.supplier_payments;
                DROP TRIGGER IF EXISTS finance_obligation_adjustments_supplier_payment_floor ON finance.obligation_adjustments;
                DROP TRIGGER IF EXISTS finance_supplier_payment_applications_capacity ON finance.supplier_payment_applications;
                DROP TRIGGER IF EXISTS finance_supplier_payment_applications_seal ON finance.supplier_payment_applications;
                DROP TRIGGER IF EXISTS finance_supplier_payments_seal ON finance.supplier_payments;
                DROP FUNCTION IF EXISTS finance.reject_supplier_payment_mismatch();
                DROP FUNCTION IF EXISTS finance.reject_supplier_payable_overpayment();
                DROP FUNCTION IF EXISTS finance.reject_supplier_payment_change();
                """);

            migrationBuilder.DropForeignKey(
                name: "finance_movements_supplier_payment_id_fkey",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropTable(
                name: "supplier_payment_applications",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "supplier_payments",
                schema: "finance");

            migrationBuilder.DropCheckConstraint(
                name: "finance_obligations_payment_epoch_ck",
                schema: "finance",
                table: "obligations");

            migrationBuilder.DropIndex(
                name: "finance_movements_supplier_payment_uq",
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
                name: "payment_epoch",
                schema: "finance",
                table: "obligations");

            migrationBuilder.DropColumn(
                name: "supplier_payment_id",
                schema: "finance",
                table: "movements");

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
        }
    }
}
