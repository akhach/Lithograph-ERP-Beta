using Lithograph.Application.Modules.People;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.People;

/// <summary>Reads the employee linked to a login. It does not change the account.</summary>
public sealed class EmployeeIdentity(LithographDbContext db) : IEmployeeIdentity
{
    public async Task<EmployeeBadge?> FindForUserAsync(Guid userId, CancellationToken cancellationToken = default) =>
        await db.Employees.AsNoTracking()
            .Where(employee => employee.UserId == userId)
            .Select(employee => new EmployeeBadge(employee.Initials, employee.AvatarColor, employee.FullName))
            .SingleOrDefaultAsync(cancellationToken);
}
