using System.Text.RegularExpressions;
using Lithograph.UnitTests.Architecture;

namespace Lithograph.UnitTests.Calculation;

public sealed class CalculationSourceTests
{
    private static readonly Regex Forbidden = new(
        @"\bdouble\b|\bfloat\b|Math\.",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    [Fact]
    public void EngineSources_DoNotUseBinaryFloatingPointOrMath()
    {
        var directory = Path.Combine(
            SourceProject.SourceDirectory,
            "Lithograph.Application",
            "Modules",
            "Calculation",
            "Engine");
        var files = Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories).ToArray();
        Assert.NotEmpty(files);

        var matches = new List<string>();
        foreach (var file in files)
        {
            var lines = File.ReadAllLines(file);
            for (var index = 0; index < lines.Length; index++)
            {
                if (Forbidden.IsMatch(lines[index]))
                {
                    matches.Add($"{Path.GetFileName(file)}:{index + 1}");
                }
            }
        }

        Assert.Empty(matches);
    }
}
