using Lithograph.Domain.Modules.Work;

namespace Lithograph.Infrastructure.Modules.Work;

/// <summary>
/// Technical work limits. <see cref="MaxImages"/> is independent of the folder-link cap.
/// </summary>
public sealed class WorkLimitOptions
{
    public const string SectionName = "Work";

    public int MaxImages { get; set; } = ImageRules.DefaultMaxCount;
}
