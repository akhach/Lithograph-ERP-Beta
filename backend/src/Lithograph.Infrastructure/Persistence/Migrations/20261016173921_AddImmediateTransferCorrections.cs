using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddImmediateTransferCorrections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements");

            migrationBuilder.AlterColumn<Guid>(
                name: "transfer_id",
                schema: "finance",
                table: "movements",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "correction_id",
                schema: "finance",
                table: "movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "leg_role",
                schema: "finance",
                table: "movements",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "transfer_corrections",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_transfer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_correction_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    declaration = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    replacement_source_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    replacement_destination_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    replacement_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    replacement_business_on = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transfer_corrections", x => x.id);
                    table.CheckConstraint("finance_transfer_corrections_action_ck", "action IN ('void', 'replace')");
                    table.CheckConstraint("finance_transfer_corrections_declaration_ck", "declaration = 'This corrects a recording mistake. It does not mean the money moved again.'");
                    table.CheckConstraint("finance_transfer_corrections_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
                    table.CheckConstraint("finance_transfer_corrections_replacement_ck", "(action = 'void' AND replacement_source_account_id IS NULL AND replacement_destination_account_id IS NULL AND replacement_amount IS NULL AND replacement_business_on IS NULL)\nOR (action = 'replace' AND replacement_source_account_id IS NOT NULL AND replacement_destination_account_id IS NOT NULL AND replacement_source_account_id <> replacement_destination_account_id AND replacement_amount = trunc(replacement_amount) AND replacement_amount BETWEEN 1 AND 999999999999 AND replacement_business_on IS NOT NULL)");
                    table.CheckConstraint("finance_transfer_corrections_self_ck", "target_correction_id IS NULL OR target_correction_id <> id");
                    table.CheckConstraint("finance_transfer_corrections_target_ck", "(target_transfer_id IS NOT NULL AND target_correction_id IS NULL) OR (target_transfer_id IS NULL AND target_correction_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "finance_transfer_corrections_actor_user_id_fkey",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_transfer_corrections_replacement_destination_account_id_fkey",
                        column: x => x.replacement_destination_account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_transfer_corrections_replacement_source_account_id_fkey",
                        column: x => x.replacement_source_account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_transfer_corrections_target_correction_id_fkey",
                        column: x => x.target_correction_id,
                        principalSchema: "finance",
                        principalTable: "transfer_corrections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_transfer_corrections_target_transfer_id_fkey",
                        column: x => x.target_transfer_id,
                        principalSchema: "finance",
                        principalTable: "transfers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "finance_movements_correction_role_uq",
                schema: "finance",
                table: "movements",
                columns: new[] { "correction_id", "leg_role" },
                unique: true,
                filter: "correction_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements",
                sql: "(transfer_id IS NOT NULL AND correction_id IS NULL AND purpose = 'internal_transfer' AND leg_role IS NULL)\nOR (correction_id IS NOT NULL AND transfer_id IS NULL AND purpose = 'transfer_correction' AND leg_role IN ('offset_source', 'offset_destination', 'replacement_source', 'replacement_destination'))");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements",
                sql: "purpose IN ('internal_transfer', 'transfer_correction')");

            migrationBuilder.CreateIndex(
                name: "finance_transfer_corrections_actor_key_uq",
                schema: "finance",
                table: "transfer_corrections",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_transfer_corrections_target_correction_uq",
                schema: "finance",
                table: "transfer_corrections",
                column: "target_correction_id",
                unique: true,
                filter: "target_correction_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "finance_transfer_corrections_target_transfer_uq",
                schema: "finance",
                table: "transfer_corrections",
                column: "target_transfer_id",
                unique: true,
                filter: "target_transfer_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_transfer_corrections_replacement_destination_account_id",
                schema: "finance",
                table: "transfer_corrections",
                column: "replacement_destination_account_id");

            migrationBuilder.CreateIndex(
                name: "IX_transfer_corrections_replacement_source_account_id",
                schema: "finance",
                table: "transfer_corrections",
                column: "replacement_source_account_id");

            migrationBuilder.AddForeignKey(
                name: "finance_movements_correction_id_fkey",
                schema: "finance",
                table: "movements",
                column: "correction_id",
                principalSchema: "finance",
                principalTable: "transfer_corrections",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(
                """
                ALTER TABLE finance.transfer_corrections
                    DROP CONSTRAINT finance_transfer_corrections_target_correction_id_fkey;

                ALTER TABLE finance.transfer_corrections
                    ADD CONSTRAINT finance_transfer_corrections_target_correction_id_fkey
                    FOREIGN KEY (target_correction_id)
                    REFERENCES finance.transfer_corrections (id)
                    ON DELETE RESTRICT
                    DEFERRABLE INITIALLY DEFERRED;

                CREATE FUNCTION finance.reject_correction_mutation()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'A posted transfer correction cannot be changed or deleted.';
                END;
                $$;

                CREATE TRIGGER finance_transfer_corrections_seal
                BEFORE UPDATE OR DELETE ON finance.transfer_corrections
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_correction_mutation();

                CREATE FUNCTION finance.reject_incomplete_correction()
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

                CREATE CONSTRAINT TRIGGER finance_transfer_corrections_shape_ck
                AFTER INSERT ON finance.transfer_corrections
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_incomplete_correction();

                CREATE CONSTRAINT TRIGGER finance_movements_correction_shape_ck
                AFTER INSERT ON finance.movements
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                WHEN (NEW.correction_id IS NOT NULL)
                EXECUTE FUNCTION finance.reject_incomplete_correction();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_movements_correction_shape_ck ON finance.movements;
                DROP TRIGGER IF EXISTS finance_transfer_corrections_shape_ck ON finance.transfer_corrections;
                DROP TRIGGER IF EXISTS finance_transfer_corrections_seal ON finance.transfer_corrections;
                DROP FUNCTION IF EXISTS finance.reject_incomplete_correction();
                DROP FUNCTION IF EXISTS finance.reject_correction_mutation();
                """);

            migrationBuilder.DropForeignKey(
                name: "finance_movements_correction_id_fkey",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropTable(
                name: "transfer_corrections",
                schema: "finance");

            migrationBuilder.DropIndex(
                name: "finance_movements_correction_role_uq",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropColumn(
                name: "correction_id",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropColumn(
                name: "leg_role",
                schema: "finance",
                table: "movements");

            migrationBuilder.AlterColumn<Guid>(
                name: "transfer_id",
                schema: "finance",
                table: "movements",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements",
                sql: "purpose = 'internal_transfer'");
        }
    }
}
