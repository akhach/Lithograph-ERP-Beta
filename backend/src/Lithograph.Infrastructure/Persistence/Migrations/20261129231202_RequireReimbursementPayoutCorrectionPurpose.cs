using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RequireReimbursementPayoutCorrectionPurpose : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_reimbursement_payout_correction_ck",
                schema: "finance",
                table: "movements",
                sql: "(reimbursement_payout_correction_id IS NOT NULL) = (purpose = 'reimbursement_payout_correction')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "finance_movements_reimbursement_payout_correction_ck",
                schema: "finance",
                table: "movements");
        }
    }
}
