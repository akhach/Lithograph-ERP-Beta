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
        if (environmentName == OfficeEnvironment.Name)
        {
            return [OfficeEnvironment.Unavailable];
        }

        if (string.IsNullOrWhiteSpace(storagePath))
        {
            return ["Files:StoragePath is not configured. Set the installation image directory, outside the repository and the web root."];
        }

        string full;
        try
        {
            if (!Path.IsPathFullyQualified(storagePath))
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
            if (StoragePathGuard.OverlapsFixedStore(full) || StoragePathGuard.ReservedForOffice(full))
            {
                return ["Testing file storage must not use the development image directory."];
            }

            var temp = Path.GetFullPath(Path.GetTempPath());
            return !PathsEqual(temp, full) && IsInside(temp, full)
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
        catch (Exception exception) when (exception is ArgumentException or FormatException or InvalidCastException or OverflowException)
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

    public static string NewTestPath() =>
        Path.Combine(Path.GetTempPath(), StoragePathGuard.TestFolder, Guid.NewGuid().ToString("N"));

    public static bool CanErase(string storagePath) =>
        CanErase(storagePath, Path.GetTempPath(), StoragePathGuard.Inspect);

    internal static bool CanErase(string storagePath, string temp, Func<string, DirectoryFacts?> inspect)
    {
        if (!StoragePathGuard.TryDirectory(storagePath, out var full)
            || !StoragePathGuard.TryDirectory(temp, out var temporary)
            || StoragePathGuard.OverlapsFixedStore(full) || StoragePathGuard.ReservedForOffice(full) || HasWebRootSegment(full))
        {
            return false;
        }

        var leaf = Path.GetFileName(full);
        return leaf.Length == 32 && Guid.TryParseExact(leaf, "N", out _)
            && PathsEqual(Path.GetDirectoryName(full)!, Path.Combine(temporary, StoragePathGuard.TestFolder))
            && StoragePathGuard.IsDirect(full, inspect, allowMissing: false);
    }

    internal static string? TryPrepare(string storagePath)
    {
        const string failure = "File storage is unavailable or not writable at the configured path.";
        try
        {
            if (StoragePathGuard.ReservedForOffice(storagePath)
                || !StoragePathGuard.IsDirect(storagePath, StoragePathGuard.Inspect, allowMissing: true))
            {
                return failure;
            }

            Directory.CreateDirectory(storagePath);
            if (!StoragePathGuard.IsDirect(storagePath, StoragePathGuard.Inspect, allowMissing: false))
            {
                return failure;
            }

            var probe = Path.Combine(storagePath, "write-probe");
            using var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            stream.WriteByte(1);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return failure;
        }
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
}

public sealed class FileStorageOptionsValidator(IHostEnvironment environment, IConfiguration configuration) : IValidateOptions<FileStorageOptions>
{
    public ValidateOptionsResult Validate(string? name, FileStorageOptions options)
    {
        var connection = configuration[DatabaseOptions.ConnectionStringKey];
        var databaseFailures = DatabaseOptionsValidator.GetFailures(environment.EnvironmentName, connection);
        if (databaseFailures.Count != 0)
        {
            return ValidateOptionsResult.Fail(databaseFailures);
        }

        var failures = FileStorageRules.GetFailures(environment.EnvironmentName, options.StoragePath, connection);
        if (failures.Count > 0)
        {
            return ValidateOptionsResult.Fail(failures);
        }

        var probe = FileStorageRules.TryPrepare(options.StoragePath!);
        return probe is null ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(probe);
    }
}
