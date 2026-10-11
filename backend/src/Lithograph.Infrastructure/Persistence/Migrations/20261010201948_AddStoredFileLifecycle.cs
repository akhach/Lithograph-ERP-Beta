using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStoredFileLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "stored_files_unattached_uploaded_idx",
                schema: "files",
                table: "stored_files");

            migrationBuilder.DropCheckConstraint(
                name: "stored_files_owner_ck",
                schema: "files",
                table: "stored_files");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "detached_at",
                schema: "files",
                table: "stored_files",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "lifecycle",
                schema: "files",
                table: "stored_files",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE files.stored_files
                SET lifecycle = CASE WHEN owner_type IS NULL THEN 'temporary' ELSE 'attached' END
                """);

            migrationBuilder.AlterColumn<string>(
                name: "lifecycle",
                schema: "files",
                table: "stored_files",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "stored_files_pending_idx",
                schema: "files",
                table: "stored_files",
                column: "id",
                filter: "lifecycle = 'deletion_pending'");

            migrationBuilder.CreateIndex(
                name: "stored_files_retained_detached_idx",
                schema: "files",
                table: "stored_files",
                column: "detached_at",
                filter: "lifecycle = 'retained'");

            migrationBuilder.CreateIndex(
                name: "stored_files_temporary_uploaded_idx",
                schema: "files",
                table: "stored_files",
                column: "uploaded_at",
                filter: "lifecycle = 'temporary'");

            migrationBuilder.AddCheckConstraint(
                name: "stored_files_attachment_ck",
                schema: "files",
                table: "stored_files",
                sql: "(lifecycle = 'attached' AND owner_type IS NOT NULL AND owner_id IS NOT NULL AND attached_at IS NOT NULL) OR (lifecycle <> 'attached' AND owner_type IS NULL AND owner_id IS NULL AND attached_at IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "stored_files_detached_ck",
                schema: "files",
                table: "stored_files",
                sql: "(lifecycle = 'retained' AND detached_at IS NOT NULL) OR (lifecycle = 'deletion_pending') OR (lifecycle IN ('temporary', 'attached') AND detached_at IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "stored_files_lifecycle_ck",
                schema: "files",
                table: "stored_files",
                sql: "lifecycle IN ('temporary', 'attached', 'retained', 'deletion_pending')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "stored_files_pending_idx",
                schema: "files",
                table: "stored_files");

            migrationBuilder.DropIndex(
                name: "stored_files_retained_detached_idx",
                schema: "files",
                table: "stored_files");

            migrationBuilder.DropIndex(
                name: "stored_files_temporary_uploaded_idx",
                schema: "files",
                table: "stored_files");

            migrationBuilder.DropCheckConstraint(
                name: "stored_files_attachment_ck",
                schema: "files",
                table: "stored_files");

            migrationBuilder.DropCheckConstraint(
                name: "stored_files_detached_ck",
                schema: "files",
                table: "stored_files");

            migrationBuilder.DropCheckConstraint(
                name: "stored_files_lifecycle_ck",
                schema: "files",
                table: "stored_files");

            migrationBuilder.DropColumn(
                name: "detached_at",
                schema: "files",
                table: "stored_files");

            migrationBuilder.DropColumn(
                name: "lifecycle",
                schema: "files",
                table: "stored_files");

            migrationBuilder.CreateIndex(
                name: "stored_files_unattached_uploaded_idx",
                schema: "files",
                table: "stored_files",
                column: "uploaded_at",
                filter: "owner_type IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "stored_files_owner_ck",
                schema: "files",
                table: "stored_files",
                sql: "(owner_type IS NULL AND owner_id IS NULL AND attached_at IS NULL) OR (owner_type IS NOT NULL AND owner_id IS NOT NULL AND attached_at IS NOT NULL)");
        }
    }
}
