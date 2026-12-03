using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBalanceChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "balance_checks",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cutoff = table.Column<DateOnly>(type: "date", nullable: false),
                    observed = table.Column<decimal>(type: "numeric", nullable: false),
                    reviewed_ledger = table.Column<decimal>(type: "numeric", nullable: false),
                    difference = table.Column<decimal>(type: "numeric", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_balance_checks", x => x.id);
                    table.CheckConstraint("balance_checks_amounts_ck", "observed = trunc(observed) AND reviewed_ledger = trunc(reviewed_ledger) AND reviewed_ledger BETWEEN 0 AND 9999999999999999 AND difference = observed - reviewed_ledger");
                    table.ForeignKey(
                        name: "FK_balance_checks_accounts_account_id",
                        column: x => x.account_id,
                        principalSchema: "finance",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_balance_checks_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_balance_checks_account_id_recorded_at_id",
                schema: "finance",
                table: "balance_checks",
                columns: new[] { "account_id", "recorded_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_balance_checks_actor_user_id_idempotency_key",
                schema: "finance",
                table: "balance_checks",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.Sql("""
                CREATE FUNCTION finance.reject_balance_check_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'A saved balance check is immutable';
                END $$;
                CREATE TRIGGER balance_checks_seal BEFORE UPDATE OR DELETE ON finance.balance_checks
                    FOR EACH ROW EXECUTE FUNCTION finance.reject_balance_check_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "balance_checks",
                schema: "finance");
            migrationBuilder.Sql("DROP FUNCTION finance.reject_balance_check_change()");
        }
    }
}
