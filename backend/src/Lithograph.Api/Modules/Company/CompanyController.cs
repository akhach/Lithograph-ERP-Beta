using Lithograph.Api.Authentication;
using Lithograph.Application.Coordination;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Company;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Company;

[ApiController]
[Route("api/company")]
public sealed class CompanyController(
    ICompanyProfile profiles,
    SaveCompanySettingsWorkflow saving,
    ICallerAccess callers) : ControllerBase
{
    [PilotOperation]
    [HttpGet("branding")]
    public async Task<CompanyBrandingResponse> Branding(CancellationToken cancellationToken)
    {
        var profile = await profiles.ReadAsync(cancellationToken);
        return CompanyProfileServiceMapping.ToBranding(profile);
    }

    [HttpGet("profile")]
    [Authorize(Policy = PermissionCatalog.ViewCompanySettingsCode)]
    public async Task<CompanyProfileResponse> Get(CancellationToken cancellationToken) =>
        await profiles.ReadAsync(cancellationToken);

    [HttpPut("profile")]
    [Authorize(Policy = PermissionCatalog.EditCompanySettingsCode)]
    public async Task<CompanyProfileResponse> Save([FromBody] CompanyProfileBody request, CancellationToken cancellationToken) =>
        await saving.SaveAsync(await RequireCallerAsync(cancellationToken), request.ToWrite(), cancellationToken);

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class CompanyProfileBody
    {
        public string? Name { get; set; }

        public string? PrimaryColor { get; set; }

        public string? AccentColor { get; set; }

        public string? TimeZone { get; set; }

        public string? DefaultDeadline { get; set; }

        public Guid? LogoFileId { get; set; }

        public int Version { get; set; }

        public CompanyProfileWrite ToWrite() =>
            new(Name, PrimaryColor, AccentColor, TimeZone, DefaultDeadline, LogoFileId, Version);
    }
}
