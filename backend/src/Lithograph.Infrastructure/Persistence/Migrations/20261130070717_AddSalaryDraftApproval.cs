using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSalaryDraftApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "salary_periods",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    month = table.Column<DateOnly>(type: "date", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    base_pay = table.Column<decimal>(type: "numeric", nullable: false),
                    overtime_hours = table.Column<decimal>(type: "numeric", nullable: false),
                    overtime_rate = table.Column<decimal>(type: "numeric", nullable: false),
                    job_pay = table.Column<decimal>(type: "numeric", nullable: false),
                    bonus = table.Column<decimal>(type: "numeric", nullable: false),
                    deductions = table.Column<decimal>(type: "numeric", nullable: false),
                    net = table.Column<decimal>(type: "numeric", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_salary_periods", x => x.id);
                    table.CheckConstraint("salary_period_components_ck", "least(base_pay, overtime_hours, overtime_rate, job_pay, bonus, deductions) >= 0");
                    table.CheckConstraint("salary_period_month_ck", "extract(day from month) = 1");
                    table.CheckConstraint("salary_period_net_ck", "net = base_pay + overtime_hours * overtime_rate + job_pay + bonus - deductions AND net = trunc(net) AND net > 0");
                    table.CheckConstraint("salary_period_version_ck", "version > 0");
                    table.ForeignKey(
                        name: "FK_salary_periods_employees_employee_id",
                        column: x => x.employee_id,
                        principalSchema: "people",
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "salary_obligations",
                schema: "finance",
                columns: table => new
                {
                    period_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reviewed_version = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    approver_employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_salary_obligations", x => x.period_id);
                    table.ForeignKey(
                        name: "FK_salary_obligations_employees_approver_employee_id",
                        column: x => x.approver_employee_id,
                        principalSchema: "people",
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_salary_obligations_salary_periods_period_id",
                        column: x => x.period_id,
                        principalSchema: "finance",
                        principalTable: "salary_periods",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_salary_obligations_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_salary_obligations_actor_user_id_idempotency_key",
                schema: "finance",
                table: "salary_obligations",
                columns: new[] { "actor_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_salary_obligations_approver_employee_id",
                schema: "finance",
                table: "salary_obligations",
                column: "approver_employee_id");

            migrationBuilder.CreateIndex(
                name: "IX_salary_periods_employee_id_month",
                schema: "finance",
                table: "salary_periods",
                columns: new[] { "employee_id", "month" },
                unique: true);

            migrationBuilder.Sql("""
                CREATE FUNCTION finance.guard_salary_period() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' OR NEW.employee_id <> OLD.employee_id OR NEW.month <> OLD.month
                        OR NEW.version <> OLD.version + 1 OR EXISTS
                        (SELECT 1 FROM finance.salary_obligations WHERE period_id = OLD.id) THEN
                        RAISE EXCEPTION 'Salary period cannot be changed';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER salary_period_seal BEFORE UPDATE OR DELETE ON finance.salary_periods
                    FOR EACH ROW EXECUTE FUNCTION finance.guard_salary_period();

                CREATE FUNCTION finance.guard_salary_obligation() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'Salary approval is immutable'; END IF;
                    IF NOT EXISTS (
                        SELECT 1 FROM finance.salary_periods p
                        JOIN people.employees subject ON subject.id = p.employee_id AND subject.is_active
                        JOIN people.employees actor ON actor.id = NEW.approver_employee_id AND actor.is_active
                        WHERE p.id = NEW.period_id AND actor.id <> subject.id AND actor.user_id = NEW.actor_user_id
                            AND NEW.reviewed_version > 0 AND p.version = NEW.reviewed_version + 1 AND p.net = NEW.amount
                    ) THEN RAISE EXCEPTION 'Salary approval does not match reviewed period or identity'; END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER salary_obligation_seal BEFORE INSERT OR UPDATE OR DELETE ON finance.salary_obligations
                    FOR EACH ROW EXECUTE FUNCTION finance.guard_salary_obligation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "salary_obligations",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "salary_periods",
                schema: "finance");
            migrationBuilder.Sql("DROP FUNCTION finance.guard_salary_obligation(); DROP FUNCTION finance.guard_salary_period();");
        }
    }
}
