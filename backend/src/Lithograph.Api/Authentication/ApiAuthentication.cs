using System.Threading.RateLimiting;
using Lithograph.Api.Errors;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Reporting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Lithograph.Api.Authentication;

public static class ApiAuthentication
{
    public static IServiceCollection AddLithographApiAuthentication(this IServiceCollection services)
    {
        services.AddPilotPolicy();
        services.AddAuthentication(SessionAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>(SessionAuthenticationHandler.SchemeName, _ => { });
        services.AddHttpContextAccessor();
        services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build();
            foreach (var permission in PermissionCatalog.All.Where(definition => definition.Enforced))
            {
                options.AddPolicy(permission.Code, policy => policy.Requirements.Add(new PermissionRequirement(permission.Code)));
            }

            foreach (var code in SalaryAccess.Capabilities.Concat([BalanceCheckAccess.View, BalanceCheckAccess.Save, LoanAccess.View, LoanAccess.Record]))
            {
                options.AddPolicy(code, policy => policy.Requirements.Add(new PermissionRequirement(code)));
            }

            options.AddPolicy(PilotDesignAccess.Design, policy => policy.Requirements.Add(new PermissionRequirement(PilotDesignAccess.Design)));
            options.AddPolicy(AccessPolicies.Administration, policy => policy.Requirements.Add(new AnyPermissionRequirement(
                PermissionCatalog.AdministerUsers.Code,
                PermissionCatalog.AdministerRoles.Code)));
            options.AddPolicy(PeoplePolicies.Maintain, policy => policy.Requirements.Add(new AnyPermissionRequirement(
                PermissionCatalog.EditEmployees.Code,
                PermissionCatalog.DeactivateEmployees.Code,
                PermissionCatalog.LinkLogin.Code)));
            options.AddPolicy(PartnerPolicies.Maintain, policy => policy.Requirements.Add(new AnyPermissionRequirement(
                PermissionCatalog.EditPartners.Code,
                PermissionCatalog.DeactivatePartners.Code)));
            options.AddPolicy(WorkPolicies.AssignTeam, policy => policy.Requirements.Add(new AnyPermissionRequirement(
                PermissionCatalog.EditWorkCode,
                PermissionCatalog.CreateWorkCode)));
            options.AddPolicy(PartnerPolicies.QuickCreate, policy =>
            {
                policy.Requirements.Add(new PermissionRequirement(PermissionCatalog.ViewPartners.Code));
                policy.Requirements.Add(new PermissionRequirement(PermissionCatalog.CreatePartners.Code));
            });
            options.AddPolicy(FinancePolicies.ReadReceipts, policy => policy.Requirements.Add(new AnyPermissionRequirement(
                PermissionCatalog.ViewAccountsCode,
                PermissionCatalog.ViewCustomerMoneyCode)));
            options.AddPolicy(PurchasingPolicies.ReadPrices, policy => policy.Requirements.Add(new AnyPermissionRequirement(
                PermissionCatalog.ViewSupplierPricesCode,
                PermissionCatalog.ManageSupplierPricesCode)));
            options.AddPolicy(PurchasingPolicies.ReadPurchases, policy => policy.Requirements.Add(new AnyPermissionRequirement(
                PermissionCatalog.ViewActualCostCode,
                PermissionCatalog.RecordPurchasesCode)));
            options.AddPolicy(CalculationPolicies.ReadTemplates, policy => policy.Requirements.Add(new AnyPermissionRequirement(
                PermissionCatalog.DesignTemplatesCode,
                PermissionCatalog.PublishTemplatesCode)));
        });
        services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, AccessAuthorizationResultHandler>();
        services.AddSingleton<Microsoft.AspNetCore.Antiforgery.IAntiforgeryAdditionalDataProvider, AntiforgeryIdentityData>();
        services.AddAntiforgery();
        services.AddOptions<Microsoft.AspNetCore.Antiforgery.AntiforgeryOptions>()
            .PostConfigure<IHostEnvironment>((options, environment) =>
            {
                options.HeaderName = AccessCookies.CsrfHeaderName;
                options.Cookie.Name = AccessCookies.CsrfCookieName;
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = CookieSecurity.AntiforgeryPolicy(environment.EnvironmentName);
                options.Cookie.IsEssential = true;
                options.Cookie.Path = "/";
            });

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                await context.HttpContext.Response.WriteAsJsonAsync(
                    new ApiError(ErrorCodes.LoginRateLimited, "Too many login attempts. Try again later."),
                    cancellationToken);
            };
            options.AddPolicy("login", httpContext =>
            {
                var permit = httpContext.RequestServices.GetRequiredService<IOptions<Lithograph.Application.Modules.Access.AuthenticationOptions>>().Value;
                return RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = Math.Clamp(permit.LoginPermitLimit, 1, 100),
                        Window = TimeSpan.FromSeconds(Math.Clamp(permit.LoginWindowSeconds, 1, 3600)),
                        QueueLimit = 0,
                    });
            });
        });

        return services;
    }
}
