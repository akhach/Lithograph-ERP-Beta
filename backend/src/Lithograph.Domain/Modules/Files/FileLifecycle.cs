namespace Lithograph.Domain.Modules.Files;

/// <summary>
/// Stored-file states. Never-attached files use <see cref="Temporary"/> and expire from <c>UploadedAt</c>.
/// An owner release uses <see cref="Retained"/> and expires from <c>DetachedAt</c>.
/// <see cref="DeletionPending"/> is claimed by cleanup and is not a live attachment.
/// </summary>
public static class FileLifecycle
{
    public const string Temporary = "temporary";

    public const string Attached = "attached";

    public const string Retained = "retained";

    public const string DeletionPending = "deletion_pending";

    public static bool IsReadyForDeletion(StoredFile? file, DateTimeOffset cutoff)
    {
        if (file is null || file.OwnerType is not null || file.Lifecycle == Attached)
        {
            return false;
        }

        return file.Lifecycle switch
        {
            Temporary => file.UploadedAt < cutoff,
            Retained => file.DetachedAt is DateTimeOffset detached && detached < cutoff,
            DeletionPending => true,
            _ => false,
        };
    }
}
