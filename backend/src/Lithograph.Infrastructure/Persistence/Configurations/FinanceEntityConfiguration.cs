using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class MoneyAccountConfiguration : IEntityTypeConfiguration<MoneyAccount>
{
    public void Configure(EntityTypeBuilder<MoneyAccount> entity)
    {
        entity.ToTable("accounts", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_accounts_seal");
            table.HasCheckConstraint("finance_accounts_kind_ck", "kind IN ('cash', 'bank')");
            table.HasCheckConstraint("finance_accounts_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "finance_accounts_opening_amount_ck",
                "opening_amount = trunc(opening_amount) AND opening_amount BETWEEN 0 AND 999999999999");
            table.HasCheckConstraint("finance_accounts_name_ck", "char_length(name) BETWEEN 1 AND 200");
        });
        entity.ToView("effective_accounts", LithographSchema.Finance);
        entity.HasKey(account => account.Id);
        entity.Property(account => account.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(account => account.Name).HasColumnName("name").HasMaxLength(AccountRules.NameMax).IsRequired();
        entity.Property(account => account.Kind).HasColumnName("kind").HasMaxLength(20).IsRequired();
        entity.Property(account => account.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(account => account.OpeningAmount).HasColumnName("opening_amount").HasColumnType("numeric(18,2)");
        entity.Property(account => account.OpeningOn).HasColumnName("opening_on").HasColumnType("date");
        entity.Property(account => account.ResponsibleEmployeeId).HasColumnName("responsible_employee_id");
        entity.Property(account => account.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(account => account.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(account => account.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(account => new { account.ActorUserId, account.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_accounts_actor_key_uq");
        entity.HasIndex(account => account.ResponsibleEmployeeId)
            .HasDatabaseName("finance_accounts_responsible_employee_id_idx");
    }
}

public sealed class ObligationConfiguration : IEntityTypeConfiguration<Obligation>
{
    public void Configure(EntityTypeBuilder<Obligation> entity)
    {
        entity.ToTable("obligations", LithographSchema.Finance, table =>
        {
            table.HasCheckConstraint("finance_obligations_kind_ck", "kind IN ('customer_receivable', 'supplier_payable')");
            table.HasCheckConstraint("finance_obligations_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "finance_obligations_cancellation_ck",
                "(cancellation_treatment = 'none' AND cancellation_marked_at IS NULL) OR (cancellation_treatment IN ('pending', 'resolved') AND cancellation_marked_at IS NOT NULL)");
            table.HasCheckConstraint(
                "finance_obligations_customer_ck",
                "(kind = 'customer_receivable' AND ((customer_company_id IS NOT NULL AND customer_contact_id IS NULL) OR (customer_company_id IS NULL AND customer_contact_id IS NOT NULL))) OR (kind = 'supplier_payable' AND customer_company_id IS NULL AND customer_contact_id IS NULL)");
            table.HasCheckConstraint("finance_obligations_allocation_epoch_ck", "allocation_epoch >= 0");
            table.HasCheckConstraint("finance_obligations_payment_epoch_ck", "payment_epoch >= 0");
            table.HasTrigger("finance_obligations_customer_seal");
        });
        entity.HasKey(obligation => obligation.Id);
        entity.Property(obligation => obligation.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(obligation => obligation.Kind).HasColumnName("kind").HasMaxLength(40).IsRequired();
        entity.Property(obligation => obligation.OwnerId).HasColumnName("owner_id");
        entity.Property(obligation => obligation.CustomerCompanyId).HasColumnName("customer_company_id");
        entity.Property(obligation => obligation.CustomerContactId).HasColumnName("customer_contact_id");
        entity.Property(obligation => obligation.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(obligation => obligation.CancellationTreatment).HasColumnName("cancellation_treatment").HasMaxLength(20).IsRequired();
        entity.Property(obligation => obligation.CancellationMarkedAt).HasColumnName("cancellation_marked_at");
        entity.Property(obligation => obligation.AllocationEpoch)
            .HasColumnName("allocation_epoch")
            .HasDefaultValue(0L)
            .ValueGeneratedOnAddOrUpdate();
        entity.Property(obligation => obligation.PaymentEpoch)
            .HasColumnName("payment_epoch")
            .HasDefaultValue(0L)
            .ValueGeneratedOnAddOrUpdate();
        entity.Property(obligation => obligation.CreatedAt).HasColumnName("created_at");
        entity.HasIndex(obligation => new { obligation.Kind, obligation.OwnerId })
            .IsUnique()
            .HasDatabaseName("finance_obligations_kind_owner_uq");
    }
}

public sealed class ObligationAdjustmentConfiguration : IEntityTypeConfiguration<ObligationAdjustment>
{
    public void Configure(EntityTypeBuilder<ObligationAdjustment> entity)
    {
        entity.ToTable("obligation_adjustments", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_obligation_adjustments_allocation_floor_ck");
            table.HasTrigger("finance_obligation_adjustments_supplier_payment_floor");
            table.HasCheckConstraint(
                "finance_obligation_adjustments_delta_ck",
                "delta <> 0 AND delta = trunc(delta) AND delta BETWEEN -999999999999 AND 999999999999");
            table.HasCheckConstraint("finance_obligation_adjustments_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
        });
        entity.HasKey(adjustment => adjustment.Id);
        entity.Property(adjustment => adjustment.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(adjustment => adjustment.ObligationId).HasColumnName("obligation_id");
        entity.Property(adjustment => adjustment.Delta).HasColumnName("delta").HasColumnType("numeric(18,2)");
        entity.Property(adjustment => adjustment.Reason).HasColumnName("reason").HasMaxLength(500).IsRequired();
        entity.Property(adjustment => adjustment.PriceVersionId).HasColumnName("price_version_id");
        entity.Property(adjustment => adjustment.CorrectionId).HasColumnName("correction_id");
        entity.Property(adjustment => adjustment.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(adjustment => adjustment.AdjustedAt).HasColumnName("adjusted_at");
        entity.Property(adjustment => adjustment.IdempotencyKey).HasColumnName("idempotency_key");
        entity.HasIndex(adjustment => new { adjustment.ActorUserId, adjustment.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_obligation_adjustments_actor_key_uq");
        entity.HasIndex(adjustment => adjustment.PriceVersionId)
            .IsUnique()
            .HasFilter("price_version_id IS NOT NULL")
            .HasDatabaseName("finance_obligation_adjustments_price_version_uq");
        entity.HasIndex(adjustment => adjustment.CorrectionId)
            .IsUnique()
            .HasFilter("correction_id IS NOT NULL")
            .HasDatabaseName("finance_obligation_adjustments_correction_uq");
        entity.HasOne<Obligation>()
            .WithMany()
            .HasForeignKey(adjustment => adjustment.ObligationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_obligation_adjustments_obligation_id_fkey");
    }
}

public sealed class CancellationDecisionConfiguration : IEntityTypeConfiguration<CancellationDecision>
{
    public void Configure(EntityTypeBuilder<CancellationDecision> entity)
    {
        entity.ToTable("cancellation_decisions", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_cancellation_decisions_seal");
            table.HasTrigger("finance_cancellation_decisions_commitment_ck");
            table.HasTrigger("finance_cancellation_decisions_refund_epoch");
            table.HasCheckConstraint(
                "finance_cancellation_decisions_amounts_ck",
                """
                retained_amount = trunc(retained_amount) AND retained_amount BETWEEN 0 AND 999999999999
                AND receivable_before = trunc(receivable_before) AND receivable_before BETWEEN 0 AND 999999999999
                AND allocated_before = trunc(allocated_before) AND allocated_before BETWEEN 0 AND 999999999999
                AND refund_due = trunc(refund_due) AND refund_due BETWEEN 0 AND 999999999999
                AND retained_amount <= receivable_before
                AND refund_due = CASE WHEN allocated_before > retained_amount THEN allocated_before - retained_amount ELSE 0 END
                """);
        });
        entity.HasKey(decision => decision.Id);
        entity.Property(decision => decision.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(decision => decision.ObligationId).HasColumnName("obligation_id");
        entity.Property(decision => decision.RetainedAmount).HasColumnName("retained_amount").HasColumnType("numeric(18,2)");
        entity.Property(decision => decision.ReceivableBefore).HasColumnName("receivable_before").HasColumnType("numeric(18,2)");
        entity.Property(decision => decision.AllocatedBefore).HasColumnName("allocated_before").HasColumnType("numeric(18,2)");
        entity.Property(decision => decision.RefundDue).HasColumnName("refund_due").HasColumnType("numeric(18,2)");
        entity.Property(decision => decision.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(decision => decision.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(decision => decision.DecidedAt).HasColumnName("decided_at");
        entity.HasIndex(decision => decision.ObligationId)
            .IsUnique()
            .HasDatabaseName("finance_cancellation_decisions_obligation_uq");
        entity.HasIndex(decision => new { decision.ActorUserId, decision.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_cancellation_decisions_actor_key_uq");
        entity.HasOne<Obligation>()
            .WithMany()
            .HasForeignKey(decision => decision.ObligationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_cancellation_decisions_obligation_id_fkey");
    }
}

public sealed class AccountTransferConfiguration : IEntityTypeConfiguration<AccountTransfer>
{
    public void Configure(EntityTypeBuilder<AccountTransfer> entity)
    {
        entity.ToTable("transfers", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_transfers_seal");
            table.HasTrigger("finance_transfers_pair_ck");
            table.HasCheckConstraint("finance_transfers_accounts_ck", "source_account_id <> destination_account_id");
            table.HasCheckConstraint("finance_transfers_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "finance_transfers_amount_ck",
                "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
            table.HasCheckConstraint("finance_transfers_note_ck", "note IS NULL OR char_length(note) BETWEEN 1 AND 500");
            table.HasCheckConstraint(
                "finance_transfers_declaration_ck",
                "declaration = 'The money left the source account and arrived in the destination account on this date, with no fee.'");
        });
        entity.HasKey(transfer => transfer.Id);
        entity.Property(transfer => transfer.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(transfer => transfer.SourceAccountId).HasColumnName("source_account_id");
        entity.Property(transfer => transfer.DestinationAccountId).HasColumnName("destination_account_id");
        entity.Property(transfer => transfer.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        entity.Property(transfer => transfer.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(transfer => transfer.BusinessOn).HasColumnName("business_on").HasColumnType("date");
        entity.Property(transfer => transfer.Note).HasColumnName("note").HasMaxLength(TransferRules.NoteMax);
        entity.Property(transfer => transfer.Declaration).HasColumnName("declaration").HasMaxLength(160).IsRequired();
        entity.Property(transfer => transfer.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(transfer => transfer.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(transfer => transfer.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(transfer => new { transfer.ActorUserId, transfer.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_transfers_actor_key_uq");
        entity.HasIndex(transfer => new { transfer.BusinessOn, transfer.Id })
            .HasDatabaseName("finance_transfers_business_id_idx");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(transfer => transfer.SourceAccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_transfers_source_account_id_fkey");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(transfer => transfer.DestinationAccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_transfers_destination_account_id_fkey");
    }
}

public sealed class AccountMovementConfiguration : IEntityTypeConfiguration<AccountMovement>
{
    public void Configure(EntityTypeBuilder<AccountMovement> entity)
    {
        entity.ToTable("movements", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_movements_seal");
            table.HasTrigger("finance_movements_correction_shape_ck");
            table.HasCheckConstraint("finance_movements_direction_ck", "direction IN ('in', 'out')");
            table.HasTrigger("finance_movements_receipt_shape_ck");
            table.HasTrigger("finance_movements_receipt_correction_shape_ck");
            table.HasTrigger("finance_movements_supplier_payment_shape_ck");
            table.HasTrigger("finance_movements_supplier_payment_correction_shape_ck");
            table.HasTrigger("finance_movements_supplier_advance_shape_ck");
            table.HasTrigger("finance_movements_supplier_advance_correction_shape_ck");
            table.HasTrigger("finance_movements_supplier_refund_shape_ck");
            table.HasTrigger("finance_movements_supplier_refund_correction_shape_ck");
            table.HasTrigger("finance_movements_customer_refund_shape_ck");
            table.HasTrigger("finance_movements_customer_refund_correction_shape_ck");
            table.HasTrigger("finance_movements_expense_advance_shape_ck");
            table.HasTrigger("finance_movements_expense_advance_return_shape_ck");
            table.HasTrigger("finance_reimbursement_payout_cap");
            table.HasCheckConstraint("finance_movements_reimbursement_ck",
                "(reimbursement_id IS NOT NULL) = (purpose = 'reimbursement_payout')");
            table.HasCheckConstraint("finance_movements_reimbursement_payout_correction_ck",
                "(reimbursement_payout_correction_id IS NOT NULL) = (purpose = 'reimbursement_payout_correction')");
            table.HasCheckConstraint(
                "finance_movements_parent_ck",
                """
                (transfer_id IS NOT NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'internal_transfer' AND leg_role IS NULL)
                OR (correction_id IS NOT NULL AND transfer_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'transfer_correction' AND leg_role IN ('offset_source', 'offset_destination', 'replacement_source', 'replacement_destination'))
                OR (receipt_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_receipt' AND leg_role IS NULL AND direction = 'in')
                OR (receipt_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'receipt_correction' AND leg_role = 'offset' AND direction = 'out')
                OR (supplier_payment_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_payment' AND leg_role IS NULL AND direction = 'out')
                OR (supplier_payment_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_payment_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))
                OR (supplier_advance_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_advance' AND leg_role IS NULL AND direction = 'out')
                OR (supplier_advance_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_advance_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))
                OR (supplier_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_refund' AND leg_role IS NULL AND direction = 'in')
                OR (supplier_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'supplier_refund_correction' AND ((leg_role = 'offset' AND direction = 'out') OR (leg_role = 'replacement' AND direction = 'in')))
                OR (customer_refund_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_correction_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_refund' AND leg_role IS NULL AND direction = 'out')
                OR (customer_refund_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND purpose = 'customer_refund_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))
                OR (expense_advance_id IS NOT NULL AND expense_advance_return_id IS NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND purpose = 'expense_advance' AND leg_role IS NULL AND direction = 'out')
                OR (expense_advance_return_id IS NOT NULL AND expense_advance_id IS NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND purpose = 'expense_advance_return' AND leg_role IS NULL AND direction = 'in')
                OR ((purpose = 'loan_event' OR (purpose IN ('reimbursement_payout', 'salary_payment', 'salary_advance') AND direction = 'out')) AND leg_role IS NULL
                    AND num_nonnulls(transfer_id, correction_id, receipt_id, receipt_correction_id, supplier_payment_id,
                        supplier_payment_correction_id, supplier_advance_id, supplier_advance_correction_id, supplier_refund_id,
                        supplier_refund_correction_id, customer_refund_id, customer_refund_correction_id, expense_advance_id, expense_advance_return_id, reimbursement_payout_correction_id) = 0)
                OR (reimbursement_payout_correction_id IS NOT NULL AND transfer_id IS NULL AND correction_id IS NULL AND receipt_id IS NULL AND receipt_correction_id IS NULL AND supplier_payment_id IS NULL AND supplier_payment_correction_id IS NULL AND supplier_advance_id IS NULL AND supplier_advance_correction_id IS NULL AND supplier_refund_id IS NULL AND supplier_refund_correction_id IS NULL AND customer_refund_id IS NULL AND customer_refund_correction_id IS NULL AND expense_advance_id IS NULL AND expense_advance_return_id IS NULL AND reimbursement_id IS NULL AND purpose = 'reimbursement_payout_correction' AND ((leg_role = 'offset' AND direction = 'in') OR (leg_role = 'replacement' AND direction = 'out')))
                """);
            table.HasCheckConstraint(
                "finance_movements_purpose_ck",
                "purpose IN ('internal_transfer', 'transfer_correction', 'customer_receipt', 'receipt_correction', 'supplier_payment', 'supplier_payment_correction', 'supplier_advance', 'supplier_advance_correction', 'supplier_refund', 'supplier_refund_correction', 'customer_refund', 'customer_refund_correction', 'expense_advance', 'expense_advance_return', 'reimbursement_payout', 'reimbursement_payout_correction', 'salary_payment', 'salary_advance', 'loan_event')");
            table.HasCheckConstraint("finance_movements_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "finance_movements_amount_ck",
                "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
            table.HasCheckConstraint("finance_movements_sequence_ck", "posting_sequence >= 1");
        });
        entity.HasKey(movement => movement.Id);
        entity.Property(movement => movement.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(movement => movement.AccountId).HasColumnName("account_id");
        entity.Property(movement => movement.TransferId).HasColumnName("transfer_id");
        entity.Property(movement => movement.CorrectionId).HasColumnName("correction_id");
        entity.Property(movement => movement.ReceiptId).HasColumnName("receipt_id");
        entity.Property(movement => movement.ReceiptCorrectionId).HasColumnName("receipt_correction_id");
        entity.Property(movement => movement.SupplierPaymentId).HasColumnName("supplier_payment_id");
        entity.Property(movement => movement.SupplierPaymentCorrectionId).HasColumnName("supplier_payment_correction_id");
        entity.Property(movement => movement.SupplierAdvanceId).HasColumnName("supplier_advance_id");
        entity.Property(movement => movement.SupplierAdvanceCorrectionId).HasColumnName("supplier_advance_correction_id");
        entity.Property(movement => movement.SupplierRefundId).HasColumnName("supplier_refund_id");
        entity.Property(movement => movement.SupplierRefundCorrectionId).HasColumnName("supplier_refund_correction_id");
        entity.Property(movement => movement.CustomerRefundId).HasColumnName("customer_refund_id");
        entity.Property(movement => movement.CustomerRefundCorrectionId).HasColumnName("customer_refund_correction_id");
        entity.Property(movement => movement.ExpenseAdvanceId).HasColumnName("expense_advance_id");
        entity.Property(movement => movement.ExpenseAdvanceReturnId).HasColumnName("expense_advance_return_id");
        entity.Property(movement => movement.ReimbursementId).HasColumnName("reimbursement_id");
        entity.Property(movement => movement.ReimbursementPayoutCorrectionId).HasColumnName("reimbursement_payout_correction_id");
        entity.HasOne<ApprovedReimbursement>().WithMany().HasForeignKey(m => m.ReimbursementId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("finance_movements_reimbursement_fkey");
        entity.HasIndex(m => m.ReimbursementId).HasFilter("reimbursement_id IS NOT NULL")
            .HasDatabaseName("finance_movements_reimbursement_idx");
        entity.Property(movement => movement.LegRole).HasColumnName("leg_role").HasMaxLength(40);
        entity.Property(movement => movement.Direction).HasColumnName("direction").HasMaxLength(3).IsRequired();
        entity.Property(movement => movement.Purpose).HasColumnName("purpose").HasMaxLength(40).IsRequired();
        entity.Property(movement => movement.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        entity.Property(movement => movement.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(movement => movement.BusinessOn).HasColumnName("business_on").HasColumnType("date");
        entity.Property(movement => movement.PostingSequence).HasColumnName("posting_sequence");
        entity.Property(movement => movement.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(movement => movement.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(movement => new { movement.AccountId, movement.PostingSequence })
            .IsUnique()
            .HasDatabaseName("finance_movements_account_sequence_uq");
        entity.HasIndex(movement => new { movement.TransferId, movement.Direction })
            .IsUnique()
            .HasDatabaseName("finance_movements_transfer_direction_uq");
        entity.HasIndex(movement => new { movement.CorrectionId, movement.LegRole })
            .IsUnique()
            .HasFilter("correction_id IS NOT NULL")
            .HasDatabaseName("finance_movements_correction_role_uq");
        entity.HasIndex(movement => movement.ReceiptId)
            .IsUnique()
            .HasFilter("receipt_id IS NOT NULL")
            .HasDatabaseName("finance_movements_receipt_uq");
        entity.HasIndex(movement => movement.ReceiptCorrectionId)
            .IsUnique()
            .HasFilter("receipt_correction_id IS NOT NULL")
            .HasDatabaseName("finance_movements_receipt_correction_uq");
        entity.HasIndex(movement => movement.SupplierPaymentId)
            .IsUnique()
            .HasFilter("supplier_payment_id IS NOT NULL")
            .HasDatabaseName("finance_movements_supplier_payment_uq");
        entity.HasIndex(movement => new { movement.SupplierPaymentCorrectionId, movement.LegRole })
            .IsUnique()
            .HasFilter("supplier_payment_correction_id IS NOT NULL")
            .HasDatabaseName("finance_movements_supplier_payment_correction_role_uq");
        entity.HasIndex(movement => movement.SupplierAdvanceId)
            .IsUnique()
            .HasFilter("supplier_advance_id IS NOT NULL")
            .HasDatabaseName("finance_movements_supplier_advance_uq");
        entity.HasIndex(movement => new { movement.SupplierAdvanceCorrectionId, movement.LegRole })
            .IsUnique()
            .HasFilter("supplier_advance_correction_id IS NOT NULL")
            .HasDatabaseName("finance_movements_supplier_advance_correction_role_uq");
        entity.HasIndex(movement => movement.SupplierRefundId)
            .IsUnique()
            .HasFilter("supplier_refund_id IS NOT NULL")
            .HasDatabaseName("finance_movements_supplier_refund_uq");
        entity.HasIndex(movement => new { movement.SupplierRefundCorrectionId, movement.LegRole })
            .IsUnique()
            .HasFilter("supplier_refund_correction_id IS NOT NULL")
            .HasDatabaseName("finance_movements_supplier_refund_correction_role_uq");
        entity.HasIndex(movement => movement.CustomerRefundId)
            .IsUnique()
            .HasFilter("customer_refund_id IS NOT NULL")
            .HasDatabaseName("finance_movements_customer_refund_uq");
        entity.HasIndex(movement => new { movement.CustomerRefundCorrectionId, movement.LegRole })
            .IsUnique()
            .HasFilter("customer_refund_correction_id IS NOT NULL")
            .HasDatabaseName("finance_movements_customer_refund_correction_role_uq");
        entity.HasIndex(movement => new { movement.ReimbursementPayoutCorrectionId, movement.LegRole })
            .IsUnique()
            .HasFilter("reimbursement_payout_correction_id IS NOT NULL")
            .HasDatabaseName("finance_movements_reimbursement_payout_correction_role_uq");
        entity.HasIndex(movement => movement.ExpenseAdvanceId)
            .IsUnique()
            .HasFilter("expense_advance_id IS NOT NULL")
            .HasDatabaseName("finance_movements_expense_advance_uq");
        entity.HasIndex(movement => movement.ExpenseAdvanceReturnId)
            .IsUnique()
            .HasFilter("expense_advance_return_id IS NOT NULL")
            .HasDatabaseName("finance_movements_expense_advance_return_uq");
        entity.HasIndex(movement => new { movement.AccountId, movement.BusinessOn, movement.PostingSequence })
            .HasDatabaseName("finance_movements_account_date_seq_idx");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(movement => movement.AccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_movements_account_id_fkey");
        entity.HasOne<AccountTransfer>()
            .WithMany()
            .HasForeignKey(movement => movement.TransferId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_movements_transfer_id_fkey");
        entity.HasOne<TransferCorrection>()
            .WithMany()
            .HasForeignKey(movement => movement.CorrectionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_movements_correction_id_fkey");
        entity.HasOne<CustomerReceipt>()
            .WithMany()
            .HasForeignKey(movement => movement.ReceiptId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_movements_receipt_id_fkey");
        entity.HasOne<ReceiptCorrection>()
            .WithMany()
            .HasForeignKey(movement => movement.ReceiptCorrectionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_movements_receipt_correction_id_fkey");
        entity.HasOne<SupplierPayment>()
            .WithMany()
            .HasForeignKey(movement => movement.SupplierPaymentId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_movements_supplier_payment_id_fkey");
        entity.HasOne<SupplierPaymentCorrection>()
            .WithMany()
            .HasForeignKey(movement => movement.SupplierPaymentCorrectionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_movements_supplier_payment_correction_id_fkey");
        entity.HasOne<SupplierAdvance>()
            .WithMany()
            .HasForeignKey(movement => movement.SupplierAdvanceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_movements_supplier_advance_id_fkey");
        entity.HasOne<SupplierAdvanceCorrection>()
            .WithMany()
            .HasForeignKey(movement => movement.SupplierAdvanceCorrectionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_movements_supplier_advance_correction_id_fkey");
        entity.HasOne<SupplierRefund>()
            .WithMany()
            .HasForeignKey(movement => movement.SupplierRefundId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_movements_supplier_refund_id_fkey");
        entity.HasOne<SupplierRefundCorrection>()
            .WithMany()
            .HasForeignKey(movement => movement.SupplierRefundCorrectionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_movements_supplier_refund_correction_id_fkey");
        entity.HasOne<CustomerRefund>()
            .WithMany()
            .HasForeignKey(movement => movement.CustomerRefundId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_movements_customer_refund_id_fkey");
        entity.HasOne<CustomerRefundCorrection>()
            .WithMany()
            .HasForeignKey(movement => movement.CustomerRefundCorrectionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_movements_customer_refund_correction_id_fkey");
        entity.HasOne<ExpenseAdvance>()
            .WithMany()
            .HasForeignKey(movement => movement.ExpenseAdvanceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_movements_expense_advance_id_fkey");
        entity.HasOne<ExpenseAdvanceReturn>()
            .WithMany()
            .HasForeignKey(movement => movement.ExpenseAdvanceReturnId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_movements_expense_advance_return_id_fkey");
        entity.HasOne<ReimbursementPayoutCorrection>()
            .WithMany()
            .HasForeignKey(movement => movement.ReimbursementPayoutCorrectionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_movements_reimbursement_payout_correction_id_fkey");
    }
}

public sealed class CustomerReceiptConfiguration : IEntityTypeConfiguration<CustomerReceipt>
{
    public void Configure(EntityTypeBuilder<CustomerReceipt> entity)
    {
        entity.ToTable("receipts", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_receipts_seal");
            table.HasTrigger("finance_receipts_shape_ck");
            table.HasTrigger("finance_receipts_allocation_serial");
            table.HasCheckConstraint(
                "finance_receipts_customer_ck",
                "(customer_company_id IS NOT NULL AND customer_contact_id IS NULL) OR (customer_company_id IS NULL AND customer_contact_id IS NOT NULL)");
            table.HasCheckConstraint("finance_receipts_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "finance_receipts_amount_ck",
                "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
            table.HasCheckConstraint("finance_receipts_note_ck", "note IS NULL OR char_length(note) BETWEEN 1 AND 500");
            table.HasCheckConstraint(
                "finance_receipts_declaration_ck",
                "(account_id IS NOT NULL AND declaration = 'The money was received into this account on this date.') OR (account_id IS NULL AND declaration = 'Historical opening')");
        });
        entity.ToView("effective_receipts", LithographSchema.Finance);
        entity.HasKey(receipt => receipt.Id);
        entity.Property(receipt => receipt.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(receipt => receipt.AccountId).HasColumnName("account_id");
        entity.Property(receipt => receipt.CustomerCompanyId).HasColumnName("customer_company_id");
        entity.Property(receipt => receipt.CustomerContactId).HasColumnName("customer_contact_id");
        entity.Property(receipt => receipt.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        entity.Property(receipt => receipt.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(receipt => receipt.BusinessOn).HasColumnName("business_on").HasColumnType("date");
        entity.Property(receipt => receipt.Note).HasColumnName("note").HasMaxLength(ReceiptRules.NoteMax);
        entity.Property(receipt => receipt.Declaration).HasColumnName("declaration").HasMaxLength(80).IsRequired();
        entity.Property(receipt => receipt.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(receipt => receipt.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(receipt => receipt.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(receipt => new { receipt.ActorUserId, receipt.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_receipts_actor_key_uq");
        entity.HasIndex(receipt => new { receipt.BusinessOn, receipt.Id })
            .HasDatabaseName("finance_receipts_business_id_idx");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(receipt => receipt.AccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_receipts_account_id_fkey");
    }
}

public sealed class ReceiptCorrectionConfiguration : IEntityTypeConfiguration<ReceiptCorrection>
{
    public void Configure(EntityTypeBuilder<ReceiptCorrection> entity)
    {
        entity.ToTable("receipt_corrections", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_receipt_corrections_seal");
            table.HasTrigger("finance_receipt_corrections_shape_ck");
            table.HasTrigger("finance_receipt_corrections_allocation_ck");
            table.HasCheckConstraint("finance_receipt_corrections_action_ck", "action IN ('void', 'replace')");
            table.HasCheckConstraint("finance_receipt_corrections_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
            table.HasCheckConstraint(
                "finance_receipt_corrections_declaration_ck",
                "declaration = 'This corrects a recording mistake. It does not mean the money moved again.'");
            table.HasCheckConstraint(
                "finance_receipt_corrections_replacement_ck",
                """
                (action = 'void' AND replacement_receipt_id IS NULL AND replacement_account_id IS NULL AND replacement_customer_company_id IS NULL AND replacement_customer_contact_id IS NULL AND replacement_amount IS NULL AND replacement_business_on IS NULL AND replacement_note IS NULL)
                OR (action = 'replace' AND replacement_receipt_id IS NOT NULL AND replacement_account_id IS NOT NULL AND replacement_amount = trunc(replacement_amount) AND replacement_amount BETWEEN 1 AND 999999999999 AND replacement_business_on IS NOT NULL AND ((replacement_customer_company_id IS NOT NULL AND replacement_customer_contact_id IS NULL) OR (replacement_customer_company_id IS NULL AND replacement_customer_contact_id IS NOT NULL)) AND (replacement_note IS NULL OR char_length(replacement_note) BETWEEN 1 AND 500))
                """);
        });
        entity.HasKey(correction => correction.Id);
        entity.Property(correction => correction.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(correction => correction.TargetReceiptId).HasColumnName("target_receipt_id");
        entity.Property(correction => correction.Action).HasColumnName("action").HasMaxLength(16).IsRequired();
        entity.Property(correction => correction.Reason).HasColumnName("reason").HasMaxLength(CorrectionRules.ReasonMax).IsRequired();
        entity.Property(correction => correction.Declaration).HasColumnName("declaration").HasMaxLength(160).IsRequired();
        entity.Property(correction => correction.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(correction => correction.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(correction => correction.RecordedAt).HasColumnName("recorded_at");
        entity.Property(correction => correction.ReplacementReceiptId).HasColumnName("replacement_receipt_id");
        entity.Property(correction => correction.ReplacementAccountId).HasColumnName("replacement_account_id");
        entity.Property(correction => correction.ReplacementCustomerCompanyId).HasColumnName("replacement_customer_company_id");
        entity.Property(correction => correction.ReplacementCustomerContactId).HasColumnName("replacement_customer_contact_id");
        entity.Property(correction => correction.ReplacementAmount).HasColumnName("replacement_amount").HasColumnType("numeric(18,2)");
        entity.Property(correction => correction.ReplacementBusinessOn).HasColumnName("replacement_business_on").HasColumnType("date");
        entity.Property(correction => correction.ReplacementNote).HasColumnName("replacement_note").HasMaxLength(ReceiptRules.NoteMax);
        entity.Property(correction => correction.FinishedWorkLeftOutstanding).HasColumnName("finished_work_left_outstanding");
        entity.HasIndex(correction => new { correction.ActorUserId, correction.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_receipt_corrections_actor_key_uq");
        entity.HasIndex(correction => correction.TargetReceiptId)
            .IsUnique()
            .HasDatabaseName("finance_receipt_corrections_target_receipt_uq");
        entity.HasIndex(correction => correction.ReplacementReceiptId)
            .IsUnique()
            .HasFilter("replacement_receipt_id IS NOT NULL")
            .HasDatabaseName("finance_receipt_corrections_replacement_receipt_uq");
        entity.HasOne<CustomerReceipt>()
            .WithMany()
            .HasForeignKey(correction => correction.TargetReceiptId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_receipt_corrections_target_receipt_id_fkey");
        entity.HasOne<CustomerReceipt>()
            .WithMany()
            .HasForeignKey(correction => correction.ReplacementReceiptId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_receipt_corrections_replacement_receipt_id_fkey");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(correction => correction.ReplacementAccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_receipt_corrections_replacement_account_id_fkey");
    }
}

public sealed class TransferCorrectionConfiguration : IEntityTypeConfiguration<TransferCorrection>
{
    public void Configure(EntityTypeBuilder<TransferCorrection> entity)
    {
        entity.ToTable("transfer_corrections", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_transfer_corrections_seal");
            table.HasTrigger("finance_transfer_corrections_shape_ck");
            table.HasCheckConstraint(
                "finance_transfer_corrections_target_ck",
                "(target_transfer_id IS NOT NULL AND target_correction_id IS NULL) OR (target_transfer_id IS NULL AND target_correction_id IS NOT NULL)");
            table.HasCheckConstraint(
                "finance_transfer_corrections_self_ck",
                "target_correction_id IS NULL OR target_correction_id <> id");
            table.HasCheckConstraint("finance_transfer_corrections_action_ck", "action IN ('void', 'replace')");
            table.HasCheckConstraint("finance_transfer_corrections_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
            table.HasCheckConstraint(
                "finance_transfer_corrections_declaration_ck",
                "declaration = 'This corrects a recording mistake. It does not mean the money moved again.'");
            table.HasCheckConstraint(
                "finance_transfer_corrections_replacement_ck",
                """
                (action = 'void' AND replacement_source_account_id IS NULL AND replacement_destination_account_id IS NULL AND replacement_amount IS NULL AND replacement_business_on IS NULL)
                OR (action = 'replace' AND replacement_source_account_id IS NOT NULL AND replacement_destination_account_id IS NOT NULL AND replacement_source_account_id <> replacement_destination_account_id AND replacement_amount = trunc(replacement_amount) AND replacement_amount BETWEEN 1 AND 999999999999 AND replacement_business_on IS NOT NULL)
                """);
        });
        entity.HasKey(correction => correction.Id);
        entity.Property(correction => correction.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(correction => correction.TargetTransferId).HasColumnName("target_transfer_id");
        entity.Property(correction => correction.TargetCorrectionId).HasColumnName("target_correction_id");
        entity.Property(correction => correction.Action).HasColumnName("action").HasMaxLength(16).IsRequired();
        entity.Property(correction => correction.Reason).HasColumnName("reason").HasMaxLength(CorrectionRules.ReasonMax).IsRequired();
        entity.Property(correction => correction.Declaration).HasColumnName("declaration").HasMaxLength(160).IsRequired();
        entity.Property(correction => correction.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(correction => correction.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(correction => correction.RecordedAt).HasColumnName("recorded_at");
        entity.Property(correction => correction.ReplacementSourceAccountId).HasColumnName("replacement_source_account_id");
        entity.Property(correction => correction.ReplacementDestinationAccountId).HasColumnName("replacement_destination_account_id");
        entity.Property(correction => correction.ReplacementAmount).HasColumnName("replacement_amount").HasColumnType("numeric(18,2)");
        entity.Property(correction => correction.ReplacementBusinessOn).HasColumnName("replacement_business_on").HasColumnType("date");
        entity.HasIndex(correction => new { correction.ActorUserId, correction.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_transfer_corrections_actor_key_uq");
        entity.HasIndex(correction => correction.TargetTransferId)
            .IsUnique()
            .HasFilter("target_transfer_id IS NOT NULL")
            .HasDatabaseName("finance_transfer_corrections_target_transfer_uq");
        entity.HasIndex(correction => correction.TargetCorrectionId)
            .IsUnique()
            .HasFilter("target_correction_id IS NOT NULL")
            .HasDatabaseName("finance_transfer_corrections_target_correction_uq");
        entity.HasOne<AccountTransfer>()
            .WithMany()
            .HasForeignKey(correction => correction.TargetTransferId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_transfer_corrections_target_transfer_id_fkey");
        entity.HasOne<TransferCorrection>()
            .WithMany()
            .HasForeignKey(correction => correction.TargetCorrectionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_transfer_corrections_target_correction_id_fkey");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(correction => correction.ReplacementSourceAccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_transfer_corrections_replacement_source_account_id_fkey");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(correction => correction.ReplacementDestinationAccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_transfer_corrections_replacement_destination_account_id_fkey");
    }
}

public sealed class ReceiptAllocationConfiguration : IEntityTypeConfiguration<ReceiptAllocation>
{
    public void Configure(EntityTypeBuilder<ReceiptAllocation> entity)
    {
        entity.ToTable("receipt_allocations", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_receipt_allocations_seal");
            table.HasTrigger("finance_receipt_allocations_capacity_ck");
            table.HasTrigger("finance_receipt_allocations_commitment_ck");
            table.HasCheckConstraint(
                "finance_receipt_allocations_kind_ck",
                "kind IN ('allocate', 'release', 'correction', 'price_change', 'refund_commitment')");
            table.HasCheckConstraint(
                "finance_receipt_allocations_delta_ck",
                """
                delta <> 0 AND delta = trunc(delta) AND delta BETWEEN -999999999999 AND 999999999999
                AND ((kind = 'allocate' AND delta > 0) OR (kind = 'release' AND delta < 0) OR (kind = 'correction') OR (kind = 'price_change' AND delta < 0) OR (kind = 'refund_commitment' AND delta < 0))
                """);
        });
        entity.HasKey(row => row.Id);
        entity.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(row => row.ReceiptId).HasColumnName("receipt_id");
        entity.Property(row => row.ObligationId).HasColumnName("obligation_id");
        entity.Property(row => row.Kind).HasColumnName("kind").HasMaxLength(20).IsRequired();
        entity.Property(row => row.Delta).HasColumnName("delta").HasColumnType("numeric(18,2)");
        entity.Property(row => row.PostingSequence)
            .HasColumnName("posting_sequence")
            .ValueGeneratedOnAdd()
            .HasDefaultValueSql("nextval('finance.allocation_posting_seq')");
        entity.Property(row => row.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(row => row.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(row => row.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(row => row.PostingSequence).IsUnique().HasDatabaseName("finance_receipt_allocations_posting_sequence_uq");
        entity.HasIndex(row => row.ReceiptId).HasDatabaseName("finance_receipt_allocations_receipt_idx");
        entity.HasIndex(row => row.ObligationId).HasDatabaseName("finance_receipt_allocations_obligation_idx");
        entity.HasOne<CustomerReceipt>()
            .WithMany()
            .HasForeignKey(row => row.ReceiptId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_receipt_allocations_receipt_id_fkey");
        entity.HasOne<Obligation>()
            .WithMany()
            .HasForeignKey(row => row.ObligationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_receipt_allocations_obligation_id_fkey");
    }
}

public sealed class SupplierPaymentConfiguration : IEntityTypeConfiguration<SupplierPayment>
{
    public void Configure(EntityTypeBuilder<SupplierPayment> entity)
    {
        entity.ToTable("supplier_payments", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_supplier_payments_seal");
            table.HasTrigger("finance_supplier_payments_shape_ck");
            table.HasCheckConstraint("finance_supplier_payments_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "finance_supplier_payments_amount_ck",
                "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
        });
        entity.HasKey(payment => payment.Id);
        entity.Property(payment => payment.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(payment => payment.AccountId).HasColumnName("account_id");
        entity.Property(payment => payment.PurchaseId).HasColumnName("purchase_id");
        entity.Property(payment => payment.ObligationId).HasColumnName("obligation_id");
        entity.Property(payment => payment.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        entity.Property(payment => payment.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(payment => payment.BusinessOn).HasColumnName("business_on").HasColumnType("date");
        entity.Property(payment => payment.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(payment => payment.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(payment => payment.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(payment => new { payment.ActorUserId, payment.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_supplier_payments_actor_key_uq");
        entity.HasIndex(payment => payment.PurchaseId).HasDatabaseName("finance_supplier_payments_purchase_idx");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(payment => payment.AccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_payments_account_id_fkey");
        entity.HasOne<Obligation>()
            .WithMany()
            .HasForeignKey(payment => payment.ObligationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_payments_obligation_id_fkey");
    }
}

public sealed class SupplierPaymentApplicationConfiguration : IEntityTypeConfiguration<SupplierPaymentApplication>
{
    public void Configure(EntityTypeBuilder<SupplierPaymentApplication> entity)
    {
        entity.ToTable("supplier_payment_applications", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_supplier_payment_applications_seal");
            table.HasTrigger("finance_supplier_payment_applications_shape_ck");
            table.HasTrigger("finance_supplier_payment_applications_capacity");
            table.HasCheckConstraint("finance_supplier_payment_applications_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "finance_supplier_payment_applications_amount_ck",
                "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
        });
        entity.HasKey(application => application.Id);
        entity.Property(application => application.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(application => application.PaymentId).HasColumnName("payment_id");
        entity.Property(application => application.ObligationId).HasColumnName("obligation_id");
        entity.Property(application => application.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        entity.Property(application => application.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(application => application.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(application => application.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(application => application.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(application => application.PaymentId)
            .IsUnique()
            .HasDatabaseName("finance_supplier_payment_applications_payment_uq");
        entity.HasIndex(application => new { application.ActorUserId, application.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_supplier_payment_applications_actor_key_uq");
        entity.HasIndex(application => application.ObligationId)
            .HasDatabaseName("finance_supplier_payment_applications_obligation_idx");
        entity.HasOne<SupplierPayment>()
            .WithMany()
            .HasForeignKey(application => application.PaymentId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_payment_applications_payment_id_fkey");
        entity.HasOne<Obligation>()
            .WithMany()
            .HasForeignKey(application => application.ObligationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_payment_applications_obligation_id_fkey");
    }
}

public sealed class SupplierPaymentCorrectionConfiguration : IEntityTypeConfiguration<SupplierPaymentCorrection>
{
    public void Configure(EntityTypeBuilder<SupplierPaymentCorrection> entity)
    {
        entity.ToTable("supplier_payment_corrections", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_supplier_payment_corrections_seal");
            table.HasTrigger("finance_supplier_payment_corrections_shape_ck");
            table.HasTrigger("finance_supplier_payment_corrections_capacity");
            table.HasCheckConstraint(
                "finance_supplier_payment_corrections_target_ck",
                "(target_payment_id IS NOT NULL AND target_correction_id IS NULL) OR (target_payment_id IS NULL AND target_correction_id IS NOT NULL)");
            table.HasCheckConstraint(
                "finance_supplier_payment_corrections_action_ck",
                """
                (action = 'void' AND replacement_account_id IS NULL AND replacement_amount IS NULL AND replacement_currency IS NULL AND replacement_business_on IS NULL)
                OR (action = 'replace' AND replacement_account_id IS NOT NULL AND replacement_currency = 'AMD' AND replacement_amount = trunc(replacement_amount) AND replacement_amount BETWEEN 1 AND 999999999999 AND replacement_business_on IS NOT NULL)
                """);
            table.HasCheckConstraint(
                "finance_supplier_payment_corrections_reason_ck",
                "char_length(reason) BETWEEN 1 AND 500");
            table.HasCheckConstraint(
                "finance_supplier_payment_corrections_declaration_ck",
                "declaration = 'This corrects a recording mistake. It does not mean the money moved again.'");
        });
        entity.HasKey(correction => correction.Id);
        entity.Property(correction => correction.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(correction => correction.TargetPaymentId).HasColumnName("target_payment_id");
        entity.Property(correction => correction.TargetCorrectionId).HasColumnName("target_correction_id");
        entity.Property(correction => correction.Action).HasColumnName("action").HasMaxLength(20).IsRequired();
        entity.Property(correction => correction.Reason).HasColumnName("reason").HasMaxLength(500).IsRequired();
        entity.Property(correction => correction.Declaration).HasColumnName("declaration").HasMaxLength(200).IsRequired();
        entity.Property(correction => correction.PurchaseId).HasColumnName("purchase_id");
        entity.Property(correction => correction.ObligationId).HasColumnName("obligation_id");
        entity.Property(correction => correction.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(correction => correction.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(correction => correction.RecordedAt).HasColumnName("recorded_at");
        entity.Property(correction => correction.ReplacementAccountId).HasColumnName("replacement_account_id");
        entity.Property(correction => correction.ReplacementAmount).HasColumnName("replacement_amount").HasColumnType("numeric(18,2)");
        entity.Property(correction => correction.ReplacementCurrency).HasColumnName("replacement_currency").HasMaxLength(3);
        entity.Property(correction => correction.ReplacementBusinessOn).HasColumnName("replacement_business_on").HasColumnType("date");
        entity.HasIndex(correction => new { correction.ActorUserId, correction.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_supplier_payment_corrections_actor_key_uq");
        entity.HasIndex(correction => correction.TargetPaymentId)
            .IsUnique()
            .HasFilter("target_payment_id IS NOT NULL")
            .HasDatabaseName("finance_supplier_payment_corrections_target_payment_uq");
        entity.HasIndex(correction => correction.TargetCorrectionId)
            .IsUnique()
            .HasFilter("target_correction_id IS NOT NULL")
            .HasDatabaseName("finance_supplier_payment_corrections_target_correction_uq");
        entity.HasOne<SupplierPayment>()
            .WithMany()
            .HasForeignKey(correction => correction.TargetPaymentId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_payment_corrections_target_payment_id_fkey");
        entity.HasOne<SupplierPaymentCorrection>()
            .WithMany()
            .HasForeignKey(correction => correction.TargetCorrectionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_payment_corrections_target_correction_id_fkey");
        entity.HasOne<Obligation>()
            .WithMany()
            .HasForeignKey(correction => correction.ObligationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_payment_corrections_obligation_id_fkey");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(correction => correction.ReplacementAccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_payment_corrections_replacement_account_id_fkey");
    }
}

public sealed class SupplierAdvanceConfiguration : IEntityTypeConfiguration<SupplierAdvance>
{
    public void Configure(EntityTypeBuilder<SupplierAdvance> entity)
    {
        entity.ToTable("supplier_advances", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_supplier_advances_seal");
            table.HasTrigger("finance_supplier_advances_shape_ck");
            table.HasCheckConstraint("finance_supplier_advances_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "finance_supplier_advances_amount_ck",
                "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
        });
        entity.ToView("effective_advances", LithographSchema.Finance);
        entity.HasKey(advance => advance.Id);
        entity.Property(advance => advance.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(advance => advance.SupplierId).HasColumnName("supplier_id");
        entity.Property(advance => advance.AccountId).HasColumnName("account_id");
        entity.Property(advance => advance.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        entity.Property(advance => advance.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(advance => advance.BusinessOn).HasColumnName("business_on").HasColumnType("date");
        entity.Property(advance => advance.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(advance => advance.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(advance => advance.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(advance => new { advance.ActorUserId, advance.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_supplier_advances_actor_key_uq");
        entity.HasIndex(advance => advance.SupplierId).HasDatabaseName("finance_supplier_advances_supplier_idx");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(advance => advance.AccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_advances_account_id_fkey");
    }
}

public sealed class SupplierAdvanceEpochConfiguration : IEntityTypeConfiguration<SupplierAdvanceEpoch>
{
    public void Configure(EntityTypeBuilder<SupplierAdvanceEpoch> entity)
    {
        entity.ToTable("supplier_advance_epochs", LithographSchema.Finance, table =>
        {
            table.HasCheckConstraint("finance_supplier_advance_epochs_epoch_ck", "epoch >= 0");
        });
        entity.HasKey(epoch => epoch.AdvanceId);
        entity.Property(epoch => epoch.AdvanceId).HasColumnName("advance_id").ValueGeneratedNever();
        entity.Property(epoch => epoch.Epoch).HasColumnName("epoch");
        entity.HasOne<SupplierAdvance>()
            .WithMany()
            .HasForeignKey(epoch => epoch.AdvanceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_advance_epochs_advance_id_fkey");
    }
}

public sealed class SupplierAdvanceApplicationConfiguration : IEntityTypeConfiguration<SupplierAdvanceApplication>
{
    public void Configure(EntityTypeBuilder<SupplierAdvanceApplication> entity)
    {
        entity.ToTable("supplier_advance_applications", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_supplier_advance_applications_seal");
            table.HasTrigger("finance_supplier_advance_applications_capacity");
            table.HasTrigger("finance_supplier_advance_applications_payable");
            table.HasCheckConstraint("finance_supplier_advance_applications_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "finance_supplier_advance_applications_amount_ck",
                "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
        });
        entity.HasKey(application => application.Id);
        entity.Property(application => application.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(application => application.AdvanceId).HasColumnName("advance_id");
        entity.Property(application => application.PurchaseId).HasColumnName("purchase_id");
        entity.Property(application => application.ObligationId).HasColumnName("obligation_id");
        entity.Property(application => application.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        entity.Property(application => application.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(application => application.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(application => application.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(application => application.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(application => new { application.ActorUserId, application.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_supplier_advance_applications_actor_key_uq");
        entity.HasIndex(application => application.AdvanceId).HasDatabaseName("finance_supplier_advance_applications_advance_idx");
        entity.HasIndex(application => application.ObligationId).HasDatabaseName("finance_supplier_advance_applications_obligation_idx");
        entity.HasOne<SupplierAdvance>()
            .WithMany()
            .HasForeignKey(application => application.AdvanceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_advance_applications_advance_id_fkey");
        entity.HasOne<Obligation>()
            .WithMany()
            .HasForeignKey(application => application.ObligationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_advance_applications_obligation_id_fkey");
    }
}

public sealed class SupplierAdvanceReleaseConfiguration : IEntityTypeConfiguration<SupplierAdvanceRelease>
{
    public void Configure(EntityTypeBuilder<SupplierAdvanceRelease> entity)
    {
        entity.ToTable("supplier_advance_releases", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_supplier_advance_releases_seal");
            table.HasTrigger("finance_supplier_advance_releases_capacity");
            table.HasTrigger("finance_supplier_advance_releases_limit");
            table.HasTrigger("finance_supplier_advance_releases_payable");
            table.HasCheckConstraint(
                "finance_supplier_advance_releases_amount_ck",
                "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
            table.HasCheckConstraint("finance_supplier_advance_releases_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
            table.HasCheckConstraint(
                "finance_supplier_advance_releases_declaration_ck",
                "declaration = 'This corrects a recording mistake. It does not mean the money moved again.'");
        });
        entity.HasKey(release => release.Id);
        entity.Property(release => release.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(release => release.ApplicationId).HasColumnName("application_id");
        entity.Property(release => release.AdvanceId).HasColumnName("advance_id");
        entity.Property(release => release.ObligationId).HasColumnName("obligation_id");
        entity.Property(release => release.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        entity.Property(release => release.Reason).HasColumnName("reason").HasMaxLength(500).IsRequired();
        entity.Property(release => release.Declaration).HasColumnName("declaration").HasMaxLength(200).IsRequired();
        entity.Property(release => release.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(release => release.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(release => release.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(release => release.ApplicationId)
            .HasDatabaseName("finance_supplier_advance_releases_application_idx");
        entity.HasIndex(release => new { release.ActorUserId, release.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_supplier_advance_releases_actor_key_uq");
        entity.HasOne<SupplierAdvanceApplication>()
            .WithMany()
            .HasForeignKey(release => release.ApplicationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_advance_releases_application_id_fkey");
        entity.HasOne<SupplierAdvance>()
            .WithMany()
            .HasForeignKey(release => release.AdvanceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_advance_releases_advance_id_fkey");
        entity.HasOne<Obligation>()
            .WithMany()
            .HasForeignKey(release => release.ObligationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_advance_releases_obligation_id_fkey");
    }
}

public sealed class SupplierAdvanceCorrectionConfiguration : IEntityTypeConfiguration<SupplierAdvanceCorrection>
{
    public void Configure(EntityTypeBuilder<SupplierAdvanceCorrection> entity)
    {
        entity.ToTable("supplier_advance_corrections", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_supplier_advance_corrections_seal");
            table.HasTrigger("finance_supplier_advance_corrections_shape_ck");
            table.HasTrigger("finance_supplier_advance_corrections_capacity");
            table.HasCheckConstraint("finance_supplier_advance_corrections_action_ck", "action IN ('void', 'replace')");
            table.HasCheckConstraint("finance_supplier_advance_corrections_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
            table.HasCheckConstraint(
                "finance_supplier_advance_corrections_declaration_ck",
                "declaration = 'This corrects a recording mistake. It does not mean the money moved again.'");
            table.HasCheckConstraint(
                "finance_supplier_advance_corrections_target_ck",
                "(target_advance_id IS NOT NULL AND target_correction_id IS NULL) OR (target_advance_id IS NULL AND target_correction_id IS NOT NULL)");
            table.HasCheckConstraint(
                "finance_supplier_advance_corrections_replacement_ck",
                """
                (action = 'void' AND replacement_account_id IS NULL AND replacement_amount IS NULL AND replacement_currency IS NULL AND replacement_business_on IS NULL)
                OR (action = 'replace' AND replacement_account_id IS NOT NULL AND replacement_currency = 'AMD' AND replacement_business_on IS NOT NULL AND replacement_amount = trunc(replacement_amount) AND replacement_amount BETWEEN 1 AND 999999999999)
                """);
        });
        entity.HasKey(correction => correction.Id);
        entity.Property(correction => correction.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(correction => correction.TargetAdvanceId).HasColumnName("target_advance_id");
        entity.Property(correction => correction.TargetCorrectionId).HasColumnName("target_correction_id");
        entity.Property(correction => correction.Action).HasColumnName("action").HasMaxLength(16).IsRequired();
        entity.Property(correction => correction.Reason).HasColumnName("reason").HasMaxLength(500).IsRequired();
        entity.Property(correction => correction.Declaration).HasColumnName("declaration").HasMaxLength(200).IsRequired();
        entity.Property(correction => correction.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(correction => correction.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(correction => correction.RecordedAt).HasColumnName("recorded_at");
        entity.Property(correction => correction.ReplacementAccountId).HasColumnName("replacement_account_id");
        entity.Property(correction => correction.ReplacementAmount).HasColumnName("replacement_amount").HasColumnType("numeric(18,2)");
        entity.Property(correction => correction.ReplacementCurrency).HasColumnName("replacement_currency").HasMaxLength(3);
        entity.Property(correction => correction.ReplacementBusinessOn).HasColumnName("replacement_business_on").HasColumnType("date");
        entity.HasIndex(correction => new { correction.ActorUserId, correction.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_supplier_advance_corrections_actor_key_uq");
        entity.HasIndex(correction => correction.TargetAdvanceId)
            .IsUnique()
            .HasFilter("target_advance_id IS NOT NULL")
            .HasDatabaseName("finance_supplier_advance_corrections_target_advance_uq");
        entity.HasIndex(correction => correction.TargetCorrectionId)
            .IsUnique()
            .HasFilter("target_correction_id IS NOT NULL")
            .HasDatabaseName("finance_supplier_advance_corrections_target_correction_uq");
        entity.HasOne<SupplierAdvance>()
            .WithMany()
            .HasForeignKey(correction => correction.TargetAdvanceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_advance_corrections_target_advance_id_fkey");
        entity.HasOne<SupplierAdvanceCorrection>()
            .WithMany()
            .HasForeignKey(correction => correction.TargetCorrectionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_advance_corrections_target_correction_id_fkey");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(correction => correction.ReplacementAccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_advance_corrections_replacement_account_id_fkey");
    }
}

public sealed class SupplierRefundConfiguration : IEntityTypeConfiguration<SupplierRefund>
{
    public void Configure(EntityTypeBuilder<SupplierRefund> entity)
    {
        entity.ToTable("supplier_refunds", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_supplier_refunds_seal");
            table.HasTrigger("finance_supplier_refunds_shape_ck");
            table.HasTrigger("finance_supplier_refunds_capacity");
            table.HasCheckConstraint(
                "finance_supplier_refunds_amount_ck",
                "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
            table.HasCheckConstraint("finance_supplier_refunds_currency_ck", "currency = 'AMD'");
        });
        entity.HasKey(refund => refund.Id);
        entity.Property(refund => refund.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(refund => refund.AdvanceId).HasColumnName("advance_id");
        entity.Property(refund => refund.AccountId).HasColumnName("account_id");
        entity.Property(refund => refund.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        entity.Property(refund => refund.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(refund => refund.BusinessOn).HasColumnName("business_on").HasColumnType("date");
        entity.Property(refund => refund.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(refund => refund.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(refund => refund.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(refund => new { refund.ActorUserId, refund.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_supplier_refunds_actor_key_uq");
        entity.HasIndex(refund => refund.AdvanceId).HasDatabaseName("finance_supplier_refunds_advance_idx");
        entity.HasOne<SupplierAdvance>()
            .WithMany()
            .HasForeignKey(refund => refund.AdvanceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_refunds_advance_id_fkey");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(refund => refund.AccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_refunds_account_id_fkey");
    }
}

public sealed class SupplierRefundCorrectionConfiguration : IEntityTypeConfiguration<SupplierRefundCorrection>
{
    public void Configure(EntityTypeBuilder<SupplierRefundCorrection> entity)
    {
        entity.ToTable("supplier_refund_corrections", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_supplier_refund_corrections_seal");
            table.HasTrigger("finance_supplier_refund_corrections_shape_ck");
            table.HasTrigger("finance_supplier_refund_corrections_capacity");
            table.HasCheckConstraint("finance_supplier_refund_corrections_action_ck", "action IN ('void', 'replace')");
            table.HasCheckConstraint("finance_supplier_refund_corrections_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
            table.HasCheckConstraint(
                "finance_supplier_refund_corrections_declaration_ck",
                "declaration = 'This corrects a recording mistake. It does not mean the money moved again.'");
            table.HasCheckConstraint(
                "finance_supplier_refund_corrections_target_ck",
                "(target_refund_id IS NOT NULL AND target_correction_id IS NULL) OR (target_refund_id IS NULL AND target_correction_id IS NOT NULL)");
            table.HasCheckConstraint(
                "finance_supplier_refund_corrections_replacement_ck",
                """
                (action = 'void' AND replacement_account_id IS NULL AND replacement_amount IS NULL AND replacement_currency IS NULL AND replacement_business_on IS NULL)
                OR (action = 'replace' AND replacement_account_id IS NOT NULL AND replacement_currency = 'AMD' AND replacement_business_on IS NOT NULL AND replacement_amount = trunc(replacement_amount) AND replacement_amount BETWEEN 1 AND 999999999999)
                """);
        });
        entity.HasKey(correction => correction.Id);
        entity.Property(correction => correction.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(correction => correction.TargetRefundId).HasColumnName("target_refund_id");
        entity.Property(correction => correction.TargetCorrectionId).HasColumnName("target_correction_id");
        entity.Property(correction => correction.Action).HasColumnName("action").HasMaxLength(16).IsRequired();
        entity.Property(correction => correction.Reason).HasColumnName("reason").HasMaxLength(500).IsRequired();
        entity.Property(correction => correction.Declaration).HasColumnName("declaration").HasMaxLength(200).IsRequired();
        entity.Property(correction => correction.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(correction => correction.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(correction => correction.RecordedAt).HasColumnName("recorded_at");
        entity.Property(correction => correction.ReplacementAccountId).HasColumnName("replacement_account_id");
        entity.Property(correction => correction.ReplacementAmount).HasColumnName("replacement_amount").HasColumnType("numeric(18,2)");
        entity.Property(correction => correction.ReplacementCurrency).HasColumnName("replacement_currency").HasMaxLength(3);
        entity.Property(correction => correction.ReplacementBusinessOn).HasColumnName("replacement_business_on").HasColumnType("date");
        entity.HasIndex(correction => new { correction.ActorUserId, correction.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_supplier_refund_corrections_actor_key_uq");
        entity.HasIndex(correction => correction.TargetRefundId)
            .IsUnique()
            .HasFilter("target_refund_id IS NOT NULL")
            .HasDatabaseName("finance_supplier_refund_corrections_target_refund_uq");
        entity.HasIndex(correction => correction.TargetCorrectionId)
            .IsUnique()
            .HasFilter("target_correction_id IS NOT NULL")
            .HasDatabaseName("finance_supplier_refund_corrections_target_correction_uq");
        entity.HasOne<SupplierRefund>()
            .WithMany()
            .HasForeignKey(correction => correction.TargetRefundId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_refund_corrections_target_refund_id_fkey");
        entity.HasOne<SupplierRefundCorrection>()
            .WithMany()
            .HasForeignKey(correction => correction.TargetCorrectionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_refund_corrections_target_correction_id_fkey");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(correction => correction.ReplacementAccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_refund_corrections_replacement_account_id_fkey");
    }
}

public sealed class CustomerRefundConfiguration : IEntityTypeConfiguration<CustomerRefund>
{
    public void Configure(EntityTypeBuilder<CustomerRefund> entity)
    {
        entity.ToTable("customer_refunds", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_customer_refunds_seal");
            table.HasTrigger("finance_customer_refunds_shape_ck");
            table.HasTrigger("finance_customer_refunds_capacity");
            table.HasCheckConstraint(
                "finance_customer_refunds_amount_ck",
                "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
            table.HasCheckConstraint("finance_customer_refunds_currency_ck", "currency = 'AMD'");
        });
        entity.HasKey(refund => refund.Id);
        entity.Property(refund => refund.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(refund => refund.DecisionId).HasColumnName("decision_id");
        entity.Property(refund => refund.AccountId).HasColumnName("account_id");
        entity.Property(refund => refund.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        entity.Property(refund => refund.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(refund => refund.BusinessOn).HasColumnName("business_on").HasColumnType("date");
        entity.Property(refund => refund.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(refund => refund.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(refund => refund.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(refund => new { refund.ActorUserId, refund.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_customer_refunds_actor_key_uq");
        entity.HasIndex(refund => refund.DecisionId).HasDatabaseName("finance_customer_refunds_decision_idx");
        entity.HasOne<CancellationDecision>()
            .WithMany()
            .HasForeignKey(refund => refund.DecisionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_customer_refunds_decision_id_fkey");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(refund => refund.AccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_customer_refunds_account_id_fkey");
    }
}

public sealed class CustomerRefundEpochConfiguration : IEntityTypeConfiguration<CustomerRefundEpoch>
{
    public void Configure(EntityTypeBuilder<CustomerRefundEpoch> entity)
    {
        entity.ToTable("customer_refund_epochs", LithographSchema.Finance, table =>
        {
            table.HasCheckConstraint("finance_customer_refund_epochs_epoch_ck", "epoch >= 0");
        });
        entity.HasKey(epoch => epoch.DecisionId);
        entity.Property(epoch => epoch.DecisionId).HasColumnName("decision_id").ValueGeneratedNever();
        entity.Property(epoch => epoch.Epoch).HasColumnName("epoch");
        entity.HasOne<CancellationDecision>()
            .WithMany()
            .HasForeignKey(epoch => epoch.DecisionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_customer_refund_epochs_decision_id_fkey");
    }
}

public sealed class CustomerRefundCorrectionConfiguration : IEntityTypeConfiguration<CustomerRefundCorrection>
{
    public void Configure(EntityTypeBuilder<CustomerRefundCorrection> entity)
    {
        entity.ToTable("customer_refund_corrections", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_customer_refund_corrections_seal");
            table.HasTrigger("finance_customer_refund_corrections_shape_ck");
            table.HasTrigger("finance_customer_refund_corrections_capacity");
            table.HasCheckConstraint("finance_customer_refund_corrections_action_ck", "action IN ('void', 'replace')");
            table.HasCheckConstraint("finance_customer_refund_corrections_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
            table.HasCheckConstraint(
                "finance_customer_refund_corrections_declaration_ck",
                "declaration = 'This corrects a recording mistake. It does not mean the money moved again.'");
            table.HasCheckConstraint(
                "finance_customer_refund_corrections_target_ck",
                "(target_refund_id IS NOT NULL AND target_correction_id IS NULL) OR (target_refund_id IS NULL AND target_correction_id IS NOT NULL)");
            table.HasCheckConstraint(
                "finance_customer_refund_corrections_replacement_ck",
                """
                (action = 'void' AND replacement_account_id IS NULL AND replacement_amount IS NULL AND replacement_currency IS NULL AND replacement_business_on IS NULL)
                OR (action = 'replace' AND replacement_account_id IS NOT NULL AND replacement_currency = 'AMD' AND replacement_business_on IS NOT NULL AND replacement_amount = trunc(replacement_amount) AND replacement_amount BETWEEN 1 AND 999999999999)
                """);
        });
        entity.HasKey(correction => correction.Id);
        entity.Property(correction => correction.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(correction => correction.TargetRefundId).HasColumnName("target_refund_id");
        entity.Property(correction => correction.TargetCorrectionId).HasColumnName("target_correction_id");
        entity.Property(correction => correction.Action).HasColumnName("action").HasMaxLength(16).IsRequired();
        entity.Property(correction => correction.Reason).HasColumnName("reason").HasMaxLength(500).IsRequired();
        entity.Property(correction => correction.Declaration).HasColumnName("declaration").HasMaxLength(200).IsRequired();
        entity.Property(correction => correction.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(correction => correction.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(correction => correction.RecordedAt).HasColumnName("recorded_at");
        entity.Property(correction => correction.ReplacementAccountId).HasColumnName("replacement_account_id");
        entity.Property(correction => correction.ReplacementAmount).HasColumnName("replacement_amount").HasColumnType("numeric(18,2)");
        entity.Property(correction => correction.ReplacementCurrency).HasColumnName("replacement_currency").HasMaxLength(3);
        entity.Property(correction => correction.ReplacementBusinessOn).HasColumnName("replacement_business_on").HasColumnType("date");
        entity.HasIndex(correction => new { correction.ActorUserId, correction.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_customer_refund_corrections_actor_key_uq");
        entity.HasIndex(correction => correction.TargetRefundId)
            .IsUnique()
            .HasFilter("target_refund_id IS NOT NULL")
            .HasDatabaseName("finance_customer_refund_corrections_target_refund_uq");
        entity.HasIndex(correction => correction.TargetCorrectionId)
            .IsUnique()
            .HasFilter("target_correction_id IS NOT NULL")
            .HasDatabaseName("finance_customer_refund_corrections_target_correction_uq");
        entity.HasOne<CustomerRefund>()
            .WithMany()
            .HasForeignKey(correction => correction.TargetRefundId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_customer_refund_corrections_target_refund_id_fkey");
        entity.HasOne<CustomerRefundCorrection>()
            .WithMany()
            .HasForeignKey(correction => correction.TargetCorrectionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_customer_refund_corrections_target_correction_id_fkey");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(correction => correction.ReplacementAccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_customer_refund_corrections_replacement_account_id_fkey");
    }
}

public sealed class ReimbursementPayoutCorrectionConfiguration : IEntityTypeConfiguration<ReimbursementPayoutCorrection>
{
    public void Configure(EntityTypeBuilder<ReimbursementPayoutCorrection> entity)
    {
        entity.ToTable("reimbursement_payout_corrections", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_reimbursement_payout_corrections_seal");
            table.HasTrigger("finance_reimbursement_payout_corrections_shape_ck");
            table.HasTrigger("finance_reimbursement_payout_corrections_capacity");
            table.HasCheckConstraint("finance_reimbursement_payout_corrections_action_ck", "action IN ('void', 'replace')");
            table.HasCheckConstraint("finance_reimbursement_payout_corrections_reason_ck", "char_length(reason) BETWEEN 1 AND 500");
            table.HasCheckConstraint(
                "finance_reimbursement_payout_corrections_declaration_ck",
                "declaration = 'This corrects a recording mistake. It does not mean the money moved again.'");
            table.HasCheckConstraint(
                "finance_reimbursement_payout_corrections_target_ck",
                "(target_payout_id IS NOT NULL AND target_correction_id IS NULL) OR (target_payout_id IS NULL AND target_correction_id IS NOT NULL)");
            table.HasCheckConstraint(
                "finance_reimbursement_payout_corrections_replacement_ck",
                """
                (action = 'void' AND replacement_account_id IS NULL AND replacement_amount IS NULL AND replacement_currency IS NULL AND replacement_business_on IS NULL)
                OR (action = 'replace' AND replacement_account_id IS NOT NULL AND replacement_currency = 'AMD' AND replacement_business_on IS NOT NULL AND replacement_amount = trunc(replacement_amount) AND replacement_amount BETWEEN 1 AND 999999999999)
                """);
        });
        entity.HasKey(correction => correction.Id);
        entity.Property(correction => correction.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(correction => correction.TargetPayoutId).HasColumnName("target_payout_id");
        entity.Property(correction => correction.TargetCorrectionId).HasColumnName("target_correction_id");
        entity.Property(correction => correction.Action).HasColumnName("action").HasMaxLength(16).IsRequired();
        entity.Property(correction => correction.Reason).HasColumnName("reason").HasMaxLength(500).IsRequired();
        entity.Property(correction => correction.Declaration).HasColumnName("declaration").HasMaxLength(200).IsRequired();
        entity.Property(correction => correction.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(correction => correction.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(correction => correction.RecordedAt).HasColumnName("recorded_at");
        entity.Property(correction => correction.ReplacementAccountId).HasColumnName("replacement_account_id");
        entity.Property(correction => correction.ReplacementAmount).HasColumnName("replacement_amount").HasColumnType("numeric(18,2)");
        entity.Property(correction => correction.ReplacementCurrency).HasColumnName("replacement_currency").HasMaxLength(3);
        entity.Property(correction => correction.ReplacementBusinessOn).HasColumnName("replacement_business_on").HasColumnType("date");
        entity.HasIndex(correction => new { correction.ActorUserId, correction.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_reimbursement_payout_corrections_actor_key_uq");
        entity.HasIndex(correction => correction.TargetPayoutId)
            .IsUnique()
            .HasFilter("target_payout_id IS NOT NULL")
            .HasDatabaseName("finance_reimbursement_payout_corrections_target_payout_uq");
        entity.HasIndex(correction => correction.TargetCorrectionId)
            .IsUnique()
            .HasFilter("target_correction_id IS NOT NULL")
            .HasDatabaseName("finance_reimbursement_payout_corrections_target_correction_uq");
        entity.HasOne<AccountMovement>()
            .WithMany()
            .HasForeignKey(correction => correction.TargetPayoutId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_reimbursement_payout_corrections_target_payout_id_fkey");
        entity.HasOne<ReimbursementPayoutCorrection>()
            .WithMany()
            .HasForeignKey(correction => correction.TargetCorrectionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_reimbursement_payout_corrections_target_correction_id_fkey");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(correction => correction.ReplacementAccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_reimbursement_payout_corrections_replacement_account_id_fkey");
    }
}

public sealed class ExpenseAdvanceConfiguration : IEntityTypeConfiguration<ExpenseAdvance>
{
    public void Configure(EntityTypeBuilder<ExpenseAdvance> entity)
    {
        entity.ToTable("expense_advances", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_expense_advances_seal");
            table.HasTrigger("finance_expense_advances_shape_ck");
            table.HasTrigger("finance_expense_advances_epoch");
            table.HasCheckConstraint("finance_expense_advances_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "finance_expense_advances_amount_ck",
                "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
        });
        entity.ToView("effective_expense_advances", LithographSchema.Finance);
        entity.HasKey(advance => advance.Id);
        entity.Property(advance => advance.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(advance => advance.EmployeeId).HasColumnName("employee_id");
        entity.Property(advance => advance.AccountId).HasColumnName("account_id");
        entity.Property(advance => advance.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        entity.Property(advance => advance.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(advance => advance.BusinessOn).HasColumnName("business_on").HasColumnType("date");
        entity.Property(advance => advance.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(advance => advance.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(advance => advance.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(advance => new { advance.ActorUserId, advance.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_expense_advances_actor_key_uq");
        entity.HasIndex(advance => advance.EmployeeId).HasDatabaseName("finance_expense_advances_employee_idx");
        entity.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(advance => advance.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_expense_advances_employee_id_fkey");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(advance => advance.AccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_expense_advances_account_id_fkey");
    }
}

public sealed class ExpenseAdvanceEpochConfiguration : IEntityTypeConfiguration<ExpenseAdvanceEpoch>
{
    public void Configure(EntityTypeBuilder<ExpenseAdvanceEpoch> entity)
    {
        entity.ToTable("expense_advance_epochs", LithographSchema.Finance, table =>
        {
            table.HasCheckConstraint("finance_expense_advance_epochs_epoch_ck", "epoch >= 0");
        });
        entity.HasKey(epoch => epoch.AdvanceId);
        entity.Property(epoch => epoch.AdvanceId).HasColumnName("advance_id").ValueGeneratedNever();
        entity.Property(epoch => epoch.Epoch).HasColumnName("epoch");
        entity.HasOne<ExpenseAdvance>()
            .WithMany()
            .HasForeignKey(epoch => epoch.AdvanceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_expense_advance_epochs_advance_id_fkey");
    }
}

public sealed class ExpenseAdvanceApplicationConfiguration : IEntityTypeConfiguration<ExpenseAdvanceApplication>
{
    public void Configure(EntityTypeBuilder<ExpenseAdvanceApplication> entity)
    {
        entity.ToTable("expense_advance_applications", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_expense_advance_applications_seal");
            table.HasTrigger("finance_expense_advance_applications_capacity");
            table.HasTrigger("finance_expense_advance_applications_payable");
            table.HasCheckConstraint("finance_expense_advance_applications_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "finance_expense_advance_applications_amount_ck",
                "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
        });
        entity.HasKey(application => application.Id);
        entity.Property(application => application.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(application => application.AdvanceId).HasColumnName("advance_id");
        entity.Property(application => application.PurchaseId).HasColumnName("purchase_id");
        entity.Property(application => application.ObligationId).HasColumnName("obligation_id");
        entity.Property(application => application.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        entity.Property(application => application.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(application => application.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(application => application.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(application => application.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(application => new { application.ActorUserId, application.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_expense_advance_applications_actor_key_uq");
        entity.HasIndex(application => application.AdvanceId).HasDatabaseName("finance_expense_advance_applications_advance_idx");
        entity.HasIndex(application => application.ObligationId).HasDatabaseName("finance_expense_advance_applications_obligation_idx");
        entity.HasOne<ExpenseAdvance>()
            .WithMany()
            .HasForeignKey(application => application.AdvanceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_expense_advance_applications_advance_id_fkey");
        entity.HasOne<Obligation>()
            .WithMany()
            .HasForeignKey(application => application.ObligationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_expense_advance_applications_obligation_id_fkey");
    }
}

public sealed class ExpenseAdvanceReturnConfiguration : IEntityTypeConfiguration<ExpenseAdvanceReturn>
{
    public void Configure(EntityTypeBuilder<ExpenseAdvanceReturn> entity)
    {
        entity.ToTable("expense_advance_returns", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_expense_advance_returns_seal");
            table.HasTrigger("finance_expense_advance_returns_shape_ck");
            table.HasTrigger("finance_expense_advance_returns_capacity");
            table.HasCheckConstraint("finance_expense_advance_returns_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "finance_expense_advance_returns_amount_ck",
                "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
        });
        entity.HasKey(row => row.Id);
        entity.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(row => row.AdvanceId).HasColumnName("advance_id");
        entity.Property(row => row.AccountId).HasColumnName("account_id");
        entity.Property(row => row.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        entity.Property(row => row.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(row => row.BusinessOn).HasColumnName("business_on").HasColumnType("date");
        entity.Property(row => row.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(row => row.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(row => row.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(row => new { row.ActorUserId, row.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_expense_advance_returns_actor_key_uq");
        entity.HasIndex(row => row.AdvanceId).HasDatabaseName("finance_expense_advance_returns_advance_idx");
        entity.HasOne<ExpenseAdvance>()
            .WithMany()
            .HasForeignKey(row => row.AdvanceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_expense_advance_returns_advance_id_fkey");
        entity.HasOne<MoneyAccount>()
            .WithMany()
            .HasForeignKey(row => row.AccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_expense_advance_returns_account_id_fkey");
    }
}

public sealed class PersonalContributionConfiguration : IEntityTypeConfiguration<PersonalContribution>
{
    public void Configure(EntityTypeBuilder<PersonalContribution> entity)
    {
        entity.ToTable("personal_contributions", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_personal_contributions_seal");
            table.HasTrigger("finance_personal_contributions_target");
            table.HasTrigger("finance_personal_contributions_payable");
            table.HasTrigger("finance_personal_contributions_shape_ck");
            table.HasCheckConstraint("finance_personal_contributions_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "finance_personal_contributions_amount_ck",
                "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
        });
        entity.HasKey(contribution => contribution.Id);
        entity.Property(contribution => contribution.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(contribution => contribution.EmployeeId).HasColumnName("employee_id");
        entity.Property(contribution => contribution.PurchaseId).HasColumnName("purchase_id");
        entity.Property(contribution => contribution.ObligationId).HasColumnName("obligation_id");
        entity.Property(contribution => contribution.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        entity.Property(contribution => contribution.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(contribution => contribution.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(contribution => contribution.IdempotencyKey).HasColumnName("idempotency_key");
        entity.Property(contribution => contribution.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(contribution => new { contribution.ActorUserId, contribution.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("finance_personal_contributions_actor_key_uq");
        entity.HasIndex(contribution => contribution.ObligationId).HasDatabaseName("finance_personal_contributions_obligation_idx");
        entity.HasIndex(contribution => contribution.EmployeeId).HasDatabaseName("finance_personal_contributions_employee_idx");
        entity.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(contribution => contribution.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_personal_contributions_employee_id_fkey");
        entity.HasOne<Obligation>()
            .WithMany()
            .HasForeignKey(contribution => contribution.ObligationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_personal_contributions_obligation_id_fkey");
    }
}

public sealed class ApprovedReimbursementConfiguration : IEntityTypeConfiguration<ApprovedReimbursement>
{
    public void Configure(EntityTypeBuilder<ApprovedReimbursement> entity)
    {
        entity.ToTable("approved_reimbursements", LithographSchema.Finance, table =>
        {
            table.HasTrigger("finance_approved_reimbursements_seal");
            table.HasTrigger("finance_approved_reimbursements_shape_ck");
            table.HasCheckConstraint("finance_approved_reimbursements_currency_ck", "currency = 'AMD'");
            table.HasCheckConstraint(
                "finance_approved_reimbursements_amount_ck",
                "amount = trunc(amount) AND amount BETWEEN 1 AND 999999999999");
        });
        entity.ToView("effective_reimbursements", LithographSchema.Finance);
        entity.HasKey(reimbursement => reimbursement.Id);
        entity.Property(reimbursement => reimbursement.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(reimbursement => reimbursement.ContributionId).HasColumnName("contribution_id");
        entity.Property(reimbursement => reimbursement.EmployeeId).HasColumnName("employee_id");
        entity.Property(reimbursement => reimbursement.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)");
        entity.Property(reimbursement => reimbursement.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(reimbursement => reimbursement.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(reimbursement => reimbursement.RecordedAt).HasColumnName("recorded_at");
        entity.HasIndex(reimbursement => reimbursement.ContributionId)
            .IsUnique()
            .HasDatabaseName("finance_approved_reimbursements_contribution_uq");
        entity.HasIndex(reimbursement => reimbursement.EmployeeId).HasDatabaseName("finance_approved_reimbursements_employee_idx");
        entity.HasOne<PersonalContribution>()
            .WithMany()
            .HasForeignKey(reimbursement => reimbursement.ContributionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_approved_reimbursements_contribution_id_fkey");
        entity.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(reimbursement => reimbursement.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_approved_reimbursements_employee_id_fkey");
    }
}
