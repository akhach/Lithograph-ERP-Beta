using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Company;

namespace Lithograph.Application.Modules.Company;

public sealed record CompanyBrandingResponse(
    string Name,
    string PrimaryColor,
    string AccentColor,
    Guid? LogoFileId);

public sealed record CompanyProfileResponse(
    Guid Id,
    string Name,
    string PrimaryColor,
    string AccentColor,
    string TimeZone,
    string DefaultDeadline,
    Guid? LogoFileId,
    int Version,
    DateTimeOffset UpdatedAt);

public sealed record CompanyProfileWrite(
    string? Name,
    string? PrimaryColor,
    string? AccentColor,
    string? TimeZone,
    string? DefaultDeadline,
    Guid? LogoFileId,
    int Version);

public interface ICompanyProfile
{
    Task EnsureAsync(CancellationToken cancellationToken = default);

    Task<CompanyProfileResponse> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>The caller holds the company profile lock.</summary>
    Task<CompanyProfile> ReadLockedAsync(ICommandContext context, CancellationToken cancellationToken);

    Task ApplyAsync(
        ICommandContext context,
        CompanyProfile profile,
        CompanySettingsFields fields,
        CancellationToken cancellationToken);
}
