using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPersonalContributions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "personal_contributions",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_personal_contributions", x => x.id);
                    table.CheckConstraint("finance_personal_contributions_amount_ck", "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("finance_personal_contributions_currency_ck", "currency = 'AMD'");
                    table.ForeignKey(
                        name: "finance_personal_contributions_employee_id_fkey",
                        column: x => x.employee_id,
                        principalSchema: "people",
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_personal_contributions_obligation_id_fkey",
                        column: x => x.obligation_id,
                        principalSchema: "finance",
                        principalTable: "obligations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "approved_reimbursements",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    contribution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_approved_reimbursements", x => x.id);
                    table.CheckConstraint("finance_approved_reimbursements_amount_ck", "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("finance_approved_reimbursements_currency_ck", "currency = 'AMD'");
                    table.ForeignKey(
                        name: "finance_approved_reimbursements_contribution_id_fkey",
                        column: x => x.contribution_id,
                        principalSchema: "finance",
                        principalTable: "personal_contributions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_approved_reimbursements_employee_id_fkey",
                        column: x => x.employee_id,
                        principalSchema: "people",
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "finance_approved_reimbursements_contribution_uq",
                schema: "finance",
                table: "approved_reimbursements",
                column: "contribution_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_approved_reimbursements_employee_idx",
                schema: "finance",
                table: "approved_reimbursements",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "finance_personal_contributions_actor_key_uq",
                schema: "finance",
                table: "personal_contributions",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_personal_contributions_employee_idx",
                schema: "finance",
                table: "personal_contributions",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "finance_personal_contributions_obligation_idx",
                schema: "finance",
                table: "personal_contributions",
                column: "obligation_id");

            migrationBuilder.Sql(
                """
                CREATE FUNCTION finance.reject_personal_contribution_change()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'A personal contribution cannot be changed.' USING ERRCODE = '23514';
                END;
                $$;

                CREATE TRIGGER finance_personal_contributions_seal
                BEFORE UPDATE OR DELETE ON finance.personal_contributions
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_personal_contribution_change();

                CREATE TRIGGER finance_approved_reimbursements_seal
                BEFORE UPDATE OR DELETE ON finance.approved_reimbursements
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_personal_contribution_change();

                CREATE FUNCTION finance.reject_personal_contribution_target()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    IF NEW.purchase_id IS DISTINCT FROM (
                        SELECT owner_id FROM finance.obligations
                        WHERE id = NEW.obligation_id AND kind = 'supplier_payable') THEN
                        RAISE EXCEPTION 'A personal contribution must name that purchase payable.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END;
                $$;

                CREATE TRIGGER finance_personal_contributions_target
                BEFORE INSERT ON finance.personal_contributions
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_personal_contribution_target();

                CREATE TRIGGER finance_personal_contributions_payable
                AFTER INSERT ON finance.personal_contributions
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_payable_overpayment();

                CREATE FUNCTION finance.reject_personal_contribution_mismatch()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_row jsonb;
                    v_id uuid;
                    v_count integer;
                BEGIN
                    v_row := to_jsonb(NEW);
                    v_id := CASE TG_TABLE_NAME
                        WHEN 'personal_contributions' THEN (v_row->>'id')::uuid
                        WHEN 'approved_reimbursements' THEN (v_row->>'contribution_id')::uuid
                        ELSE NULL
                    END;
                    IF v_id IS NULL THEN
                        RETURN NULL;
                    END IF;

                    SELECT COUNT(*) INTO v_count
                    FROM finance.personal_contributions AS contribution
                    JOIN finance.approved_reimbursements AS reimbursement
                      ON reimbursement.contribution_id = contribution.id
                    WHERE contribution.id = v_id
                      AND reimbursement.employee_id = contribution.employee_id
                      AND reimbursement.amount = contribution.amount
                      AND reimbursement.currency = contribution.currency;

                    IF v_count <> 1 THEN
                        RAISE EXCEPTION 'A personal contribution does not match its reimbursement.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER finance_personal_contributions_shape_ck
                AFTER INSERT ON finance.personal_contributions
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_personal_contribution_mismatch();

                CREATE CONSTRAINT TRIGGER finance_approved_reimbursements_shape_ck
                AFTER INSERT ON finance.approved_reimbursements
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_personal_contribution_mismatch();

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
                    v_personal numeric;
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

                    SELECT COALESCE(SUM(contribution.amount), 0) INTO v_personal
                    FROM finance.personal_contributions AS contribution
                    WHERE contribution.obligation_id = p_obligation;

                    RETURN v_total + v_advances + v_employee + v_personal;
                END;
                $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_approved_reimbursements_shape_ck ON finance.approved_reimbursements;
                DROP TRIGGER IF EXISTS finance_personal_contributions_shape_ck ON finance.personal_contributions;
                DROP TRIGGER IF EXISTS finance_personal_contributions_payable ON finance.personal_contributions;
                DROP TRIGGER IF EXISTS finance_personal_contributions_target ON finance.personal_contributions;
                DROP TRIGGER IF EXISTS finance_approved_reimbursements_seal ON finance.approved_reimbursements;
                DROP TRIGGER IF EXISTS finance_personal_contributions_seal ON finance.personal_contributions;
                DROP FUNCTION IF EXISTS finance.reject_personal_contribution_mismatch();
                DROP FUNCTION IF EXISTS finance.reject_personal_contribution_target();
                DROP FUNCTION IF EXISTS finance.reject_personal_contribution_change();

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

            migrationBuilder.DropTable(
                name: "approved_reimbursements",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "personal_contributions",
                schema: "finance");
        }
    }
}
