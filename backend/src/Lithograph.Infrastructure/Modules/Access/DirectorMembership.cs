using Lithograph.Application.Modules.Access;
using Lithograph.Domain.Modules.Access;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Access;

public sealed class DirectorMembership(LithographDbContext db) : IDirectorMembership
{
    public Task<bool> IsActiveDirectorAsync(Guid userId, CancellationToken cancellationToken = default) =>
        db.UserRoles.AsNoTracking().AnyAsync(
            assignment => assignment.UserId == userId
                && assignment.User.IsActive
                && assignment.Role.IsSystem
                && assignment.Role.NormalizedName == DirectorRole.NormalizedName,
            cancellationToken);
}
