using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Access;

/// <summary>
/// Narrow maintenance write for idle tracking. It is allow-listed because an authenticated read
/// must not open a command-runner transaction. The statement sets only <c>last_activity_at</c>,
/// and only when that session is unrevoked, inside its absolute expiry, and inside its idle window.
/// It cannot clear <c>revoked_at</c>, extend <c>expires_at</c>, or change the token hash.
/// </summary>
public sealed class SessionActivity(LithographDbContext db)
{
    public Task<int> TouchAsync(
        Guid sessionId,
        DateTimeOffset touchedAt,
        DateTimeOffset idleNotBefore,
        CancellationToken cancellationToken)
    {
        return db.Sessions
            .Where(session => session.Id == sessionId
                && session.RevokedAt == null
                && session.ExpiresAt > touchedAt
                && session.LastActivityAt > idleNotBefore)
            .ExecuteUpdateAsync(setters => setters.SetProperty(session => session.LastActivityAt, touchedAt), cancellationToken);
    }
}
