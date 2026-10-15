using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SealCalculationResultChildren : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // creation_xid is the top-level transaction that inserted the result.
            // Child rows are allowed only in that same transaction, which is how one command creates the aggregate.
            // A later transaction cannot append inputs, rates, or outputs. The column is not part of the entity model.
            migrationBuilder.Sql(
                """
                ALTER TABLE calculation.results
                    ADD COLUMN creation_xid xid8 NOT NULL DEFAULT pg_current_xact_id();

                CREATE FUNCTION calculation.reject_late_result_child()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    parent_xid xid8;
                BEGIN
                    SELECT result.creation_xid
                    INTO parent_xid
                    FROM calculation.results AS result
                    WHERE result.id = NEW.result_id;

                    IF parent_xid IS DISTINCT FROM pg_current_xact_id() THEN
                        RAISE EXCEPTION 'sealed calculation result';
                    END IF;

                    RETURN NEW;
                END;
                $$;

                CREATE TRIGGER calculation_result_inputs_insert_seal
                BEFORE INSERT ON calculation.result_inputs
                FOR EACH ROW
                EXECUTE FUNCTION calculation.reject_late_result_child();

                CREATE TRIGGER calculation_result_rates_insert_seal
                BEFORE INSERT ON calculation.result_rates
                FOR EACH ROW
                EXECUTE FUNCTION calculation.reject_late_result_child();

                CREATE TRIGGER calculation_result_outputs_insert_seal
                BEFORE INSERT ON calculation.result_outputs
                FOR EACH ROW
                EXECUTE FUNCTION calculation.reject_late_result_child();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS calculation_result_outputs_insert_seal ON calculation.result_outputs;
                DROP TRIGGER IF EXISTS calculation_result_rates_insert_seal ON calculation.result_rates;
                DROP TRIGGER IF EXISTS calculation_result_inputs_insert_seal ON calculation.result_inputs;
                DROP FUNCTION IF EXISTS calculation.reject_late_result_child();
                ALTER TABLE calculation.results DROP COLUMN IF EXISTS creation_xid;
                """);
        }
    }
}
