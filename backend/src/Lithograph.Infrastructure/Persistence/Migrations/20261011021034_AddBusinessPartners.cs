using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBusinessPartners : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "partners");

            migrationBuilder.EnsureSchema(
                name: "platform");

            migrationBuilder.CreateTable(
                name: "companies",
                schema: "partners",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    phone = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    is_client = table.Column<bool>(type: "boolean", nullable: false),
                    is_supplier = table.Column<bool>(type: "boolean", nullable: false),
                    stage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_companies", x => x.id);
                    table.CheckConstraint("partners_companies_email_ck", "email IS NULL OR char_length(email) BETWEEN 1 AND 200");
                    table.CheckConstraint("partners_companies_name_ck", "char_length(name) BETWEEN 1 AND 200");
                    table.CheckConstraint("partners_companies_phone_ck", "phone IS NULL OR char_length(phone) BETWEEN 1 AND 80");
                    table.CheckConstraint("partners_companies_stage_ck", "stage IN ('potential', 'established')");
                    table.CheckConstraint("partners_companies_version_ck", "version > 0");
                });

            migrationBuilder.CreateTable(
                name: "idempotency_records",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    command_type = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    fingerprint = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    command_class = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    resource_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status_code = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_idempotency_records", x => x.id);
                    table.CheckConstraint("idempotency_records_class_ck", "command_class IN ('financial', 'other')");
                    table.CheckConstraint("idempotency_records_command_type_ck", "char_length(command_type) BETWEEN 1 AND 80");
                    table.CheckConstraint("idempotency_records_expiry_ck", "(command_class = 'financial' AND expires_at IS NULL) OR (command_class = 'other' AND expires_at IS NOT NULL)");
                    table.CheckConstraint("idempotency_records_fingerprint_ck", "fingerprint ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("idempotency_records_resource_type_ck", "char_length(resource_type) BETWEEN 1 AND 40");
                    table.CheckConstraint("idempotency_records_status_ck", "status_code BETWEEN 100 AND 599");
                    table.ForeignKey(
                        name: "idempotency_records_actor_user_id_fkey",
                        column: x => x.actor_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "contacts",
                schema: "partners",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    phone = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    company_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_representative = table.Column<bool>(type: "boolean", nullable: false),
                    is_client = table.Column<bool>(type: "boolean", nullable: false),
                    is_supplier = table.Column<bool>(type: "boolean", nullable: false),
                    stage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contacts", x => x.id);
                    table.CheckConstraint("partners_contacts_email_ck", "email IS NULL OR char_length(email) BETWEEN 1 AND 200");
                    table.CheckConstraint("partners_contacts_name_ck", "char_length(name) BETWEEN 1 AND 200");
                    table.CheckConstraint("partners_contacts_phone_ck", "phone IS NULL OR char_length(phone) BETWEEN 1 AND 80");
                    table.CheckConstraint("partners_contacts_representative_ck", "is_representative = false OR company_id IS NOT NULL");
                    table.CheckConstraint("partners_contacts_stage_ck", "stage IN ('potential', 'established')");
                    table.CheckConstraint("partners_contacts_version_ck", "version > 0");
                    table.ForeignKey(
                        name: "partners_contacts_company_id_fkey",
                        column: x => x.company_id,
                        principalSchema: "partners",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "partners_companies_name_id_idx",
                schema: "partners",
                table: "companies",
                columns: new[] { "name", "id" });

            migrationBuilder.CreateIndex(
                name: "partners_contacts_company_id_idx",
                schema: "partners",
                table: "contacts",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "partners_contacts_name_id_idx",
                schema: "partners",
                table: "contacts",
                columns: new[] { "name", "id" });

            migrationBuilder.CreateIndex(
                name: "idempotency_records_scope_uq",
                schema: "platform",
                table: "idempotency_records",
                columns: new[] { "actor_user_id", "command_type", "idempotency_key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "contacts",
                schema: "partners");

            migrationBuilder.DropTable(
                name: "idempotency_records",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "companies",
                schema: "partners");
        }
    }
}
