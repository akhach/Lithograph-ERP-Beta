using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Lithograph.Api.Hosting;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Partners;
using Lithograph.Application.Modules.Work;
using Lithograph.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace Lithograph.Api.Authentication;

// Opt in individual routed actions, not URL prefixes, controllers or permissions
// shared with projects. Ordinary session, CSRF and authorization checks still apply.
[AttributeUsage(AttributeTargets.Method)]
internal sealed class PilotOperationAttribute(params string[] query) : Attribute
{
    internal bool Allows(string key) => query.Contains(key, StringComparer.OrdinalIgnoreCase);
}

internal static class PilotApi
{
    internal static void AddPilotPolicy(this IServiceCollection services)
    {
        services.AddSingleton(provider => new WorkTrackingPilot(
            provider.GetRequiredService<IHostEnvironment>().EnvironmentName == OfficeEnvironment.Name));
        services.AddOptions<JsonOptions>().Configure<WorkTrackingPilot>((options, pilot) =>
        {
            if (!pilot.Enabled) return;
            var json = options.JsonSerializerOptions;
            json.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
            json.AllowDuplicateProperties = false;
            json.TypeInfoResolver = json.TypeInfoResolver!.WithAddedModifier(Project);
        });
    }

    internal static void UsePilotPolicy(this WebApplication app)
    {
        var pilot = app.Services.GetRequiredService<WorkTrackingPilot>();
        if (!pilot.Enabled) return;
        app.Use((context, next) =>
        {
            var endpoint = context.GetEndpoint();
            if (endpoint is not null
                && (endpoint.Metadata.GetMetadata<ControllerActionDescriptor>() is not null
                    || context.Request.Path.StartsWithSegments("/api"))
                && endpoint.Metadata.GetMetadata<OfficeStatusEndpoints.ProtectedStatus>() is null)
            {
                var operation = endpoint.Metadata.GetMetadata<PilotOperationAttribute>();
                pilot.RejectIf(operation is null || context.Request.Query.Keys.Any(key => !operation.Allows(key)));
            }

            return next(context);
        });
    }

    // Keep the normal wire contract intact elsewhere. Omit even null placeholders
    // and internal status inputs, including on create, retry and post-save reads.
    private static void Project(JsonTypeInfo type)
    {
        if (type.Type == typeof(OrderResponse))
            Keep("id", "referenceNumber", "kind", "customer", "representative", "orderTypeId", "orderTypeName",
                "title", "description", "quantity", "workState", "workFinishedAt", "cancelledAt", "cancellationReason",
                "deadline", "isUrgent", "derivedStatus", "version", "team", "activity", "folders", "timeZone",
                "defaultDeadlineTime", "images", "checklist");
        else if (type.Type == typeof(OrderListItemResponse))
            Keep("id", "recordType", "referenceNumber", "title", "clientName", "derivedStatus", "deadline",
                "isUrgent", "assignee", "overdue", "previewFileId", "version");
        else if (type.Type == typeof(OrderTypeResponse))
            Keep("id", "name", "isActive", "version");
        else if (type.Type == typeof(QuickClientMatch))
            Keep("matchKind", "matchedName", "partyKind", "partyId", "partyName", "context", "phone",
                "email", "isClient", "isActive", "stage", "selectable");
        else if (type.Type == typeof(PartnerCompanyResponse) || type.Type == typeof(PartnerContactResponse))
            Keep("id", "name", "phone", "email", "isClient", "stage", "isActive", "version", "mainContactName",
                "companyId", "companyName", "companyIsActive", "isRepresentative");

        void Keep(params string[] names)
        {
            foreach (var property in type.Properties.Where(p => !names.Contains(p.Name)))
                property.ShouldSerialize = static (_, _) => false;
        }
    }
}
