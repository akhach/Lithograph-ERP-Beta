using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkCore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "work");

            migrationBuilder.CreateTable(
                name: "order_types",
                schema: "work",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    calculator_template_id = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_order_types", x => x.id);
                    table.CheckConstraint("work_order_types_calculator_ck", "calculator_template_id IS NULL");
                    table.CheckConstraint("work_order_types_name_ck", "char_length(name) BETWEEN 1 AND 80");
                    table.CheckConstraint("work_order_types_version_ck", "version > 0");
                });

            migrationBuilder.CreateTable(
                name: "projects",
                schema: "work",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference_number = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    customer_company_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    representative_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    deadline = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_urgent = table.Column<bool>(type: "boolean", nullable: false),
                    work_finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancellation_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_projects", x => x.id);
                    table.CheckConstraint("work_projects_cancel_ck", "cancelled_at IS NULL OR char_length(cancellation_reason) BETWEEN 1 AND 500");
                    table.CheckConstraint("work_projects_customer_ck", "(customer_company_id IS NOT NULL AND customer_contact_id IS NULL) OR (customer_company_id IS NULL AND customer_contact_id IS NOT NULL)");
                    table.CheckConstraint("work_projects_description_ck", "description IS NULL OR char_length(description) BETWEEN 1 AND 4000");
                    table.CheckConstraint("work_projects_reference_ck", "reference_number ~ '^PRJ-[0-9]{4}-[0-9]{6}$'");
                    table.CheckConstraint("work_projects_title_ck", "char_length(title) BETWEEN 1 AND 200");
                    table.CheckConstraint("work_projects_version_ck", "version > 0");
                    table.ForeignKey(
                        name: "projects_created_by_user_id_fkey",
                        column: x => x.created_by_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "projects_customer_company_id_fkey",
                        column: x => x.customer_company_id,
                        principalSchema: "partners",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "projects_customer_contact_id_fkey",
                        column: x => x.customer_contact_id,
                        principalSchema: "partners",
                        principalTable: "contacts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "projects_representative_contact_id_fkey",
                        column: x => x.representative_contact_id,
                        principalSchema: "partners",
                        principalTable: "contacts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reference_counters",
                schema: "work",
                columns: table => new
                {
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    last_value = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reference_counters", x => new { x.kind, x.year });
                    table.CheckConstraint("work_reference_kind_ck", "kind IN ('order', 'project')");
                    table.CheckConstraint("work_reference_value_ck", "last_value > 0");
                    table.CheckConstraint("work_reference_year_ck", "year BETWEEN 2000 AND 9999");
                });

            migrationBuilder.CreateTable(
                name: "orders",
                schema: "work",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference_number = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_company_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    representative_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    work_state = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    work_finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancellation_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    deadline = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_urgent = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_orders", x => x.id);
                    table.CheckConstraint("work_orders_cancel_ck", "cancelled_at IS NULL OR char_length(cancellation_reason) BETWEEN 1 AND 500");
                    table.CheckConstraint("work_orders_description_ck", "description IS NULL OR char_length(description) BETWEEN 1 AND 4000");
                    table.CheckConstraint("work_orders_quantity_ck", "quantity BETWEEN 1 AND 1000000");
                    table.CheckConstraint("work_orders_reference_ck", "reference_number ~ '^ORD-[0-9]{4}-[0-9]{6}$'");
                    table.CheckConstraint("work_orders_shape_ck", "(kind = 'standalone' AND project_id IS NULL AND ((customer_company_id IS NOT NULL AND customer_contact_id IS NULL) OR (customer_company_id IS NULL AND customer_contact_id IS NOT NULL))) OR (kind = 'project' AND project_id IS NOT NULL AND customer_company_id IS NULL AND customer_contact_id IS NULL)");
                    table.CheckConstraint("work_orders_state_ck", "work_state IN ('needs_clarification', 'pricing', 'in_production', 'on_hold')");
                    table.CheckConstraint("work_orders_title_ck", "char_length(title) BETWEEN 1 AND 200");
                    table.CheckConstraint("work_orders_version_ck", "version > 0");
                    table.ForeignKey(
                        name: "FK_orders_order_types_order_type_id",
                        column: x => x.order_type_id,
                        principalSchema: "work",
                        principalTable: "order_types",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_orders_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "work",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "orders_created_by_user_id_fkey",
                        column: x => x.created_by_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "orders_customer_company_id_fkey",
                        column: x => x.customer_company_id,
                        principalSchema: "partners",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "orders_customer_contact_id_fkey",
                        column: x => x.customer_contact_id,
                        principalSchema: "partners",
                        principalTable: "contacts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "orders_representative_contact_id_fkey",
                        column: x => x.representative_contact_id,
                        principalSchema: "partners",
                        principalTable: "contacts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "activity",
                schema: "work",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    summary = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_activity", x => x.id);
                    table.CheckConstraint("work_activity_action_ck", "action IN ('created', 'updated', 'finished', 'reopened', 'cancelled')");
                    table.CheckConstraint("work_activity_summary_ck", "char_length(summary) BETWEEN 1 AND 500");
                    table.CheckConstraint("work_activity_target_ck", "(project_id IS NOT NULL AND order_id IS NULL) OR (project_id IS NULL AND order_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_activity_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "work",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_activity_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "work",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "activity_actor_user_id_fkey",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "team_assignments",
                schema: "work",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_team_assignments", x => x.id);
                    table.CheckConstraint("work_team_role_ck", "role IN ('owner', 'assignee', 'participant', 'observer')");
                    table.CheckConstraint("work_team_target_ck", "(project_id IS NOT NULL AND order_id IS NULL) OR (project_id IS NULL AND order_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_team_assignments_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "work",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_team_assignments_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "work",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "team_assignments_employee_id_fkey",
                        column: x => x.employee_id,
                        principalSchema: "people",
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_activity_actor_user_id",
                schema: "work",
                table: "activity",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "work_activity_order_idx",
                schema: "work",
                table: "activity",
                columns: new[] { "order_id", "at", "id" });

            migrationBuilder.CreateIndex(
                name: "work_activity_project_idx",
                schema: "work",
                table: "activity",
                columns: new[] { "project_id", "at", "id" });

            migrationBuilder.CreateIndex(
                name: "work_order_types_name_idx",
                schema: "work",
                table: "order_types",
                column: "name");

            migrationBuilder.CreateIndex(
                name: "IX_orders_created_by_user_id",
                schema: "work",
                table: "orders",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_orders_customer_company_id",
                schema: "work",
                table: "orders",
                column: "customer_company_id");

            migrationBuilder.CreateIndex(
                name: "IX_orders_customer_contact_id",
                schema: "work",
                table: "orders",
                column: "customer_contact_id");

            migrationBuilder.CreateIndex(
                name: "IX_orders_order_type_id",
                schema: "work",
                table: "orders",
                column: "order_type_id");

            migrationBuilder.CreateIndex(
                name: "IX_orders_project_id",
                schema: "work",
                table: "orders",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "IX_orders_representative_contact_id",
                schema: "work",
                table: "orders",
                column: "representative_contact_id");

            migrationBuilder.CreateIndex(
                name: "work_orders_reference_uq",
                schema: "work",
                table: "orders",
                column: "reference_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_projects_created_by_user_id",
                schema: "work",
                table: "projects",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_projects_customer_company_id",
                schema: "work",
                table: "projects",
                column: "customer_company_id");

            migrationBuilder.CreateIndex(
                name: "IX_projects_customer_contact_id",
                schema: "work",
                table: "projects",
                column: "customer_contact_id");

            migrationBuilder.CreateIndex(
                name: "IX_projects_representative_contact_id",
                schema: "work",
                table: "projects",
                column: "representative_contact_id");

            migrationBuilder.CreateIndex(
                name: "work_projects_reference_uq",
                schema: "work",
                table: "projects",
                column: "reference_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_team_assignments_employee_id",
                schema: "work",
                table: "team_assignments",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "work_team_order_member_uq",
                schema: "work",
                table: "team_assignments",
                columns: new[] { "order_id", "role", "employee_id" },
                unique: true,
                filter: "order_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "work_team_order_singular_uq",
                schema: "work",
                table: "team_assignments",
                columns: new[] { "order_id", "role" },
                unique: true,
                filter: "order_id IS NOT NULL AND role IN ('owner', 'assignee')");

            migrationBuilder.CreateIndex(
                name: "work_team_project_member_uq",
                schema: "work",
                table: "team_assignments",
                columns: new[] { "project_id", "role", "employee_id" },
                unique: true,
                filter: "project_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "work_team_project_singular_uq",
                schema: "work",
                table: "team_assignments",
                columns: new[] { "project_id", "role" },
                unique: true,
                filter: "project_id IS NOT NULL AND role IN ('owner', 'assignee')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "activity",
                schema: "work");

            migrationBuilder.DropTable(
                name: "reference_counters",
                schema: "work");

            migrationBuilder.DropTable(
                name: "team_assignments",
                schema: "work");

            migrationBuilder.DropTable(
                name: "orders",
                schema: "work");

            migrationBuilder.DropTable(
                name: "order_types",
                schema: "work");

            migrationBuilder.DropTable(
                name: "projects",
                schema: "work");
        }
    }
}
