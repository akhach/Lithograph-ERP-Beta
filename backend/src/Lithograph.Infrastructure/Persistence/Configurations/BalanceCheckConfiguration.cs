using Lithograph.Domain.Modules.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class BalanceCheckConfiguration : IEntityTypeConfiguration<BalanceCheck>
{
    public void Configure(EntityTypeBuilder<BalanceCheck> entity)
    {
        entity.ToTable("balance_checks", LithographSchema.Finance, table =>
        {
            table.HasCheckConstraint("balance_checks_amounts_ck",
                "observed = trunc(observed) AND reviewed_ledger = trunc(reviewed_ledger) " +
                "AND reviewed_ledger BETWEEN 0 AND 9999999999999999 AND difference = observed - reviewed_ledger");
        });
        entity.HasKey(c => c.Id);
        entity.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(c => c.AccountId).HasColumnName("account_id");
        entity.Property(c => c.Cutoff).HasColumnName("cutoff");
        entity.Property(c => c.Observed).HasColumnName("observed");
        entity.Property(c => c.ReviewedLedger).HasColumnName("reviewed_ledger");
        entity.Property(c => c.Difference).HasColumnName("difference");
        entity.Property(c => c.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(c => c.RecordedAt).HasColumnName("recorded_at");
        entity.Property(c => c.IdempotencyKey).HasColumnName("idempotency_key");
        entity.HasOne<MoneyAccount>().WithMany().HasForeignKey(c => c.AccountId).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(c => new { c.AccountId, c.RecordedAt, c.Id });
        entity.HasIndex(c => new { c.ActorUserId, c.IdempotencyKey }).IsUnique();
    }
}
