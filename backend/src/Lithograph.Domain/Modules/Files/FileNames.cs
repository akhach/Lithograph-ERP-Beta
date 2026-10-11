using System.Text;
using System.Text.RegularExpressions;

namespace Lithograph.Domain.Modules.Files;

/// <summary>Display names are stored text. Storage names are generated and are the only filesystem names.</summary>
public static partial class FileNames
{
    public static string StorageName(Guid id, ImageKind kind) => $"{id:N}.{ImageKinds.Extension(kind)}";

    public static string PartialName(Guid id) => $"{id:N}.partial";

    public static bool IsFinalName(string? name) => name is not null && FinalNamePattern().IsMatch(name);

    public static bool IsPartialName(string? name) => name is not null && PartialNamePattern().IsMatch(name);

    public static bool IsManagedName(string? name) => IsFinalName(name) || IsPartialName(name);

    public static string DisplayName(string? supplied)
    {
        var name = supplied ?? string.Empty;
        name = name.Replace('\\', '/');
        var slash = name.LastIndexOf('/');
        if (slash >= 0)
        {
            name = name[(slash + 1)..];
        }

        var builder = new StringBuilder(name.Length);
        foreach (var character in name)
        {
            if (!char.IsControl(character))
            {
                builder.Append(character);
            }
        }

        name = builder.ToString().Trim();
        if (name is "" or "." or "..")
        {
            return "image";
        }

        return name.Length <= FileLimits.MaxDisplayNameLength
            ? name
            : name[..FileLimits.MaxDisplayNameLength];
    }

    [GeneratedRegex("^[0-9a-f]{32}\\.(jpg|png|webp)$", RegexOptions.CultureInvariant)]
    private static partial Regex FinalNamePattern();

    [GeneratedRegex("^[0-9a-f]{32}\\.partial$", RegexOptions.CultureInvariant)]
    private static partial Regex PartialNamePattern();
}
