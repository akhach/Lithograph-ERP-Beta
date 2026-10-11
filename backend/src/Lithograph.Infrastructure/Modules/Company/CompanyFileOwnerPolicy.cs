using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Files;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Company;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Company;

/// <summary>
/// The active logo is the file named by the company profile. Any signed-in user may read that file.
/// Attaching or detaching requires company administration. The settings save performs both with the upload permission.
/// </summary>
public sealed class CompanyFileOwnerPolicy(LithographDbContext db) : IFileOwnerPolicy
{
    public string OwnerType => CompanyRules.OwnerType;

    public async Task<FileOwnerAnswer> EvaluateAsync(
        Caller caller,
        Guid ownerId,
        Guid fileId,
        FileOwnerAction action,
        CancellationToken cancellationToken)
    {
        var profile = await db.CompanyProfiles.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (profile is null || profile.Id != ownerId)
        {
            return FileOwnerAnswer.Missing;
        }

        if (action == FileOwnerAction.Read)
        {
            return profile.LogoFileId == fileId ? FileOwnerAnswer.Allow : FileOwnerAnswer.Deny;
        }

        return caller.Permissions.Contains(PermissionCatalog.EditCompanySettingsCode)
            ? FileOwnerAnswer.Allow
            : FileOwnerAnswer.Deny;
    }
}
