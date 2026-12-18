using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OpeningEmployeesLoans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "salary_period_net_ck",
                schema: "finance",
                table: "salary_periods");

            migrationBuilder.DropCheckConstraint(
                name: "opening_kind",
                schema: "finance",
                table: "opening_facts");

            migrationBuilder.AddColumn<bool>(
                name: "opening_arrears",
                schema: "finance",
                table: "salary_periods",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AlterColumn<Guid>(
                name: "movement_id",
                schema: "finance",
                table: "salary_advances",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "lender",
                schema: "finance",
                table: "opening_facts",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "loan_id",
                schema: "finance",
                table: "loan_events",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "account_id",
                schema: "finance",
                table: "expense_advances",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "contribution_id",
                schema: "finance",
                table: "approved_reimbursements",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddCheckConstraint(
                name: "salary_period_net_ck",
                schema: "finance",
                table: "salary_periods",
                sql: "net = trunc(net) AND net > 0 AND CASE WHEN opening_arrears\r\n  THEN greatest(base_pay, overtime_hours, overtime_rate, job_pay, bonus, deductions) = 0\r\n  ELSE net = base_pay + overtime_hours * overtime_rate + job_pay + bonus - deductions END");

            migrationBuilder.AddCheckConstraint(
                name: "opening_kind",
                schema: "finance",
                table: "opening_facts",
                sql: "kind IN ('account','customerPayment','customerAdvance','supplierPayment','supplierAdvance','customerDebt','supplierDebt',\r\n         'expenseAdvance','reimbursement','salaryAdvance','salaryArrears','loanPrincipal')\r\nAND (kind='loanPrincipal') = (lender IS NOT NULL)\r\nAND (lender IS NULL OR length(trim(lender)) > 0)\r\nAND (kind IN ('supplierPayment','supplierAdvance','supplierDebt')) = (supplier_id IS NOT NULL)\r\nAND (kind IN ('customerPayment','supplierPayment','customerDebt','supplierDebt')) = (obligation_id IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_loan_events_loan_id",
                schema: "finance",
                table: "loan_events",
                column: "loan_id");

            migrationBuilder.AddForeignKey(
                name: "FK_loan_events_opening_facts_loan_id",
                schema: "finance",
                table: "loan_events",
                column: "loan_id",
                principalSchema: "finance",
                principalTable: "opening_facts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                CREATE VIEW finance.effective_expense_advances AS
                SELECT a.id,a.employee_id,a.account_id,coalesce(f.amount,a.amount) AS amount,a.currency,
                       a.business_on,a.actor_user_id,a.idempotency_key,a.recorded_at
                FROM finance.expense_advances a LEFT JOIN finance.current_openings f
                  ON a.account_id IS NULL AND f.kind='expenseAdvance' AND f.source_id=a.id;
                CREATE VIEW finance.effective_reimbursements AS
                SELECT r.id,r.contribution_id,r.employee_id,coalesce(f.amount,r.amount) AS amount,
                       r.currency,r.actor_user_id,r.recorded_at
                FROM finance.approved_reimbursements r LEFT JOIN finance.current_openings f
                  ON r.contribution_id IS NULL AND f.kind='reimbursement' AND f.source_id=r.id;
                CREATE FUNCTION finance.check_opening_recorder() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE approval uuid;
                BEGIN
                  IF TG_TABLE_NAME='movements' THEN
                    approval := NEW.reimbursement_id;
                  ELSE
                    WITH RECURSIVE chain(payout, parent) AS (
                      SELECT NEW.target_payout_id, NEW.target_correction_id
                      UNION
                      SELECT c.target_payout_id,c.target_correction_id
                      FROM finance.reimbursement_payout_corrections c JOIN chain ON c.id=chain.parent)
                    SELECT m.reimbursement_id INTO approval FROM finance.movements m JOIN chain ON chain.payout=m.id;
                  END IF;
                  IF EXISTS (SELECT FROM finance.approved_reimbursements r
                    WHERE r.id=approval AND r.contribution_id IS NULL AND NOT EXISTS (
                      SELECT FROM people.employees WHERE user_id=NEW.actor_user_id AND is_active AND id<>r.employee_id))
                  THEN RAISE EXCEPTION 'Invalid opening reimbursement recorder' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER opening_payout_identity BEFORE INSERT ON finance.movements
                  FOR EACH ROW WHEN (NEW.reimbursement_id IS NOT NULL) EXECUTE FUNCTION finance.check_opening_recorder();
                CREATE TRIGGER opening_payout_correction_identity BEFORE INSERT ON finance.reimbursement_payout_corrections
                  FOR EACH ROW EXECUTE FUNCTION finance.check_opening_recorder();
                CREATE VIEW finance.effective_salary_obligations AS
                SELECT o.period_id,coalesce(f.amount,o.amount) AS amount
                FROM finance.salary_obligations o LEFT JOIN finance.current_openings f
                  ON f.kind='salaryArrears' AND f.source_id=o.period_id;
                ALTER VIEW finance.salary_dues RENAME TO ordinary_salary_dues;
                CREATE VIEW finance.salary_dues AS
                SELECT d.period_id,d.employee_id,d.month,o.amount AS approved,
                       d.remaining-d.approved+o.amount AS remaining
                FROM finance.ordinary_salary_dues d JOIN finance.effective_salary_obligations o USING(period_id);
                ALTER VIEW finance.salary_advance_balances RENAME TO ordinary_salary_advance_balances;
                CREATE VIEW finance.salary_advance_balances AS
                SELECT * FROM finance.ordinary_salary_advance_balances
                UNION ALL
                SELECT a.id,a.employee_id,f.business_on,f.amount,
                       f.amount-coalesce((SELECT sum(amount) FROM finance.salary_advance_applications WHERE advance_id=a.id),0)
                FROM finance.salary_advances a JOIN finance.current_openings f ON f.source_id=a.id
                WHERE a.movement_id IS NULL AND f.kind='salaryAdvance';

                -- Only an opening loan's immutable root ID can identify a tracked payment.
                CREATE VIEW finance.loan_balances AS
                SELECT root.id,root.reference,root.lender,root.business_on,r.starting_on,f.amount AS principal,
                       f.amount-coalesce((SELECT sum(principal_paid) FROM finance.loan_events WHERE loan_id=root.id),0) AS remaining
                FROM finance.opening_facts root JOIN finance.current_openings f ON f.source_id=root.id
                  JOIN finance.opening_revisions r ON r.id=root.revision_id
                WHERE root.kind='loanPrincipal' AND root.previous_id IS NULL;
                CREATE TABLE finance.loan_epochs (
                  loan_id uuid PRIMARY KEY REFERENCES finance.opening_facts(id), epoch bigint NOT NULL
                );
                CREATE FUNCTION finance.check_loan_payment() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  INSERT INTO finance.loan_epochs AS e VALUES(NEW.loan_id,1)
                    ON CONFLICT (loan_id) DO UPDATE SET epoch=e.epoch+1;
                  IF NOT EXISTS (SELECT FROM finance.loan_balances l JOIN finance.movements m ON m.id=NEW.movement_id
                     WHERE l.id=NEW.loan_id AND l.lender=NEW.lender AND l.remaining>=0
                       AND m.direction='out' AND m.currency='AMD' AND m.business_on>=l.starting_on)
                  THEN RAISE EXCEPTION 'Principal payment exceeds remaining principal.' USING ERRCODE='23514'; END IF;
                  RETURN NULL;
                END $$;
                CREATE TRIGGER loan_payment_capacity AFTER INSERT ON finance.loan_events
                  FOR EACH ROW WHEN (NEW.loan_id IS NOT NULL) EXECUTE FUNCTION finance.check_loan_payment();

                CREATE FUNCTION finance.opening_remaining(category text, source uuid)
                RETURNS numeric LANGUAGE sql STABLE AS $$
                  SELECT CASE category
                    WHEN 'expenseAdvance' THEN
                      (SELECT amount FROM finance.effective_expense_advances WHERE id=source)
                      -coalesce((SELECT sum(amount) FROM finance.expense_advance_applications WHERE advance_id=source),0)
                      -coalesce((SELECT sum(amount) FROM finance.expense_advance_returns WHERE advance_id=source),0)
                    WHEN 'reimbursement' THEN
                      (SELECT amount FROM finance.effective_reimbursements WHERE id=source)-finance.effective_reimbursement_paid(source)
                    WHEN 'salaryAdvance' THEN (SELECT unapplied FROM finance.salary_advance_balances WHERE id=source)
                    WHEN 'salaryArrears' THEN (SELECT remaining FROM finance.salary_dues WHERE period_id=source)
                    WHEN 'loanPrincipal' THEN (SELECT remaining FROM finance.loan_balances WHERE id=source)
                  END
                $$;

                -- Keep both sides of ordinary movement/contribution checks. The alternate
                -- shape requires a matching opening fact created in this very transaction.
                DROP TRIGGER finance_expense_advances_shape_ck ON finance.expense_advances;
                CREATE CONSTRAINT TRIGGER finance_expense_advances_shape_ck AFTER INSERT ON finance.expense_advances
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.account_id IS NOT NULL)
                  EXECUTE FUNCTION finance.reject_expense_advance_mismatch();
                DROP TRIGGER finance_approved_reimbursements_shape_ck ON finance.approved_reimbursements;
                CREATE CONSTRAINT TRIGGER finance_approved_reimbursements_shape_ck AFTER INSERT ON finance.approved_reimbursements
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.contribution_id IS NOT NULL)
                  EXECUTE FUNCTION finance.reject_personal_contribution_mismatch();
                DROP TRIGGER salary_advance_seal ON finance.salary_advances;
                CREATE TRIGGER salary_advance_seal BEFORE UPDATE OR DELETE ON finance.salary_advances
                  FOR EACH ROW EXECUTE FUNCTION finance.guard_salary_advance();
                CREATE TRIGGER salary_advance_funding BEFORE INSERT ON finance.salary_advances
                  FOR EACH ROW WHEN (NEW.movement_id IS NOT NULL) EXECUTE FUNCTION finance.guard_salary_advance();

                CREATE FUNCTION finance.require_employee_opening() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP<>'INSERT' OR NOT EXISTS (
                    SELECT FROM finance.opening_facts f JOIN finance.opening_revisions r ON r.id=f.revision_id
                    WHERE f.kind=TG_ARGV[0] AND f.source_id=NEW.id AND f.previous_id IS NULL
                      AND r.posting_transaction=pg_current_xact_id())
                  THEN RAISE EXCEPTION 'Missing employee opening' USING ERRCODE='23514'; END IF;
                  RETURN NULL;
                END $$;
                CREATE CONSTRAINT TRIGGER expense_opening AFTER INSERT ON finance.expense_advances
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.account_id IS NULL)
                  EXECUTE FUNCTION finance.require_employee_opening('expenseAdvance');
                CREATE CONSTRAINT TRIGGER reimbursement_opening AFTER INSERT ON finance.approved_reimbursements
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.contribution_id IS NULL)
                  EXECUTE FUNCTION finance.require_employee_opening('reimbursement');
                CREATE CONSTRAINT TRIGGER salary_advance_opening AFTER INSERT ON finance.salary_advances
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.movement_id IS NULL)
                  EXECUTE FUNCTION finance.require_employee_opening('salaryAdvance');
                CREATE CONSTRAINT TRIGGER salary_period_opening AFTER INSERT OR UPDATE ON finance.salary_periods
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.opening_arrears)
                  EXECUTE FUNCTION finance.require_employee_opening('salaryArrears');

                CREATE FUNCTION finance.check_extended_opening() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE root finance.opening_facts%ROWTYPE; actor uuid; subject uuid; recorder uuid;
                BEGIN
                  SELECT actor_user_id INTO actor FROM finance.opening_revisions
                    WHERE id=NEW.revision_id AND posting_transaction=pg_current_xact_id()
                      AND action=CASE WHEN NEW.previous_id IS NULL THEN 'confirm' ELSE 'correct' END
                      AND NEW.business_on<starting_on;
                  IF actor IS NULL OR (NEW.previous_id IS NULL AND NEW.amount<=0)
                    OR (NEW.previous_id IS NOT NULL AND NOT EXISTS (SELECT FROM finance.opening_facts p
                      WHERE p.id=NEW.previous_id AND (p.source_id,p.kind,p.reference,p.business_on,p.lender)
                      IS NOT DISTINCT FROM (NEW.source_id,NEW.kind,NEW.reference,NEW.business_on,NEW.lender)))
                  THEN RAISE EXCEPTION 'Invalid opening origin' USING ERRCODE='23514'; END IF;
                  SELECT * INTO STRICT root FROM finance.opening_facts WHERE source_id=NEW.source_id AND previous_id IS NULL;

                  -- Serialize against ordinary consumers, including writers on older snapshots.
                  CASE root.kind
                  WHEN 'expenseAdvance' THEN
                    UPDATE finance.expense_advance_epochs SET epoch=epoch+1 WHERE advance_id=root.source_id;
                    SELECT employee_id INTO subject FROM finance.expense_advances
                      WHERE id=root.source_id AND account_id IS NULL AND amount=root.amount AND business_on=root.business_on
                        AND idempotency_key=root.id AND actor_user_id=(SELECT actor_user_id FROM finance.opening_revisions WHERE id=root.revision_id);
                  WHEN 'reimbursement' THEN
                    INSERT INTO finance.reimbursement_payout_epochs AS e VALUES(root.source_id,1)
                      ON CONFLICT (reimbursement_id) DO UPDATE SET epoch=e.epoch+1;
                    SELECT employee_id INTO subject FROM finance.approved_reimbursements
                      WHERE id=root.source_id AND contribution_id IS NULL AND amount=root.amount
                        AND actor_user_id=(SELECT actor_user_id FROM finance.opening_revisions WHERE id=root.revision_id);
                  WHEN 'salaryAdvance' THEN
                    INSERT INTO finance.salary_advance_epochs AS e VALUES(root.source_id,1)
                      ON CONFLICT (advance_id) DO UPDATE SET epoch=e.epoch+1;
                    SELECT employee_id,recorder_employee_id INTO subject,recorder FROM finance.salary_advances
                      WHERE id=root.source_id AND movement_id IS NULL;
                  WHEN 'salaryArrears' THEN
                    INSERT INTO finance.salary_allocation_epochs AS e VALUES(root.source_id,1)
                      ON CONFLICT (period_id) DO UPDATE SET epoch=e.epoch+1;
                    SELECT p.employee_id,o.approver_employee_id INTO subject,recorder
                      FROM finance.salary_periods p JOIN finance.salary_obligations o ON o.period_id=p.id
                      WHERE p.id=root.source_id AND p.opening_arrears AND p.month<=root.business_on
                        AND o.amount=root.amount AND o.idempotency_key=root.id;
                  WHEN 'loanPrincipal' THEN
                    IF root.id<>root.source_id THEN RAISE EXCEPTION 'Invalid loan identity' USING ERRCODE='23514'; END IF;
                    INSERT INTO finance.loan_epochs AS e VALUES(root.id,1)
                      ON CONFLICT (loan_id) DO UPDATE SET epoch=e.epoch+1;
                  END CASE;
                  IF root.kind<>'loanPrincipal' AND NOT EXISTS (SELECT FROM people.employees WHERE id=subject AND is_active)
                  THEN RAISE EXCEPTION 'Invalid employee opening' USING ERRCODE='23514'; END IF;
                  IF root.kind IN ('salaryArrears','salaryAdvance','reimbursement') AND NOT EXISTS (
                    SELECT FROM people.employees WHERE user_id=actor AND is_active AND id<>subject
                      AND (NEW.previous_id IS NOT NULL OR recorder IS NULL OR id=recorder))
                  THEN RAISE EXCEPTION 'Invalid opening identity' USING ERRCODE='23514'; END IF;
                  IF coalesce(finance.opening_remaining(root.kind,root.source_id),-1)<0
                  THEN RAISE EXCEPTION 'Opening amount is below effective settlements.' USING ERRCODE='23514'; END IF;
                  RETURN NULL;
                END $$;
                DROP TRIGGER opening_fact_shape ON finance.opening_facts;
                CREATE CONSTRAINT TRIGGER opening_fact_shape AFTER INSERT ON finance.opening_facts
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
                  WHEN (NEW.kind NOT IN ('expenseAdvance','reimbursement','salaryAdvance','salaryArrears','loanPrincipal'))
                  EXECUTE FUNCTION finance.check_opening_fact();
                CREATE CONSTRAINT TRIGGER extended_opening_shape AFTER INSERT ON finance.opening_facts
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
                  WHEN (NEW.kind IN ('expenseAdvance','reimbursement','salaryAdvance','salaryArrears','loanPrincipal'))
                  EXECUTE FUNCTION finance.check_extended_opening();
                """);
            RedirectCapacityReads(migrationBuilder, true);
        }

        // Preserve existing checks, including payout correction chains and salary actor checks.
        // As in FinancialOpening, fail migration rather than silently missing a changed guard.
        private static void RedirectCapacityReads(MigrationBuilder migrationBuilder, bool forward)
        {
            foreach (var (guard, original, effective) in new[]
            {
                ("reject_expense_advance_capacity", "expense_advances", "effective_expense_advances"),
                ("check_reimbursement_payout", "approved_reimbursements", "effective_reimbursements"),
                ("reject_reimbursement_payout_correction_capacity", "approved_reimbursements", "effective_reimbursements"),
                ("guard_salary_allocation", "salary_obligations", "effective_salary_obligations"),
            })
            {
                var (from, to) = forward ? (original, effective) : (effective, original);
                migrationBuilder.Sql($"""
                    DO $$
                    DECLARE body text := pg_get_functiondef('finance.{guard}()'::regprocedure);
                    BEGIN
                      IF position('finance.{from}' in body)=0 THEN RAISE EXCEPTION 'Unexpected {guard}'; END IF;
                      EXECUTE replace(body,'finance.{from}','finance.{to}');
                    END $$;
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT FROM finance.opening_facts WHERE kind IN
                    ('expenseAdvance','reimbursement','salaryAdvance','salaryArrears','loanPrincipal'))
                  THEN RAISE EXCEPTION 'Cannot discard employee or loan history'; END IF;
                END $$;
                """);
            RedirectCapacityReads(migrationBuilder, false);
            migrationBuilder.Sql("""
                DROP TRIGGER extended_opening_shape ON finance.opening_facts;
                DROP TRIGGER opening_fact_shape ON finance.opening_facts;
                CREATE CONSTRAINT TRIGGER opening_fact_shape AFTER INSERT ON finance.opening_facts
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance.check_opening_fact();
                DROP TRIGGER expense_opening ON finance.expense_advances;
                DROP TRIGGER reimbursement_opening ON finance.approved_reimbursements;
                DROP TRIGGER salary_advance_opening ON finance.salary_advances;
                DROP TRIGGER salary_period_opening ON finance.salary_periods;
                DROP TRIGGER loan_payment_capacity ON finance.loan_events;
                DROP TRIGGER opening_payout_identity ON finance.movements;
                DROP TRIGGER opening_payout_correction_identity ON finance.reimbursement_payout_corrections;
                DROP FUNCTION finance.check_opening_recorder();
                DROP FUNCTION finance.require_employee_opening(),finance.check_extended_opening(),
                  finance.check_loan_payment(),finance.opening_remaining(text,uuid);
                DROP VIEW finance.loan_balances,finance.effective_expense_advances,finance.effective_reimbursements,
                  finance.salary_dues,finance.salary_advance_balances;
                DROP VIEW finance.effective_salary_obligations;
                DROP TABLE finance.loan_epochs;
                ALTER VIEW finance.ordinary_salary_dues RENAME TO salary_dues;
                ALTER VIEW finance.ordinary_salary_advance_balances RENAME TO salary_advance_balances;
                DROP TRIGGER salary_advance_seal ON finance.salary_advances;
                DROP TRIGGER salary_advance_funding ON finance.salary_advances;
                CREATE TRIGGER salary_advance_seal BEFORE INSERT OR UPDATE OR DELETE ON finance.salary_advances
                  FOR EACH ROW EXECUTE FUNCTION finance.guard_salary_advance();
                DROP TRIGGER finance_expense_advances_shape_ck ON finance.expense_advances;
                CREATE CONSTRAINT TRIGGER finance_expense_advances_shape_ck AFTER INSERT ON finance.expense_advances
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance.reject_expense_advance_mismatch();
                DROP TRIGGER finance_approved_reimbursements_shape_ck ON finance.approved_reimbursements;
                CREATE CONSTRAINT TRIGGER finance_approved_reimbursements_shape_ck AFTER INSERT ON finance.approved_reimbursements
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance.reject_personal_contribution_mismatch();
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_loan_events_opening_facts_loan_id",
                schema: "finance",
                table: "loan_events");

            migrationBuilder.DropCheckConstraint(
                name: "salary_period_net_ck",
                schema: "finance",
                table: "salary_periods");

            migrationBuilder.DropCheckConstraint(
                name: "opening_kind",
                schema: "finance",
                table: "opening_facts");

            migrationBuilder.DropIndex(
                name: "IX_loan_events_loan_id",
                schema: "finance",
                table: "loan_events");

            migrationBuilder.DropColumn(
                name: "opening_arrears",
                schema: "finance",
                table: "salary_periods");

            migrationBuilder.DropColumn(
                name: "lender",
                schema: "finance",
                table: "opening_facts");

            migrationBuilder.DropColumn(
                name: "loan_id",
                schema: "finance",
                table: "loan_events");

            migrationBuilder.AlterColumn<Guid>(
                name: "movement_id",
                schema: "finance",
                table: "salary_advances",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "account_id",
                schema: "finance",
                table: "expense_advances",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "contribution_id",
                schema: "finance",
                table: "approved_reimbursements",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "salary_period_net_ck",
                schema: "finance",
                table: "salary_periods",
                sql: "net = base_pay + overtime_hours * overtime_rate + job_pay + bonus - deductions AND net = trunc(net) AND net > 0");

            migrationBuilder.AddCheckConstraint(
                name: "opening_kind",
                schema: "finance",
                table: "opening_facts",
                sql: "kind IN ('account','customerPayment','customerAdvance','supplierPayment','supplierAdvance','customerDebt','supplierDebt')\r\nAND (kind IN ('supplierPayment','supplierAdvance','supplierDebt')) = (supplier_id IS NOT NULL)\r\nAND (kind IN ('customerPayment','supplierPayment','customerDebt','supplierDebt')) = (obligation_id IS NOT NULL)");
        }
    }
}
