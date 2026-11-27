using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SealCancellationDecisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE FUNCTION finance.reject_cancellation_decision_change()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'A cancellation decision cannot be changed.' USING ERRCODE = '23514';
                END;
                $$;

                CREATE TRIGGER finance_cancellation_decisions_seal
                BEFORE UPDATE OR DELETE ON finance.cancellation_decisions
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_cancellation_decision_change();

                CREATE FUNCTION finance.reject_cancellation_decision_commitment()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_obligation uuid;
                    v_actor uuid;
                    v_key uuid;
                    v_due numeric;
                    v_reserved numeric;
                BEGIN
                    IF TG_TABLE_NAME = 'receipt_allocations' THEN
                        IF NEW.kind IS DISTINCT FROM 'refund_commitment' THEN
                            RETURN NULL;
                        END IF;

                        SELECT obligation_id, actor_user_id, idempotency_key, refund_due
                        INTO v_obligation, v_actor, v_key, v_due
                        FROM finance.cancellation_decisions
                        WHERE obligation_id = NEW.obligation_id
                          AND actor_user_id = NEW.actor_user_id
                          AND idempotency_key = NEW.idempotency_key;
                        IF NOT FOUND THEN
                            IF EXISTS (
                                SELECT 1 FROM finance.cancellation_decisions
                                WHERE idempotency_key = NEW.idempotency_key
                            ) THEN
                                RAISE EXCEPTION 'A refund commitment cannot belong to another cancellation decision.' USING ERRCODE = '23514';
                            END IF;
                            RAISE EXCEPTION 'A refund commitment must belong to a cancellation decision.' USING ERRCODE = '23514';
                        END IF;
                    ELSE
                        v_obligation := NEW.obligation_id;
                        v_actor := NEW.actor_user_id;
                        v_key := NEW.idempotency_key;
                        v_due := NEW.refund_due;
                    END IF;

                    SELECT COALESCE(-SUM(delta), 0) INTO v_reserved
                    FROM finance.receipt_allocations
                    WHERE kind = 'refund_commitment'
                      AND obligation_id = v_obligation
                      AND actor_user_id = v_actor
                      AND idempotency_key = v_key;

                    IF v_reserved <> v_due THEN
                        RAISE EXCEPTION 'A cancellation decision must reserve exactly its refund due.' USING ERRCODE = '23514';
                    END IF;

                    IF EXISTS (
                        SELECT 1 FROM finance.receipt_allocations
                        WHERE kind = 'refund_commitment'
                          AND obligation_id = v_obligation
                          AND (actor_user_id <> v_actor OR idempotency_key <> v_key)
                    ) THEN
                        RAISE EXCEPTION 'A refund commitment cannot belong to another cancellation decision.' USING ERRCODE = '23514';
                    END IF;

                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER finance_cancellation_decisions_commitment_ck
                AFTER INSERT ON finance.cancellation_decisions
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_cancellation_decision_commitment();

                CREATE CONSTRAINT TRIGGER finance_receipt_allocations_commitment_ck
                AFTER INSERT ON finance.receipt_allocations
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_cancellation_decision_commitment();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_receipt_allocations_commitment_ck ON finance.receipt_allocations;
                DROP TRIGGER IF EXISTS finance_cancellation_decisions_commitment_ck ON finance.cancellation_decisions;
                DROP FUNCTION IF EXISTS finance.reject_cancellation_decision_commitment();
                DROP TRIGGER IF EXISTS finance_cancellation_decisions_seal ON finance.cancellation_decisions;
                DROP FUNCTION IF EXISTS finance.reject_cancellation_decision_change();
                """);
        }
    }
}
