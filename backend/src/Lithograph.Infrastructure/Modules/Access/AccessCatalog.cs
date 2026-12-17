using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Lithograph.Infrastructure.Modules.Access;

public sealed partial class AccessCatalog(LithographDbContext db, ICommandRunner runner, ILogger<AccessCatalog> logger) : IAccessCatalog
{
    public async Task SynchronizeAsync(CancellationToken cancellationToken = default)
    {
        await runner.RunAsync((context, token) => ApplyAsync(context, token), cancellationToken);
        LogSynchronized(logger);
    }

    internal async Task ApplyAsync(ICommandContext context, CancellationToken cancellationToken)
    {
        await context.AcquireAsync(AccessAdvisoryLocks.Director, cancellationToken);
        await ApplyUnderDirectorLockAsync(context, cancellationToken);
    }

    internal async Task ApplyUnderDirectorLockAsync(ICommandContext context, CancellationToken cancellationToken)
    {
        var now = context.UtcNow;
        var existing = await db.Permissions.ToListAsync(cancellationToken);
        var byCode = existing.ToDictionary(permission => permission.Code, StringComparer.Ordinal);

        foreach (var definition in PermissionCatalog.All)
        {
            if (!byCode.TryGetValue(definition.Code, out var permission))
            {
                permission = new Permission
                {
                    Id = Guid.CreateVersion7(),
                    Code = definition.Code,
                    CreatedAt = now,
                };
                byCode[definition.Code] = permission;
                db.Permissions.Add(permission);
            }

            permission.Name = definition.Name;
            permission.Module = definition.Module;
            permission.SensitivityClass = definition.SensitivityClass;
            permission.Enforced = definition.Enforced;
            permission.Description = definition.Description;
        }

        var director = await db.Roles.SingleOrDefaultAsync(
            role => role.NormalizedName == DirectorRole.NormalizedName,
            cancellationToken);
        if (director is null)
        {
            director = new Role
            {
                Id = Guid.CreateVersion7(),
                CreatedAt = now,
            };
            db.Roles.Add(director);
        }

        director.Name = DirectorRole.Name;
        director.NormalizedName = DirectorRole.NormalizedName;
        director.IsSystem = true;
        await context.FlushAsync(ModuleNames.Access, cancellationToken);

        var assigned = await db.RolePermissions
            .Where(assignment => assignment.RoleId == director.Id)
            .Select(assignment => assignment.PermissionId)
            .ToListAsync(cancellationToken);
        var assignedIds = assigned.ToHashSet();
        var added = new List<string>();

        foreach (var definition in PermissionCatalog.All)
        {
            var permission = byCode[definition.Code];
            if (assignedIds.Contains(permission.Id))
            {
                continue;
            }

            db.RolePermissions.Add(new RolePermission
            {
                RoleId = director.Id,
                PermissionId = permission.Id,
                AssignedAt = now,
            });
            added.Add(definition.Code);
        }

        if (added.Count > 0)
        {
            AccessHistory.Add(
                db,
                context,
                null,
                AccessSubjects.Role,
                director.Id,
                AccessActions.CatalogSynchronized,
                "Catalog synchronization added permissions to the Director role: " + string.Join(", ", added.OrderBy(code => code, StringComparer.Ordinal)) + ".");
        }

        await context.FlushAsync(ModuleNames.Access, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Access catalog synchronized.")]
    private static partial void LogSynchronized(ILogger logger);
}
