using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Company;
using Lithograph.Application.Modules.Files;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Company;

namespace Lithograph.Application.Coordination;

/// <summary>
/// Saves the company profile and, when the logo changes, attaches the new file and releases the previous one
/// in the same transaction. File bytes are left for the file lifecycle.
/// </summary>
public sealed class SaveCompanySettingsWorkflow(
    ICommandRunner runner,
    ICompanyProfile profiles,
    ICompanyLogoFiles logos,
    IStoredFileFault faults)
{
    public async Task<CompanyProfileResponse> SaveAsync(Caller caller, CompanyProfileWrite write, CancellationToken cancellationToken = default)
    {
        if (!caller.Permissions.Contains(PermissionCatalog.EditCompanySettingsCode))
        {
            throw Forbidden();
        }

        if (!CompanyRules.TryNormalize(
                write.Name,
                write.PrimaryColor,
                write.AccentColor,
                write.TimeZone,
                write.DefaultDeadline,
                write.LogoFileId,
                write.Version,
                out var fields,
                out var errors))
        {
            throw new RequestException(ErrorCodes.ValidationFailed, "One or more fields are invalid.", 400, errors);
        }

        return await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(CompanyAdvisoryLocks.Profile, token);
            var current = await profiles.ReadLockedAsync(context, token);
            if (current.Version != write.Version)
            {
                throw new RequestException(
                    ErrorCodes.ConcurrencyConflict,
                    "These settings were changed by someone else. Reload and try again.",
                    409);
            }

            var logoChanged = fields.LogoFileId != current.LogoFileId;
            if (logoChanged)
            {
                if (!caller.Permissions.Contains(PermissionCatalog.UploadFilesCode))
                {
                    throw Forbidden();
                }

                var fileIds = new List<Guid>();
                if (current.LogoFileId is Guid previous)
                {
                    fileIds.Add(previous);
                }

                if (fields.LogoFileId is Guid next)
                {
                    fileIds.Add(next);
                }

                fileIds.Sort();
                foreach (var fileId in fileIds.Distinct())
                {
                    await context.AcquireAsync(FilesAdvisoryLocks.StoredFile(fileId), token);
                }

                await logos.ReplaceAsync(context, caller, current.Id, current.LogoFileId, fields.LogoFileId, token);
            }

            await profiles.ApplyAsync(context, current, fields, token);
            if (logoChanged)
            {
                faults.BeforeLifecycleCommit();
            }

            return CompanyProfileServiceMapping.ToResponse(current);
        }, cancellationToken);
    }

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission for this action.", 403);
}

/// <summary>Shared response shape so the workflow does not depend on the infrastructure service.</summary>
public static class CompanyProfileServiceMapping
{
    public static CompanyProfileResponse ToResponse(CompanyProfile profile) => new(
        profile.Id,
        profile.Name,
        profile.PrimaryColor,
        profile.AccentColor,
        profile.TimeZone,
        CompanyRules.FormatDeadline(profile.DefaultDeadline),
        profile.LogoFileId,
        profile.Version,
        profile.UpdatedAt);

    public static CompanyBrandingResponse ToBranding(CompanyProfileResponse profile) =>
        new(profile.Name, profile.PrimaryColor, profile.AccentColor, profile.LogoFileId);
}
