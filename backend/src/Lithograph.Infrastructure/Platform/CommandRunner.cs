using System.Data;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Purchasing;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using NpgsqlTypes;

namespace Lithograph.Infrastructure.Platform;

public sealed partial class CommandRunner(
    LithographDbContext db,
    CommandGate gate,
    LockHelper locks,
    TimeProvider clock,
    IOptions<AuthenticationOptions> authentication,
    ILogger<CommandRunner> logger) : ICommandRunner
{
    public Task RunAsync(Func<ICommandContext, CancellationToken, Task> command, CancellationToken cancellationToken) =>
        RunAsync<object?>(
            async (context, token) =>
            {
                await command(context, token);
                return null;
            },
            cancellationToken);

    public async Task<T> RunAsync<T>(Func<ICommandContext, CancellationToken, Task<T>> command, CancellationToken cancellationToken)
    {
        if (gate.TransactionOpen)
        {
            throw new TransactionOwnershipException("A command is already running on this context.");
        }

        var timeoutSeconds = Math.Clamp(authentication.Value.LockTimeoutSeconds, 1, 30);
        gate.TransactionOpen = true;
        IDbContextTransaction? transaction = null;
        try
        {
            transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            // Allow-listed reviewed SQL: sets the lock wait for this transaction only. The value is a clamped integer.
            var lockTimeout = $"{timeoutSeconds}s";
            await db.Database.ExecuteSqlAsync($"SELECT set_config('lock_timeout', {lockTimeout}, true)", cancellationToken);
            var context = new CommandContext(db, gate, locks, clock, new LockPlan());
            var result = await command(context, cancellationToken);
            if (db.ChangeTracker.HasChanges())
            {
                throw new TransactionOwnershipException("Unsaved tracked changes remain after the command.");
            }

            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (Exception exception)
        {
            if (transaction is not null)
            {
                await RollbackAsync(transaction);
            }

            var mapped = MapConflict(exception);
            if (!ReferenceEquals(mapped, exception))
            {
                LogRolledBack(logger, mapped.GetType().Name);
                throw mapped;
            }

            LogRolledBack(logger, exception.GetType().Name);
            throw;
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }

            gate.TransactionOpen = false;
            gate.Module = null;
        }
    }

    public async Task<T> ReadSnapshotAsync<T>(Func<CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            throw new TransactionOwnershipException("A snapshot read cannot start inside an open transaction.");
        }

        IDbContextTransaction? transaction = null;
        try
        {
            transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
            var result = await read(cancellationToken);
            if (db.ChangeTracker.HasChanges())
            {
                throw new TransactionOwnershipException("A snapshot read cannot change tracked rows.");
            }

            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            if (transaction is not null)
            {
                await RollbackAsync(transaction);
            }

            throw;
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    public async Task<T> RunIdempotentAsync<T>(
        IdempotencyScope scope,
        Func<ICommandContext, CancellationToken, Task<IdempotencyOutcome>> command,
        Func<Guid, CancellationToken, Task<T>> replay,
        CancellationToken cancellationToken)
    {
        if (gate.TransactionOpen)
        {
            throw new TransactionOwnershipException("A command is already running on this context.");
        }

        ValidateScope(scope);
        var timeoutSeconds = Math.Clamp(authentication.Value.LockTimeoutSeconds, 1, 30);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            gate.TransactionOpen = true;
            IDbContextTransaction? transaction = null;
            try
            {
                transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                // Allow-listed reviewed SQL: sets the lock wait for this transaction only. The value is a clamped integer.
                var lockTimeout = $"{timeoutSeconds}s";
                await db.Database.ExecuteSqlAsync($"SELECT set_config('lock_timeout', {lockTimeout}, true)", cancellationToken);
                var claimId = Guid.CreateVersion7();
                var claimed = await ClaimIdempotencyAsync(transaction, claimId, scope, clock.GetUtcNow(), cancellationToken);
                if (!claimed)
                {
                    await RollbackAsync(transaction);
                    await transaction.DisposeAsync();
                    transaction = null;
                    gate.TransactionOpen = false;
                    db.ChangeTracker.Clear();
                    var committed = await ReadCommittedAsync(scope, cancellationToken);
                    if (committed.Expired)
                    {
                        continue;
                    }

                    return await replay(committed.ResourceId, cancellationToken);
                }

                var context = new CommandContext(db, gate, locks, clock, new LockPlan(),
                    scope.CommandType is "finance.opening.draft" or "finance.opening.confirm" or "finance.opening.correct");
                var outcome = await command(context, cancellationToken);
                await CompleteIdempotencyAsync(transaction, claimId, outcome, cancellationToken);
                if (db.ChangeTracker.HasChanges())
                {
                    throw new TransactionOwnershipException("Unsaved tracked changes remain after the command.");
                }

                await transaction.CommitAsync(cancellationToken);
                await transaction.DisposeAsync();
                transaction = null;
                gate.TransactionOpen = false;
                gate.Module = null;
                db.ChangeTracker.Clear();
                return await replay(outcome.ResourceId, cancellationToken);
            }
            catch (Exception exception)
            {
                if (transaction is not null)
                {
                    await RollbackAsync(transaction);
                }

                var mapped = MapConflict(exception);
                if (!ReferenceEquals(mapped, exception))
                {
                    LogRolledBack(logger, mapped.GetType().Name);
                    throw mapped;
                }

                LogRolledBack(logger, exception.GetType().Name);
                throw;
            }
            finally
            {
                if (transaction is not null)
                {
                    await transaction.DisposeAsync();
                }

                gate.TransactionOpen = false;
                gate.Module = null;
            }
        }

        throw InProgress();
    }

    public async Task<bool> HasReusableResultAsync(IdempotencyScope scope, CancellationToken cancellationToken)
    {
        ValidateScope(scope);
        var row = await db.IdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(
            record => record.ActorUserId == scope.ActorUserId
                && record.CommandType == scope.CommandType
                && record.IdempotencyKey == scope.Key,
            cancellationToken);
        if (row is null
            || row.ResourceType == PendingResource
            || !FingerprintMatches(row.Fingerprint, scope))
        {
            return false;
        }

        return row.ExpiresAt is not DateTimeOffset expires || expires > clock.GetUtcNow();
    }

    public async Task<CommittedResource?> ReadCommittedResourceAsync(
        Guid actorUserId,
        string commandType,
        Guid key,
        CancellationToken cancellationToken)
    {
        if (actorUserId == Guid.Empty
            || key == Guid.Empty
            || string.IsNullOrWhiteSpace(commandType)
            || commandType.Length > 80)
        {
            throw new InvalidOperationException("The idempotency scope is incomplete.");
        }

        var row = await db.IdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(
            record => record.ActorUserId == actorUserId
                && record.CommandType == commandType
                && record.IdempotencyKey == key,
            cancellationToken);
        if (row is null || row.ResourceType == PendingResource || row.ResourceId == Guid.Empty)
        {
            return null;
        }

        return new CommittedResource(row.ResourceType, row.ResourceId);
    }

    private async Task RollbackAsync(IDbContextTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync();
        }
        catch (Exception exception)
        {
            LogRollbackFailed(logger, exception.GetType().Name);
        }
    }

    internal static Exception MapConflict(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres
                && postgres.SqlState is PostgresErrorCodes.DeadlockDetected
                    or PostgresErrorCodes.LockNotAvailable
                    or PostgresErrorCodes.SerializationFailure)
            {
                return new RequestException(
                    ErrorCodes.ConflictRetry,
                    "The request conflicted with another change. Try again.",
                    StatusCodes.Status409Conflict);
            }

            if (current is PostgresException raised
                && raised.SqlState is PostgresErrorCodes.RaiseException or PostgresErrorCodes.CheckViolation)
            {
                var translated = FinanceTriggerRejections.Translate(raised);
                if (!ReferenceEquals(translated, raised))
                {
                    return translated;
                }
            }
        }

        return exception;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Command rolled back ({ExceptionType}).")]
    private static partial void LogRolledBack(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Command rollback failed ({ExceptionType}).")]
    private static partial void LogRollbackFailed(ILogger logger, string exceptionType);

    private const string PendingResource = "pending";

    // Non-financial creates (partners and work) record command class "other" and expire after seven days.
    // Financial postings must not use this lifetime. Their duplicate protection has to remain for the life of the posting.
    private static readonly TimeSpan PartnerCreationLifetime = TimeSpan.FromDays(7);

    private readonly record struct CommittedIdempotency(bool Expired, Guid ResourceId);

    private static void ValidateScope(IdempotencyScope scope)
    {
        if (scope.ActorUserId == Guid.Empty
            || scope.Key == Guid.Empty
            || string.IsNullOrWhiteSpace(scope.CommandType)
            || scope.CommandType.Length > 80
            || scope.Fingerprint.Length != 64
            || !scope.Fingerprint.All(static character => character is (>= '0' and <= '9') or (>= 'a' and <= 'f'))
            || (scope.CompatibleFingerprint is not null
                && (scope.CompatibleFingerprint.Length != 64
                    || !scope.CompatibleFingerprint.All(static character => character is (>= '0' and <= '9') or (>= 'a' and <= 'f')))))
        {
            throw new InvalidOperationException("The idempotency scope is incomplete.");
        }
    }

    // The compatible hash is the same request stored before a later field was added. It does not execute that request again.
    private static bool FingerprintMatches(string stored, IdempotencyScope scope)
    {
        var trimmed = stored.Trim();
        return string.Equals(trimmed, scope.Fingerprint, StringComparison.Ordinal)
            || (scope.CompatibleFingerprint is not null
                && string.Equals(trimmed, scope.CompatibleFingerprint, StringComparison.Ordinal));
    }

    // Allow-listed reviewed SQL: inserts this actor's key or leaves a committed row in place. No unique-violation is caught.
    private async Task<bool> ClaimIdempotencyAsync(
        IDbContextTransaction transaction,
        Guid claimId,
        IdempotencyScope scope,
        DateTimeOffset created,
        CancellationToken cancellationToken)
    {
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        try
        {
            await using var command = new NpgsqlCommand(
                @"INSERT INTO platform.idempotency_records (
                    id, actor_user_id, command_type, idempotency_key, fingerprint, command_class,
                    resource_type, resource_id, status_code, created_at, expires_at)
                  VALUES (
                    @id, @actor_user_id, @command_type, @idempotency_key, @fingerprint, @command_class,
                    @resource_type, @resource_id, @status_code, @created_at, @expires_at)
                  ON CONFLICT (actor_user_id, command_type, idempotency_key) DO NOTHING
                  RETURNING id",
                connection,
                (NpgsqlTransaction)transaction.GetDbTransaction());
            command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Uuid) { Value = claimId });
            command.Parameters.Add(new NpgsqlParameter("actor_user_id", NpgsqlDbType.Uuid) { Value = scope.ActorUserId });
            command.Parameters.Add(new NpgsqlParameter("command_type", NpgsqlDbType.Text) { Value = scope.CommandType });
            command.Parameters.Add(new NpgsqlParameter("idempotency_key", NpgsqlDbType.Uuid) { Value = scope.Key });
            var financial = scope.CommandClass == IdempotencyRecord.Financial;
            if (!financial && scope.CommandClass != IdempotencyRecord.Other)
            {
                throw new InvalidOperationException("The idempotency command class is not supported.");
            }

            command.Parameters.Add(new NpgsqlParameter("fingerprint", NpgsqlDbType.Text) { Value = scope.Fingerprint });
            command.Parameters.Add(new NpgsqlParameter("command_class", NpgsqlDbType.Text) { Value = scope.CommandClass });
            command.Parameters.Add(new NpgsqlParameter("resource_type", NpgsqlDbType.Text) { Value = PendingResource });
            command.Parameters.Add(new NpgsqlParameter("resource_id", NpgsqlDbType.Uuid) { Value = claimId });
            command.Parameters.Add(new NpgsqlParameter("status_code", NpgsqlDbType.Integer) { Value = StatusCodes.Status201Created });
            command.Parameters.Add(new NpgsqlParameter("created_at", NpgsqlDbType.TimestampTz) { Value = created });
            command.Parameters.Add(new NpgsqlParameter("expires_at", NpgsqlDbType.TimestampTz)
            {
                Value = financial ? DBNull.Value : created.Add(PartnerCreationLifetime),
            });
            var scalar = await command.ExecuteScalarAsync(cancellationToken);
            return scalar is Guid;
        }
        catch (PostgresException postgres) when (postgres.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            throw InProgress();
        }
    }

    // Allow-listed reviewed SQL: replaces the placeholder resource after the partner row exists, still inside the claim transaction.
    private async Task CompleteIdempotencyAsync(
        IDbContextTransaction transaction,
        Guid claimId,
        IdempotencyOutcome outcome,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(outcome.ResourceType)
            || outcome.ResourceType == PendingResource
            || outcome.ResourceType.Length > 40
            || outcome.ResourceId == Guid.Empty)
        {
            throw new InvalidOperationException("The idempotent command did not name its resource.");
        }

        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await using var command = new NpgsqlCommand(
            @"UPDATE platform.idempotency_records
              SET resource_type = @resource_type, resource_id = @resource_id
              WHERE id = @id",
            connection,
            (NpgsqlTransaction)transaction.GetDbTransaction());
        command.Parameters.Add(new NpgsqlParameter("resource_type", NpgsqlDbType.Text) { Value = outcome.ResourceType });
        command.Parameters.Add(new NpgsqlParameter("resource_id", NpgsqlDbType.Uuid) { Value = outcome.ResourceId });
        command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Uuid) { Value = claimId });
        var updated = await command.ExecuteNonQueryAsync(cancellationToken);
        if (updated != 1)
        {
            throw new InvalidOperationException("The idempotency claim could not be completed.");
        }
    }

    private async Task<CommittedIdempotency> ReadCommittedAsync(IdempotencyScope scope, CancellationToken cancellationToken)
    {
        var row = await db.IdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(
            record => record.ActorUserId == scope.ActorUserId
                && record.CommandType == scope.CommandType
                && record.IdempotencyKey == scope.Key,
            cancellationToken);
        if (row is null || row.ResourceType == PendingResource)
        {
            throw InProgress();
        }

        if (!FingerprintMatches(row.Fingerprint, scope))
        {
            throw Reused();
        }

        if (row.CommandClass == IdempotencyRecord.Financial)
        {
            return new CommittedIdempotency(false, row.ResourceId);
        }

        if (row.ExpiresAt is DateTimeOffset expires && expires <= clock.GetUtcNow())
        {
            await DeleteExpiredIdempotencyAsync(row.Id, cancellationToken);
            return new CommittedIdempotency(true, Guid.Empty);
        }

        return new CommittedIdempotency(false, row.ResourceId);
    }

    // Allow-listed reviewed SQL: drops one expired key in its own transaction, then the caller claims it again.
    private async Task DeleteExpiredIdempotencyAsync(Guid recordId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await using var command = new NpgsqlCommand(
            @"DELETE FROM platform.idempotency_records
              WHERE id = @id AND expires_at IS NOT NULL AND expires_at <= @now",
            connection,
            (NpgsqlTransaction)transaction.GetDbTransaction());
        command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Uuid) { Value = recordId });
        command.Parameters.Add(new NpgsqlParameter("now", NpgsqlDbType.TimestampTz) { Value = clock.GetUtcNow() });
        await command.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static RequestException InProgress() =>
        new(ErrorCodes.IdempotencyInProgress, "This request is still being saved. Try again.", StatusCodes.Status409Conflict);

    private static RequestException Reused() =>
        new(ErrorCodes.IdempotencyKeyReused, "This idempotency key was already used for a different request.", StatusCodes.Status422UnprocessableEntity);

    private sealed class CommandContext(LithographDbContext db, CommandGate gate, LockHelper locks, TimeProvider clock, LockPlan plan,
        bool opening = false)
        : ICommandContext
    {
        private bool admitted = opening;
        public DateTimeOffset UtcNow => clock.GetUtcNow();

        public Task AcquireAsync(AdvisoryLock request, CancellationToken cancellationToken) =>
            locks.AcquireAsync(plan, request, cancellationToken);

        public async Task FlushAsync(string module, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(module))
            {
                throw new TransactionOwnershipException("A module write scope is required.");
            }

            if (!admitted && (module == ModuleNames.Finance ||
                module == ModuleNames.Purchasing && db.ChangeTracker.Entries().Any(e => e.State == EntityState.Added
                    && e.Entity is Purchase or PurchaseCorrection or CostAllocationRevision)))
            {
                await locks.AdmitFinanceAsync(false, cancellationToken);
                admitted = true;
            }
            gate.Module = module;
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            finally
            {
                gate.Module = null;
            }
        }
    }
}
