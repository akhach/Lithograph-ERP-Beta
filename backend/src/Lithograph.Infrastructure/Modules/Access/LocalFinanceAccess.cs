using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.People;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Access;

internal static class LocalFinanceAccess
{
    internal static bool SupportsOpening(string profile) =>
        profile is OfficeEnvironment.Local or DatabaseOptionsValidator.TestingEnvironment;

    internal static Task<Guid?> BoundEmployeeAsync(LithographDbContext db, Guid userId, CancellationToken ct) =>
        VerifiedEmployeeAsync(db, userId, true, ct);

    // The service login has SELECT only on installation_state. Neither reusable roles
    // nor a later login with the same name can acquire this binding.
    private static async Task<Guid?> VerifiedEmployeeAsync(LithographDbContext db, Guid userId,
        bool requireBinding, CancellationToken ct)
    {
        if (userId == Guid.Empty) return null;
        var matches = await MatchingEmployees(db.InstallationStates, db.Users, db.Employees, userId, requireBinding)
            .Take(2).ToListAsync(ct);
        return matches is [var id] && id != Guid.Empty ? id : null;
    }

    internal static IQueryable<Guid> MatchingEmployees(IQueryable<InstallationState> states,
        IQueryable<UserAccount> users, IQueryable<Employee> employees, Guid userId, bool requireBinding) =>
        from state in states
        join user in users on state.InitialLocalDirectorId equals user.Id
        join employee in employees on user.Id equals employee.UserId
        where state.Id == InstallationState.SingletonId && state.InitializedAt != null
            && user.Id == userId && user.IsActive && employee.IsActive
            && user.RoleAssignments.Any(r => r.Role.IsSystem && r.Role.NormalizedName == DirectorRole.NormalizedName)
            && (!requireBinding || state.LocalFinanceEmployeeId == employee.Id)
            && !employees.Any(other => other.UserId == userId && other.Id != employee.Id)
        select employee.Id;

    internal static async Task ProvisionAsync(LithographDbContext db, ICommandContext command,
        Guid userId, Guid employeeId, CancellationToken ct)
    {
        // Called only by private LocalFinance maintenance under the Director lock.
        await command.AcquireAsync(PeopleAdvisoryLocks.Employee(employeeId), ct);
        if (await VerifiedEmployeeAsync(db, userId, false, ct) != employeeId)
            throw new InvalidOperationException("Unverified initial Director or employee.");
        var state = await db.InstallationStates.SingleAsync(ct);
        if (!state.BindLocalFinance(userId, employeeId)) return;
        AccessHistory.Add(db, command, userId, AccessSubjects.User, userId, "user.local_finance_provisioned",
            $"Private LocalOperation maintenance; employee {employeeId:D}: {string.Join(", ", LocalFinancePermissions.Codes)}.");
        await command.FlushAsync(ModuleNames.Access, ct);
    }

    internal static async Task ApplyAsync(LithographDbContext db, string profile, Guid userId,
        List<string> permissions, CancellationToken ct)
    {
        if (profile != OfficeEnvironment.Local) return;
        var verified = await BoundEmployeeAsync(db, userId, ct);
        ApplyBinding(permissions, verified);
    }

    internal static void ApplyBinding(List<string> permissions, Guid? verifiedEmployee)
    {
        permissions.RemoveAll(LocalFinancePermissions.Codes.Contains);
        if (verifiedEmployee.HasValue) permissions.AddRange(LocalFinancePermissions.Codes);
    }

    // Reload after waits and in replay/recovery snapshots; never rely on the login projection.
    internal static async Task<HashSet<string>> CurrentAsync(LithographDbContext db, string profile,
        Guid userId, CancellationToken ct)
    {
        if (!SupportsOpening(profile)) return [];
        var grants = await db.UserRoles.Where(a => a.UserId == userId && a.User.IsActive)
            .SelectMany(a => a.Role.PermissionAssignments).Select(p => p.Permission.Code).ToListAsync(ct);
        await ApplyAsync(db, profile, userId, grants, ct);
        return grants.ToHashSet(StringComparer.Ordinal);
    }
}
