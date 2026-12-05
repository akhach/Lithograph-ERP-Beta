using System.Text.Json.Serialization;
using Lithograph.Application.Modules.Purchasing;

namespace Lithograph.Application.Modules.Reporting;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PilotSettings(string Title, Dictionary<string, string> Constraints,
    string[] EnabledInputs, Dictionary<string, string> ReplaceableDefaults);

public sealed record PilotLayout(string Source, string[] Columns, string[] Ordering, string Total)
{
    internal static PilotLayout AllocatedCosts => new("allocated-purchase-costs/r1",
        ["allocationId", "purchaseId", "purchasedOn", "supplierId", "supplierName", "targetKind", "targetReference",
         "projectReference", "amount", "currency"], ["purchasedOn desc", "allocationId asc"], "sum(amount) AMD before pagination");
}

public sealed record PilotDefinition(PilotLayout Layout, PilotSettings Settings);
public sealed record DraftState(Guid Id, int Revision, int PublishedVersion, PilotDefinition Draft, Guid[] Recipients);
public sealed record PublishedPilot(Guid Id, int Version, PilotDefinition Definition, string OpenReceipt);
public sealed record ListedPilot(Guid Id, int Version, string Title);
public sealed record PilotResult(Guid Id, int Version, AllocatedPurchaseCostReport Report);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EditPilot(int ExpectedRevision, PilotSettings Settings);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PublishPilot(int ExpectedRevision);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SharePilot(int ExpectedRevision, Guid[] Recipients);

public interface IAllocatedCostTemplates
{
    Task<DraftState> CreateAsync(Guid actor, PilotSettings settings, CancellationToken ct);
    Task<DraftState> DraftAsync(Guid actor, Guid id, CancellationToken ct);
    Task<DraftState> EditAsync(Guid actor, Guid id, EditPilot edit, CancellationToken ct);
    Task<DraftState> PublishAsync(Guid actor, Guid id, PublishPilot publish, CancellationToken ct);
    Task<DraftState> ShareAsync(Guid actor, Guid id, SharePilot share, CancellationToken ct);
    Task<ListedPilot[]> ListAsync(Guid actor, CancellationToken ct);
    Task<PublishedPilot> OpenAsync(Guid actor, Guid id, CancellationToken ct);
    Task<PilotResult> RunAsync(Guid actor, Guid id, int version, string? openReceipt, IReadOnlyDictionary<string, string?[]> inputs, CancellationToken ct);
}
