using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Rehearsal;
using Microsoft.Win32.SafeHandles;

namespace Lithograph.Infrastructure;

/// <summary>
/// Snapshot the public subset of a previously verified D2a release. No request path is
/// ever used for a disk lookup. Local hashes check consistency, not publisher identity.
/// </summary>
public static partial class PackagedFrontendFiles
{
    private const string Prefix = "app/wwwroot/";
    private const string ManifestName = "release-manifest.json";
    private const string InvalidPackage = "The packaged frontend is missing, unsafe or inconsistent with the release inventory.";

    public static IReadOnlyDictionary<string, ReadOnlyMemory<byte>> Load(string applicationBase, string? expectedManifest = null)
    {
        try
        {
            return LoadChecked(applicationBase, expectedManifest);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException
            or ArgumentException or NotSupportedException)
        {
            throw new InvalidOperationException(InvalidPackage);
        }
    }

    private static Dictionary<string, ReadOnlyMemory<byte>> LoadChecked(string applicationBase, string? expectedManifest)
    {
        if (!StoragePathGuard.TryDirectory(applicationBase, out var app)
            || Path.GetFileName(app) != "app"
            || !StoragePathGuard.IsDirect(Path.Combine(app, "wwwroot", "assets"), StoragePathGuard.Inspect, allowMissing: false))
        {
            throw new InvalidOperationException(InvalidPackage);
        }

        var release = Path.GetDirectoryName(app)!;
        var json = ReadFile(Path.Combine(release, ManifestName));
        var sums = Encoding.UTF8.GetString(ReadFile(Path.Combine(release, "SHA256SUMS"))).Split('\n');
        var manifest = JsonSerializer.Deserialize<Manifest>(json, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            AllowDuplicateProperties = false,
        });
        if (manifest is not { Format: 1, Product: "Lithograph ERP Beta", FrontendMode: "production", Files: not null }
            || sums.Length != manifest.Files.Length + 2 || sums[^1] != "")
        {
            throw new InvalidOperationException(InvalidPackage);
        }

        var checksums = sums[..^1].ToHashSet(StringComparer.Ordinal);
        var digest = Convert.ToHexStringLower(SHA256.HashData(json));
        if ((expectedManifest is not null && digest != expectedManifest) || !checksums.Remove($"{digest}  {ManifestName}"))
        {
            throw new InvalidOperationException(InvalidPackage);
        }

        var files = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in manifest.Files)
        {
            if (entry?.Path is not { } path || !names.Add(path) || !checksums.Remove($"{entry.Sha256}  {path}"))
            {
                throw new InvalidOperationException(InvalidPackage);
            }

            if (!path.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var relative = path[Prefix.Length..];
            if (!path.StartsWith(Prefix, StringComparison.Ordinal)
                || (relative != "index.html" && !AssetName().IsMatch(relative)))
            {
                throw new InvalidOperationException(InvalidPackage);
            }

            var bytes = ReadFile(Path.Combine(app, "wwwroot", relative));
            if (bytes.Length != entry.Bytes || entry.Sha256 != Convert.ToHexStringLower(SHA256.HashData(bytes)))
            {
                throw new InvalidOperationException(InvalidPackage);
            }

            files.Add("/" + relative, bytes);
        }

        if (!files.TryGetValue("/index.html", out var index))
        {
            throw new InvalidOperationException(InvalidPackage);
        }

        var html = new UTF8Encoding(false, true).GetString(index.Span);
        if (!ModuleScript().IsMatch(html) || InvalidMarkup().IsMatch(html)
            || References().Matches(html).Any(match => !match.Groups[1].Value.StartsWith("/assets/", StringComparison.Ordinal)
                || !files.ContainsKey(match.Groups[1].Value)))
        {
            throw new InvalidOperationException(InvalidPackage);
        }

        return files;
    }

    internal static byte[] ReadFile(string path)
    {
        using var stream = OpenSingleFile(path);
        if (stream.Length > 32 * 1024 * 1024)
        {
            throw new InvalidOperationException(InvalidPackage);
        }

        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    internal static FileStream OpenSingleFile(string path)
    {
        if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
        {
            throw new InvalidOperationException(InvalidPackage);
        }

        var stream = File.OpenRead(path);
        if (!string.Equals(WindowsFinalPath.FinalOfHandle(stream.SafeFileHandle), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)
            || !GetFileInformationByHandleEx(stream.SafeFileHandle, FileStandardInfo, out var info, Marshal.SizeOf<StandardInfo>())
            || info.NumberOfLinks != 1 || stream.Length <= 0)
        {
            stream.Dispose();
            throw new InvalidOperationException(InvalidPackage);
        }

        return stream;
    }

    // D2a's flat JS/CSS asset grammar, excluding Win32 device names.
    [GeneratedRegex(@"\Aassets/(?!(?i:con|prn|aux|nul|com[0-9]|lpt[0-9])\.)[a-zA-Z0-9_-][a-zA-Z0-9_.-]*\.(?:js|css)\z")]
    private static partial Regex AssetName();

    [GeneratedRegex("""<script\b[^>]*\btype=["']module["'][^>]*\bsrc=["']/assets/[^"']+\.js["']""")]
    private static partial Regex ModuleScript();

    [GeneratedRegex("""<(?:base|iframe|object|embed)\b|<script\b(?![^>]*\bsrc=["'])""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InvalidMarkup();

    [GeneratedRegex("""\b(?:src|href)\s*=\s*["']([^"']*)["']""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex References();

    private sealed record Manifest(int Format, string Product, string FrontendMode, Entry[] Files);
    private sealed record Entry(string Path, long Bytes, string Sha256);

    // A hard link is not a reparse point. Check the link count on the handle being read.
    private const int FileStandardInfo = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct StandardInfo
    {
        public long AllocationSize;
        public long EndOfFile;
        public uint NumberOfLinks;
        public byte DeletePending;
        public byte Directory;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int informationClass, out StandardInfo info, int size);
}
