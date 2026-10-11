namespace Lithograph.Domain.Modules.Company;

/// <summary>
/// The one operating company for this installation (A-TEN-02).
/// <see cref="LogoFileId"/> is a file id. The foreign key is configured centrally, with no navigation.
/// </summary>
public sealed class CompanyProfile
{
    public Guid Id { get; set; }

    public bool Singleton { get; set; }

    public string Name { get; set; } = string.Empty;

    public string PrimaryColor { get; set; } = string.Empty;

    public string AccentColor { get; set; } = string.Empty;

    public string TimeZone { get; set; } = string.Empty;

    public TimeOnly DefaultDeadline { get; set; }

    public Guid? LogoFileId { get; set; }

    public int Version { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static CompanyProfile CreateDefault(DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        Singleton = true,
        Name = CompanyRules.DefaultName,
        PrimaryColor = CompanyRules.DefaultPrimary,
        AccentColor = CompanyRules.DefaultAccent,
        TimeZone = CompanyRules.DefaultTimeZone,
        DefaultDeadline = CompanyRules.DefaultDeadline,
        LogoFileId = null,
        Version = 1,
        UpdatedAt = now,
    };
}
