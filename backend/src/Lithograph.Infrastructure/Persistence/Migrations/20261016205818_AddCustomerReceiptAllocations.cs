using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerReceiptAllocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("CREATE SEQUENCE finance.allocation_posting_seq AS bigint START WITH 1 INCREMENT BY 1;");

            migrationBuilder.AddColumn<bool>(
                name: "finished_work_left_outstanding",
                schema: "finance",
                table: "receipt_corrections",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "customer_company_id",
                schema: "finance",
                table: "obligations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "customer_contact_id",
                schema: "finance",
                table: "obligations",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "receipt_allocations",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    obligation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    delta = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    posting_sequence = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('finance.allocation_posting_seq')"),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receipt_allocations", x => x.id);
                    table.CheckConstraint("finance_receipt_allocations_delta_ck", "delta <> 0 AND delta = trunc(delta) AND delta BETWEEN -999999999999 AND 999999999999\nAND ((kind = 'allocate' AND delta > 0) OR (kind = 'release' AND delta < 0) OR (kind = 'correction') OR (kind = 'price_change' AND delta < 0))");
                    table.CheckConstraint("finance_receipt_allocations_kind_ck", "kind IN ('allocate', 'release', 'correction', 'price_change')");
                    table.ForeignKey(
                        name: "finance_receipt_allocations_actor_user_id_fkey",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_receipt_allocations_obligation_id_fkey",
                        column: x => x.obligation_id,
                        principalSchema: "finance",
                        principalTable: "obligations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_receipt_allocations_receipt_id_fkey",
                        column: x => x.receipt_id,
                        principalSchema: "finance",
                        principalTable: "receipts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_obligations_customer_company_id",
                schema: "finance",
                table: "obligations",
                column: "customer_company_id");

            migrationBuilder.CreateIndex(
                name: "IX_obligations_customer_contact_id",
                schema: "finance",
                table: "obligations",
                column: "customer_contact_id");

            migrationBuilder.CreateIndex(
                name: "finance_receipt_allocations_obligation_idx",
                schema: "finance",
                table: "receipt_allocations",
                column: "obligation_id");

            migrationBuilder.CreateIndex(
                name: "finance_receipt_allocations_posting_sequence_uq",
                schema: "finance",
                table: "receipt_allocations",
                column: "posting_sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_receipt_allocations_receipt_idx",
                schema: "finance",
                table: "receipt_allocations",
                column: "receipt_id");

            migrationBuilder.CreateIndex(
                name: "IX_receipt_allocations_actor_user_id",
                schema: "finance",
                table: "receipt_allocations",
                column: "actor_user_id");

            migrationBuilder.AddForeignKey(
                name: "finance_obligations_customer_company_id_fkey",
                schema: "finance",
                table: "obligations",
                column: "customer_company_id",
                principalSchema: "partners",
                principalTable: "companies",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "finance_obligations_customer_contact_id_fkey",
                schema: "finance",
                table: "obligations",
                column: "customer_contact_id",
                principalSchema: "partners",
                principalTable: "contacts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(
                """
                ALTER SEQUENCE finance.allocation_posting_seq OWNED BY finance.receipt_allocations.posting_sequence;

                DO $$
                DECLARE
                    v_bad integer;
                BEGIN
                    SELECT count(*) INTO v_bad
                    FROM finance.obligations obligation
                    WHERE obligation.kind = 'customer_receivable'
                      AND EXISTS (SELECT 1 FROM work.orders work_order WHERE work_order.id = obligation.owner_id)
                      AND EXISTS (SELECT 1 FROM work.projects project WHERE project.id = obligation.owner_id);
                    IF v_bad > 0 THEN
                        RAISE EXCEPTION 'A customer receivable matches both an order and a project.';
                    END IF;

                    SELECT count(*) INTO v_bad
                    FROM finance.obligations obligation
                    JOIN work.orders work_order ON work_order.id = obligation.owner_id
                    WHERE obligation.kind = 'customer_receivable'
                      AND work_order.project_id IS NOT NULL;
                    IF v_bad > 0 THEN
                        RAISE EXCEPTION 'A project order has a customer receivable.';
                    END IF;

                    SELECT count(*) INTO v_bad
                    FROM finance.obligations obligation
                    WHERE obligation.kind = 'customer_receivable'
                      AND NOT EXISTS (
                          SELECT 1 FROM work.orders work_order
                          WHERE work_order.id = obligation.owner_id AND work_order.project_id IS NULL)
                      AND NOT EXISTS (
                          SELECT 1 FROM work.projects project WHERE project.id = obligation.owner_id);
                    IF v_bad > 0 THEN
                        RAISE EXCEPTION 'A customer receivable has no standalone order or project.';
                    END IF;

                    SELECT count(*) INTO v_bad
                    FROM finance.obligations obligation
                    JOIN work.orders work_order ON work_order.id = obligation.owner_id
                    WHERE obligation.kind = 'customer_receivable'
                      AND work_order.project_id IS NULL
                      AND (
                          (work_order.customer_company_id IS NULL AND work_order.customer_contact_id IS NULL)
                          OR (work_order.customer_company_id IS NOT NULL AND work_order.customer_contact_id IS NOT NULL));
                    IF v_bad > 0 THEN
                        RAISE EXCEPTION 'A standalone order receivable has no single customer.';
                    END IF;

                    SELECT count(*) INTO v_bad
                    FROM finance.obligations obligation
                    JOIN work.projects project ON project.id = obligation.owner_id
                    WHERE obligation.kind = 'customer_receivable'
                      AND (
                          (project.customer_company_id IS NULL AND project.customer_contact_id IS NULL)
                          OR (project.customer_company_id IS NOT NULL AND project.customer_contact_id IS NOT NULL));
                    IF v_bad > 0 THEN
                        RAISE EXCEPTION 'A project receivable has no single customer.';
                    END IF;

                    UPDATE finance.obligations obligation
                    SET customer_company_id = work_order.customer_company_id,
                        customer_contact_id = work_order.customer_contact_id
                    FROM work.orders work_order
                    WHERE obligation.kind = 'customer_receivable'
                      AND obligation.owner_id = work_order.id
                      AND work_order.project_id IS NULL;

                    UPDATE finance.obligations obligation
                    SET customer_company_id = project.customer_company_id,
                        customer_contact_id = project.customer_contact_id
                    FROM work.projects project
                    WHERE obligation.kind = 'customer_receivable'
                      AND obligation.owner_id = project.id;

                    SELECT count(*) INTO v_bad
                    FROM finance.obligations obligation
                    WHERE obligation.kind = 'supplier_payable'
                      AND (obligation.customer_company_id IS NOT NULL OR obligation.customer_contact_id IS NOT NULL);
                    IF v_bad > 0 THEN
                        RAISE EXCEPTION 'A supplier payable was given a customer.';
                    END IF;

                    SELECT count(*) INTO v_bad
                    FROM finance.obligations obligation
                    WHERE obligation.kind = 'customer_receivable'
                      AND (
                          (obligation.customer_company_id IS NULL AND obligation.customer_contact_id IS NULL)
                          OR (obligation.customer_company_id IS NOT NULL AND obligation.customer_contact_id IS NOT NULL));
                    IF v_bad > 0 THEN
                        RAISE EXCEPTION 'A customer receivable has no single customer.';
                    END IF;
                END $$;

                ALTER TABLE finance.obligations
                ADD CONSTRAINT finance_obligations_customer_ck
                CHECK ((kind = 'customer_receivable' AND ((customer_company_id IS NOT NULL AND customer_contact_id IS NULL) OR (customer_company_id IS NULL AND customer_contact_id IS NOT NULL))) OR (kind = 'supplier_payable' AND customer_company_id IS NULL AND customer_contact_id IS NULL));

                CREATE FUNCTION finance.reject_obligation_customer_change()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    IF NEW.customer_company_id IS DISTINCT FROM OLD.customer_company_id
                       OR NEW.customer_contact_id IS DISTINCT FROM OLD.customer_contact_id THEN
                        RAISE EXCEPTION 'The receivable customer cannot be changed.';
                    END IF;
                    RETURN NEW;
                END;
                $$;

                CREATE TRIGGER finance_obligations_customer_seal
                BEFORE UPDATE ON finance.obligations
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_obligation_customer_change();

                CREATE FUNCTION finance.reject_allocation_mutation()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'A posted receipt allocation cannot be changed or deleted.';
                END;
                $$;

                CREATE TRIGGER finance_receipt_allocations_seal
                BEFORE UPDATE OR DELETE ON finance.receipt_allocations
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_allocation_mutation();

                CREATE FUNCTION finance.reject_allocation_overflow()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_amount numeric;
                    v_net numeric;
                    v_superseded boolean;
                    v_kind text;
                    v_cancellation text;
                    v_receipt_company uuid;
                    v_receipt_contact uuid;
                    v_obligation_company uuid;
                    v_obligation_contact uuid;
                    v_obligation_net numeric;
                    v_obligation_total numeric;
                BEGIN
                    PERFORM id FROM finance.receipts WHERE id = NEW.receipt_id FOR UPDATE;
                    SELECT amount, customer_company_id, customer_contact_id
                    INTO v_amount, v_receipt_company, v_receipt_contact
                    FROM finance.receipts
                    WHERE id = NEW.receipt_id;
                    IF NOT FOUND OR v_amount IS NULL THEN
                        RAISE EXCEPTION 'An allocation has no receipt.';
                    END IF;

                    PERFORM id FROM finance.obligations WHERE id = NEW.obligation_id FOR UPDATE;
                    SELECT kind, cancellation_treatment, customer_company_id, customer_contact_id
                    INTO v_kind, v_cancellation, v_obligation_company, v_obligation_contact
                    FROM finance.obligations
                    WHERE id = NEW.obligation_id;
                    IF NOT FOUND OR v_kind IS NULL THEN
                        RAISE EXCEPTION 'An allocation has no obligation.';
                    END IF;

                    IF v_kind <> 'customer_receivable' THEN
                        RAISE EXCEPTION 'A supplier payable cannot receive a customer allocation.';
                    END IF;

                    IF NEW.delta > 0 AND v_cancellation = 'pending' THEN
                        RAISE EXCEPTION 'A cancellation-pending receivable accepts no new allocation.';
                    END IF;

                    IF v_receipt_company IS DISTINCT FROM v_obligation_company
                       OR v_receipt_contact IS DISTINCT FROM v_obligation_contact THEN
                        RAISE EXCEPTION 'An allocation must use the same customer.';
                    END IF;

                    SELECT EXISTS (
                        SELECT 1 FROM finance.receipt_corrections correction
                        WHERE correction.target_receipt_id = NEW.receipt_id)
                    INTO v_superseded;

                    SELECT COALESCE(SUM(delta), 0) INTO v_net
                    FROM finance.receipt_allocations
                    WHERE receipt_id = NEW.receipt_id;

                    IF v_superseded THEN
                        IF v_net <> 0 THEN
                            RAISE EXCEPTION 'A superseded receipt cannot keep an allocation.';
                        END IF;
                    ELSIF v_net < 0 OR v_net > v_amount THEN
                        RAISE EXCEPTION 'Receipt allocations exceed the receipt.';
                    END IF;

                    SELECT COALESCE(SUM(delta), 0) INTO v_obligation_net
                    FROM finance.receipt_allocations
                    WHERE obligation_id = NEW.obligation_id;

                    SELECT COALESCE(SUM(delta), 0) INTO v_obligation_total
                    FROM finance.obligation_adjustments
                    WHERE obligation_id = NEW.obligation_id;

                    IF v_obligation_net < 0 OR v_obligation_net > v_obligation_total THEN
                        RAISE EXCEPTION 'Receivable allocations exceed the obligation.';
                    END IF;

                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER finance_receipt_allocations_capacity_ck
                AFTER INSERT ON finance.receipt_allocations
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_allocation_overflow();

                CREATE FUNCTION finance.reject_receivable_below_allocations()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_kind text;
                    v_total numeric;
                    v_allocated numeric;
                BEGIN
                    PERFORM id FROM finance.obligations WHERE id = NEW.obligation_id FOR UPDATE;
                    SELECT kind INTO v_kind FROM finance.obligations WHERE id = NEW.obligation_id;
                    IF NOT FOUND OR v_kind IS NULL OR v_kind <> 'customer_receivable' THEN
                        RETURN NULL;
                    END IF;

                    SELECT COALESCE(SUM(delta), 0) INTO v_total
                    FROM finance.obligation_adjustments
                    WHERE obligation_id = NEW.obligation_id;

                    SELECT COALESCE(SUM(delta), 0) INTO v_allocated
                    FROM finance.receipt_allocations
                    WHERE obligation_id = NEW.obligation_id;

                    IF v_total < 0 OR v_total < v_allocated THEN
                        RAISE EXCEPTION 'A receivable cannot fall below its allocations or below zero.';
                    END IF;

                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER finance_obligation_adjustments_allocation_floor_ck
                AFTER INSERT ON finance.obligation_adjustments
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_receivable_below_allocations();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_obligation_adjustments_allocation_floor_ck ON finance.obligation_adjustments;
                DROP FUNCTION IF EXISTS finance.reject_receivable_below_allocations();
                DROP TRIGGER IF EXISTS finance_obligations_customer_seal ON finance.obligations;
                DROP FUNCTION IF EXISTS finance.reject_obligation_customer_change();
                DROP FUNCTION IF EXISTS finance.reject_allocation_overflow();
                DROP FUNCTION IF EXISTS finance.reject_allocation_mutation();
                """);

            migrationBuilder.DropForeignKey(
                name: "finance_obligations_customer_company_id_fkey",
                schema: "finance",
                table: "obligations");

            migrationBuilder.DropForeignKey(
                name: "finance_obligations_customer_contact_id_fkey",
                schema: "finance",
                table: "obligations");

            migrationBuilder.DropTable(
                name: "receipt_allocations",
                schema: "finance");

            migrationBuilder.DropIndex(
                name: "IX_obligations_customer_company_id",
                schema: "finance",
                table: "obligations");

            migrationBuilder.DropIndex(
                name: "IX_obligations_customer_contact_id",
                schema: "finance",
                table: "obligations");

            migrationBuilder.DropCheckConstraint(
                name: "finance_obligations_customer_ck",
                schema: "finance",
                table: "obligations");

            migrationBuilder.DropColumn(
                name: "finished_work_left_outstanding",
                schema: "finance",
                table: "receipt_corrections");

            migrationBuilder.DropColumn(
                name: "customer_company_id",
                schema: "finance",
                table: "obligations");

            migrationBuilder.DropColumn(
                name: "customer_contact_id",
                schema: "finance",
                table: "obligations");
        }
    }
}
