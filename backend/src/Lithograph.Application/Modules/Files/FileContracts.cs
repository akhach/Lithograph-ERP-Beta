using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;

namespace Lithograph.Application.Modules.Files;

public sealed record StoredFileResponse(
    Guid Id,
    string FileName,
    string MediaType,
    long ByteSize,
    int Width,
    int Height,
    string ChecksumSha256,
    DateTimeOffset UploadedAt,
    Guid UploadedByUserId,
    string? OwnerType,
    Guid? OwnerId);

public sealed class StoredFileContent(Stream body, string mediaType, string fileName) : IAsyncDisposable
{
    public Stream Body { get; } = body;

    public string MediaType { get; } = mediaType;

    public string FileName { get; } = fileName;

    public ValueTask DisposeAsync() => Body.DisposeAsync();
}

public interface IStoredFileAdministration
{
    Task<StoredFileResponse> UploadAsync(Caller caller, Stream content, string? displayName, CancellationToken cancellationToken = default);

    Task<StoredFileResponse> GetAsync(Caller caller, Guid fileId, CancellationToken cancellationToken = default);

    Task<StoredFileContent> OpenContentAsync(Caller caller, Guid fileId, CancellationToken cancellationToken = default);

    Task DeleteAsync(Caller caller, Guid fileId, CancellationToken cancellationToken = default);

    Task<StoredFileResponse> AttachAsync(Caller caller, Guid fileId, string? ownerType, Guid? ownerId, CancellationToken cancellationToken = default);

    Task<StoredFileResponse> DetachAsync(Caller caller, Guid fileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Claims a bounded batch of expired temporary or retained rows, then deletes those bytes and rows.
    /// A file that is attached, or whose retention has not elapsed, is left in place. There is no scheduled job and no directory scan.
    /// </summary>
    Task RemoveAbandonedAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Replaces the company logo inside an existing command. The previous file becomes retained.
/// This does not delete bytes.
/// </summary>
public interface ICompanyLogoFiles
{
    Task ReplaceAsync(
        ICommandContext context,
        Caller caller,
        Guid companyId,
        Guid? previousFileId,
        Guid? nextFileId,
        CancellationToken cancellationToken);
}

/// <summary>
/// Attaches and retains order or project images inside the caller's command.
/// The caller already holds the stored-file locks. Bytes are not deleted.
/// </summary>
public interface IWorkImageFiles
{
    Task ApplyAsync(
        ICommandContext context,
        Caller caller,
        string ownerType,
        Guid ownerId,
        IReadOnlyList<Guid> removed,
        IReadOnlyList<Guid> added,
        CancellationToken cancellationToken);
}

public interface IStoredFileFault
{
    void BeforeMetadataSave();

    void BeforeLifecycleCommit();

    Task WaitAfterLockAsync(CancellationToken cancellationToken);
}

public sealed class NoStoredFileFault : IStoredFileFault
{
    public void BeforeMetadataSave()
    {
    }

    public void BeforeLifecycleCommit()
    {
    }

    public Task WaitAfterLockAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
