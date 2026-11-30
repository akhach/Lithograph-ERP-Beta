using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.People;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.People;
using Lithograph.Infrastructure.Modules.Access;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Lithograph.Infrastructure.Modules.People;

public sealed partial class EmployeeAdministration(LithographDbContext db, ICommandRunner runner, ILogger<EmployeeAdministration> logger)
    : IEmployeeAdministration
{
    public async Task<IReadOnlyList<EmployeeResponse>> ListAsync(string? search, string? status, CancellationToken cancellationToken = default)
    {
        var rows = await Filtered(search, status)
            .OrderBy(employee => employee.FullName)
            .ThenBy(employee => employee.Id)
            .ToListAsync(cancellationToken);
        return await WithAccountsAsync(rows, cancellationToken);
    }

    public async Task<EmployeeResponse> GetAsync(Guid employeeId, CancellationToken cancellationToken = default)
    {
        var employee = await db.Employees.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == employeeId, cancellationToken)
            ?? throw NotFound();
        return (await WithAccountsAsync([employee], cancellationToken)).Single();
    }

    public async Task<EmployeeResponse> CreateAsync(Caller actor, EmployeeWrite request, CancellationToken cancellationToken = default)
    {
        var draft = Clean(request);
        try
        {
            var employeeId = await runner.RunAsync(async (context, token) =>
            {
                RequirePermissions(actor, EmployeeAccess.Required(null, draft));
                await RequireFreeLoginAsync(draft.UserId, null, token);
                var employee = new Employee
                {
                    Id = Guid.CreateVersion7(),
                    FullName = draft.FullName,
                    Initials = draft.Initials,
                    AvatarColor = draft.AvatarColor,
                    IsActive = draft.IsActive,
                    UserId = draft.UserId,
                    CreatedAt = context.UtcNow,
                };
                db.Employees.Add(employee);
                await context.FlushAsync(ModuleNames.People, token);
                return employee.Id;
            }, cancellationToken);
            LogCreated(logger, employeeId, actor.UserId);
            return await GetAsync(employeeId, cancellationToken);
        }
        catch (DbUpdateException exception) when (UniqueConstraints.NameOf(exception) == "employees_user_id_uq")
        {
            throw AlreadyLinked();
        }
    }

    public async Task<EmployeeResponse> UpdateAsync(Caller actor, Guid employeeId, EmployeeWrite request, CancellationToken cancellationToken = default)
    {
        var draft = Clean(request);
        try
        {
            await runner.RunAsync(async (context, token) =>
            {
                // Salary commands verify the active employee and login link under this same lock.
                await context.AcquireAsync(PeopleAdvisoryLocks.Employee(employeeId), token);
                var employee = await db.Employees.SingleOrDefaultAsync(candidate => candidate.Id == employeeId, token) ?? throw NotFound();
                var current = new EmployeeState(employee.FullName, employee.Initials, employee.AvatarColor, employee.IsActive, employee.UserId);
                RequirePermissions(actor, EmployeeAccess.Required(current, draft));
                if (current == draft)
                {
                    return;
                }

                await RequireFreeLoginAsync(draft.UserId, employee.Id, token);
                employee.FullName = draft.FullName;
                employee.Initials = draft.Initials;
                employee.AvatarColor = draft.AvatarColor;
                employee.IsActive = draft.IsActive;
                employee.UserId = draft.UserId;
                employee.UpdatedAt = context.UtcNow;
                await context.FlushAsync(ModuleNames.People, token);
            }, cancellationToken);
        }
        catch (DbUpdateException exception) when (UniqueConstraints.NameOf(exception) == "employees_user_id_uq")
        {
            throw AlreadyLinked();
        }

        LogUpdated(logger, employeeId, actor.UserId);
        return await GetAsync(employeeId, cancellationToken);
    }

    public async Task<IReadOnlyList<LoginAccountChoice>> ListLoginAccountsAsync(CancellationToken cancellationToken = default)
    {
        var linked = await db.Employees.AsNoTracking()
            .Where(employee => employee.UserId != null)
            .Select(employee => employee.UserId!.Value)
            .ToListAsync(cancellationToken);
        var linkedIds = linked.ToHashSet();
        var accounts = await db.Users.AsNoTracking()
            .OrderBy(user => user.Username)
            .Select(user => new { user.Id, user.Username, user.IsActive })
            .ToListAsync(cancellationToken);
        return accounts
            .Select(account => new LoginAccountChoice(account.Id, account.Username, account.IsActive, linkedIds.Contains(account.Id)))
            .ToArray();
    }

    private IQueryable<Employee> Filtered(string? search, string? status)
    {
        var query = ApplyStatus(db.Employees.AsNoTracking(), status);
        var term = search?.Trim();
        if (string.IsNullOrEmpty(term))
        {
            return query;
        }

        var pattern = "%" + term.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
        return query.Where(employee =>
            EF.Functions.ILike(employee.FullName, pattern, "\\")
            || EF.Functions.ILike(employee.Initials, pattern, "\\"));
    }

    private async Task<IReadOnlyList<EmployeeResponse>> WithAccountsAsync(IReadOnlyList<Employee> rows, CancellationToken cancellationToken)
    {
        var userIds = rows.Where(employee => employee.UserId is not null).Select(employee => employee.UserId!.Value).Distinct().ToArray();
        var accounts = await db.Users.AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .Select(user => new AccountRow(user.Id, user.Username, user.IsActive))
            .ToDictionaryAsync(account => account.Id, cancellationToken);
        return rows.Select(employee =>
        {
            AccountRow? account = employee.UserId is Guid userId && accounts.TryGetValue(userId, out var found) ? found : null;
            return new EmployeeResponse(
                employee.Id,
                employee.FullName,
                employee.Initials,
                employee.AvatarColor,
                employee.IsActive,
                employee.UserId,
                account?.Username,
                account is null ? null : account.IsActive);
        }).ToArray();
    }

    private sealed record AccountRow(Guid Id, string Username, bool IsActive);

    private async Task RequireFreeLoginAsync(Guid? userId, Guid? employeeId, CancellationToken cancellationToken)
    {
        if (userId is null)
        {
            return;
        }

        var exists = await db.Users.AsNoTracking().AnyAsync(user => user.Id == userId, cancellationToken);
        if (!exists)
        {
            throw RequestException.Validation("userId", "That login account does not exist.");
        }

        var taken = await db.Employees.AsNoTracking().AnyAsync(
            employee => employee.UserId == userId && employee.Id != employeeId,
            cancellationToken);
        if (taken)
        {
            throw AlreadyLinked();
        }
    }

    private static IQueryable<Employee> ApplyStatus(IQueryable<Employee> query, string? status)
    {
        if (string.IsNullOrWhiteSpace(status) || string.Equals(status, "all", StringComparison.OrdinalIgnoreCase))
        {
            return query;
        }

        if (string.Equals(status, "active", StringComparison.OrdinalIgnoreCase))
        {
            return query.Where(employee => employee.IsActive);
        }

        if (string.Equals(status, "inactive", StringComparison.OrdinalIgnoreCase))
        {
            return query.Where(employee => !employee.IsActive);
        }

        throw RequestException.Validation("status", "Status must be active, inactive, or all.");
    }

    private static EmployeeState Clean(EmployeeWrite request)
    {
        var name = EmployeeText.CleanName(request.FullName) ?? throw RequestException.Validation("fullName", "Enter the full name.");
        var initials = EmployeeText.CleanInitials(request.Initials) ?? throw RequestException.Validation("initials", "Enter one or two letters.");
        if (!AvatarColors.IsAllowed(request.AvatarColor))
        {
            throw RequestException.Validation("avatarColor", "Choose an avatar color.");
        }

        return new EmployeeState(name, initials, request.AvatarColor!, request.IsActive, request.UserId);
    }

    private static void RequirePermissions(Caller actor, IReadOnlyList<string> required)
    {
        if (required.Any(code => !actor.Permissions.Contains(code)))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission for this action.", StatusCodes.Status403Forbidden);
        }
    }

    private static RequestException NotFound() =>
        new(ErrorCodes.NotFound, "Employee was not found.", StatusCodes.Status404NotFound);

    private static RequestException AlreadyLinked() =>
        new(ErrorCodes.UserAlreadyLinked, "That login account is already linked to another employee.", StatusCodes.Status409Conflict);

    [LoggerMessage(Level = LogLevel.Information, Message = "Employee {EmployeeId} created by {ActorId}.")]
    private static partial void LogCreated(ILogger logger, Guid employeeId, Guid actorId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Employee {EmployeeId} updated by {ActorId}.")]
    private static partial void LogUpdated(ILogger logger, Guid employeeId, Guid actorId);
}
