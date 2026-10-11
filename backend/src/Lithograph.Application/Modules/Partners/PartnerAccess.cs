using Lithograph.Domain.Modules.Access;

namespace Lithograph.Application.Modules.Partners;

public sealed record CompanyState(
    string Name,
    string? Phone,
    string? Email,
    bool IsClient,
    bool IsSupplier,
    string Stage,
    bool IsActive);

public sealed record ContactState(
    string Name,
    string? Phone,
    string? Email,
    Guid? CompanyId,
    bool IsRepresentative,
    bool IsClient,
    bool IsSupplier,
    string Stage,
    bool IsActive);

/// <summary>Which partner permissions a save uses. Unchanged fields do not require them.</summary>
public static class PartnerAccess
{
    public static IReadOnlyList<string> Required(CompanyState? current, CompanyState next)
    {
        if (current is null)
        {
            return [PermissionCatalog.CreatePartners.Code];
        }

        var required = new List<string>();
        if (current.Name != next.Name
            || current.Phone != next.Phone
            || current.Email != next.Email
            || current.IsClient != next.IsClient
            || current.IsSupplier != next.IsSupplier
            || current.Stage != next.Stage)
        {
            required.Add(PermissionCatalog.EditPartners.Code);
        }

        if (current.IsActive != next.IsActive)
        {
            required.Add(PermissionCatalog.DeactivatePartners.Code);
        }

        return required;
    }

    public static IReadOnlyList<string> Required(ContactState? current, ContactState next)
    {
        if (current is null)
        {
            return [PermissionCatalog.CreatePartners.Code];
        }

        var required = new List<string>();
        if (current.Name != next.Name
            || current.Phone != next.Phone
            || current.Email != next.Email
            || current.CompanyId != next.CompanyId
            || current.IsRepresentative != next.IsRepresentative
            || current.IsClient != next.IsClient
            || current.IsSupplier != next.IsSupplier
            || current.Stage != next.Stage)
        {
            required.Add(PermissionCatalog.EditPartners.Code);
        }

        if (current.IsActive != next.IsActive)
        {
            required.Add(PermissionCatalog.DeactivatePartners.Code);
        }

        return required;
    }
}
