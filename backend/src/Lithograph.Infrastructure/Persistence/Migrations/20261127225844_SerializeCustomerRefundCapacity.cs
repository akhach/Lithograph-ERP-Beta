using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SerializeCustomerRefundCapacity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "customer_refund_epochs",
                schema: "finance",
                columns: table => new
                {
                    decision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    epoch = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_refund_epochs", x => x.decision_id);
                    table.CheckConstraint("finance_customer_refund_epochs_epoch_ck", "epoch >= 0");
                    table.ForeignKey(
                        name: "finance_customer_refund_epochs_decision_id_fkey",
                        column: x => x.decision_id,
                        principalSchema: "finance",
                        principalTable: "cancellation_decisions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql(
                """
                INSERT INTO finance.customer_refund_epochs (decision_id, epoch)
                SELECT id, 0 FROM finance.cancellation_decisions;

                CREATE FUNCTION finance.ensure_customer_refund_epoch()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    INSERT INTO finance.customer_refund_epochs (decision_id, epoch)
                    VALUES (NEW.id, 0);
                    RETURN NULL;
                END;
                $$;

                CREATE TRIGGER finance_cancellation_decisions_refund_epoch
                AFTER INSERT ON finance.cancellation_decisions
                FOR EACH ROW
                EXECUTE FUNCTION finance.ensure_customer_refund_epoch();

                CREATE OR REPLACE FUNCTION finance.reject_customer_refund_capacity()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_due numeric;
                    v_obligation uuid;
                    v_actor uuid;
                    v_key uuid;
                    v_reserved numeric;
                    v_paid numeric;
                BEGIN
                    SELECT refund_due, obligation_id, actor_user_id, idempotency_key
                    INTO v_due, v_obligation, v_actor, v_key
                    FROM finance.cancellation_decisions
                    WHERE id = NEW.decision_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'A customer refund must belong to a cancellation decision.' USING ERRCODE = '23514';
                    END IF;

                    UPDATE finance.customer_refund_epochs
                    SET epoch = epoch + 1
                    WHERE decision_id = NEW.decision_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'A customer refund has no authorization serial.' USING ERRCODE = '23514';
                    END IF;

                    SELECT COALESCE(-SUM(delta), 0) INTO v_reserved
                    FROM finance.receipt_allocations
                    WHERE kind = 'refund_commitment'
                      AND obligation_id = v_obligation
                      AND actor_user_id = v_actor
                      AND idempotency_key = v_key;

                    IF v_reserved <> v_due THEN
                        RAISE EXCEPTION 'A customer refund must be backed by the committed receipts.' USING ERRCODE = '23514';
                    END IF;

                    SELECT COALESCE(SUM(amount), 0) INTO v_paid
                    FROM finance.customer_refunds
                    WHERE decision_id = NEW.decision_id;

                    IF v_paid > v_reserved THEN
                        RAISE EXCEPTION 'A customer refund cannot exceed the amount still to refund.' USING ERRCODE = '23514';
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
                CREATE OR REPLACE FUNCTION finance.reject_customer_refund_capacity()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_due numeric;
                    v_obligation uuid;
                    v_actor uuid;
                    v_key uuid;
                    v_reserved numeric;
                    v_paid numeric;
                BEGIN
                    SELECT refund_due, obligation_id, actor_user_id, idempotency_key
                    INTO v_due, v_obligation, v_actor, v_key
                    FROM finance.cancellation_decisions
                    WHERE id = NEW.decision_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'A customer refund must belong to a cancellation decision.' USING ERRCODE = '23514';
                    END IF;

                    SELECT COALESCE(-SUM(delta), 0) INTO v_reserved
                    FROM finance.receipt_allocations
                    WHERE kind = 'refund_commitment'
                      AND obligation_id = v_obligation
                      AND actor_user_id = v_actor
                      AND idempotency_key = v_key;

                    IF v_reserved <> v_due THEN
                        RAISE EXCEPTION 'A customer refund must be backed by the committed receipts.' USING ERRCODE = '23514';
                    END IF;

                    SELECT COALESCE(SUM(amount), 0) INTO v_paid
                    FROM finance.customer_refunds
                    WHERE decision_id = NEW.decision_id;

                    IF v_paid > v_reserved THEN
                        RAISE EXCEPTION 'A customer refund cannot exceed the amount still to refund.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END;
                $$;

                DROP TRIGGER IF EXISTS finance_cancellation_decisions_refund_epoch ON finance.cancellation_decisions;
                DROP FUNCTION IF EXISTS finance.ensure_customer_refund_epoch();
                """);

            migrationBuilder.DropTable(
                name: "customer_refund_epochs",
                schema: "finance");
        }
    }
}
