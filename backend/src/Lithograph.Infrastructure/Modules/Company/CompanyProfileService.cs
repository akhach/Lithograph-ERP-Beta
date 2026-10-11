using Lithograph.Application.Coordination;
using Lithograph.Application.Modules.Company;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Company;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Company;

public sealed class CompanyProfileService(LithographDbContext db, ICommandRunner runner) : ICompanyProfile
{
    public Task EnsureAsync(CancellationToken cancellationToken = default) =>
        runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(CompanyAdvisoryLocks.Profile, token);
            await ReadLockedAsync(context, token);
        }, cancellationToken);

    public async Task<CompanyProfileResponse> ReadAsync(CancellationToken cancellationToken = default)
    {
        var profile = await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(CompanyAdvisoryLocks.Profile, token);
            return await ReadLockedAsync(context, token);
        }, cancellationToken);
        return CompanyProfileServiceMapping.ToResponse(profile);
    }

    public async Task<CompanyProfile> ReadLockedAsync(ICommandContext context, CancellationToken cancellationToken)
    {
        var profile = await db.CompanyProfiles.SingleOrDefaultAsync(cancellationToken);
        if (profile is not null)
        {
            return profile;
        }

        profile = CompanyProfile.CreateDefault(context.UtcNow);
        db.CompanyProfiles.Add(profile);
        await context.FlushAsync(ModuleNames.Company, cancellationToken);
        return profile;
    }

    public async Task ApplyAsync(
        ICommandContext context,
        CompanyProfile profile,
        CompanySettingsFields fields,
        CancellationToken cancellationToken)
    {
        profile.Name = fields.Name;
        profile.PrimaryColor = fields.PrimaryColor;
        profile.AccentColor = fields.AccentColor;
        profile.TimeZone = fields.TimeZone;
        profile.DefaultDeadline = fields.DefaultDeadline;
        profile.LogoFileId = fields.LogoFileId;
        profile.Version += 1;
        profile.UpdatedAt = context.UtcNow;
        await context.FlushAsync(ModuleNames.Company, cancellationToken);
    }
}
