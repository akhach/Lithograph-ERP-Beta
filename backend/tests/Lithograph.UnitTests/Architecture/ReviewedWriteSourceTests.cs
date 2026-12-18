namespace Lithograph.UnitTests.Architecture;

public sealed class ReviewedWriteSourceTests
{
    private static readonly string[] Tokens =
    [
        ".BeginTransactionAsync",
        ".BeginTransaction",
        ".CommitAsync(",
        ".Commit(",
        ".RollbackAsync(",
        ".Rollback(",
        ".ExecuteUpdateAsync",
        ".ExecuteUpdate",
        ".ExecuteDeleteAsync",
        ".ExecuteDelete",
        ".ExecuteSqlInterpolatedAsync",
        ".ExecuteSqlInterpolated",
        ".ExecuteSqlRawAsync",
        ".ExecuteSqlRaw",
        ".ExecuteSqlAsync",
        ".ExecuteSql",
        ".ExecuteScalarAsync",
        ".ExecuteNonQueryAsync",
    ];

    private static readonly (string FileSuffix, string Method, string Token)[] Allowed =
    [
        ("Platform/CommandRunner.cs", "ReadSnapshotAsync", ".BeginTransactionAsync"),
        ("Platform/CommandRunner.cs", "ReadSnapshotAsync", ".CommitAsync("),
        ("Platform/CommandRunner.cs", "RunAsync", ".BeginTransactionAsync"),
        ("Platform/CommandRunner.cs", "RunAsync", ".CommitAsync("),
        ("Platform/CommandRunner.cs", "RollbackAsync", ".RollbackAsync("),
        ("Platform/CommandRunner.cs", "RunAsync", ".ExecuteSqlAsync"),
        ("Platform/CommandRunner.cs", "RunIdempotentAsync", ".BeginTransactionAsync"),
        ("Platform/CommandRunner.cs", "RunIdempotentAsync", ".CommitAsync("),
        ("Platform/CommandRunner.cs", "RunIdempotentAsync", ".ExecuteSqlAsync"),
        ("Platform/CommandRunner.cs", "ClaimIdempotencyAsync", ".ExecuteScalarAsync"),
        ("Health/DatabaseReadinessCheck.cs", "CheckHealthAsync", ".ExecuteScalarAsync"),
        ("Installation/OfficeDatabase.cs", "RequireVacantAsync", ".ExecuteScalarAsync"),
        ("Installation/OfficeDatabase.cs", "RequireFreshAsync", ".ExecuteScalarAsync"),
        ("Installation/OfficeDatabase.cs", "IdentityAsync", ".ExecuteScalarAsync"),
        ("Installation/OfficeDatabase.cs", "CompatibleAsync", ".ExecuteScalarAsync"),
        ("Installation/OfficeDatabase.cs", "ProvisionAsync", ".ExecuteNonQueryAsync"),
        ("Installation/OfficeDatabase.cs", "ApplyForwardAsync", ".ExecuteNonQueryAsync"),
        ("Platform/CommandRunner.cs", "CompleteIdempotencyAsync", ".ExecuteNonQueryAsync"),
        ("Platform/CommandRunner.cs", "DeleteExpiredIdempotencyAsync", ".BeginTransactionAsync"),
        ("Platform/CommandRunner.cs", "DeleteExpiredIdempotencyAsync", ".CommitAsync("),
        ("Platform/CommandRunner.cs", "DeleteExpiredIdempotencyAsync", ".ExecuteNonQueryAsync"),
        ("Platform/LockHelper.cs", "AcquireAsync", ".ExecuteSqlInterpolatedAsync"),
        ("Platform/LockHelper.cs", "AdmitFinanceAsync", ".ExecuteSqlInterpolatedAsync"),
        ("Modules/Access/SessionActivity.cs", "TouchAsync", ".ExecuteUpdateAsync"),
    ];

    [Fact]
    public void BulkWritesAndTransactionOwnership_AppearOnlyInAllowListedMethods()
    {
        var matches = SourceFiles()
            .SelectMany(file => Find(file.Path, File.ReadAllText(file.Path)))
            .ToArray();

        var unexpected = matches
            .Where(match => !Allowed.Any(allowed =>
                match.Path.EndsWith(allowed.FileSuffix.Replace('/', Path.DirectorySeparatorChar), StringComparison.Ordinal)
                && match.Method == allowed.Method
                && match.Token == allowed.Token))
            .Select(match => $"{match.Path}:{match.Line} {match.Method} {match.Token}")
            .ToArray();

        Assert.Empty(unexpected);
        Assert.Contains(matches, match => match.Token == ".BeginTransactionAsync");
        Assert.Contains(matches, match => match.Token == ".ExecuteSqlAsync");
        Assert.Contains(matches, match => match.Token == ".ExecuteSqlInterpolatedAsync");
        Assert.Contains(matches, match => match.Token == ".ExecuteUpdateAsync");
    }

    private static IEnumerable<(string Path, string Relative)> SourceFiles()
    {
        foreach (var path in Directory.EnumerateFiles(SourceProject.SourceDirectory, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(SourceProject.SourceDirectory, path);
            if (relative.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || relative.EndsWith(".Designer.cs", StringComparison.Ordinal)
                || relative.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || relative.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            {
                continue;
            }

            yield return (path, relative);
        }
    }

    internal static IReadOnlyList<SourceMatch> Find(string path, string source)
    {
        var stripped = Strip(source);
        var matches = new List<SourceMatch>();
        var methods = new Stack<string>();
        methods.Push("<file>");
        for (var index = 0; index < stripped.Length; index++)
        {
            if (stripped[index] == '{')
            {
                var name = MethodNameBefore(stripped, index);
                methods.Push(name is null || IsBlockKeyword(name) ? methods.Peek() : name);
                continue;
            }

            if (stripped[index] == '}')
            {
                if (methods.Count > 1)
                {
                    methods.Pop();
                }

                continue;
            }

            foreach (var token in Tokens)
            {
                if (!StartsWith(stripped, index, token))
                {
                    continue;
                }

                if (Tokens.Any(longer => longer.Length > token.Length && StartsWith(stripped, index, longer)))
                {
                    continue;
                }

                matches.Add(new SourceMatch(path, methods.Peek(), token, LineNumber(stripped, index)));
                break;
            }
        }

        return matches;
    }

    private static bool StartsWith(string source, int index, string token) =>
        index + token.Length <= source.Length
        && string.CompareOrdinal(source, index, token, 0, token.Length) == 0;

    private static int LineNumber(string source, int index) =>
        source.Take(index).Count(character => character == '\n') + 1;

    private static bool IsBlockKeyword(string name) =>
        name is "if" or "for" or "foreach" or "while" or "switch" or "catch" or "using" or "lock";

    private static string? MethodNameBefore(string source, int braceIndex)
    {
        var index = braceIndex - 1;
        while (index >= 0 && char.IsWhiteSpace(source[index]))
        {
            index--;
        }

        if (index < 0 || source[index] != ')')
        {
            return null;
        }

        var depth = 1;
        index--;
        while (index >= 0 && depth > 0)
        {
            if (source[index] == ')')
            {
                depth++;
            }
            else if (source[index] == '(')
            {
                depth--;
            }

            index--;
        }

        while (index >= 0 && char.IsWhiteSpace(source[index]))
        {
            index--;
        }

        if (index >= 0 && source[index] == '>')
        {
            var angles = 1;
            index--;
            while (index >= 0 && angles > 0)
            {
                if (source[index] == '>')
                {
                    angles++;
                }
                else if (source[index] == '<')
                {
                    angles--;
                }

                index--;
            }

            while (index >= 0 && char.IsWhiteSpace(source[index]))
            {
                index--;
            }
        }

        var end = index;
        while (index >= 0 && (char.IsLetterOrDigit(source[index]) || source[index] == '_'))
        {
            index--;
        }

        return end < 0 || index == end ? null : source[(index + 1)..(end + 1)];
    }

    private static string Strip(string source)
    {
        var buffer = source.ToCharArray();
        var index = 0;
        while (index < buffer.Length)
        {
            if (buffer[index] == '/' && index + 1 < buffer.Length && buffer[index + 1] == '/')
            {
                while (index < buffer.Length && buffer[index] != '\n')
                {
                    buffer[index++] = ' ';
                }

                continue;
            }

            if (buffer[index] == '/' && index + 1 < buffer.Length && buffer[index + 1] == '*')
            {
                buffer[index++] = ' ';
                buffer[index++] = ' ';
                while (index + 1 < buffer.Length && !(buffer[index] == '*' && buffer[index + 1] == '/'))
                {
                    if (buffer[index] != '\n')
                    {
                        buffer[index] = ' ';
                    }

                    index++;
                }

                if (index < buffer.Length)
                {
                    buffer[index++] = ' ';
                }

                if (index < buffer.Length)
                {
                    buffer[index++] = ' ';
                }

                continue;
            }

            if (buffer[index] == '"')
            {
                index++;
                while (index < buffer.Length && buffer[index] != '"')
                {
                    if (buffer[index] == '\\')
                    {
                        buffer[index++] = ' ';
                    }

                    if (index < buffer.Length && buffer[index] != '\n')
                    {
                        buffer[index] = ' ';
                    }

                    index++;
                }

                if (index < buffer.Length)
                {
                    index++;
                }

                continue;
            }

            index++;
        }

        return new string(buffer);
    }

    internal sealed record SourceMatch(string Path, string Method, string Token, int Line);
}
