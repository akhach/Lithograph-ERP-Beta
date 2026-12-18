using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GuardOpeningPaymentCapacity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                -- Starting capacity uses the immutable initial price or gross purchase total.
                -- Only the current tip of each historical payment counts, never an advance,
                -- a later allocation/release, a live payment or another document's balance.
                CREATE FUNCTION finance.opening_payment_remaining(p_obligation uuid)
                RETURNS numeric LANGUAGE sql STABLE AS $$
                    SELECT CASE o.kind
                        WHEN 'customer_receivable' THEN (
                            SELECT v.amount FROM finance.obligation_adjustments a
                            JOIN work.agreed_price_versions v ON v.id = a.price_version_id
                            WHERE a.obligation_id = o.id AND v.sequence = 1)
                        WHEN 'supplier_payable' THEN (
                            SELECT p.supplier_total FROM purchasing.purchases p WHERE p.id = o.owner_id)
                        END - (
                            SELECT coalesce(sum(f.amount), 0) FROM finance.current_openings f
                            WHERE f.obligation_id = o.id AND f.kind IN ('customerPayment', 'supplierPayment'))
                    FROM finance.obligations o WHERE o.id = p_obligation
                $$;

                -- The unique revision chain and posting_transaction check serialize opening
                -- writers. AFTER INSERT sees the replacement instead of its predecessor.
                CREATE FUNCTION finance.guard_opening_payment_capacity()
                RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF coalesce(finance.opening_payment_remaining(NEW.obligation_id), -1) < 0 THEN
                        RAISE EXCEPTION 'Historical payments exceed the original document total.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END $$;
                CREATE TRIGGER opening_payment_capacity AFTER INSERT ON finance.opening_facts
                    FOR EACH ROW WHEN (NEW.kind IN ('customerPayment', 'supplierPayment'))
                    EXECUTE FUNCTION finance.guard_opening_payment_capacity();

                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT FROM (SELECT DISTINCT obligation_id FROM finance.current_openings
                                     WHERE kind IN ('customerPayment', 'supplierPayment')) AS documents
                        WHERE coalesce(finance.opening_payment_remaining(obligation_id), -1) < 0)
                    THEN RAISE EXCEPTION 'Review and correct existing historical overpayments before upgrading.';
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER opening_payment_capacity ON finance.opening_facts;
                DROP FUNCTION finance.guard_opening_payment_capacity();
                DROP FUNCTION finance.opening_payment_remaining(uuid);
                """);
        }
    }
}
