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
using Microsoft.Extensions.Options;
using Npgsql;

namespace Lithograph.Infrastructure.Modules.Access;

public sealed partial class AccessService(
    LithographDbContext db,
    ICommandRunner runner,
    AccessCatalog catalog,
    PasswordHashing passwords,
    SessionActivity activity,
    IAccessSetupFault setupFault,
    TimeProvider clock,
    IOptions<AuthenticationOptions> authentication,
    ILogger<AccessService> logger, IHostEnvironment environment) : IAccessService, ISessionValidator
{
    public async Task<SetupStatusResponse> GetSetupStatusAsync(CancellationToken cancellationToken = default)
    {
        var state = await db.InstallationStates.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var hasUser = await db.Users.AsNoTracking().AnyAsync(cancellationToken);
        return new SetupStatusResponse(state?.InitializedAt is null && !hasUser);
    }

    public Task SetupDirectorAsync(string password, CancellationToken cancellationToken = default) =>
        SetupDirectorAsync(password, null, false, cancellationToken);

    // Local maintenance only. Recheck on this command's connection, after taking
    // the Director lock and before even the first catalog write.
    internal async Task SetupDirectorAsync(string password, Func<CancellationToken, Task>? verifyOffice,
        bool local, CancellationToken cancellationToken)
    {
        if (!PasswordRules.IsAcceptable(password))
        {
            throw RequestException.Validation(
                "password",
                $"Password must be at least {PasswordRules.MinimumLength} characters.");
        }

        try
        {
            await runner.RunAsync(async (context, token) =>
            {
                await context.AcquireAsync(AccessAdvisoryLocks.Director, token);
                if (verifyOffice is not null)
                {
                    await verifyOffice(token);
                }

                await catalog.ApplyUnderDirectorLockAsync(context, token);
                if (await SetupIsClosedAsync(token))
                {
                    throw SetupClosed();
                }

                var director = await db.Roles.SingleAsync(
                    role => role.NormalizedName == DirectorRole.NormalizedName,
                    token);
                var now = context.UtcNow;
                var user = new UserAccount
                {
                    Id = Guid.CreateVersion7(),
                    Username = Usernames.Director,
                    NormalizedUsername = Usernames.Normalize(Usernames.Director),
                    IsActive = true,
                    CreatedAt = now,
                };
                user.PasswordHash = passwords.Hash(user, password);
                user.RoleAssignments.Add(new UserRole
                {
                    UserId = user.Id,
                    RoleId = director.Id,
                    AssignedAt = now,
                });
                db.Users.Add(user);

                var state = await db.InstallationStates.SingleOrDefaultAsync(token);
                if (state is null)
                {
                    state = new InstallationState { Id = InstallationState.SingletonId };
                    db.InstallationStates.Add(state);
                }

                state.InitializedAt = now;
                if (local && verifyOffice is not null) state.InitialLocalDirectorId = user.Id;
                await context.FlushAsync(ModuleNames.Access, token);
                setupFault.AfterDirectorPersisted();
            }, cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            throw SetupClosed();
        }

        LogDirectorCreated(logger);
    }

    public async Task<LoginResult> LoginAsync(string username, string password, CancellationToken cancellationToken = default)
    {
        var normalized = username is null ? string.Empty : Usernames.Normalize(username);
        UserAccount? user = null;
        if (normalized.Length is > 0 and <= Usernames.MaxLength)
        {
            user = await db.Users.AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.NormalizedUsername == normalized, cancellationToken);
        }

        var supplied = password ?? string.Empty;
        var tooLong = supplied.Length > PasswordRules.MaximumLength;
        var matches = false;
        if (user is null || tooLong)
        {
            passwords.VerifyDummy(tooLong ? "timing-equalization-only" : supplied);
        }
        else
        {
            matches = passwords.Verify(user.PasswordHash, supplied);
        }

        if (user is null || !user.IsActive || !matches)
        {
            var reason = user is null ? "Unknown" : !user.IsActive ? "Inactive" : "Password";
            LogLoginFailed(logger, reason);
            throw InvalidCredentials();
        }

        var lifetime = TimeSpan.FromHours(authentication.Value.SessionLifetimeHours);
        var token = SessionTokens.Create();
        var tokenHash = SessionTokens.Hash(token);
        DateTimeOffset expiresAt = default;
        await runner.RunAsync(async (context, commandToken) =>
        {
            var tracked = await db.Users.SingleAsync(candidate => candidate.Id == user.Id, commandToken);
            var now = context.UtcNow;
            tracked.LastLoginAt = now;
            expiresAt = now.Add(lifetime);
            db.Sessions.Add(new UserSession
            {
                Id = Guid.CreateVersion7(),
                UserId = tracked.Id,
                TokenHash = tokenHash,
                CreatedAt = now,
                ExpiresAt = expiresAt,
                LastActivityAt = now,
            });
            await context.FlushAsync(ModuleNames.Access, commandToken);
        }, cancellationToken);

        LogLoggedIn(logger, user.Id);
        return new LoginResult(await ProjectAsync(user.Id, cancellationToken), token, expiresAt);
    }

    public async Task LogoutAsync(string? sessionToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sessionToken))
        {
            return;
        }

        var hash = SessionTokens.Hash(sessionToken);
        await runner.RunAsync(async (context, token) =>
        {
            var session = await db.Sessions.SingleOrDefaultAsync(candidate => candidate.TokenHash == hash, token);
            if (session is null || session.RevokedAt is not null)
            {
                return;
            }

            session.RevokedAt = context.UtcNow;
            await context.FlushAsync(ModuleNames.Access, token);
        }, cancellationToken);
    }

    public Task<CurrentUserResponse> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken = default) =>
        ProjectAsync(userId, cancellationToken);

    public async Task ChangePasswordAsync(
        Guid userId,
        string? currentSessionToken,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        if (!PasswordRules.IsAcceptable(newPassword))
        {
            throw RequestException.Validation(
                "newPassword",
                $"Password must be at least {PasswordRules.MinimumLength} characters.");
        }

        var user = await db.Users.SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (user is null || !passwords.Verify(user.PasswordHash, currentPassword ?? string.Empty))
        {
            throw RequestException.Validation("currentPassword", "Current password is incorrect.");
        }

        var keep = string.IsNullOrWhiteSpace(currentSessionToken) ? null : SessionTokens.Hash(currentSessionToken);
        await runner.RunAsync(async (context, token) =>
        {
            var tracked = await db.Users.SingleAsync(candidate => candidate.Id == userId, token);
            tracked.PasswordHash = passwords.Hash(tracked, newPassword);
            tracked.UpdatedAt = context.UtcNow;
            var sessions = await db.Sessions
                .Where(session => session.UserId == userId && session.RevokedAt == null)
                .ToListAsync(token);
            foreach (var session in sessions)
            {
                if (keep is null || !string.Equals(session.TokenHash, keep, StringComparison.Ordinal))
                {
                    session.RevokedAt = context.UtcNow;
                }
            }

            AccessHistory.Add(
                db,
                context,
                userId,
                AccessSubjects.User,
                userId,
                AccessActions.PasswordChanged,
                "Changed their own password. Other sessions were revoked.");
            await context.FlushAsync(ModuleNames.Access, token);
        }, cancellationToken);

        LogPasswordChanged(logger, userId);
    }

    public async Task<SessionValidation> ValidateAsync(string sessionToken, CancellationToken cancellationToken = default)
    {
        var session = await db.Sessions.AsNoTracking()
            .Where(candidate => candidate.TokenHash == SessionTokens.Hash(sessionToken))
            .Select(candidate => new SessionRow(
                candidate.Id,
                candidate.UserId,
                candidate.User.Username,
                candidate.User.IsActive,
                candidate.ExpiresAt,
                candidate.LastActivityAt,
                candidate.RevokedAt))
            .SingleOrDefaultAsync(cancellationToken);

        if (session is null)
        {
            return new SessionValidation(SessionStatus.Missing, null, null);
        }

        if (session.RevokedAt is not null || !session.IsActive)
        {
            LogSessionRejected(logger, SessionStatus.Revoked);
            return new SessionValidation(SessionStatus.Revoked, null, null);
        }

        var now = clock.GetUtcNow();
        var options = authentication.Value;
        if (session.ExpiresAt <= now || session.LastActivityAt.AddHours(options.SessionIdleHours) <= now)
        {
            LogSessionRejected(logger, SessionStatus.Expired);
            return new SessionValidation(SessionStatus.Expired, null, null);
        }

        if (session.LastActivityAt.AddMinutes(options.ActivityTouchMinutes) <= now)
        {
            await activity.TouchAsync(session.Id, now, now.AddHours(-options.SessionIdleHours), cancellationToken);
        }

        return new SessionValidation(SessionStatus.Valid, session.UserId, session.Username);
    }

    private async Task<bool> SetupIsClosedAsync(CancellationToken cancellationToken)
    {
        var state = await db.InstallationStates.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return state?.InitializedAt is not null || await db.Users.AnyAsync(cancellationToken);
    }

    private async Task<CurrentUserResponse> ProjectAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking()
            .Where(candidate => candidate.Id == userId)
            .Select(candidate => new
            {
                candidate.Id,
                candidate.Username,
                candidate.IsActive,
                Roles = candidate.RoleAssignments.Select(assignment => assignment.Role.Name).ToList(),
                Permissions = candidate.RoleAssignments
                    .SelectMany(assignment => assignment.Role.PermissionAssignments)
                    .Select(assignment => assignment.Permission.Code)
                    .ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (user is null || !user.IsActive)
        {
            throw new RequestException(ErrorCodes.SessionRevoked, "Your session is no longer valid.", StatusCodes.Status401Unauthorized);
        }

        await LocalFinanceAccess.ApplyAsync(db, environment.EnvironmentName, user.Id, user.Permissions, cancellationToken);
        return new CurrentUserResponse(
            user.Id,
            user.Username,
            user.Roles.Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray(),
            user.Permissions.Distinct(StringComparer.Ordinal).OrderBy(code => code, StringComparer.Ordinal).ToArray());
    }

    private static RequestException SetupClosed() =>
        new(ErrorCodes.SetupAlreadyCompleted, "Initial setup has already been completed.", StatusCodes.Status409Conflict);

    private static RequestException InvalidCredentials() =>
        new(ErrorCodes.InvalidCredentials, "Invalid username or password.", StatusCodes.Status401Unauthorized);

    private static bool IsUniqueViolation(DbUpdateException exception)
    {
        for (var current = exception.InnerException; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres && postgres.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                return true;
            }
        }

        return false;
    }

    private sealed record SessionRow(
        Guid Id,
        Guid UserId,
        string Username,
        bool IsActive,
        DateTimeOffset ExpiresAt,
        DateTimeOffset LastActivityAt,
        DateTimeOffset? RevokedAt);

    [LoggerMessage(Level = LogLevel.Information, Message = "Initial director account created.")]
    private static partial void LogDirectorCreated(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Login failed ({Reason}).")]
    private static partial void LogLoginFailed(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "User {UserId} logged in.")]
    private static partial void LogLoggedIn(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "User {UserId} changed their password.")]
    private static partial void LogPasswordChanged(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Session rejected ({Status}).")]
    private static partial void LogSessionRejected(ILogger logger, SessionStatus status);
}
