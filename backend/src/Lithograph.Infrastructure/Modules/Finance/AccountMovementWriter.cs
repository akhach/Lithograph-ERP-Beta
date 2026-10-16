using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;

namespace Lithograph.Infrastructure.Modules.Finance;

/// <summary>The only construction path for a posted movement. Callers must already hold the account lock.</summary>
public static class AccountMovementWriter
{
    public static AccountMovement Add(
        LithographDbContext db,
        Guid accountId,
        Guid transferId,
        string direction,
        decimal amount,
        string currency,
        DateOnly businessOn,
        int postingSequence,
        Guid actorUserId,
        DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            TransferId = transferId,
            CorrectionId = null,
            LegRole = null,
            Direction = direction,
            Purpose = TransferRules.Purpose,
            Amount = amount,
            Currency = currency,
            BusinessOn = businessOn,
            PostingSequence = postingSequence,
            ActorUserId = actorUserId,
            RecordedAt = recordedAt,
        };
        db.Movements.Add(movement);
        return movement;
    }

    public static AccountMovement AddCorrection(
        LithographDbContext db,
        Guid accountId,
        Guid correctionId,
        string legRole,
        string direction,
        decimal amount,
        string currency,
        DateOnly businessOn,
        int postingSequence,
        Guid actorUserId,
        DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            TransferId = null,
            CorrectionId = correctionId,
            LegRole = legRole,
            Direction = direction,
            Purpose = CorrectionRules.Purpose,
            Amount = amount,
            Currency = currency,
            BusinessOn = businessOn,
            PostingSequence = postingSequence,
            ActorUserId = actorUserId,
            RecordedAt = recordedAt,
        };
        db.Movements.Add(movement);
        return movement;
    }
}
