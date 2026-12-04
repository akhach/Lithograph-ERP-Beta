namespace Lithograph.Domain.Modules;

/// <summary>Module name derived from an entity's namespace, which is the write-scope key.</summary>
public static class ModuleIdentity
{
    public const string Prefix = "Lithograph.Domain.Modules.";

    public static string? Of(Type type)
    {
        var ns = type.Namespace;
        if (ns is null || !ns.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var rest = ns[Prefix.Length..];
        var dot = rest.IndexOf('.', StringComparison.Ordinal);
        var name = dot < 0 ? rest : rest[..dot];
        return name.Length == 0 ? null : name;
    }
}

public static class ModuleNames
{
    public const string Access = "Access";

    public const string Company = "Company";

    public const string People = "People";

    public const string Files = "Files";

    public const string Partners = "Partners";

    public const string Catalog = "Catalog";

    public const string Work = "Work";

    public const string Finance = "Finance";

    public const string Purchasing = "Purchasing";

    public const string Calculation = "Calculation";

    public const string Reporting = "Reporting";

    public const string Platform = "Platform";
}
