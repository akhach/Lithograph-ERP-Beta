using System.Reflection;

namespace Lithograph.UnitTests.Architecture;

public sealed class ProjectDependencyTests
{
    private static readonly Dictionary<string, string[]> AllowedProjectReferences = new(StringComparer.Ordinal)
    {
        ["Lithograph.Domain"] = [],
        ["Lithograph.Application"] = ["Lithograph.Domain"],
        ["Lithograph.Infrastructure"] = ["Lithograph.Application", "Lithograph.Domain"],
        ["Lithograph.Api"] = ["Lithograph.Application", "Lithograph.Infrastructure", "Lithograph.Domain"],
    };

    private static readonly string[] ForbiddenInCoreLayers =
    [
        "Microsoft.AspNetCore",
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
        "Lithograph.Infrastructure",
        "Lithograph.Api",
    ];

    public static TheoryData<string> SourceProjects => new(AllowedProjectReferences.Keys);

    public static TheoryData<string> CoreLayers => new("Lithograph.Domain", "Lithograph.Application");

    [Fact]
    public void EverySourceProject_HasDependencyRules()
    {
        var onDisk = Directory.GetDirectories(SourceProject.SourceDirectory)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Order(StringComparer.Ordinal);

        Assert.Equal(AllowedProjectReferences.Keys.Order(StringComparer.Ordinal), onDisk);
    }

    [Theory]
    [MemberData(nameof(SourceProjects))]
    public void ProjectReferences_PointOnlyInward(string project)
    {
        var declared = SourceProject.Load(project).ProjectReferences;

        Assert.Empty(declared.Except(AllowedProjectReferences[project], StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(CoreLayers))]
    public void CoreLayers_DeclareNoWebOrDatabaseDependencies(string project)
    {
        var source = SourceProject.Load(project);

        Assert.Equal("Microsoft.NET.Sdk", source.Sdk);
        Assert.Empty(source.FrameworkReferences);
        Assert.DoesNotContain(source.PackageReferences, IsForbiddenInCoreLayers);
    }

    [Theory]
    [MemberData(nameof(CoreLayers))]
    public void CoreLayers_CompiledAssemblies_ReferenceNoWebOrDatabaseAssemblies(string assemblyName)
    {
        var referenced = Assembly.Load(assemblyName).GetReferencedAssemblies().Select(reference => reference.Name ?? string.Empty);

        Assert.DoesNotContain(referenced, IsForbiddenInCoreLayers);
    }

    [Fact]
    public void Infrastructure_CompiledAssembly_DoesNotReferenceApi()
    {
        var referenced = Assembly.Load("Lithograph.Infrastructure").GetReferencedAssemblies().Select(reference => reference.Name);

        Assert.DoesNotContain("Lithograph.Api", referenced);
    }

    private static bool IsForbiddenInCoreLayers(string name) =>
        ForbiddenInCoreLayers.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal));
}
