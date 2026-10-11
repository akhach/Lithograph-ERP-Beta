using System.Security.Cryptography;
using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Files;
using Microsoft.Extensions.Options;

namespace Lithograph.Infrastructure.Modules.Files;

internal enum FileDeleteResult
{
    Deleted,
    Missing,
    Failed,
}

public sealed class ImageFileStore(IOptions<FileStorageOptions> options)
{
    private readonly string root = Path.GetFullPath(options.Value.StoragePath!);

    public async Task<(string PartialName, long Size, string Checksum)> WritePartialAsync(
        Guid fileId,
        Stream input,
        CancellationToken cancellationToken)
    {
        var partialName = FileNames.PartialName(fileId);
        var path = PathFor(partialName);
        await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long total = 0;
        while (true)
        {
            var read = await input.ReadAsync(buffer, cancellationToken);
            if (read == 0)
            {
                break;
            }

            if (total > FileLimits.MaxBytes - read)
            {
                throw RequestException.Validation("file", "The image is larger than 10,485,760 bytes.");
            }

            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            hash.AppendData(buffer.AsSpan(0, read));
            total += read;
        }

        var checksum = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
        return (partialName, total, checksum);
    }

    public string Promote(Guid fileId, ImageKind kind)
    {
        var partialName = FileNames.PartialName(fileId);
        var finalName = FileNames.StorageName(fileId, kind);
        File.Move(PathFor(partialName), PathFor(finalName));
        return finalName;
    }

    public Stream OpenRead(string storageName)
    {
        var path = PathFor(storageName);
        if (IsReparsePoint(path))
        {
            throw new IOException("Refusing to follow a link in file storage.");
        }

        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);
    }

    public bool DeleteIfExists(string storageName) => TryDelete(storageName) == FileDeleteResult.Deleted;

    internal FileDeleteResult TryDelete(string storageName)
    {
        if (!FileNames.IsManagedName(storageName))
        {
            return FileDeleteResult.Failed;
        }

        var path = PathFor(storageName);
        if (IsReparsePoint(path))
        {
            return FileDeleteResult.Failed;
        }

        if (!File.Exists(path))
        {
            return FileDeleteResult.Missing;
        }

        try
        {
            File.Delete(path);
            return FileDeleteResult.Deleted;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return File.Exists(path) ? FileDeleteResult.Failed : FileDeleteResult.Missing;
        }
    }

    public string InspectPath(string storageName) => PathFor(storageName);

    private string PathFor(string storageName)
    {
        if (!FileNames.IsManagedName(storageName))
        {
            throw new InvalidOperationException("The storage name is not a generated file name.");
        }

        var path = Path.GetFullPath(Path.Combine(root, storageName));
        var prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The storage name escapes the image directory.");
        }

        return path;
    }

    private static bool IsReparsePoint(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            return false;
        }

        return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    }
}
