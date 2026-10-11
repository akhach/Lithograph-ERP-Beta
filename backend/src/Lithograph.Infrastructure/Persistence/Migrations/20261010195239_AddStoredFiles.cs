using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStoredFiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "files");

            migrationBuilder.CreateTable(
                name: "stored_files",
                schema: "files",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    storage_name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    display_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    media_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    byte_size = table.Column<long>(type: "bigint", nullable: false),
                    width = table.Column<int>(type: "integer", nullable: false),
                    height = table.Column<int>(type: "integer", nullable: false),
                    checksum_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    uploaded_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    owner_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: true),
                    attached_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stored_files", x => x.id);
                    table.CheckConstraint("stored_files_bytes_ck", "byte_size > 0 AND byte_size <= 10485760");
                    table.CheckConstraint("stored_files_checksum_ck", "checksum_sha256 ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("stored_files_media_ck", "media_type IN ('image/jpeg', 'image/png', 'image/webp')");
                    table.CheckConstraint("stored_files_owner_ck", "(owner_type IS NULL AND owner_id IS NULL AND attached_at IS NULL) OR (owner_type IS NOT NULL AND owner_id IS NOT NULL AND attached_at IS NOT NULL)");
                    table.CheckConstraint("stored_files_owner_type_ck", "owner_type IS NULL OR owner_type ~ '^[a-z][a-z0-9_]{0,39}$'");
                    table.CheckConstraint("stored_files_pixels_ck", "width > 0 AND height > 0 AND width <= 8192 AND height <= 8192 AND width::bigint * height::bigint <= 8388608");
                    table.CheckConstraint("stored_files_storage_name_ck", "storage_name ~ '^[0-9a-f]{32}\\.(jpg|png|webp)$'");
                    table.ForeignKey(
                        name: "stored_files_uploaded_by_user_id_fkey",
                        column: x => x.uploaded_by_user_id,
                        principalSchema: "access",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "stored_files_storage_name_uq",
                schema: "files",
                table: "stored_files",
                column: "storage_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "stored_files_unattached_uploaded_idx",
                schema: "files",
                table: "stored_files",
                column: "uploaded_at",
                filter: "owner_type IS NULL");

            migrationBuilder.CreateIndex(
                name: "stored_files_uploaded_by_idx",
                schema: "files",
                table: "stored_files",
                column: "uploaded_by_user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "stored_files",
                schema: "files");
        }
    }
}
