using System.Text.RegularExpressions;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Files;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Company;
using Lithograph.Domain.Modules.Files;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Lithograph.Infrastructure.Modules.Files;

public sealed partial class StoredFileAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    ImageFileStore store,
    IEnumerable<IFileOwnerPolicy> owners,
    IStoredFileFault fault,
    TimeProvider clock,
    ILogger<StoredFileAdministration> logger) : IStoredFileAdministration, ICompanyLogoFiles
{
    public async Task<StoredFileResponse> UploadAsync(
        Caller caller,
        Stream content,
        string? displayName,
        CancellationToken cancellationToken = default)
    {
        RequireUpload(caller);
        await RemoveAbandonedAsync(cancellationToken);
        var id = Guid.CreateVersion7();
        var partialName = FileNames.PartialName(id);
        string? finalName = null;
        var committed = false;
        try
        {
            var written = await store.WritePartialAsync(id, content, cancellationToken);
            if (written.Size <= 0)
            {
                throw RequestException.Validation("file", "Choose an image file.");
            }

            var inspected = ImageContentInspector.Inspect(store.InspectPath(partialName));
            finalName = store.Promote(id, inspected.Kind);
            fault.BeforeMetadataSave();
            var saved = await runner.RunAsync(async (context, token) =>
            {
                var file = new StoredFile
                {
                    Id = id,
                    StorageName = finalName,
                    DisplayName = FileNames.DisplayName(displayName),
                    MediaType = inspected.MediaType,
                    ByteSize = written.Size,
                    Width = inspected.Width,
                    Height = inspected.Height,
                    ChecksumSha256 = written.Checksum,
                    UploadedByUserId = caller.UserId,
                    UploadedAt = context.UtcNow,
                    Lifecycle = FileLifecycle.Temporary,
                };
                db.StoredFiles.Add(file);
                await context.FlushAsync(ModuleNames.Files, token);
                return ToResponse(file);
            }, cancellationToken);
            committed = true;
            LogUploaded(logger, id, caller.UserId, written.Size);
            return saved;
        }
        catch (Exception exception)
        {
            if (!committed)
            {
                if (finalName is not null)
                {
                    store.DeleteIfExists(finalName);
                }

                store.DeleteIfExists(partialName);
                LogDiscarded(logger, id, exception.GetType().Name);
            }

            throw;
        }
    }

    public async Task<StoredFileResponse> GetAsync(Caller caller, Guid fileId, CancellationToken cancellationToken = default)
    {
        var file = await RequireReadableAsync(caller, fileId, cancellationToken);
        return ToResponse(file);
    }

    public async Task<StoredFileContent> OpenContentAsync(Caller caller, Guid fileId, CancellationToken cancellationToken = default)
    {
        var file = await RequireReadableAsync(caller, fileId, cancellationToken);
        try
        {
            return new StoredFileContent(store.OpenRead(file.StorageName), file.MediaType, file.DisplayName);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            throw NotFound();
        }
    }

    public async Task DeleteAsync(Caller caller, Guid fileId, CancellationToken cancellationToken = default)
    {
        RequireUpload(caller);
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(FilesAdvisoryLocks.StoredFile(fileId), token);
            var file = await db.StoredFiles.SingleOrDefaultAsync(candidate => candidate.Id == fileId, token) ?? throw NotFound();
            if (file.Lifecycle == FileLifecycle.Attached || file.OwnerType is not null)
            {
                throw await CanSeeAsync(caller, file, token) ? Referenced() : Forbidden();
            }

            if (file.Lifecycle == FileLifecycle.DeletionPending)
            {
                throw NotFound();
            }

            if (file.Lifecycle != FileLifecycle.Temporary || file.UploadedByUserId != caller.UserId)
            {
                throw Forbidden();
            }

            file.Lifecycle = FileLifecycle.DeletionPending;
            await context.FlushAsync(ModuleNames.Files, token);
        }, cancellationToken);
        if (!await DeletePendingBytesAsync(fileId, cancellationToken))
        {
            throw DeleteDeferred();
        }

        LogDeleted(logger, fileId, caller.UserId);
    }

    public async Task<StoredFileResponse> AttachAsync(
        Caller caller,
        Guid fileId,
        string? ownerType,
        Guid? ownerId,
        CancellationToken cancellationToken = default)
    {
        RequireUpload(caller);
        var type = CleanOwnerType(ownerType);
        if (ownerId is null || ownerId == Guid.Empty)
        {
            throw RequestException.Validation("ownerId", "Choose the owning record.");
        }

        var policy = Find(type) ?? throw UnsupportedOwner();
        return await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(FilesAdvisoryLocks.StoredFile(fileId), token);
            await fault.WaitAfterLockAsync(token);
            var file = await db.StoredFiles.SingleOrDefaultAsync(candidate => candidate.Id == fileId, token) ?? throw NotFound();
            if (file.Lifecycle == FileLifecycle.DeletionPending)
            {
                throw NotFound();
            }

            if (file.UploadedByUserId != caller.UserId)
            {
                throw Forbidden();
            }

            if (file.Lifecycle != FileLifecycle.Temporary || file.OwnerType is not null)
            {
                throw file.Lifecycle == FileLifecycle.Attached ? Referenced() : Forbidden();
            }

            var answer = await policy.EvaluateAsync(caller, ownerId.Value, file.Id, FileOwnerAction.Attach, token);
            if (answer == FileOwnerAnswer.Missing)
            {
                throw OwnerMissing();
            }

            if (answer != FileOwnerAnswer.Allow)
            {
                throw Forbidden();
            }

            file.Lifecycle = FileLifecycle.Attached;
            file.OwnerType = type;
            file.OwnerId = ownerId;
            file.AttachedAt = context.UtcNow;
            file.DetachedAt = null;
            await context.FlushAsync(ModuleNames.Files, token);
            fault.BeforeLifecycleCommit();
            return ToResponse(file);
        }, cancellationToken);
    }

    public async Task<StoredFileResponse> DetachAsync(Caller caller, Guid fileId, CancellationToken cancellationToken = default) =>
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(FilesAdvisoryLocks.StoredFile(fileId), token);
            var file = await db.StoredFiles.SingleOrDefaultAsync(candidate => candidate.Id == fileId, token) ?? throw NotFound();
            if (file.Lifecycle != FileLifecycle.Attached || file.OwnerType is null || file.OwnerId is null)
            {
                throw Forbidden();
            }

            var policy = Find(file.OwnerType) ?? throw UnsupportedOwner();
            var answer = await policy.EvaluateAsync(caller, file.OwnerId.Value, file.Id, FileOwnerAction.Detach, token);
            if (answer != FileOwnerAnswer.Allow)
            {
                throw answer == FileOwnerAnswer.Missing ? OwnerMissing() : Forbidden();
            }

            file.Lifecycle = FileLifecycle.Retained;
            file.OwnerType = null;
            file.OwnerId = null;
            file.AttachedAt = null;
            file.DetachedAt = context.UtcNow;
            await context.FlushAsync(ModuleNames.Files, token);
            fault.BeforeLifecycleCommit();
            return ToResponse(file);
        }, cancellationToken);

    public async Task ReplaceAsync(
        ICommandContext context,
        Caller caller,
        Guid companyId,
        Guid? previousFileId,
        Guid? nextFileId,
        CancellationToken cancellationToken)
    {
        if (previousFileId == nextFileId)
        {
            return;
        }

        if (!caller.Permissions.Contains(PermissionCatalog.EditCompanySettingsCode)
            || !caller.Permissions.Contains(PermissionCatalog.UploadFilesCode))
        {
            throw Forbidden();
        }

        var policy = Find(CompanyRules.OwnerType) ?? throw UnsupportedOwner();
        if (nextFileId is Guid next)
        {
            var file = await db.StoredFiles.SingleOrDefaultAsync(candidate => candidate.Id == next, cancellationToken) ?? throw NotFound();
            if (file.Lifecycle == FileLifecycle.DeletionPending)
            {
                throw NotFound();
            }

            if (file.UploadedByUserId != caller.UserId || file.Lifecycle != FileLifecycle.Temporary || file.OwnerType is not null)
            {
                throw Forbidden();
            }

            var answer = await policy.EvaluateAsync(caller, companyId, file.Id, FileOwnerAction.Attach, cancellationToken);
            if (answer == FileOwnerAnswer.Missing)
            {
                throw OwnerMissing();
            }

            if (answer != FileOwnerAnswer.Allow)
            {
                throw Forbidden();
            }

            file.Lifecycle = FileLifecycle.Attached;
            file.OwnerType = CompanyRules.OwnerType;
            file.OwnerId = companyId;
            file.AttachedAt = context.UtcNow;
            file.DetachedAt = null;
        }

        if (previousFileId is Guid previous)
        {
            var file = await db.StoredFiles.SingleOrDefaultAsync(candidate => candidate.Id == previous, cancellationToken);
            if (file is not null
                && file.Lifecycle == FileLifecycle.Attached
                && file.OwnerType == CompanyRules.OwnerType
                && file.OwnerId == companyId)
            {
                var answer = await policy.EvaluateAsync(caller, companyId, file.Id, FileOwnerAction.Detach, cancellationToken);
                if (answer == FileOwnerAnswer.Missing)
                {
                    throw OwnerMissing();
                }

                if (answer != FileOwnerAnswer.Allow)
                {
                    throw Forbidden();
                }

                file.Lifecycle = FileLifecycle.Retained;
                file.OwnerType = null;
                file.OwnerId = null;
                file.AttachedAt = null;
                file.DetachedAt = context.UtcNow;
            }
            else if (file is not null && file.Lifecycle == FileLifecycle.Attached)
            {
                throw Forbidden();
            }
        }

        await context.FlushAsync(ModuleNames.Files, cancellationToken);
    }

    public async Task RemoveAbandonedAsync(CancellationToken cancellationToken = default)
    {
        var cutoff = clock.GetUtcNow() - FileLimits.TemporaryRetention;
        var expiredIds = await ClaimExpiredIdsAsync(cutoff, cancellationToken);
        if (expiredIds.Count == 0)
        {
            return;
        }

        var claimed = await runner.RunAsync(async (context, token) =>
        {
            var ready = new List<Guid>();
            foreach (var id in expiredIds)
            {
                await context.AcquireAsync(FilesAdvisoryLocks.StoredFile(id), token);
                await fault.WaitAfterLockAsync(token);
                var file = await db.StoredFiles.SingleOrDefaultAsync(candidate => candidate.Id == id, token);
                if (!FileLifecycle.IsReadyForDeletion(file, cutoff))
                {
                    continue;
                }

                file!.Lifecycle = FileLifecycle.DeletionPending;
                ready.Add(id);
            }

            if (ready.Count > 0)
            {
                await context.FlushAsync(ModuleNames.Files, token);
            }

            return ready;
        }, cancellationToken);
        foreach (var id in claimed)
        {
            if (!await DeletePendingBytesAsync(id, cancellationToken))
            {
                LogDeleteDeferred(logger, id);
            }
        }
    }

    private async Task<List<Guid>> ClaimExpiredIdsAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        var temporaryIds = await db.StoredFiles.AsNoTracking()
            .Where(file => file.Lifecycle == FileLifecycle.Temporary && file.UploadedAt < cutoff)
            .OrderBy(file => file.UploadedAt)
            .ThenBy(file => file.Id)
            .Take(FileLimits.AbandonedBatchSize)
            .Select(file => file.Id)
            .ToListAsync(cancellationToken);
        var retainedIds = await db.StoredFiles.AsNoTracking()
            .Where(file => file.Lifecycle == FileLifecycle.Retained && file.DetachedAt < cutoff)
            .OrderBy(file => file.DetachedAt)
            .ThenBy(file => file.Id)
            .Take(FileLimits.AbandonedBatchSize)
            .Select(file => file.Id)
            .ToListAsync(cancellationToken);
        var pendingIds = await db.StoredFiles.AsNoTracking()
            .Where(file => file.Lifecycle == FileLifecycle.DeletionPending)
            .OrderBy(file => file.Id)
            .Take(FileLimits.AbandonedBatchSize)
            .Select(file => file.Id)
            .ToListAsync(cancellationToken);
        var expiredIds = temporaryIds.Concat(retainedIds).Concat(pendingIds).Distinct().Take(FileLimits.AbandonedBatchSize).ToList();
        expiredIds.Sort();
        return expiredIds;
    }

    private async Task<bool> DeletePendingBytesAsync(Guid fileId, CancellationToken cancellationToken) =>
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(FilesAdvisoryLocks.StoredFile(fileId), token);
            var file = await db.StoredFiles.SingleOrDefaultAsync(candidate => candidate.Id == fileId, token);
            if (file is null)
            {
                return true;
            }

            if (file.Lifecycle != FileLifecycle.DeletionPending || file.OwnerType is not null)
            {
                return true;
            }

            var result = store.TryDelete(file.StorageName);
            if (result == FileDeleteResult.Failed)
            {
                return false;
            }

            db.StoredFiles.Remove(file);
            await context.FlushAsync(ModuleNames.Files, token);
            return true;
        }, cancellationToken);

    private async Task<bool> CanSeeAsync(Caller caller, StoredFile file, CancellationToken cancellationToken)
    {
        if (file.UploadedByUserId == caller.UserId)
        {
            return true;
        }

        if (file.OwnerType is null || file.OwnerId is null)
        {
            return false;
        }

        var policy = Find(file.OwnerType);
        if (policy is null)
        {
            return false;
        }

        var answer = await policy.EvaluateAsync(caller, file.OwnerId.Value, file.Id, FileOwnerAction.Read, cancellationToken);
        return answer == FileOwnerAnswer.Allow;
    }

    private async Task<StoredFile> RequireReadableAsync(Caller caller, Guid fileId, CancellationToken cancellationToken)
    {
        var file = await db.StoredFiles.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == fileId, cancellationToken)
            ?? throw NotFound();
        if (file.Lifecycle == FileLifecycle.DeletionPending)
        {
            throw NotFound();
        }

        if (file.Lifecycle == FileLifecycle.Retained)
        {
            throw Forbidden();
        }

        if (file.Lifecycle == FileLifecycle.Temporary || file.OwnerType is null || file.OwnerId is null)
        {
            if (file.Lifecycle != FileLifecycle.Temporary || file.UploadedByUserId != caller.UserId || !CanUpload(caller))
            {
                throw Forbidden();
            }

            return file;
        }

        var policy = Find(file.OwnerType) ?? throw UnsupportedOwner();
        var answer = await policy.EvaluateAsync(caller, file.OwnerId.Value, file.Id, FileOwnerAction.Read, cancellationToken);
        if (answer == FileOwnerAnswer.Allow)
        {
            return file;
        }

        throw answer == FileOwnerAnswer.Missing ? NotFound() : Forbidden();
    }

    private IFileOwnerPolicy? Find(string ownerType) =>
        owners.FirstOrDefault(policy => string.Equals(policy.OwnerType, ownerType, StringComparison.Ordinal));

    private static string CleanOwnerType(string? ownerType)
    {
        var type = ownerType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!OwnerTypePattern().IsMatch(type))
        {
            throw RequestException.Validation("ownerType", "Choose a supported record.");
        }

        return type;
    }

    private static bool CanUpload(Caller caller) => caller.Permissions.Contains(PermissionCatalog.UploadFiles.Code);

    private static void RequireUpload(Caller caller)
    {
        if (!CanUpload(caller))
        {
            throw Forbidden();
        }
    }

    private static StoredFileResponse ToResponse(StoredFile file) => new(
        file.Id,
        file.DisplayName,
        file.MediaType,
        file.ByteSize,
        file.Width,
        file.Height,
        file.ChecksumSha256,
        file.UploadedAt,
        file.UploadedByUserId,
        file.OwnerType,
        file.OwnerId);

    private static RequestException NotFound() =>
        new(ErrorCodes.NotFound, "The image was not found.", StatusCodes.Status404NotFound);

    private static RequestException OwnerMissing() =>
        new(ErrorCodes.NotFound, "The owning record was not found.", StatusCodes.Status404NotFound);

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission for this action.", StatusCodes.Status403Forbidden);

    private static RequestException UnsupportedOwner() =>
        new(ErrorCodes.UnsupportedOwner, "This image cannot be attached to that kind of record.", StatusCodes.Status422UnprocessableEntity);

    private static RequestException Referenced() =>
        new(ErrorCodes.FileReferenced, "This image is still attached. Remove the attachment before deleting it.", StatusCodes.Status409Conflict);

    private static RequestException DeleteDeferred() =>
        new(ErrorCodes.InternalError, "The image could not be deleted. A later upload will try again.", StatusCodes.Status500InternalServerError);

    [GeneratedRegex("^[a-z][a-z0-9_]{0,39}$", RegexOptions.CultureInvariant)]
    private static partial Regex OwnerTypePattern();

    [LoggerMessage(Level = LogLevel.Information, Message = "Stored file {FileId} uploaded by {ActorId} ({ByteSize} bytes).")]
    private static partial void LogUploaded(ILogger logger, Guid fileId, Guid actorId, long byteSize);

    [LoggerMessage(Level = LogLevel.Information, Message = "Stored file {FileId} deleted by {ActorId}.")]
    private static partial void LogDeleted(ILogger logger, Guid fileId, Guid actorId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Stored file {FileId} was not kept ({ExceptionType}).")]
    private static partial void LogDiscarded(ILogger logger, Guid fileId, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Stored file {FileId} remains deletion-pending because its bytes were not removed.")]
    private static partial void LogDeleteDeferred(ILogger logger, Guid fileId);
}
