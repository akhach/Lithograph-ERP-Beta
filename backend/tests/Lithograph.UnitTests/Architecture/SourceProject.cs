using System.Xml.Linq;

namespace Lithograph.UnitTests.Architecture;

/// <summary>Declared references read from a source project's <c>.csproj</c> file.</summary>
internal sealed record SourceProject(
    string Name,
    string Sdk,
    IReadOnlySet<string> ProjectReferences,
    IReadOnlySet<string> PackageReferences,
    IReadOnlySet<string> FrameworkReferences)
{
    public static string SourceDirectory { get; } = Path.Combine(FindBackendRoot(), "src");

    public static SourceProject Load(string name)
    {
        var document = XDocument.Load(Path.Combine(SourceDirectory, name, name + ".csproj"));

        return new SourceProject(
            name,
            document.Root?.Attribute("Sdk")?.Value ?? string.Empty,
            Includes(document, "ProjectReference", Path.GetFileNameWithoutExtension),
            Includes(document, "PackageReference", include => include),
            Includes(document, "FrameworkReference", include => include));
    }

    private static HashSet<string> Includes(XDocument document, string element, Func<string, string> map) =>
        document.Descendants(element)
            .Select(node => node.Attribute("Include")?.Value)
            .OfType<string>()
            .Select(include => map(include.Replace('\\', Path.DirectorySeparatorChar)))
            .ToHashSet(StringComparer.Ordinal);

    private static string FindBackendRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Lithograph.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Could not locate backend/Lithograph.slnx above the test output directory.");
    }
}
