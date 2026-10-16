using Lithograph.Application.Modules.Access;
using Microsoft.AspNetCore.Authorization;

namespace Lithograph.Api.Authentication;

public static class AccessPolicies
{
    public const string AdministerUsers = "access.administer_users";

    public const string AdministerRoles = "access.administer_roles";

    public const string Administration = "access.administration";
}

public static class PeoplePolicies
{
    public const string View = "people.view_employees";

    public const string Create = "people.create_employees";

    public const string Link = "people.link_login";

    public const string Maintain = "people.maintain";
}

public static class WorkPolicies
{
    public const string AssignTeam = "work.assign_team";
}

public static class FinancePolicies
{
    public const string ReadReceipts = "finance.read_receipts";
}

public static class PurchasingPolicies
{
    public const string ReadPrices = "purchasing.read_supplier_prices";

    public const string ReadPurchases = "purchasing.read_purchases";
}

public static class CalculationPolicies
{
    public const string ReadTemplates = "calculation.read_templates";
}

public static class PartnerPolicies
{
    public const string View = "partners.view_partners";

    public const string Create = "partners.create_partners";

    public const string Maintain = "partners.maintain";

    public const string QuickCreate = "partners.quick_create";
}

public sealed class PermissionRequirement(string code) : IAuthorizationRequirement
{
    public string Code { get; } = code;
}

public sealed class AnyPermissionRequirement(params string[] codes) : IAuthorizationRequirement
{
    public IReadOnlyList<string> Codes { get; } = codes;
}

/// <summary>Uses the permissions loaded for this request. The next request loads them again.</summary>
public sealed class PermissionAuthorizationHandler(ICallerAccess callers) : IAuthorizationHandler
{
    public async Task HandleAsync(AuthorizationHandlerContext context)
    {
        Caller? caller = null;
        var loaded = false;
        foreach (var requirement in context.PendingRequirements.ToArray())
        {
            if (requirement is PermissionRequirement single)
            {
                caller = await LoadAsync();
                if (caller is not null && caller.Permissions.Contains(single.Code))
                {
                    context.Succeed(single);
                }
            }
            else if (requirement is AnyPermissionRequirement any)
            {
                caller = await LoadAsync();
                if (caller is not null && any.Codes.Any(code => caller.Permissions.Contains(code)))
                {
                    context.Succeed(any);
                }
            }
        }

        async Task<Caller?> LoadAsync()
        {
            if (!loaded)
            {
                caller = await callers.GetAsync(CancellationToken.None);
                loaded = true;
            }

            return caller;
        }
    }
}
