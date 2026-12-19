using System.Security.Claims;
using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace Lithograph.Infrastructure.Modules.Access;

/// <summary>Loads permissions from the database once per request. A later request sees role changes.</summary>
public sealed class CallerAccess(IHttpContextAccessor http, LithographDbContext db, IHostEnvironment environment) : ICallerAccess
{
    private Caller? _caller;
    private bool _loaded;

    public async Task<Caller?> GetAsync(CancellationToken cancellationToken)
    {
        if (_loaded)
        {
            return _caller;
        }

        _loaded = true;
        var idValue = http.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(idValue, out var userId))
        {
            return null;
        }

        var user = await db.Users.AsNoTracking()
            .Where(candidate => candidate.Id == userId && candidate.IsActive)
            .Select(candidate => new
            {
                candidate.Id,
                candidate.Username,
                Permissions = candidate.RoleAssignments
                    .SelectMany(assignment => assignment.Role.PermissionAssignments)
                    .Select(assignment => assignment.Permission.Code)
                    .ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (user is null)
        {
            return null;
        }

        await LocalFinanceAccess.ApplyAsync(db, environment.EnvironmentName, user.Id, user.Permissions, cancellationToken);
        _caller = new Caller(user.Id, user.Username, user.Permissions.ToHashSet(StringComparer.Ordinal));
        return _caller;
    }
}
