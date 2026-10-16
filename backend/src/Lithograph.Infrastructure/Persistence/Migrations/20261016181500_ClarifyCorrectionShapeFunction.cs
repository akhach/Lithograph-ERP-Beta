using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(LithographDbContext))]
    [Migration("20261016181500_ClarifyCorrectionShapeFunction")]
    public partial class ClarifyCorrectionShapeFunction : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION finance.reject_incomplete_correction()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    posted_id uuid;
                    action text;
                    target_transfer uuid;
                    target_correction uuid;
                    replacement_source uuid;
                    replacement_destination uuid;
                    replacement_amount numeric(18,2);
                    replacement_date date;
                    target_source uuid;
                    target_destination uuid;
                    target_amount numeric(18,2);
                    target_date date;
                    target_action text;
                    movement_count integer;
                    walked uuid;
                    steps integer := 0;
                BEGIN
                    IF TG_TABLE_NAME = 'movements' THEN
                        posted_id := NEW.correction_id;
                    ELSE
                        posted_id := NEW.id;
                    END IF;

                    SELECT
                        finance.transfer_corrections.action,
                        finance.transfer_corrections.target_transfer_id,
                        finance.transfer_corrections.target_correction_id,
                        finance.transfer_corrections.replacement_source_account_id,
                        finance.transfer_corrections.replacement_destination_account_id,
                        finance.transfer_corrections.replacement_amount,
                        finance.transfer_corrections.replacement_business_on
                    INTO
                        action,
                        target_transfer,
                        target_correction,
                        replacement_source,
                        replacement_destination,
                        replacement_amount,
                        replacement_date
                    FROM finance.transfer_corrections
                    WHERE finance.transfer_corrections.id = posted_id;

                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'A correction movement requires its correction.';
                    END IF;

                    IF target_transfer IS NOT NULL THEN
                        SELECT source_account_id, destination_account_id, amount, business_on
                        INTO target_source, target_destination, target_amount, target_date
                        FROM finance.transfers
                        WHERE id = target_transfer;
                        IF NOT FOUND THEN
                            RAISE EXCEPTION 'A correction must target an existing transfer.';
                        END IF;
                    ELSE
                        SELECT
                            finance.transfer_corrections.action,
                            finance.transfer_corrections.replacement_source_account_id,
                            finance.transfer_corrections.replacement_destination_account_id,
                            finance.transfer_corrections.replacement_amount,
                            finance.transfer_corrections.replacement_business_on
                        INTO target_action, target_source, target_destination, target_amount, target_date
                        FROM finance.transfer_corrections
                        WHERE finance.transfer_corrections.id = target_correction;
                        IF NOT FOUND THEN
                            RAISE EXCEPTION 'A correction must target an existing correction.';
                        END IF;
                        IF target_action = 'void' THEN
                            RAISE EXCEPTION 'A voided record cannot be corrected.';
                        END IF;
                    END IF;

                    walked := target_correction;
                    WHILE walked IS NOT NULL LOOP
                        IF walked = posted_id THEN
                            RAISE EXCEPTION 'A correction chain cannot cycle.';
                        END IF;
                        steps := steps + 1;
                        IF steps > 1000 THEN
                            RAISE EXCEPTION 'A correction chain cannot cycle.';
                        END IF;
                        SELECT finance.transfer_corrections.target_correction_id
                        INTO walked
                        FROM finance.transfer_corrections
                        WHERE finance.transfer_corrections.id = walked;
                    END LOOP;

                    SELECT COUNT(*) INTO movement_count
                    FROM finance.movements
                    WHERE finance.movements.correction_id = posted_id;

                    IF action = 'void' THEN
                        IF movement_count <> 2
                            OR NOT EXISTS (
                                SELECT 1 FROM finance.movements
                                WHERE finance.movements.correction_id = posted_id
                                  AND leg_role = 'offset_source'
                                  AND account_id = target_source
                                  AND direction = 'in'
                                  AND amount = target_amount
                                  AND currency = 'AMD'
                                  AND business_on = target_date
                                  AND purpose = 'transfer_correction')
                            OR NOT EXISTS (
                                SELECT 1 FROM finance.movements
                                WHERE finance.movements.correction_id = posted_id
                                  AND leg_role = 'offset_destination'
                                  AND account_id = target_destination
                                  AND direction = 'out'
                                  AND amount = target_amount
                                  AND currency = 'AMD'
                                  AND business_on = target_date
                                  AND purpose = 'transfer_correction')
                        THEN
                            RAISE EXCEPTION 'A committed void must have the two offset legs of the corrected record and no replacement.';
                        END IF;
                    ELSIF action = 'replace' THEN
                        IF movement_count <> 4
                            OR NOT EXISTS (
                                SELECT 1 FROM finance.movements
                                WHERE finance.movements.correction_id = posted_id
                                  AND leg_role = 'offset_source'
                                  AND account_id = target_source
                                  AND direction = 'in'
                                  AND amount = target_amount
                                  AND currency = 'AMD'
                                  AND business_on = target_date
                                  AND purpose = 'transfer_correction')
                            OR NOT EXISTS (
                                SELECT 1 FROM finance.movements
                                WHERE finance.movements.correction_id = posted_id
                                  AND leg_role = 'offset_destination'
                                  AND account_id = target_destination
                                  AND direction = 'out'
                                  AND amount = target_amount
                                  AND currency = 'AMD'
                                  AND business_on = target_date
                                  AND purpose = 'transfer_correction')
                            OR NOT EXISTS (
                                SELECT 1 FROM finance.movements
                                WHERE finance.movements.correction_id = posted_id
                                  AND leg_role = 'replacement_source'
                                  AND account_id = replacement_source
                                  AND direction = 'out'
                                  AND amount = replacement_amount
                                  AND currency = 'AMD'
                                  AND business_on = replacement_date
                                  AND purpose = 'transfer_correction')
                            OR NOT EXISTS (
                                SELECT 1 FROM finance.movements
                                WHERE finance.movements.correction_id = posted_id
                                  AND leg_role = 'replacement_destination'
                                  AND account_id = replacement_destination
                                  AND direction = 'in'
                                  AND amount = replacement_amount
                                  AND currency = 'AMD'
                                  AND business_on = replacement_date
                                  AND purpose = 'transfer_correction')
                        THEN
                            RAISE EXCEPTION 'A committed replacement must have the two offset legs and the corrected pair.';
                        END IF;
                    ELSE
                        RAISE EXCEPTION 'A correction action must be void or replace.';
                    END IF;

                    RETURN NULL;
                END;
                $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
