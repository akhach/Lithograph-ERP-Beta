using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Infrastructure.Persistence;

namespace Lithograph.Infrastructure.Modules.Access;

internal static class AccessHistory
{
    public static void Add(
        LithographDbContext db,
        ICommandContext context,
        Guid? actorUserId,
        string subjectType,
        Guid subjectId,
        string action,
        string summary)
    {
        db.AccessChanges.Add(new AccessChange
        {
            Id = Guid.CreateVersion7(),
            OccurredAt = context.UtcNow,
            ActorUserId = actorUserId,
            SubjectType = subjectType,
            SubjectId = subjectId,
            Action = action,
            Summary = summary,
        });
    }
}
