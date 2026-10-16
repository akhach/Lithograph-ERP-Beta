using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCashAndBankAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "accounts",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    opening_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    opening_on = table.Column<DateOnly>(type: "date", nullable: false),
                    responsible_employee_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_accounts", x => x.id);
                    table.CheckConstraint("finance_accounts_currency_ck", "currency = 'AMD'");
                    table.CheckConstraint("finance_accounts_kind_ck", "kind IN ('cash', 'bank')");
                    table.CheckConstraint("finance_accounts_name_ck", "char_length(name) BETWEEN 1 AND 200");
                    table.CheckConstraint("finance_accounts_opening_amount_ck", "opening_amount = trunc(opening_amount) AND opening_amount BETWEEN 0 AND 999999999999");
                    table.ForeignKey(
                        name: "finance_accounts_actor_user_id_fkey",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "finance_accounts_responsible_employee_id_fkey",
                        column: x => x.responsible_employee_id,
                        principalSchema: "people",
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "finance_accounts_actor_key_uq",
                schema: "finance",
                table: "accounts",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "finance_accounts_responsible_employee_id_idx",
                schema: "finance",
                table: "accounts",
                column: "responsible_employee_id");

            migrationBuilder.Sql(
                """
                CREATE FUNCTION finance.reject_account_mutation()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'A posted cash or bank account cannot be changed.';
                END;
                $$;

                CREATE TRIGGER finance_accounts_seal
                BEFORE UPDATE OR DELETE ON finance.accounts
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_account_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_accounts_seal ON finance.accounts;
                DROP FUNCTION IF EXISTS finance.reject_account_mutation();
                """);

            migrationBuilder.DropTable(
                name: "accounts",
                schema: "finance");
        }
    }
}
