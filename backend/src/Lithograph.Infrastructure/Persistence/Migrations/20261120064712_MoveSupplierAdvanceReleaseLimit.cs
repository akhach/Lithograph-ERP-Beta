using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MoveSupplierAdvanceReleaseLimit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_supplier_advance_releases_remainder ON finance.supplier_advance_releases;

                CREATE TRIGGER finance_supplier_advance_releases_limit
                AFTER INSERT ON finance.supplier_advance_releases
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_advance_release_remainder();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS finance_supplier_advance_releases_limit ON finance.supplier_advance_releases;

                CREATE TRIGGER finance_supplier_advance_releases_remainder
                AFTER INSERT ON finance.supplier_advance_releases
                FOR EACH ROW
                EXECUTE FUNCTION finance.reject_supplier_advance_release_remainder();
                """);
        }
    }
}
