namespace Lithograph.Infrastructure.Modules.Access;

public sealed class AccessStartupOptions
{
    public const string SectionName = "Access";

    public bool SynchronizeOnStartup { get; set; } = true;
}
