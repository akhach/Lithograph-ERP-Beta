using Lithograph.Infrastructure.Rehearsal;

namespace Lithograph.Infrastructure.Modules.Files;

// Only an authoritative inventory can say a resource has no applicable location.
// A known path is always reserved lexically, even on a disconnected volume.
internal readonly record struct OptionalBoundary(string? Path, bool NotApplicable = false);

internal sealed record OfficeStorageBoundaries(
    string Temporary, string Release, string Public, OptionalBoundary Checkout, OptionalBoundary Backup, params string[] Other);

// Null is unknown, never evidence of absence. Office facts are supplied, not discovered in D1a.
internal abstract record DirectoryFacts
{
    internal sealed record Existing(string? FinalPath, bool IsFixed, bool IsRedirected, bool? HasGitEntry) : DirectoryFacts;
    internal sealed record ConfirmedAbsent : DirectoryFacts;
}

internal static class StoragePathGuard
{
    internal const string TestFolder = "lithograph-beta-files";
    internal const string OfficeFolder = "LithographOffice";
    internal const string RecoveryFolder = "LithographRecovery";

    internal static bool ReservedForOffice(string path) =>
        TryDirectory(path, out var full) && (Overlaps(full, full[..3] + OfficeFolder)
            || Overlaps(full, full[..3] + RecoveryFolder));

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

        bool IsSeparate(string? root) =>
            TryDirectory(root, out var protectedPath)
            && !Overlaps(full, protectedPath)
            && !Overlaps(protectedPath, RehearsalPathGuard.ProtectedInstallation)
            && IsDirect(protectedPath, inspect, allowMissing: true);

        bool IsSafeOptionalBoundary(OptionalBoundary boundary) =>
            boundary.NotApplicable ? boundary.Path is null : IsSeparate(boundary.Path);

        if (!IsSafeOptionalBoundary(boundaries.Checkout) || !IsSafeOptionalBoundary(boundaries.Backup))
        {
            return false;
        }

        string[] roots = [boundaries.Temporary, boundaries.Release, boundaries.Public, .. boundaries.Other,
            FileStorageLocations.DevelopmentDirectory, RehearsalPairs.Source.Directory,
            RehearsalPairs.Restore.Directory, FileStorageLocations.StoreRoot + @"\rehearsal-backup"];
        return roots.All(IsSeparate)
            && IsDirect(full, inspect, allowMissing: false, rejectCheckout: true);
    }

    // The entire non-operational store includes dev, both rehearsal pairs and rehearsal-backup.
    internal static bool OverlapsFixedStore(string full) =>
        Overlaps(full, FileStorageLocations.StoreRoot) || Overlaps(full, RehearsalPathGuard.ProtectedInstallation);

    internal static bool Overlaps(string left, string right) =>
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
                if (facts is DirectoryFacts.ConfirmedAbsent)
                {
                    return allowMissing;
                }

                if (facts is not DirectoryFacts.Existing existing || !existing.IsFixed || existing.IsRedirected
                    || (rejectCheckout && existing.HasGitEntry != false)
                    || !string.Equals(current, existing.FinalPath, StringComparison.OrdinalIgnoreCase))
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

    // Non-operational preparation may create a missing child, never assume a missing drive.
    internal static DirectoryFacts? Inspect(string path)
    {
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(path);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return path.Length > 3 ? new DirectoryFacts.ConfirmedAbsent() : null;
        }

        var redirected = (attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory;
        var local = new DriveInfo(path).DriveType == DriveType.Fixed;
        return new DirectoryFacts.Existing(local && !redirected ? WindowsFinalPath.FinalOfExisting(path) : null,
            local, redirected, HasGitEntry: null);
    }
}
