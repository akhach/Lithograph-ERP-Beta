namespace Lithograph.UnitTests.Architecture;

public sealed class MovementWriteBoundaryTests
{
    [Fact]
    public void AccountMovements_AreConstructedOnlyByTheMovementWriter()
    {
        var matches = Directory.EnumerateFiles(SourceProject.SourceDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.EndsWith(".Designer.cs", StringComparison.Ordinal))
            .SelectMany(path => Markers(path, File.ReadAllText(path)))
            .ToArray();

        Assert.NotEmpty(matches);
        Assert.All(matches, match => Assert.EndsWith(
            $"Modules{Path.DirectorySeparatorChar}Finance{Path.DirectorySeparatorChar}AccountMovementWriter.cs",
            match,
            StringComparison.Ordinal));
    }

    private static IEnumerable<string> Markers(string path, string source)
    {
        if (source.Contains("new AccountMovement", StringComparison.Ordinal) || source.Contains(".Movements.Add", StringComparison.Ordinal))
        {
            yield return path;
        }
    }
}
