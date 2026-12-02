using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSalaryAdvances : Migration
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

            migrationBuilder.CreateTable(
                name: "salary_advances",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    movement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recorder_employee_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_salary_advances", x => x.id);
                    table.CheckConstraint("salary_advance_nonself_ck", "employee_id <> recorder_employee_id");
                    table.ForeignKey(
                        name: "FK_salary_advances_employees_employee_id",
                        column: x => x.employee_id,
                        principalSchema: "people",
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_salary_advances_employees_recorder_employee_id",
                        column: x => x.recorder_employee_id,
                        principalSchema: "people",
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_salary_advances_movements_movement_id",
                        column: x => x.movement_id,
                        principalSchema: "finance",
                        principalTable: "movements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "salary_advance_applications",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    advance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    applicator_employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_salary_advance_applications", x => x.id);
                    table.CheckConstraint("salary_application_amount_ck", "amount = trunc(amount) AND amount > 0");
                    table.ForeignKey(
                        name: "FK_salary_advance_applications_employees_applicator_employee_id",
                        column: x => x.applicator_employee_id,
                        principalSchema: "people",
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_salary_advance_applications_salary_advances_advance_id",
                        column: x => x.advance_id,
                        principalSchema: "finance",
                        principalTable: "salary_advances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_salary_advance_applications_salary_obligations_period_id",
                        column: x => x.period_id,
                        principalSchema: "finance",
                        principalTable: "salary_obligations",
                        principalColumn: "period_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_salary_advance_applications_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements",
                sql: "(transfer_id IS NOT NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'internal_transfer' AND leg_role IS NULL)\r\nOR (correction_id IS NOT NULL AND transfer_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'transfer_correction' AND leg_role IN ('offset_source', 'offset_destination', 'replacement_source', 'replacement_destination'))\r\nOR (receipt_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_receipt' AND leg_role IS NULL AND direction = 'in')\r\nOR (receipt_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'receipt_correction' AND leg_role = 'offset' AND direction = 'out')\r\nOR (supplier_payment_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_payment' AND leg_role IS NULL AND direction = 'out')\r\nOR (supplier_payment_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_payment_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\r\nOR (supplier_advance_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_advance' AND leg_role IS NULL AND direction = 'out')\r\nOR (supplier_advance_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_advance_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\r\nOR (supplier_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_refund' AND leg_role IS NULL AND direction = 'in')\r\nOR (supplier_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_refund_correction' AND ((leg_role = 'offset' AND direction = 'out') OR (leg_role = 'replacement' AND direction = 'in')))\r\nOR (customer_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_refund' AND leg_role IS NULL AND direction = 'out')\r\nOR (customer_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_refund_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\r\nOR (expense_advance_id IS NOT NULL AND expense_advance_return_id IS NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND purpose = 'expense_advance' AND leg_role IS NULL AND direction = 'out')\r\nOR (expense_advance_return_id IS NOT NULL AND expense_advance_id IS NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND purpose = 'expense_advance_return' AND leg_role IS NULL AND direction = 'in')\r\nOR (purpose IN ('reimbursement_payout', 'salary_payment', 'salary_advance') AND direction = 'out' AND leg_role IS NULL\r\n    AND num_nonnulls(transfer_id, correction_id, receipt_id, receipt_correction_id, supplier_payment_id,\r\n        supplier_payment_correction_id, supplier_advance_id, supplier_advance_correction_id, supplier_refund_id,\r\n        supplier_refund_correction_id, customer_refund_id, customer_refund_correction_id, expense_advance_id, expense_advance_return_id, reimbursement_payout_correction_id) = 0)\r\nOR (reimbursement_payout_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND reimbursement_id IS NULL AND purpose = 'reimbursement_payout_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements",
                sql: "purpose IN ('internal_transfer', 'transfer_correction', 'customer_receipt', 'receipt_correction', 'supplier_payment', 'supplier_payment_correction', 'supplier_advance', 'supplier_advance_correction', 'supplier_refund', 'supplier_refund_correction', 'customer_refund', 'customer_refund_correction', 'expense_advance', 'expense_advance_return', 'reimbursement_payout', 'reimbursement_payout_correction', 'salary_payment', 'salary_advance')");

            migrationBuilder.CreateIndex(
                name: "IX_salary_advance_applications_actor_user_id",
                schema: "finance",
                table: "salary_advance_applications",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_salary_advance_applications_advance_id",
                schema: "finance",
                table: "salary_advance_applications",
                column: "advance_id");

            migrationBuilder.CreateIndex(
                name: "IX_salary_advance_applications_applicator_employee_id",
                schema: "finance",
                table: "salary_advance_applications",
                column: "applicator_employee_id");

            migrationBuilder.CreateIndex(
                name: "IX_salary_advance_applications_period_id",
                schema: "finance",
                table: "salary_advance_applications",
                column: "period_id");

            migrationBuilder.CreateIndex(
                name: "IX_salary_advances_employee_id",
                schema: "finance",
                table: "salary_advances",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "IX_salary_advances_movement_id",
                schema: "finance",
                table: "salary_advances",
                column: "movement_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_salary_advances_recorder_employee_id",
                schema: "finance",
                table: "salary_advances",
                column: "recorder_employee_id");
            migrationBuilder.Sql("""
                CREATE VIEW finance.salary_dues AS
                  SELECT p.id AS period_id, p.employee_id, p.month, o.amount AS approved,
                    o.amount - COALESCE((SELECT sum(amount) FROM finance.salary_payment_allocations WHERE period_id=p.id),0)
                             - COALESCE((SELECT sum(amount) FROM finance.salary_advance_applications WHERE period_id=p.id),0) AS remaining
                  FROM finance.salary_periods p JOIN finance.salary_obligations o ON o.period_id=p.id;
                CREATE VIEW finance.salary_advance_balances AS
                  SELECT a.id, a.employee_id, m.business_on, m.amount,
                    m.amount - COALESCE((SELECT sum(amount) FROM finance.salary_advance_applications WHERE advance_id=a.id),0) AS unapplied
                  FROM finance.salary_advances a JOIN finance.movements m ON m.id=a.movement_id;

                CREATE FUNCTION finance.guard_salary_advance() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'Salary advance is immutable'; END IF;
                  IF NOT EXISTS (SELECT FROM finance.movements m
                    JOIN people.employees actor ON actor.id=NEW.recorder_employee_id AND actor.user_id=m.actor_user_id AND actor.is_active
                    JOIN people.employees subject ON subject.id=NEW.employee_id AND subject.is_active
                    WHERE m.id=NEW.movement_id AND m.purpose='salary_advance' AND m.reimbursement_id IS NULL)
                  THEN RAISE EXCEPTION 'Invalid salary advance movement or identity'; END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER salary_advance_seal BEFORE INSERT OR UPDATE OR DELETE ON finance.salary_advances
                  FOR EACH ROW EXECUTE FUNCTION finance.guard_salary_advance();
                CREATE FUNCTION finance.check_salary_advance_link() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NOT EXISTS (SELECT FROM finance.salary_advances WHERE movement_id=NEW.id)
                  THEN RAISE EXCEPTION 'Missing salary advance'; END IF;
                  RETURN NULL;
                END $$;
                CREATE CONSTRAINT TRIGGER salary_advance_link AFTER INSERT ON finance.movements
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.purpose='salary_advance')
                  EXECUTE FUNCTION finance.check_salary_advance_link();

                -- A stale repeatable-read snapshot cannot spend either balance: every consumer
                -- writes the corresponding epoch. Payments already write salary_allocation_epochs.
                CREATE TABLE finance.salary_advance_epochs (
                  advance_id uuid PRIMARY KEY REFERENCES finance.salary_advances(id), epoch bigint NOT NULL
                );
                CREATE FUNCTION finance.guard_salary_application() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'Salary application is immutable'; END IF;
                  INSERT INTO finance.salary_allocation_epochs AS e VALUES (NEW.period_id,1)
                    ON CONFLICT (period_id) DO UPDATE SET epoch=e.epoch+1;
                  INSERT INTO finance.salary_advance_epochs AS e VALUES (NEW.advance_id,1)
                    ON CONFLICT (advance_id) DO UPDATE SET epoch=e.epoch+1;
                  IF NOT EXISTS (SELECT FROM finance.salary_advance_balances a
                    JOIN finance.salary_periods p ON p.employee_id=a.employee_id AND p.id=NEW.period_id
                    JOIN people.employees subject ON subject.id=a.employee_id AND subject.is_active
                    JOIN people.employees actor ON actor.id=NEW.applicator_employee_id AND actor.user_id=NEW.actor_user_id AND actor.is_active
                    WHERE a.id=NEW.advance_id AND a.unapplied>=0 AND actor.id<>subject.id)
                  THEN RAISE EXCEPTION 'Invalid salary advance application'; END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER salary_application_seal AFTER INSERT OR UPDATE OR DELETE ON finance.salary_advance_applications
                  FOR EACH ROW EXECUTE FUNCTION finance.guard_salary_application();

                CREATE FUNCTION finance.check_salary_due() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF (SELECT remaining FROM finance.salary_dues WHERE period_id=NEW.period_id)<0
                  THEN RAISE EXCEPTION 'Allocation exceeds unpaid salary'; END IF;
                  RETURN NULL;
                END $$;
                CREATE CONSTRAINT TRIGGER salary_due_after_application AFTER INSERT ON finance.salary_advance_applications
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance.check_salary_due();
                CREATE CONSTRAINT TRIGGER salary_due_after_payment AFTER INSERT ON finance.salary_payment_allocations
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance.check_salary_due();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER salary_due_after_payment ON finance.salary_payment_allocations;
                DROP TRIGGER salary_due_after_application ON finance.salary_advance_applications;
                DROP TRIGGER salary_application_seal ON finance.salary_advance_applications;
                DROP TRIGGER salary_advance_link ON finance.movements;
                DROP TRIGGER salary_advance_seal ON finance.salary_advances;
                DROP FUNCTION finance.check_salary_due(), finance.guard_salary_application(),
                  finance.check_salary_advance_link(), finance.guard_salary_advance();
                DROP VIEW finance.salary_dues, finance.salary_advance_balances;
                DROP TABLE finance.salary_advance_epochs;
                """);
            migrationBuilder.DropTable(
                name: "salary_advance_applications",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "salary_advances",
                schema: "finance");

            migrationBuilder.DropCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements",
                sql: "(transfer_id IS NOT NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'internal_transfer' AND leg_role IS NULL)\r\nOR (correction_id IS NOT NULL AND transfer_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'transfer_correction' AND leg_role IN ('offset_source', 'offset_destination', 'replacement_source', 'replacement_destination'))\r\nOR (receipt_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_receipt' AND leg_role IS NULL AND direction = 'in')\r\nOR (receipt_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'receipt_correction' AND leg_role = 'offset' AND direction = 'out')\r\nOR (supplier_payment_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_payment' AND leg_role IS NULL AND direction = 'out')\r\nOR (supplier_payment_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_payment_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\r\nOR (supplier_advance_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_advance' AND leg_role IS NULL AND direction = 'out')\r\nOR (supplier_advance_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_advance_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\r\nOR (supplier_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_refund' AND leg_role IS NULL AND direction = 'in')\r\nOR (supplier_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_refund_correction' AND ((leg_role = 'offset' AND direction = 'out') OR (leg_role = 'replacement' AND direction = 'in')))\r\nOR (customer_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_refund' AND leg_role IS NULL AND direction = 'out')\r\nOR (customer_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_refund_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\r\nOR (expense_advance_id IS NOT NULL AND expense_advance_return_id IS NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND purpose = 'expense_advance' AND leg_role IS NULL AND direction = 'out')\r\nOR (expense_advance_return_id IS NOT NULL AND expense_advance_id IS NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND purpose = 'expense_advance_return' AND leg_role IS NULL AND direction = 'in')\r\nOR (purpose IN ('reimbursement_payout', 'salary_payment') AND direction = 'out' AND leg_role IS NULL\r\n    AND num_nonnulls(transfer_id, correction_id, receipt_id, receipt_correction_id, supplier_payment_id,\r\n        supplier_payment_correction_id, supplier_advance_id, supplier_advance_correction_id, supplier_refund_id,\r\n        supplier_refund_correction_id, customer_refund_id, customer_refund_correction_id, expense_advance_id, expense_advance_return_id, reimbursement_payout_correction_id) = 0)\r\nOR (reimbursement_payout_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND reimbursement_id IS NULL AND purpose = 'reimbursement_payout_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements",
                sql: "purpose IN ('internal_transfer', 'transfer_correction', 'customer_receipt', 'receipt_correction', 'supplier_payment', 'supplier_payment_correction', 'supplier_advance', 'supplier_advance_correction', 'supplier_refund', 'supplier_refund_correction', 'customer_refund', 'customer_refund_correction', 'expense_advance', 'expense_advance_return', 'reimbursement_payout', 'reimbursement_payout_correction', 'salary_payment')");
        }
    }
}
