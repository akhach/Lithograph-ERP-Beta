using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FinancialOpening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "finance_supplier_payments_purchase_id_fkey",
                schema: "finance",
                table: "supplier_payments");

            migrationBuilder.DropCheckConstraint(
                name: "finance_receipts_declaration_ck",
                schema: "finance",
                table: "receipts");

            migrationBuilder.AlterColumn<Guid>(
                name: "account_id",
                schema: "finance",
                table: "supplier_advances",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "account_id",
                schema: "finance",
                table: "receipts",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.CreateTable(
                name: "opening_revisions",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    previous_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "text", nullable: false),
                    starting_on = table.Column<DateOnly>(type: "date", nullable: false),
                    draft = table.Column<string>(type: "jsonb", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_opening_revisions", x => x.id);
                    table.CheckConstraint("opening_action", "action IN ('draft','confirm','correct') AND (action = 'correct') = (reason IS NOT NULL) AND length(trim(reason)) >= 3");
                    table.CheckConstraint("opening_revision", "revision > 0 AND (revision = 1) = (previous_id IS NULL)");
                    table.ForeignKey(
                        name: "FK_opening_revisions_opening_revisions_previous_id",
                        column: x => x.previous_id,
                        principalSchema: "finance",
                        principalTable: "opening_revisions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opening_revisions_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "opening_facts",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    previous_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    reference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    business_on = table.Column<DateOnly>(type: "date", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    obligation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_opening_facts", x => x.id);
                    table.CheckConstraint("opening_amount", "amount = trunc(amount) AND amount BETWEEN 0 AND 999999999999 AND length(trim(reference)) >= 3");
                    table.CheckConstraint("opening_kind", "kind IN ('account','customerPayment','customerAdvance','supplierPayment','supplierAdvance','customerDebt','supplierDebt')\r\nAND (kind IN ('supplierPayment','supplierAdvance','supplierDebt')) = (supplier_id IS NOT NULL)\r\nAND (kind IN ('customerPayment','supplierPayment','customerDebt','supplierDebt')) = (obligation_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_opening_facts_companies_supplier_id",
                        column: x => x.supplier_id,
                        principalSchema: "partners",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opening_facts_obligations_obligation_id",
                        column: x => x.obligation_id,
                        principalSchema: "finance",
                        principalTable: "obligations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opening_facts_opening_facts_previous_id",
                        column: x => x.previous_id,
                        principalSchema: "finance",
                        principalTable: "opening_facts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opening_facts_opening_revisions_revision_id",
                        column: x => x.revision_id,
                        principalSchema: "finance",
                        principalTable: "opening_revisions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "finance_receipts_declaration_ck",
                schema: "finance",
                table: "receipts",
                sql: "(account_id IS NOT NULL AND declaration = 'The money was received into this account on this date.') OR (account_id IS NULL AND declaration = 'Historical opening')");

            migrationBuilder.CreateIndex(
                name: "IX_opening_facts_obligation_id",
                schema: "finance",
                table: "opening_facts",
                column: "obligation_id");

            migrationBuilder.CreateIndex(
                name: "IX_opening_facts_previous_id",
                schema: "finance",
                table: "opening_facts",
                column: "previous_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_opening_facts_reference",
                schema: "finance",
                table: "opening_facts",
                column: "reference",
                unique: true,
                filter: "previous_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_opening_facts_revision_id",
                schema: "finance",
                table: "opening_facts",
                column: "revision_id");

            migrationBuilder.CreateIndex(
                name: "IX_opening_facts_source_id",
                schema: "finance",
                table: "opening_facts",
                column: "source_id",
                unique: true,
                filter: "previous_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_opening_facts_supplier_id",
                schema: "finance",
                table: "opening_facts",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "IX_opening_revisions_action",
                schema: "finance",
                table: "opening_revisions",
                column: "action",
                unique: true,
                filter: "action = 'confirm'");

            migrationBuilder.CreateIndex(
                name: "IX_opening_revisions_actor_user_id",
                schema: "finance",
                table: "opening_revisions",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_opening_revisions_previous_id",
                schema: "finance",
                table: "opening_revisions",
                column: "previous_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_opening_revisions_revision",
                schema: "finance",
                table: "opening_revisions",
                column: "revision",
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE finance.receipts ALTER COLUMN account_id DROP DEFAULT;
                ALTER TABLE finance.supplier_advances ALTER COLUMN account_id DROP DEFAULT;
                -- EF flushes under savepoints, so xmin may be a subtransaction ID.
                ALTER TABLE finance.opening_revisions ADD COLUMN posting_transaction xid8 NOT NULL DEFAULT pg_current_xact_id();
                CREATE VIEW finance.current_openings AS
                SELECT f.* FROM finance.opening_facts f
                WHERE NOT EXISTS (SELECT FROM finance.opening_facts n WHERE n.previous_id=f.id);

                CREATE VIEW finance.effective_accounts AS
                SELECT a.id,a.name,a.kind,a.currency,coalesce(f.amount,a.opening_amount) AS opening_amount,
                    a.opening_on,a.responsible_employee_id,a.actor_user_id,a.idempotency_key,a.recorded_at
                FROM finance.accounts a LEFT JOIN finance.current_openings f ON f.source_id=a.id AND f.kind='account';
                CREATE VIEW finance.effective_receipts AS
                SELECT r.id,r.account_id,r.customer_company_id,r.customer_contact_id,coalesce(f.amount,r.amount) AS amount,
                    r.currency,r.business_on,r.note,r.declaration,r.actor_user_id,r.idempotency_key,r.recorded_at
                FROM finance.receipts r LEFT JOIN finance.current_openings f ON f.source_id=r.id AND r.account_id IS NULL;
                CREATE VIEW finance.effective_advances AS
                SELECT a.id,a.supplier_id,a.account_id,coalesce(f.amount,a.amount) AS amount,
                    a.currency,a.business_on,a.actor_user_id,a.idempotency_key,a.recorded_at
                FROM finance.supplier_advances a LEFT JOIN finance.current_openings f ON f.source_id=a.id AND a.account_id IS NULL;

                CREATE FUNCTION finance.guard_opening_revision() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP <> 'INSERT' OR (NEW.revision=1 AND NEW.action<>'draft')
                    OR (NEW.revision>1 AND NOT EXISTS (
                      SELECT FROM finance.opening_revisions p WHERE p.id=NEW.previous_id AND p.revision=NEW.revision-1
                      AND (NEW.action='correct')=(p.action<>'draft')
                      AND (NEW.action='draft' OR (NEW.starting_on=p.starting_on AND NEW.draft=p.draft))))
                  THEN RAISE EXCEPTION 'Invalid opening revision' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER opening_revision_chain BEFORE INSERT OR UPDATE OR DELETE ON finance.opening_revisions
                  FOR EACH ROW EXECUTE FUNCTION finance.guard_opening_revision();
                CREATE TRIGGER opening_fact_seal BEFORE UPDATE OR DELETE ON finance.opening_facts
                  FOR EACH ROW EXECUTE FUNCTION finance.reject_obligation_adjustment_mutation();

                -- Only a matching, sealed opening can omit the funding movement. The original
                -- movement-side triggers still reject any movement against a historical source.
                DROP TRIGGER finance_receipts_shape_ck ON finance.receipts;
                CREATE CONSTRAINT TRIGGER finance_receipts_shape_ck AFTER INSERT ON finance.receipts
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.account_id IS NOT NULL)
                  EXECUTE FUNCTION finance.reject_incomplete_receipt();
                DROP TRIGGER finance_supplier_advances_shape_ck ON finance.supplier_advances;
                CREATE CONSTRAINT TRIGGER finance_supplier_advances_shape_ck AFTER INSERT ON finance.supplier_advances
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.account_id IS NOT NULL)
                  EXECUTE FUNCTION finance.reject_supplier_advance_mismatch();
                CREATE FUNCTION finance.require_opening_source() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NOT EXISTS (SELECT FROM finance.opening_facts f WHERE f.source_id=NEW.id AND f.previous_id IS NULL
                    AND f.amount=NEW.amount AND f.business_on=NEW.business_on
                    AND ((TG_TABLE_NAME='receipts' AND f.kind IN ('customerAdvance','customerPayment'))
                      OR (TG_TABLE_NAME='supplier_advances' AND f.kind='supplierAdvance')))
                  THEN RAISE EXCEPTION 'Missing financial opening' USING ERRCODE='23514'; END IF;
                  RETURN NULL;
                END $$;
                CREATE CONSTRAINT TRIGGER opening_receipt AFTER INSERT ON finance.receipts
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.account_id IS NULL)
                  EXECUTE FUNCTION finance.require_opening_source();
                CREATE CONSTRAINT TRIGGER opening_advance AFTER INSERT ON finance.supplier_advances
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.account_id IS NULL)
                  EXECUTE FUNCTION finance.require_opening_source();

                -- Keep the ordinary purchase FK. The payment owner slot can instead identify
                -- a specific independent supplier debt; the existing owner/obligation check stays.
                ALTER TABLE finance.supplier_payments ADD COLUMN independent boolean NOT NULL DEFAULT false,
                  ADD COLUMN purchase_record_id uuid GENERATED ALWAYS AS
                    (CASE WHEN NOT independent THEN purchase_id END) STORED REFERENCES purchasing.purchases(id);
                CREATE FUNCTION finance.check_payable_owner() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE supplier uuid;
                BEGIN
                  SELECT supplier_id INTO supplier FROM finance.opening_facts
                    WHERE kind='supplierDebt' AND previous_id IS NULL AND source_id=NEW.purchase_id AND obligation_id=NEW.obligation_id;
                  IF TG_TABLE_NAME='supplier_payments' THEN
                    NEW.independent := supplier IS NOT NULL;
                  ELSE
                    IF supplier IS NULL THEN SELECT supplier_id INTO supplier FROM purchasing.purchases WHERE id=NEW.purchase_id; END IF;
                    IF NOT EXISTS (SELECT FROM finance.supplier_advances a,finance.obligations o
                      WHERE a.id=NEW.advance_id AND a.supplier_id=supplier AND o.id=NEW.obligation_id
                        AND o.owner_id=NEW.purchase_id AND o.kind='supplier_payable')
                    THEN RAISE EXCEPTION 'Unrelated advance' USING ERRCODE='23514'; END IF;
                  END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER payment_owner BEFORE INSERT ON finance.supplier_payments
                  FOR EACH ROW EXECUTE FUNCTION finance.check_payable_owner();
                CREATE TRIGGER advance_owner BEFORE INSERT ON finance.supplier_advance_applications
                  FOR EACH ROW EXECUTE FUNCTION finance.check_payable_owner();

                ALTER FUNCTION finance.effective_supplier_applied(uuid) RENAME TO ordinary_supplier_applied;
                CREATE FUNCTION finance.effective_supplier_applied(p_obligation uuid) RETURNS numeric LANGUAGE sql STABLE AS $$
                  SELECT finance.ordinary_supplier_applied(p_obligation) + coalesce(sum(amount),0)
                    FROM finance.current_openings WHERE kind='supplierPayment' AND obligation_id=p_obligation
                $$;
                ALTER FUNCTION finance.effective_supplier_advance(uuid) RENAME TO ordinary_supplier_advance;
                CREATE FUNCTION finance.effective_supplier_advance(p_advance uuid) RETURNS numeric LANGUAGE sql STABLE AS $$
                  SELECT coalesce((SELECT amount FROM finance.current_openings WHERE source_id=p_advance AND kind='supplierAdvance'),
                    finance.ordinary_supplier_advance(p_advance))
                $$;
                CREATE TRIGGER opening_supplier_capacity AFTER INSERT ON finance.opening_facts
                  FOR EACH ROW WHEN (NEW.kind='supplierPayment') EXECUTE FUNCTION finance.reject_supplier_payable_overpayment();

                CREATE FUNCTION finance.check_opening_fact() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE root finance.opening_facts%ROWTYPE;
                BEGIN
                  IF NOT EXISTS (SELECT FROM finance.opening_revisions r WHERE r.id=NEW.revision_id
                    AND r.posting_transaction=pg_current_xact_id()
                    AND r.action=CASE WHEN NEW.previous_id IS NULL THEN 'confirm' ELSE 'correct' END
                    AND CASE WHEN NEW.kind='account' THEN NEW.business_on=r.starting_on ELSE NEW.business_on<r.starting_on END)
                  THEN RAISE EXCEPTION 'Invalid opening origin' USING ERRCODE='23514'; END IF;
                  IF NEW.previous_id IS NOT NULL AND NOT EXISTS (SELECT FROM finance.opening_facts f WHERE f.id=NEW.previous_id
                    AND (f.source_id,f.kind,f.reference,f.business_on,f.supplier_id,f.obligation_id)
                    IS NOT DISTINCT FROM (NEW.source_id,NEW.kind,NEW.reference,NEW.business_on,NEW.supplier_id,NEW.obligation_id))
                  THEN RAISE EXCEPTION 'Invalid opening replacement' USING ERRCODE='23514'; END IF;
                  SELECT * INTO STRICT root FROM finance.opening_facts WHERE source_id=NEW.source_id AND previous_id IS NULL;
                  IF root.kind='account' THEN
                    IF EXISTS (SELECT FROM finance.accounts WHERE id=root.source_id AND opening_amount=root.amount AND opening_on=root.business_on)
                    THEN RETURN NULL; END IF;
                  ELSIF root.kind IN ('customerAdvance','customerPayment') THEN
                    UPDATE finance.allocation_serial SET epoch=epoch+1 WHERE subject_kind='receipt' AND subject_id=root.source_id;
                    IF EXISTS (SELECT FROM finance.receipts WHERE id=root.source_id AND account_id IS NULL AND amount=root.amount AND business_on=root.business_on)
                      AND NEW.amount >= (SELECT coalesce(sum(delta),0) FROM finance.receipt_allocations
                        WHERE receipt_id=root.source_id AND kind<>'refund_commitment')
                      AND (root.kind='customerAdvance' OR EXISTS (SELECT FROM finance.receipt_allocations
                        WHERE receipt_id=root.source_id AND obligation_id=root.obligation_id AND delta=root.amount))
                    THEN RETURN NULL; END IF;
                  ELSIF root.kind='supplierAdvance' THEN
                    UPDATE finance.supplier_advance_epochs SET epoch=epoch+1 WHERE advance_id=root.source_id;
                    IF EXISTS (SELECT FROM finance.supplier_advances WHERE id=root.source_id AND account_id IS NULL
                      AND amount=root.amount AND supplier_id=root.supplier_id AND business_on=root.business_on)
                      AND NEW.amount >= finance.unreleased_supplier_advance(root.source_id)+finance.effective_supplier_refunds(root.source_id)
                    THEN RETURN NULL; END IF;
                  ELSIF root.kind='supplierPayment' THEN
                    IF EXISTS (SELECT FROM finance.obligations o JOIN purchasing.purchases p ON p.id=o.owner_id
                      WHERE o.id=root.obligation_id AND o.kind='supplier_payable' AND p.supplier_id=root.supplier_id)
                    THEN RETURN NULL; END IF;
                  ELSIF EXISTS (SELECT FROM finance.obligations o WHERE o.id=root.obligation_id AND o.owner_id=root.source_id
                    AND (o.kind='supplier_payable')=(root.kind='supplierDebt')
                    AND NEW.amount=(SELECT sum(delta) FROM finance.obligation_adjustments WHERE obligation_id=o.id))
                  THEN RETURN NULL; END IF;
                  RAISE EXCEPTION 'Invalid opening fact' USING ERRCODE='23514';
                END $$;
                CREATE CONSTRAINT TRIGGER opening_fact_shape AFTER INSERT ON finance.opening_facts
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance.check_opening_fact();

                -- Preserve the serialized M4 allocation checks; only change the capacity source.
                DO $$
                DECLARE body text := pg_get_functiondef('finance.reject_allocation_overflow()'::regprocedure);
                BEGIN
                  IF position('FROM finance.receipts' in body)=0 THEN RAISE EXCEPTION 'Unexpected M4 capacity function'; END IF;
                  EXECUTE replace(body,'FROM finance.receipts','FROM finance.effective_receipts');
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT FROM finance.opening_revisions) THEN RAISE EXCEPTION 'Cannot discard opening history'; END IF;
                  EXECUTE replace(pg_get_functiondef('finance.reject_allocation_overflow()'::regprocedure),
                    'FROM finance.effective_receipts','FROM finance.receipts');
                END $$;
                DROP VIEW finance.effective_accounts,finance.effective_receipts,finance.effective_advances;
                DROP FUNCTION finance.effective_supplier_applied(uuid),finance.effective_supplier_advance(uuid);
                ALTER FUNCTION finance.ordinary_supplier_applied(uuid) RENAME TO effective_supplier_applied;
                ALTER FUNCTION finance.ordinary_supplier_advance(uuid) RENAME TO effective_supplier_advance;
                DROP VIEW finance.current_openings;
                DROP TRIGGER payment_owner ON finance.supplier_payments;
                DROP TRIGGER advance_owner ON finance.supplier_advance_applications;
                ALTER TABLE finance.supplier_payments DROP COLUMN purchase_record_id, DROP COLUMN independent;
                DROP TRIGGER opening_receipt ON finance.receipts;
                DROP TRIGGER opening_advance ON finance.supplier_advances;
                DROP TRIGGER finance_receipts_shape_ck ON finance.receipts;
                DROP TRIGGER finance_supplier_advances_shape_ck ON finance.supplier_advances;
                CREATE CONSTRAINT TRIGGER finance_receipts_shape_ck AFTER INSERT ON finance.receipts
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance.reject_incomplete_receipt();
                CREATE CONSTRAINT TRIGGER finance_supplier_advances_shape_ck AFTER INSERT ON finance.supplier_advances
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance.reject_supplier_advance_mismatch();
                DROP TRIGGER opening_fact_shape ON finance.opening_facts;
                DROP TRIGGER opening_revision_chain ON finance.opening_revisions;
                DROP FUNCTION finance.require_opening_source(),finance.check_payable_owner(),finance.check_opening_fact(),finance.guard_opening_revision();
                """);
            migrationBuilder.DropTable(
                name: "opening_facts",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "opening_revisions",
                schema: "finance");

            migrationBuilder.DropCheckConstraint(
                name: "finance_receipts_declaration_ck",
                schema: "finance",
                table: "receipts");

            migrationBuilder.AlterColumn<Guid>(
                name: "account_id",
                schema: "finance",
                table: "supplier_advances",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "account_id",
                schema: "finance",
                table: "receipts",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "finance_receipts_declaration_ck",
                schema: "finance",
                table: "receipts",
                sql: "declaration = 'The money was received into this account on this date.'");

            migrationBuilder.AddForeignKey(
                name: "finance_supplier_payments_purchase_id_fkey",
                schema: "finance",
                table: "supplier_payments",
                column: "purchase_id",
                principalSchema: "purchasing",
                principalTable: "purchases",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
