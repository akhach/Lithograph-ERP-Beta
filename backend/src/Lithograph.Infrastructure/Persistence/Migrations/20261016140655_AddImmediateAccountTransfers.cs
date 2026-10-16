using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddImmediateAccountTransfers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "transfers",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    destination_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    business_on = table.Column<DateOnly>(type: "date", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    declaration = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transfers", x => x.id);
                    table.CheckConstraint("finance_transfers_accounts_ck", "source_account_id <> destination_account_id");
                    table.CheckConstraint("finance_transfers_amount_ck", "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("finance_transfers_currency_ck", "currency = 'AMD'");
                    table.CheckConstraint("finance_transfers_declaration_ck", "declaration = 'The money left the source account and arrived in the destination account on this date, with no fee.'");
                    table.CheckConstraint("finance_transfers_note_ck", "note IS NULL OR char_length(note) BETWEEN 1 AND 500");
                    table.ForeignKey(
                        name: "finance_transfers_actor_user_id_fkey",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_transfers_destination_account_id_fkey",
                        column: x => x.destination_account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_transfers_source_account_id_fkey",
                        column: x => x.source_account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "movements",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    transfer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    direction = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    purpose = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    business_on = table.Column<DateOnly>(type: "date", nullable: false),
                    posting_sequence = table.Column<int>(type: "integer", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_movements", x => x.id);
                    table.CheckConstraint("finance_movements_amount_ck", "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("finance_movements_currency_ck", "currency = 'AMD'");
                    table.CheckConstraint("finance_movements_direction_ck", "direction IN ('in', 'out')");
                    table.CheckConstraint("finance_movements_purpose_ck", "purpose = 'internal_transfer'");
                    table.CheckConstraint("finance_movements_sequence_ck", "posting_sequence >= 1");
                    table.ForeignKey(
                        name: "finance_movements_account_id_fkey",
                        column: x => x.account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_movements_actor_user_id_fkey",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_movements_transfer_id_fkey",
                        column: x => x.transfer_id,
                        principalSchema: "finance",
                        principalTable: "transfers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "finance_movements_account_date_seq_idx",
                schema: "finance",
                table: "movements",
                columns: new[] { "account_id", "business_on", "posting_sequence" });

            migrationBuilder.CreateIndex(
                name: "finance_movements_account_sequence_uq",
                schema: "finance",
                table: "movements",
                columns: new[] { "account_id", "posting_sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_movements_transfer_direction_uq",
                schema: "finance",
                table: "movements",
                columns: new[] { "transfer_id", "direction" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_movements_actor_user_id",
                schema: "finance",
                table: "movements",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "finance_transfers_actor_key_uq",
                schema: "finance",
                table: "transfers",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_transfers_business_id_idx",
                schema: "finance",
                table: "transfers",
                columns: new[] { "business_on", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_transfers_destination_account_id",
                schema: "finance",
                table: "transfers",
                column: "destination_account_id");

            migrationBuilder.CreateIndex(
                name: "IX_transfers_source_account_id",
                schema: "finance",
                table: "transfers",
                column: "source_account_id");

            migrationBuilder.Sql(
                """
                CREATE FUNCTION finance.reject_transfer_mutation()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'A posted transfer cannot be changed or deleted.';
                END;
                $$;

                CREATE TRIGGER finance_transfers_seal
                BEFORE UPDATE OR DELETE ON finance.transfers
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_transfer_mutation();

                CREATE FUNCTION finance.reject_movement_mutation()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'A posted account movement cannot be changed or deleted.';
                END;
                $$;

                CREATE TRIGGER finance_movements_seal
                BEFORE UPDATE OR DELETE ON finance.movements
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_movement_mutation();

                CREATE FUNCTION finance.reject_incomplete_transfer()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    IF (
                        SELECT COUNT(*)
                        FROM finance.movements
                        WHERE transfer_id = NEW.id
                    ) <> 2
                    OR NOT EXISTS (
                        SELECT 1
                        FROM finance.movements
                        WHERE transfer_id = NEW.id
                          AND account_id = NEW.source_account_id
                          AND direction = 'out'
                          AND amount = NEW.amount
                          AND currency = NEW.currency
                          AND business_on = NEW.business_on
                          AND purpose = 'internal_transfer'
                    )
                    OR NOT EXISTS (
                        SELECT 1
                        FROM finance.movements
                        WHERE transfer_id = NEW.id
                          AND account_id = NEW.destination_account_id
                          AND direction = 'in'
                          AND amount = NEW.amount
                          AND currency = NEW.currency
                          AND business_on = NEW.business_on
                          AND purpose = 'internal_transfer'
                    ) THEN
                        RAISE EXCEPTION 'A committed transfer must have one matching outgoing leg and one matching incoming leg.';
                    END IF;

                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER finance_transfers_pair_ck
                AFTER INSERT ON finance.transfers
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_incomplete_transfer();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_transfers_pair_ck ON finance.transfers;
                DROP TRIGGER IF EXISTS finance_transfers_seal ON finance.transfers;
                DROP TRIGGER IF EXISTS finance_movements_seal ON finance.movements;
                DROP FUNCTION IF EXISTS finance.reject_incomplete_transfer();
                DROP FUNCTION IF EXISTS finance.reject_transfer_mutation();
                DROP FUNCTION IF EXISTS finance.reject_movement_mutation();
                """);

            migrationBuilder.DropTable(
                name: "movements",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "transfers",
                schema: "finance");
        }
    }
}
