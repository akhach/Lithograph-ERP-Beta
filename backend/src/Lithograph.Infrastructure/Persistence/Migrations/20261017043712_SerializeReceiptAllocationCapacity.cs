using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SerializeReceiptAllocationCapacity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "allocation_epoch",
                schema: "finance",
                table: "obligations",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddCheckConstraint(
                name: "finance_obligations_allocation_epoch_ck",
                schema: "finance",
                table: "obligations",
                sql: "allocation_epoch >= 0");

            migrationBuilder.Sql(
                """
                CREATE TABLE finance.allocation_serial (
                    subject_kind text NOT NULL,
                    subject_id uuid NOT NULL,
                    epoch bigint NOT NULL DEFAULT 0,
                    CONSTRAINT finance_allocation_serial_pk PRIMARY KEY (subject_kind, subject_id),
                    CONSTRAINT finance_allocation_serial_kind_ck CHECK (subject_kind = 'receipt'),
                    CONSTRAINT finance_allocation_serial_epoch_ck CHECK (epoch >= 0),
                    CONSTRAINT finance_allocation_serial_receipt_fkey FOREIGN KEY (subject_id) REFERENCES finance.receipts (id) ON DELETE CASCADE
                );

                INSERT INTO finance.allocation_serial (subject_kind, subject_id, epoch)
                SELECT 'receipt', id, 0 FROM finance.receipts;

                CREATE FUNCTION finance.ensure_receipt_allocation_serial()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    INSERT INTO finance.allocation_serial (subject_kind, subject_id, epoch)
                    VALUES ('receipt', NEW.id, 0);
                    RETURN NULL;
                END;
                $$;

                CREATE TRIGGER finance_receipts_allocation_serial
                AFTER INSERT ON finance.receipts
                FOR EACH ROW
                EXECUTE FUNCTION finance.ensure_receipt_allocation_serial();

                CREATE OR REPLACE FUNCTION finance.reject_allocation_overflow()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_amount numeric;
                    v_net numeric;
                    v_pair numeric;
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
                    SELECT kind INTO v_kind FROM finance.obligations WHERE id = NEW.obligation_id;
                    IF NOT FOUND OR v_kind IS NULL THEN
                        RAISE EXCEPTION 'An allocation has no obligation.';
                    END IF;
                    IF v_kind <> 'customer_receivable' THEN
                        RAISE EXCEPTION 'A supplier payable cannot receive a customer allocation.';
                    END IF;

                    UPDATE finance.allocation_serial
                    SET epoch = epoch + 1
                    WHERE subject_kind = 'receipt' AND subject_id = NEW.receipt_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'An allocation has no receipt serial.';
                    END IF;

                    UPDATE finance.obligations
                    SET allocation_epoch = allocation_epoch + 1
                    WHERE id = NEW.obligation_id
                    RETURNING cancellation_treatment, customer_company_id, customer_contact_id
                    INTO v_cancellation, v_obligation_company, v_obligation_contact;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'An allocation has no obligation.';
                    END IF;

                    SELECT amount, customer_company_id, customer_contact_id
                    INTO v_amount, v_receipt_company, v_receipt_contact
                    FROM finance.receipts
                    WHERE id = NEW.receipt_id;
                    IF NOT FOUND OR v_amount IS NULL THEN
                        RAISE EXCEPTION 'An allocation has no receipt.';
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

                    SELECT COALESCE(SUM(delta), 0) INTO v_pair
                    FROM finance.receipt_allocations
                    WHERE receipt_id = NEW.receipt_id AND obligation_id = NEW.obligation_id;
                    IF v_pair < 0 THEN
                        RAISE EXCEPTION 'A receipt cannot release more than it allocated to one receivable.';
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

                CREATE OR REPLACE FUNCTION finance.reject_receivable_below_allocations()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_kind text;
                    v_total numeric;
                    v_allocated numeric;
                BEGIN
                    SELECT kind INTO v_kind FROM finance.obligations WHERE id = NEW.obligation_id;
                    IF NOT FOUND OR v_kind IS NULL OR v_kind <> 'customer_receivable' THEN
                        RETURN NULL;
                    END IF;

                    UPDATE finance.obligations
                    SET allocation_epoch = allocation_epoch + 1
                    WHERE id = NEW.obligation_id;
                    IF NOT FOUND THEN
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

                CREATE FUNCTION finance.reject_receipt_correction_with_allocation()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_net numeric;
                BEGIN
                    UPDATE finance.allocation_serial
                    SET epoch = epoch + 1
                    WHERE subject_kind = 'receipt' AND subject_id = NEW.target_receipt_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'A receipt correction has no allocation serial.';
                    END IF;

                    SELECT COALESCE(SUM(delta), 0) INTO v_net
                    FROM finance.receipt_allocations
                    WHERE receipt_id = NEW.target_receipt_id;

                    IF v_net <> 0 THEN
                        RAISE EXCEPTION 'A receipt correction cannot leave an allocation on the corrected receipt.';
                    END IF;

                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER finance_receipt_corrections_allocation_ck
                AFTER INSERT ON finance.receipt_corrections
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_receipt_correction_with_allocation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_receipt_corrections_allocation_ck ON finance.receipt_corrections;
                DROP FUNCTION IF EXISTS finance.reject_receipt_correction_with_allocation();
                DROP TRIGGER IF EXISTS finance_receipts_allocation_serial ON finance.receipts;
                DROP FUNCTION IF EXISTS finance.ensure_receipt_allocation_serial();

                CREATE OR REPLACE FUNCTION finance.reject_allocation_overflow()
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

                CREATE OR REPLACE FUNCTION finance.reject_receivable_below_allocations()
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

                DROP TABLE IF EXISTS finance.allocation_serial;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "finance_obligations_allocation_epoch_ck",
                schema: "finance",
                table: "obligations");

            migrationBuilder.DropColumn(
                name: "allocation_epoch",
                schema: "finance",
                table: "obligations");
        }
    }
}
