namespace Lithograph.Domain.Modules.Files;

/// <summary>
/// One uploaded image. <see cref="StorageName"/> is generated. <see cref="DisplayName"/> is never a filesystem path.
/// <see cref="OwnerType"/> and <see cref="OwnerId"/> are an opaque reference with no foreign key (architecture §3.2).
/// Attachment order is not stored here.
/// <see cref="UploadedAt"/> starts the 24-hour retention of a never-attached file.
/// <see cref="DetachedAt"/> starts that same retention after an owner releases the file.
/// </summary>
public sealed class StoredFile
{
    public Guid Id { get; set; }

    public string StorageName { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string MediaType { get; set; } = string.Empty;

    public long ByteSize { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public string ChecksumSha256 { get; set; } = string.Empty;

    public Guid UploadedByUserId { get; set; }

    public DateTimeOffset UploadedAt { get; set; }

    public string Lifecycle { get; set; } = FileLifecycle.Temporary;

    public string? OwnerType { get; set; }

    public Guid? OwnerId { get; set; }

    public DateTimeOffset? AttachedAt { get; set; }

    public DateTimeOffset? DetachedAt { get; set; }
}
