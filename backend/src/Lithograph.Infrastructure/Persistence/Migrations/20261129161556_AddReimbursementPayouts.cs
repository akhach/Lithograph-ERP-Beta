using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReimbursementPayouts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Serialize cap checks even across different funding accounts. At repeatable
            // read a stale writer conflicts on this row instead of summing a stale snapshot.
            migrationBuilder.Sql("""
                CREATE TABLE finance.reimbursement_payout_epochs (
                    reimbursement_id uuid PRIMARY KEY REFERENCES finance.approved_reimbursements(id),
                    epoch bigint NOT NULL
                );
                CREATE FUNCTION finance.check_reimbursement_payout() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    INSERT INTO finance.reimbursement_payout_epochs AS e VALUES (NEW.reimbursement_id, 1)
                    ON CONFLICT (reimbursement_id) DO UPDATE SET epoch = e.epoch + 1;
                    IF (SELECT sum(amount) FROM finance.movements WHERE reimbursement_id = NEW.reimbursement_id)
                        > (SELECT amount FROM finance.approved_reimbursements WHERE id = NEW.reimbursement_id) THEN
                        RAISE EXCEPTION 'This payout exceeds the unpaid reimbursement.';
                    END IF;
                    RETURN NEW;
                END $$;
                """);
            migrationBuilder.DropCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements");

            migrationBuilder.AddColumn<Guid>(
                name: "reimbursement_id",
                schema: "finance",
                table: "movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "finance_movements_reimbursement_idx",
                schema: "finance",
                table: "movements",
                column: "reimbursement_id",
                filter: "reimbursement_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements",
                sql: "(transfer_id IS NOT NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'internal_transfer' AND leg_role IS NULL)\r\nOR (correction_id IS NOT NULL AND transfer_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'transfer_correction' AND leg_role IN ('offset_source', 'offset_destination', 'replacement_source', 'replacement_destination'))\r\nOR (receipt_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_receipt' AND leg_role IS NULL AND direction = 'in')\r\nOR (receipt_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'receipt_correction' AND leg_role = 'offset' AND direction = 'out')\r\nOR (supplier_payment_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_payment' AND leg_role IS NULL AND direction = 'out')\r\nOR (supplier_payment_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_payment_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\r\nOR (supplier_advance_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_advance' AND leg_role IS NULL AND direction = 'out')\r\nOR (supplier_advance_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_advance_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\r\nOR (supplier_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_refund' AND leg_role IS NULL AND direction = 'in')\r\nOR (supplier_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_refund_correction' AND ((leg_role = 'offset' AND direction = 'out') OR (leg_role = 'replacement' AND direction = 'in')))\r\nOR (customer_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_refund' AND leg_role IS NULL AND direction = 'out')\r\nOR (customer_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_refund_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\r\nOR (expense_advance_id IS NOT NULL AND expense_advance_return_id IS NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND purpose = 'expense_advance' AND leg_role IS NULL AND direction = 'out')\r\nOR (expense_advance_return_id IS NOT NULL AND expense_advance_id IS NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND purpose = 'expense_advance_return' AND leg_role IS NULL AND direction = 'in')\r\nOR (purpose = 'reimbursement_payout' AND direction = 'out' AND leg_role IS NULL\r\n    AND num_nonnulls(transfer_id, correction_id, receipt_id, receipt_correction_id, supplier_payment_id,\r\n        supplier_payment_correction_id, supplier_advance_id, supplier_advance_correction_id, supplier_refund_id,\r\n        supplier_refund_correction_id, customer_refund_id, customer_refund_correction_id, expense_advance_id, expense_advance_return_id) = 0)");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements",
                sql: "purpose IN ('internal_transfer', 'transfer_correction', 'customer_receipt', 'receipt_correction', 'supplier_payment', 'supplier_payment_correction', 'supplier_advance', 'supplier_advance_correction', 'supplier_refund', 'supplier_refund_correction', 'customer_refund', 'customer_refund_correction', 'expense_advance', 'expense_advance_return', 'reimbursement_payout')");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_reimbursement_ck",
                schema: "finance",
                table: "movements",
                sql: "(reimbursement_id IS NOT NULL) = (purpose = 'reimbursement_payout')");

            migrationBuilder.AddForeignKey(
                name: "finance_movements_reimbursement_fkey",
                schema: "finance",
                table: "movements",
                column: "reimbursement_id",
                principalSchema: "finance",
                principalTable: "approved_reimbursements",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.Sql("""
                CREATE TRIGGER finance_reimbursement_payout_cap AFTER INSERT ON finance.movements
                FOR EACH ROW WHEN (NEW.reimbursement_id IS NOT NULL)
                EXECUTE FUNCTION finance.check_reimbursement_payout();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER finance_reimbursement_payout_cap ON finance.movements;
                DROP FUNCTION finance.check_reimbursement_payout();
                DROP TABLE finance.reimbursement_payout_epochs;
                """);
            migrationBuilder.DropForeignKey(
                name: "finance_movements_reimbursement_fkey",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropIndex(
                name: "finance_movements_reimbursement_idx",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropCheckConstraint(
                name: "finance_movements_reimbursement_ck",
                schema: "finance",
                table: "movements");

            migrationBuilder.DropColumn(
                name: "reimbursement_id",
                schema: "finance",
                table: "movements");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_parent_ck",
                schema: "finance",
                table: "movements",
                sql: "(transfer_id IS NOT NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'internal_transfer' AND leg_role IS NULL)\nOR (correction_id IS NOT NULL AND transfer_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'transfer_correction' AND leg_role IN ('offset_source', 'offset_destination', 'replacement_source', 'replacement_destination'))\nOR (receipt_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_receipt' AND leg_role IS NULL AND direction = 'in')\nOR (receipt_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'receipt_correction' AND leg_role = 'offset' AND direction = 'out')\nOR (supplier_payment_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_payment' AND leg_role IS NULL AND direction = 'out')\nOR (supplier_payment_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_payment_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\nOR (supplier_advance_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_advance' AND leg_role IS NULL AND direction = 'out')\nOR (supplier_advance_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_advance_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\nOR (supplier_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_refund' AND leg_role IS NULL AND direction = 'in')\nOR (supplier_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_refund_correction' AND ((leg_role = 'offset' AND direction = 'out') OR (leg_role = 'replacement' AND direction = 'in')))\nOR (customer_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_refund' AND leg_role IS NULL AND direction = 'out')\nOR (customer_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_refund_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))\nOR (expense_advance_id IS NOT NULL AND expense_advance_return_id IS NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND purpose = 'expense_advance' AND leg_role IS NULL AND direction = 'out')\nOR (expense_advance_return_id IS NOT NULL AND expense_advance_id IS NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND purpose = 'expense_advance_return' AND leg_role IS NULL AND direction = 'in')");

            migrationBuilder.AddCheckConstraint(
                name: "finance_movements_purpose_ck",
                schema: "finance",
                table: "movements",
                sql: "purpose IN ('internal_transfer', 'transfer_correction', 'customer_receipt', 'receipt_correction', 'supplier_payment', 'supplier_payment_correction', 'supplier_advance', 'supplier_advance_correction', 'supplier_refund', 'supplier_refund_correction', 'customer_refund', 'customer_refund_correction', 'expense_advance', 'expense_advance_return')");
        }
    }
}
