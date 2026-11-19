using Lithograph.Infrastructure.Persistence;
using Lithograph.Infrastructure.Rehearsal;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Lithograph.Infrastructure.Modules.Files;

public sealed class FileStorageOptions
{
    public const string SectionName = "Files";

    public string? StoragePath { get; set; }
}

/// <summary>The beta development image directory. It is outside the repository and the web root. Tests must not use it.</summary>
public static class FileStorageLocations
{
    public const string StoreRoot = @"D:\LithographBetaFiles";

    public const string DevelopmentDirectory = @"D:\LithographBetaFiles\dev";
}

public static class FileStorageRules
{
    public static IReadOnlyList<string> GetFailures(string environmentName, string? storagePath, string? connectionString = null)
    {
        if (string.IsNullOrWhiteSpace(storagePath))
        {
            return ["Files:StoragePath is not configured. Set the installation image directory, outside the repository and the web root."];
        }

        string full;
        try
        {
            if (!Path.IsPathRooted(storagePath))
            {
                return ["Files:StoragePath must be an absolute path outside the repository and the web root."];
            }

            full = Path.GetFullPath(storagePath);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return ["Files:StoragePath is not a valid path."];
        }

        if (HasWebRootSegment(full))
        {
            return ["Files:StoragePath must be outside the public web root."];
        }

        if (IsDevelopment(environmentName))
        {
            return PathsEqual(full, FileStorageLocations.DevelopmentDirectory)
                ? []
                : [$"In Development, Files:StoragePath must be '{FileStorageLocations.DevelopmentDirectory}'."];
        }

        if (IsTesting(environmentName))
        {
            if (IsDevelopmentStore(full))
            {
                return ["Testing file storage must not use the development image directory."];
            }

            var temp = Path.GetFullPath(Path.GetTempPath());
            return IsInside(temp, full)
                ? []
                : ["Testing file storage must be under the system temporary directory, outside the development image directory."];
        }

        if (RehearsalPairs.IsNamedEnvironment(environmentName))
        {
            return RehearsalFailures(full, connectionString);
        }

        return ["File storage is configured only for the Development, Testing, and Rehearsal environments."];
    }

    private static IReadOnlyList<string> RehearsalFailures(string full, string? connectionString)
    {
        var pair = RehearsalPairs.All.FirstOrDefault(candidate => PathsEqual(full, candidate.Directory));
        if (pair is null)
        {
            return [$"In the {RehearsalPairs.EnvironmentName} environment Files:StoragePath must be '{RehearsalPairs.Source.Directory}' or '{RehearsalPairs.Restore.Directory}'."];
        }

        if (!TryReadDatabase(connectionString, out var database, out var connectionFailure))
        {
            return [connectionFailure!];
        }

        if (!string.Equals(database, pair.Database, StringComparison.Ordinal))
        {
            return ["The rehearsal database and file directory are a crossed pair. Source and restore cannot be mixed."];
        }

        var resolved = RehearsalPathGuard.Failures(full, WindowsFinalPath.Resolve);
        if (resolved.Count > 0)
        {
            return resolved;
        }

        return [];
    }

    private static bool TryReadDatabase(string? connectionString, out string? database, out string? failure)
    {
        database = null;
        failure = null;
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            failure = "Rehearsal file storage must be paired with its rehearsal database.";
            return false;
        }

        try
        {
            database = new NpgsqlConnectionStringBuilder(connectionString).Database;
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or InvalidCastException)
        {
            failure = $"'{DatabaseOptions.ConnectionStringKey}' is not a valid PostgreSQL connection string.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(database))
        {
            failure = "Rehearsal file storage must be paired with its rehearsal database.";
            return false;
        }

        return true;
    }

    public static bool CanErase(string storagePath)
    {
        string full;
        try
        {
            if (!Path.IsPathRooted(storagePath))
            {
                return false;
            }

            full = Path.GetFullPath(storagePath);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        if (IsDevelopmentStore(full) || HasWebRootSegment(full) || IsRehearsalStore(full))
        {
            return false;
        }

        if (IsReparsePoint(full))
        {
            return false;
        }

        return IsInside(Path.GetFullPath(Path.GetTempPath()), full);
    }

    public static string? TryPrepare(string storagePath)
    {
        try
        {
            Directory.CreateDirectory(storagePath);
            if (IsReparsePoint(storagePath))
            {
                return $"File storage is unavailable or not writable at '{storagePath}'.";
            }

            var probe = Path.Combine(storagePath, "write-probe");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return $"File storage is unavailable or not writable at '{storagePath}'.";
        }
    }

    public static bool IsRehearsalStore(string fullPath)
    {
        foreach (var pair in RehearsalPairs.All)
        {
            var root = Path.GetFullPath(pair.Directory);
            if (PathsEqual(fullPath, root) || IsInside(root, fullPath))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsDevelopmentStore(string fullPath)
    {
        var root = Path.GetFullPath(FileStorageLocations.StoreRoot);
        return PathsEqual(fullPath, root) || IsInside(root, fullPath);
    }

    public static bool IsInside(string root, string candidate)
    {
        var prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    public static bool PathsEqual(string left, string right) =>
        string.Equals(
            Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);

    private static bool IsDevelopment(string environmentName) =>
        string.Equals(environmentName, Environments.Development, StringComparison.OrdinalIgnoreCase);

    private static bool IsTesting(string environmentName) =>
        string.Equals(environmentName, "Testing", StringComparison.OrdinalIgnoreCase);

    private static bool HasWebRootSegment(string fullPath) =>
        fullPath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(segment => segment.Equals("wwwroot", StringComparison.OrdinalIgnoreCase));

    private static bool IsReparsePoint(string path)
    {
        if (!Directory.Exists(path) && !File.Exists(path))
        {
            return false;
        }

        return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    }
}

public sealed class FileStorageOptionsValidator(IHostEnvironment environment, IConfiguration configuration) : IValidateOptions<FileStorageOptions>
{
    public ValidateOptionsResult Validate(string? name, FileStorageOptions options)
    {
        var failures = FileStorageRules.GetFailures(
            environment.EnvironmentName,
            options.StoragePath,
            configuration[DatabaseOptions.ConnectionStringKey]).ToList();
        if (failures.Count > 0)
        {
            return ValidateOptionsResult.Fail(failures);
        }

        var probe = FileStorageRules.TryPrepare(options.StoragePath!);
        if (probe is not null)
        {
            failures.Add(probe);
            return ValidateOptionsResult.Fail(failures);
        }

        return ValidateOptionsResult.Success;
    }
}
