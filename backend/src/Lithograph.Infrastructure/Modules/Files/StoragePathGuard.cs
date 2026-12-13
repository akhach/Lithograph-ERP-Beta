using Lithograph.Infrastructure.Rehearsal;

namespace Lithograph.Infrastructure.Modules.Files;

// Facts are supplied, not discovered from Office settings in D1a. A missing boundary
// or an unresolved existing directory cannot be used as evidence of isolation.
internal sealed record OfficeStorageBoundaries(
    string Temporary, string Release, string Public, string Checkout, string Backup, params string[] Other);

internal sealed record DirectoryFacts(string? FinalPath, bool IsFixed, bool IsRedirected, bool? HasGitEntry);

internal static class StoragePathGuard
{
    internal const string TestFolder = "lithograph-beta-files";

    internal static bool AcceptsOffice(
        string? path, OfficeStorageBoundaries? boundaries, Func<string, DirectoryFacts?> inspect)
    {
        if (boundaries?.Other is null || !TryDirectory(path, out var full))
        {
            return false;
        }

        string[] excluded = ["wwwroot", ".git", "temp", "tmp", TestFolder];
        if (full.Split('\\').Intersect(excluded, StringComparer.OrdinalIgnoreCase).Any()
            || OverlapsFixedStore(full))
        {
            return false;
        }

        string[] roots = [boundaries.Temporary, boundaries.Release, boundaries.Public,
            boundaries.Checkout, boundaries.Backup, .. boundaries.Other];
        foreach (var root in roots)
        {
            if (!TryDirectory(root, out var protectedPath) || Overlaps(full, protectedPath)
                || Overlaps(protectedPath, RehearsalPathGuard.ProtectedInstallation)
                || !IsDirect(protectedPath, inspect, allowMissing: false))
            {
                return false;
            }
        }

        // A rehearsal or development directory may not exist on an Office host.
        // If present it must not alias the proposed artwork directory.
        string[] fixedPaths = [FileStorageLocations.DevelopmentDirectory, RehearsalPairs.Source.Directory,
            RehearsalPairs.Restore.Directory, FileStorageLocations.StoreRoot + @"\rehearsal-backup"];
        return fixedPaths.All(root => IsDirect(root, inspect, allowMissing: true))
            && IsDirect(full, inspect, allowMissing: false, rejectCheckout: true);
    }

    // The entire non-operational store includes dev, both rehearsal pairs and rehearsal-backup.
    internal static bool OverlapsFixedStore(string full) =>
        Overlaps(full, FileStorageLocations.StoreRoot) || Overlaps(full, RehearsalPathGuard.ProtectedInstallation);

    private static bool Overlaps(string left, string right) =>
        FileStorageRules.PathsEqual(left, right) || FileStorageRules.IsInside(left, right) || FileStorageRules.IsInside(right, left);

    internal static bool TryDirectory(string? path, out string full)
    {
        full = string.Empty;
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var value = path.Replace('/', '\\').TrimEnd('\\');
        if (value.Length < 4 || !char.IsAsciiLetter(value[0]) || value[1] != ':' || value[2] != '\\')
        {
            return false;
        }

        // Avoid device paths, short-name expansion, streams and Win32 normalization aliases.
        var invalid = Path.GetInvalidFileNameChars();
        foreach (var part in value[3..].Split('\\'))
        {
            if (part.Length == 0 || part.EndsWith('.') || part.EndsWith(' ') || part.Contains('~')
                || part.IndexOfAny(invalid) >= 0)
            {
                return false;
            }
        }

        full = value;
        return true;
    }

    internal static bool IsDirect(
        string path, Func<string, DirectoryFacts?> inspect, bool allowMissing, bool rejectCheckout = false)
    {
        if (!TryDirectory(path, out var full))
        {
            return false;
        }

        try
        {
            // Inspect from the drive down; never follow a redirected parent to inspect its child.
            var current = full[..3];
            foreach (var part in full[3..].Split('\\').Prepend(string.Empty))
            {
                current = Path.Combine(current, part);
                var facts = inspect(current);
                if (facts is null)
                {
                    return allowMissing && current.Length > 3;
                }

                if (!facts.IsFixed || facts.IsRedirected || (rejectCheckout && facts.HasGitEntry != false)
                    || !string.Equals(current, facts.FinalPath, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    // Only for existing non-operational workflows. Null means confirmed absent,
    // not an access failure or a directory whose final path could not be read.
    internal static DirectoryFacts? Inspect(string path)
    {
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(path);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }

        var redirected = (attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory;
        var local = new DriveInfo(path).DriveType == DriveType.Fixed;
        return new(local && !redirected ? WindowsFinalPath.FinalOfExisting(path) : null, local, redirected, HasGitEntry: null);
    }
}
