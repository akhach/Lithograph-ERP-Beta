using Lithograph.Domain.Modules.Finance;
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
                "(cancellation_treatment = 'none' AND cancellation_marked_at IS NULL) OR (cancellation_treatment = 'pending' AND cancellation_marked_at IS NOT NULL)");
        });
        entity.HasKey(obligation => obligation.Id);
        entity.Property(obligation => obligation.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(obligation => obligation.Kind).HasColumnName("kind").HasMaxLength(40).IsRequired();
        entity.Property(obligation => obligation.OwnerId).HasColumnName("owner_id");
        entity.Property(obligation => obligation.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        entity.Property(obligation => obligation.CancellationTreatment).HasColumnName("cancellation_treatment").HasMaxLength(20).IsRequired();
        entity.Property(obligation => obligation.CancellationMarkedAt).HasColumnName("cancellation_marked_at");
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
            table.HasCheckConstraint("finance_movements_direction_ck", "direction IN ('in', 'out')");
            table.HasCheckConstraint("finance_movements_purpose_ck", "purpose = 'internal_transfer'");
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
    }
}
