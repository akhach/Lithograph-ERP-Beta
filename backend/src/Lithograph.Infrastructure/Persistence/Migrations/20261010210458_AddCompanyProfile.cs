using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "company");

            migrationBuilder.CreateTable(
                name: "profile",
                schema: "company",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    singleton = table.Column<bool>(type: "boolean", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    primary_color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    accent_color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    time_zone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    default_deadline = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    logo_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profile", x => x.id);
                    table.CheckConstraint("company_profile_accent_color_ck", "accent_color ~ '^#[0-9A-F]{6}$'");
                    table.CheckConstraint("company_profile_name_ck", "char_length(name) BETWEEN 1 AND 200");
                    table.CheckConstraint("company_profile_primary_color_ck", "primary_color ~ '^#[0-9A-F]{6}$'");
                    table.CheckConstraint("company_profile_singleton_ck", "singleton");
                    table.CheckConstraint("company_profile_time_zone_ck", "char_length(time_zone) BETWEEN 1 AND 64");
                    table.CheckConstraint("company_profile_version_ck", "version > 0");
                    table.ForeignKey(
                        name: "company_profile_logo_file_id_fkey",
                        column: x => x.logo_file_id,
                        principalSchema: "files",
                        principalTable: "stored_files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "company_profile_logo_file_id_idx",
                schema: "company",
                table: "profile",
                column: "logo_file_id");

            migrationBuilder.CreateIndex(
                name: "company_profile_singleton_uq",
                schema: "company",
                table: "profile",
                column: "singleton",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "profile",
                schema: "company");
        }
    }
}
