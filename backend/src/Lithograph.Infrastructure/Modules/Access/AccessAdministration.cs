using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Lithograph.Infrastructure.Modules.Access;

public sealed partial class AccessAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    PasswordHashing passwords,
    WorkTrackingPilot pilot,
    ILogger<AccessAdministration> logger, IHostEnvironment environment) : IAccessAdministration
{
    public async Task<IReadOnlyList<UserSummaryResponse>> ListUsersAsync(CancellationToken cancellationToken = default)
    {
        var rows = await db.Users.AsNoTracking()
            .OrderBy(user => user.NormalizedUsername)
            .Select(user => new
            {
                user.Id,
                user.Username,
                user.IsActive,
                Roles = user.RoleAssignments.Select(assignment => assignment.Role.Name).ToList(),
            })
            .ToListAsync(cancellationToken);
        return rows.Select(user => new UserSummaryResponse(
            user.Id,
            user.Username,
            user.IsActive,
            user.Roles.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray())).ToArray();
    }

    public async Task<UserDetailResponse> GetUserAsync(Guid userId, CancellationToken cancellationToken = default) =>
        await ProjectUserAsync(userId, cancellationToken) ?? throw NotFound("User");

    public async Task<UserDetailResponse> CreateUserAsync(Caller actor, UserWrite request, CancellationToken cancellationToken = default)
    {
        var username = RequireUsername(request.Username);
        RequirePassword(request.Password, "password");
        var roleIds = request.RoleIds ?? [];
        try
        {
            var userId = await runner.RunAsync(async (context, token) =>
            {
                await context.AcquireAsync(AccessAdvisoryLocks.Director, token);
                var roles = await LoadRolesAsync(roleIds, token);
                RequireCanGrant(actor, roles.SelectMany(role => role.PermissionCodes));
                var user = new UserAccount
                {
                    Id = Guid.CreateVersion7(),
                    Username = username,
                    NormalizedUsername = Usernames.Normalize(username),
                    IsActive = request.IsActive,
                    CreatedAt = context.UtcNow,
                };
                user.PasswordHash = passwords.Hash(user, request.Password!);
                db.Users.Add(user);
                foreach (var role in roles)
                {
                    db.UserRoles.Add(new UserRole
                    {
                        UserId = user.Id,
                        RoleId = role.Id,
                        AssignedAt = context.UtcNow,
                    });
                }

                var willHaveDirector = roles.Any(role => role.IsDirector);
                if (!DirectorProtection.KeepsAUsableDirector(await OtherUsableDirectorsAsync(user.Id, token), request.IsActive, willHaveDirector))
                {
                    throw LastDirector();
                }

                AccessHistory.Add(
                    db,
                    context,
                    actor.UserId,
                    AccessSubjects.User,
                    user.Id,
                    AccessActions.UserCreated,
                    $"Created user {username}. Roles: {RoleList(roles)}.");
                await context.FlushAsync(ModuleNames.Access, token);
                return user.Id;
            }, cancellationToken);
            LogUserCreated(logger, userId, actor.UserId);
            return (await ProjectUserAsync(userId, cancellationToken))!;
        }
        catch (DbUpdateException exception) when (UniqueConstraints.NameOf(exception) == "users_normalized_username_uq")
        {
            throw UsernameTaken();
        }
    }

    public async Task<UserDetailResponse> UpdateUserAsync(Caller actor, Guid userId, UserWrite request, CancellationToken cancellationToken = default)
    {
        var username = RequireUsername(request.Username);
        if (request.RoleIds is null)
        {
            throw RequestException.Validation("roleIds", "Choose the roles for this user.");
        }

        try
        {
            await runner.RunAsync(async (context, token) =>
            {
                await context.AcquireAsync(AccessAdvisoryLocks.Director, token);
                var user = await db.Users.Include(candidate => candidate.RoleAssignments)
                    .SingleOrDefaultAsync(candidate => candidate.Id == userId, token) ?? throw NotFound("User");
                var roles = await LoadRolesAsync(request.RoleIds, token);
                var currentRoleIds = user.RoleAssignments.Select(assignment => assignment.RoleId).ToHashSet();
                var addedRoleIds = roles.Select(role => role.Id).Where(id => !currentRoleIds.Contains(id)).ToArray();
                var added = roles.Where(role => addedRoleIds.Contains(role.Id)).ToArray();
                RequireCanGrant(actor, added.SelectMany(role => role.PermissionCodes));

                var willHaveDirector = roles.Any(role => role.IsDirector);
                if (!DirectorProtection.KeepsAUsableDirector(await OtherUsableDirectorsAsync(user.Id, token), request.IsActive, willHaveDirector))
                {
                    throw LastDirector();
                }

                var notes = new List<string>();
                if (!string.Equals(user.Username, username, StringComparison.Ordinal))
                {
                    notes.Add($"Username changed from {user.Username} to {username}.");
                    user.Username = username;
                    user.NormalizedUsername = Usernames.Normalize(username);
                }

                if (user.IsActive != request.IsActive)
                {
                    user.IsActive = request.IsActive;
                    notes.Add(request.IsActive ? "Activated." : "Deactivated. Sessions revoked.");
                    if (!request.IsActive)
                    {
                        await RevokeSessionsAsync(user.Id, context, token);
                    }
                }

                var sameRoles = currentRoleIds.SetEquals(roles.Select(role => role.Id));
                if (!sameRoles)
                {
                    db.UserRoles.RemoveRange(user.RoleAssignments);
                    foreach (var role in roles)
                    {
                        db.UserRoles.Add(new UserRole
                        {
                            UserId = user.Id,
                            RoleId = role.Id,
                            AssignedAt = context.UtcNow,
                        });
                    }

                    notes.Add($"Roles set to {RoleList(roles)}.");
                }

                if (notes.Count == 0)
                {
                    return;
                }

                user.UpdatedAt = context.UtcNow;
                AccessHistory.Add(db, context, actor.UserId, AccessSubjects.User, user.Id, AccessActions.UserUpdated, string.Join(' ', notes));
                await context.FlushAsync(ModuleNames.Access, token);
            }, cancellationToken);
        }
        catch (DbUpdateException exception) when (UniqueConstraints.NameOf(exception) == "users_normalized_username_uq")
        {
            throw UsernameTaken();
        }

        LogUserUpdated(logger, userId, actor.UserId);
        return (await ProjectUserAsync(userId, cancellationToken))!;
    }

    public async Task ResetPasswordAsync(Caller actor, Guid userId, string? password, CancellationToken cancellationToken = default)
    {
        RequirePassword(password, "password");
        var updated = await runner.RunAsync(async (context, token) =>
        {
            var user = await db.Users.SingleOrDefaultAsync(candidate => candidate.Id == userId, token) ?? throw NotFound("User");
            user.PasswordHash = passwords.Hash(user, password!);
            user.UpdatedAt = context.UtcNow;
            await RevokeSessionsAsync(user.Id, context, token);
            AccessHistory.Add(
                db,
                context,
                actor.UserId,
                AccessSubjects.User,
                user.Id,
                AccessActions.PasswordReset,
                "Administrator reset the password and revoked every session.");
            await context.FlushAsync(ModuleNames.Access, token);
            return true;
        }, cancellationToken);
        if (updated)
        {
            LogPasswordReset(logger, userId, actor.UserId);
        }
    }

    public async Task<IReadOnlyList<RoleSummaryResponse>> ListRolesAsync(CancellationToken cancellationToken = default)
    {
        var rows = await db.Roles.AsNoTracking()
            .OrderBy(role => role.NormalizedName)
            .Select(role => new RoleSummaryResponse(
                role.Id,
                role.Name,
                role.Description,
                role.IsSystem,
                role.UserAssignments.Count))
            .ToListAsync(cancellationToken);
        return rows;
    }

    public async Task<RoleDetailResponse> GetRoleAsync(Guid roleId, CancellationToken cancellationToken = default) =>
        await ProjectRoleAsync(roleId, cancellationToken) ?? throw NotFound("Role");

    public async Task<RoleDetailResponse> CreateRoleAsync(Caller actor, RoleWrite request, CancellationToken cancellationToken = default)
    {
        var name = RequireRoleName(request.Name);
        var description = RequireDescription(request.Description);
        var permissionIds = request.PermissionIds ?? [];
        try
        {
            var roleId = await runner.RunAsync(async (context, token) =>
            {
                var permissions = await LoadPermissionsAsync(permissionIds, token);
                RejectDirectorOnlyPermission(permissions);
                RequireCanGrant(actor, permissions.Select(permission => permission.Code));
                var role = new Role
                {
                    Id = Guid.CreateVersion7(),
                    Name = name,
                    NormalizedName = RoleNames.Normalize(name),
                    Description = description,
                    IsSystem = false,
                    CreatedAt = context.UtcNow,
                };
                db.Roles.Add(role);
                foreach (var permission in permissions)
                {
                    db.RolePermissions.Add(new RolePermission
                    {
                        RoleId = role.Id,
                        PermissionId = permission.Id,
                        AssignedAt = context.UtcNow,
                    });
                }

                AccessHistory.Add(
                    db,
                    context,
                    actor.UserId,
                    AccessSubjects.Role,
                    role.Id,
                    AccessActions.RoleCreated,
                    $"Created role {name}. Permissions: {PermissionList(permissions)}.");
                await context.FlushAsync(ModuleNames.Access, token);
                return role.Id;
            }, cancellationToken);
            LogRoleCreated(logger, roleId, actor.UserId);
            return (await ProjectRoleAsync(roleId, cancellationToken))!;
        }
        catch (DbUpdateException exception) when (UniqueConstraints.NameOf(exception) == "roles_normalized_name_uq")
        {
            throw RoleNameTaken();
        }
    }

    public async Task<RoleDetailResponse> UpdateRoleAsync(Caller actor, Guid roleId, RoleWrite request, CancellationToken cancellationToken = default)
    {
        var name = RequireRoleName(request.Name);
        var description = RequireDescription(request.Description);
        if (request.PermissionIds is null)
        {
            throw RequestException.Validation("permissionIds", "Choose the permissions for this role.");
        }

        try
        {
            await runner.RunAsync(async (context, token) =>
            {
                var role = await db.Roles.Include(candidate => candidate.PermissionAssignments)
                    .SingleOrDefaultAsync(candidate => candidate.Id == roleId, token) ?? throw NotFound("Role");
                var permissions = await LoadPermissionsAsync(request.PermissionIds, token);
                if (role.IsSystem)
                {
                    if (!string.Equals(RoleNames.Normalize(name), role.NormalizedName, StringComparison.Ordinal))
                    {
                        throw RoleProtected("The Director role cannot be renamed.");
                    }

                    var requestedCodes = permissions.Select(permission => permission.Code).ToHashSet(StringComparer.Ordinal);
                    var catalogCodes = PermissionCatalog.All.Select(definition => definition.Code).ToHashSet(StringComparer.Ordinal);
                    var assignedIds = role.PermissionAssignments.Select(assignment => assignment.PermissionId).ToHashSet();
                    var dropsCurrent = assignedIds.Any(id => permissions.All(permission => permission.Id != id));
                    if (!catalogCodes.IsSubsetOf(requestedCodes) || dropsCurrent)
                    {
                        throw RoleProtected("The Director role keeps every permission.");
                    }
                }
                else
                {
                    RejectDirectorOnlyPermission(permissions);
                    var currentCodes = await db.RolePermissions.AsNoTracking()
                        .Where(assignment => assignment.RoleId == role.Id)
                        .Select(assignment => assignment.Permission.Code)
                        .ToListAsync(token);
                    // Never save a pilot subset over a role with dormant permissions.
                    pilot.RejectIf(currentCodes.Any(code => !pilot.Allows(code)));
                    var added = permissions.Select(permission => permission.Code).Except(currentCodes, StringComparer.Ordinal);
                    RequireCanGrant(actor, added);
                }

                var notes = new List<string>();
                if (!string.Equals(role.Name, name, StringComparison.Ordinal))
                {
                    notes.Add($"Name changed from {role.Name} to {name}.");
                    role.Name = name;
                    role.NormalizedName = RoleNames.Normalize(name);
                }

                if (!string.Equals(role.Description, description, StringComparison.Ordinal))
                {
                    notes.Add("Description changed.");
                    role.Description = description;
                }

                var currentIds = role.PermissionAssignments.Select(assignment => assignment.PermissionId).ToHashSet();
                if (!currentIds.SetEquals(permissions.Select(permission => permission.Id)))
                {
                    db.RolePermissions.RemoveRange(role.PermissionAssignments);
                    foreach (var permission in permissions)
                    {
                        db.RolePermissions.Add(new RolePermission
                        {
                            RoleId = role.Id,
                            PermissionId = permission.Id,
                            AssignedAt = context.UtcNow,
                        });
                    }

                    notes.Add($"Permissions set to {PermissionList(permissions)}.");
                }

                if (notes.Count == 0)
                {
                    return;
                }

                AccessHistory.Add(db, context, actor.UserId, AccessSubjects.Role, role.Id, AccessActions.RoleUpdated, string.Join(' ', notes));
                await context.FlushAsync(ModuleNames.Access, token);
            }, cancellationToken);
        }
        catch (DbUpdateException exception) when (UniqueConstraints.NameOf(exception) == "roles_normalized_name_uq")
        {
            throw RoleNameTaken();
        }

        LogRoleUpdated(logger, roleId, actor.UserId);
        return (await ProjectRoleAsync(roleId, cancellationToken))!;
    }

    public async Task DeleteRoleAsync(Caller actor, Guid roleId, CancellationToken cancellationToken = default)
    {
        await runner.RunAsync(async (context, token) =>
        {
            var role = await db.Roles.Include(candidate => candidate.PermissionAssignments)
                .SingleOrDefaultAsync(candidate => candidate.Id == roleId, token) ?? throw NotFound("Role");
            if (role.IsSystem)
            {
                throw RoleProtected("The Director role cannot be deleted.");
            }

            var assigned = await db.UserRoles.AnyAsync(assignment => assignment.RoleId == role.Id, token);
            if (assigned)
            {
                throw new RequestException(
                    ErrorCodes.RoleInUse,
                    "This role is still assigned. Remove it from those users before deleting it.",
                    StatusCodes.Status409Conflict);
            }

            var name = role.Name;
            db.RolePermissions.RemoveRange(role.PermissionAssignments);
            db.Roles.Remove(role);
            AccessHistory.Add(
                db,
                context,
                actor.UserId,
                AccessSubjects.Role,
                role.Id,
                AccessActions.RoleDeleted,
                $"Deleted unassigned role {name}. Users who do not have it were left unchanged.");
            await context.FlushAsync(ModuleNames.Access, token);
        }, cancellationToken);
        LogRoleDeleted(logger, roleId, actor.UserId);
    }

    public async Task<IReadOnlyList<PermissionResponse>> ListPermissionsAsync(CancellationToken cancellationToken = default)
    {
        var permissions = await db.Permissions.AsNoTracking()
            .OrderBy(permission => permission.Module)
            .ThenBy(permission => permission.Code)
            .Select(permission => new PermissionResponse(
                permission.Id,
                permission.Code,
                permission.Name,
                permission.Module,
                permission.SensitivityClass,
                permission.Enforced,
                permission.Description))
            .ToListAsync(cancellationToken);
        return permissions.Where(permission => pilot.Allows(permission.Code)).ToArray();
    }

    public async Task<IReadOnlyList<AccessChangeResponse>> ListChangesAsync(Guid? subjectId, CancellationToken cancellationToken = default)
    {
        var query = db.AccessChanges.AsNoTracking().AsQueryable();
        if (subjectId is Guid id)
        {
            query = query.Where(change => change.SubjectId == id);
        }

        var changes = await query
            .OrderByDescending(change => change.OccurredAt)
            .Take(30)
            .Select(change => new
            {
                change.Id,
                change.OccurredAt,
                ActorUsername = change.Actor != null ? change.Actor.Username : null,
                change.SubjectType,
                change.SubjectId,
                change.Action,
                change.Summary,
            })
            .ToListAsync(cancellationToken);
        var subjectIds = changes.Select(change => change.SubjectId).Distinct().ToArray();
        var userNames = await db.Users.AsNoTracking()
            .Where(user => subjectIds.Contains(user.Id))
            .Select(user => new { user.Id, user.Username })
            .ToDictionaryAsync(user => user.Id, user => user.Username, cancellationToken);
        var roleNames = await db.Roles.AsNoTracking()
            .Where(role => subjectIds.Contains(role.Id))
            .Select(role => new { role.Id, role.Name })
            .ToDictionaryAsync(role => role.Id, role => role.Name, cancellationToken);

        return changes.Select(change => new AccessChangeResponse(
            change.Id,
            change.OccurredAt,
            change.ActorUsername,
            change.SubjectType,
            change.SubjectId,
            SubjectName(change.SubjectType, change.SubjectId, userNames, roleNames),
            change.Action,
            change.Summary)).ToArray();
    }

    private static string? SubjectName(
        string subjectType,
        Guid subjectId,
        IReadOnlyDictionary<Guid, string> userNames,
        IReadOnlyDictionary<Guid, string> roleNames)
    {
        if (subjectType == AccessSubjects.User && userNames.TryGetValue(subjectId, out var username))
        {
            return username;
        }

        if (subjectType == AccessSubjects.Role && roleNames.TryGetValue(subjectId, out var roleName))
        {
            return roleName;
        }

        return null;
    }

    private async Task<int> OtherUsableDirectorsAsync(Guid editedUserId, CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking()
            .Where(user => user.Id != editedUserId && user.IsActive)
            .Where(user => user.RoleAssignments.Any(assignment =>
                assignment.Role.IsSystem && assignment.Role.NormalizedName == DirectorRole.NormalizedName))
            .CountAsync(cancellationToken);

    private async Task<RoleRow[]> LoadRolesAsync(IReadOnlyList<Guid> roleIds, CancellationToken cancellationToken)
    {
        var distinct = roleIds.Distinct().ToArray();
        var roles = await db.Roles.AsNoTracking()
            .Where(role => distinct.Contains(role.Id))
            .Select(role => new RoleRow(
                role.Id,
                role.Name,
                role.IsSystem && role.NormalizedName == DirectorRole.NormalizedName,
                role.PermissionAssignments.Select(assignment => assignment.Permission.Code).ToList()))
            .ToListAsync(cancellationToken);
        if (roles.Count != distinct.Length)
        {
            throw RequestException.Validation("roleIds", "One of the roles does not exist.");
        }

        return roles.ToArray();
    }

    private async Task<PermissionRow[]> LoadPermissionsAsync(IReadOnlyList<Guid> permissionIds, CancellationToken cancellationToken)
    {
        var distinct = permissionIds.Distinct().ToArray();
        var permissions = await db.Permissions.AsNoTracking()
            .Where(permission => distinct.Contains(permission.Id))
            .Select(permission => new PermissionRow(permission.Id, permission.Code))
            .ToListAsync(cancellationToken);
        if (permissions.Count != distinct.Length)
        {
            throw RequestException.Validation("permissionIds", "One of the permissions does not exist.");
        }

        pilot.RejectIf(permissions.Any(permission => !pilot.Allows(permission.Code)));
        return permissions.OrderBy(permission => permission.Code, StringComparer.Ordinal).ToArray();
    }

    private async Task RevokeSessionsAsync(Guid userId, ICommandContext context, CancellationToken cancellationToken)
    {
        var sessions = await db.Sessions
            .Where(session => session.UserId == userId && session.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var session in sessions)
        {
            session.RevokedAt = context.UtcNow;
        }
    }

    private async Task<UserDetailResponse?> ProjectUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking()
            .Where(candidate => candidate.Id == userId)
            .Select(candidate => new
            {
                candidate.Id,
                candidate.Username,
                candidate.IsActive,
                Roles = candidate.RoleAssignments.Select(assignment => new UserRoleResponse(
                    assignment.RoleId,
                    assignment.Role.Name,
                    assignment.Role.IsSystem)).ToList(),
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
        return new UserDetailResponse(
            user.Id,
            user.Username,
            user.IsActive,
            user.Roles.OrderBy(role => role.Name, StringComparer.OrdinalIgnoreCase).ToArray(),
            user.Permissions.Where(pilot.Allows).Distinct(StringComparer.Ordinal).OrderBy(code => code, StringComparer.Ordinal).ToArray());
    }

    private async Task<RoleDetailResponse?> ProjectRoleAsync(Guid roleId, CancellationToken cancellationToken)
    {
        var role = await db.Roles.AsNoTracking()
            .Where(candidate => candidate.Id == roleId)
            .Select(candidate => new
            {
                candidate.Id,
                candidate.Name,
                candidate.Description,
                candidate.IsSystem,
                UserCount = candidate.UserAssignments.Count,
                Permissions = candidate.PermissionAssignments.Select(assignment =>
                    new PermissionRow(assignment.PermissionId, assignment.Permission.Code)).ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);
        return role is null
            ? null
            : new RoleDetailResponse(role.Id, role.Name, role.Description, role.IsSystem, role.UserCount,
                role.Permissions.Where(permission => pilot.Allows(permission.Code)).Select(permission => permission.Id).ToArray());
    }

    private static void RejectDirectorOnlyPermission(IReadOnlyList<PermissionRow> permissions)
    {
        if (permissions.Any(permission => permission.Code == PermissionCatalog.AgreePrice.Code))
        {
            throw RequestException.Validation("permissionIds", "Agreeing a customer price stays on the Director role.");
        }
    }

    private static void RequireCanGrant(Caller actor, IEnumerable<string> permissionCodes)
    {
        var missing = AssignmentGuard.NotHeld(actor.Permissions, permissionCodes);
        if (missing.Count > 0)
        {
            throw new RequestException(
                ErrorCodes.PrivilegeEscalation,
                "You cannot grant a permission you do not hold.",
                StatusCodes.Status403Forbidden);
        }
    }

    private static string RequireUsername(string? username)
    {
        var trimmed = username?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > Usernames.MaxLength)
        {
            throw RequestException.Validation("username", "Enter a username.");
        }

        return trimmed;
    }

    private static string RequireRoleName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > RoleNames.MaxLength)
        {
            throw RequestException.Validation("name", "Enter a role name.");
        }

        return trimmed;
    }

    private static string? RequireDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return null;
        }

        var trimmed = description.Trim();
        if (trimmed.Length > RoleNames.DescriptionMaxLength)
        {
            throw RequestException.Validation("description", "The description is too long.");
        }

        return trimmed;
    }

    private static void RequirePassword(string? password, string field)
    {
        if (!PasswordRules.IsAcceptable(password))
        {
            throw RequestException.Validation(field, $"Password must be at least {PasswordRules.MinimumLength} characters.");
        }
    }

    private static string RoleList(IEnumerable<RoleRow> roles)
    {
        var names = roles.Select(role => role.Name).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
        return names.Length == 0 ? "none" : string.Join(", ", names);
    }

    private static string PermissionList(IEnumerable<PermissionRow> permissions)
    {
        var codes = permissions.Select(permission => permission.Code).ToArray();
        return codes.Length == 0 ? "none" : string.Join(", ", codes);
    }

    private static RequestException NotFound(string resource) =>
        new(ErrorCodes.NotFound, $"{resource} was not found.", StatusCodes.Status404NotFound);

    private static RequestException UsernameTaken() =>
        new(ErrorCodes.UsernameTaken, "That username is already in use.", StatusCodes.Status409Conflict);

    private static RequestException RoleNameTaken() =>
        new(ErrorCodes.RoleNameTaken, "That role name is already in use.", StatusCodes.Status409Conflict);

    private static RequestException LastDirector() =>
        new(ErrorCodes.LastDirector, "The last usable Director cannot be deactivated or removed from the Director role.", StatusCodes.Status409Conflict);

    private static RequestException RoleProtected(string message) =>
        new(ErrorCodes.RoleProtected, message, StatusCodes.Status409Conflict);

    private sealed record RoleRow(Guid Id, string Name, bool IsDirector, List<string> PermissionCodes);

    private sealed record PermissionRow(Guid Id, string Code);

    [LoggerMessage(Level = LogLevel.Information, Message = "User {UserId} created by {ActorId}.")]
    private static partial void LogUserCreated(ILogger logger, Guid userId, Guid actorId);

    [LoggerMessage(Level = LogLevel.Information, Message = "User {UserId} updated by {ActorId}.")]
    private static partial void LogUserUpdated(ILogger logger, Guid userId, Guid actorId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Administrator reset the password for user {UserId}. Actor {ActorId}.")]
    private static partial void LogPasswordReset(ILogger logger, Guid userId, Guid actorId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Role {RoleId} created by {ActorId}.")]
    private static partial void LogRoleCreated(ILogger logger, Guid roleId, Guid actorId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Role {RoleId} updated by {ActorId}.")]
    private static partial void LogRoleUpdated(ILogger logger, Guid roleId, Guid actorId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Role {RoleId} deleted by {ActorId}.")]
    private static partial void LogRoleDeleted(ILogger logger, Guid roleId, Guid actorId);
}

internal static class UniqueConstraints
{
    public static string? NameOf(DbUpdateException exception)
    {
        for (var current = exception.InnerException; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres && postgres.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                return postgres.ConstraintName;
            }
        }

        return null;
    }
}
