using Lithograph.Infrastructure.Modules.Files;

namespace Lithograph.Infrastructure.Rehearsal;

/// <summary>
/// Rejects a rehearsal directory whose final path is not that pair's own directory.
/// Junctions and other reparse points that land in a protected directory are rejected.
/// </summary>
public static class RehearsalPathGuard
{
    public const string ProtectedInstallation = @"D:\Lithograph ERP";

    public static IReadOnlyList<string> Failures(string lexicalPath, Func<string, string?> resolveFinal)
    {
        string? resolved;
        try
        {
            resolved = resolveFinal(lexicalPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ["Rehearsal file storage could not be resolved. A junction or alias was not followed."];
        }

        if (string.IsNullOrWhiteSpace(resolved))
        {
            return ["Rehearsal file storage could not be resolved. A junction or alias was not followed."];
        }

        var finalPath = Path.GetFullPath(resolved);
        if (IsProtected(finalPath, lexicalPath))
        {
            return ["Rehearsal file storage must not be a junction or alias into a protected directory."];
        }

        if (!FileStorageRules.PathsEqual(finalPath, lexicalPath))
        {
            return ["Rehearsal file storage must not be a junction or alias. The resolved directory is not the rehearsal directory."];
        }

        return [];
    }

    public static bool IsProtected(string candidate, string allowedPath)
    {
        if (FileStorageRules.PathsEqual(candidate, allowedPath))
        {
            return false;
        }

        if (FileStorageRules.PathsEqual(candidate, FileStorageLocations.StoreRoot))
        {
            return true;
        }

        if (IsSameOrInside(candidate, FileStorageLocations.DevelopmentDirectory)
            || IsSameOrInside(candidate, ProtectedInstallation))
        {
            return true;
        }

        foreach (var pair in RehearsalPairs.All)
        {
            if (FileStorageRules.PathsEqual(pair.Directory, allowedPath))
            {
                continue;
            }

            if (IsSameOrInside(candidate, pair.Directory))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSameOrInside(string candidate, string root) =>
        FileStorageRules.PathsEqual(candidate, root) || FileStorageRules.IsInside(Path.GetFullPath(root), Path.GetFullPath(candidate));
}
