using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplierAdvanceReleaseAmounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "finance_supplier_advance_releases_application_uq",
                schema: "finance",
                table: "supplier_advance_releases");

            migrationBuilder.AddColumn<decimal>(
                name: "amount",
                schema: "finance",
                table: "supplier_advance_releases",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.Sql(
                """
                UPDATE finance.supplier_advance_releases AS rel
                SET amount = application.amount
                FROM finance.supplier_advance_applications AS application
                WHERE application.id = rel.application_id;

                ALTER TABLE finance.supplier_advance_releases
                ALTER COLUMN amount DROP DEFAULT;
                """);

            migrationBuilder.CreateIndex(
                name: "finance_supplier_advance_releases_application_idx",
                schema: "finance",
                table: "supplier_advance_releases",
                column: "application_id");

            migrationBuilder.AddCheckConstraint(
                name: "finance_supplier_advance_releases_amount_ck",
                schema: "finance",
                table: "supplier_advance_releases",
                sql: "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");

            migrationBuilder.Sql(
                """
                CREATE FUNCTION finance.reject_supplier_advance_release_remainder()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_application numeric;
                    v_released numeric;
                BEGIN
                    SELECT amount INTO v_application
                    FROM finance.supplier_advance_applications
                    WHERE id = NEW.application_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'This supplier-advance application could not be matched.' USING ERRCODE = '23514';
                    END IF;

                    SELECT COALESCE(SUM(amount), 0) INTO v_released
                    FROM finance.supplier_advance_releases
                    WHERE application_id = NEW.application_id;
                    IF v_released > v_application THEN
                        RAISE EXCEPTION 'This release is more than the amount still applied from this application.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END;
                $$;

                CREATE TRIGGER finance_supplier_advance_releases_remainder
                AFTER INSERT ON finance.supplier_advance_releases
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_advance_release_remainder();

                CREATE OR REPLACE FUNCTION finance.unreleased_supplier_advance(p_advance uuid)
                RETURNS numeric
                LANGUAGE sql
                STABLE
                AS $$
                    SELECT COALESCE((
                        SELECT SUM(application.amount)
                        FROM finance.supplier_advance_applications AS application
                        WHERE application.advance_id = p_advance
                    ), 0) - COALESCE((
                        SELECT SUM(rel.amount)
                        FROM finance.supplier_advance_releases AS rel
                        WHERE rel.advance_id = p_advance
                    ), 0);
                $$;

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
                    RETURN v_total + v_advances;
                END;
                $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_supplier_advance_releases_remainder ON finance.supplier_advance_releases;
                DROP FUNCTION IF EXISTS finance.reject_supplier_advance_release_remainder();

                CREATE OR REPLACE FUNCTION finance.unreleased_supplier_advance(p_advance uuid)
                RETURNS numeric
                LANGUAGE sql
                STABLE
                AS $$
                    SELECT COALESCE(SUM(application.amount), 0)
                    FROM finance.supplier_advance_applications AS application
                    WHERE application.advance_id = p_advance
                      AND NOT EXISTS (
                          SELECT 1
                          FROM finance.supplier_advance_releases AS rel
                          WHERE rel.application_id = application.id);
                $$;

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

                    SELECT COALESCE(SUM(application.amount), 0) INTO v_advances
                    FROM finance.supplier_advance_applications AS application
                    WHERE application.obligation_id = p_obligation
                      AND NOT EXISTS (
                          SELECT 1
                          FROM finance.supplier_advance_releases AS rel
                          WHERE rel.application_id = application.id);
                    RETURN v_total + v_advances;
                END;
                $$;
                """);

            migrationBuilder.DropIndex(
                name: "finance_supplier_advance_releases_application_idx",
                schema: "finance",
                table: "supplier_advance_releases");

            migrationBuilder.DropCheckConstraint(
                name: "finance_supplier_advance_releases_amount_ck",
                schema: "finance",
                table: "supplier_advance_releases");

            migrationBuilder.DropColumn(
                name: "amount",
                schema: "finance",
                table: "supplier_advance_releases");

            migrationBuilder.CreateIndex(
                name: "finance_supplier_advance_releases_application_uq",
                schema: "finance",
                table: "supplier_advance_releases",
                column: "application_id",
                unique: true);
        }
    }
}
