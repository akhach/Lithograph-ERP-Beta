using System.Text.Json.Serialization;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Work;

namespace Lithograph.Application.Modules.Work;

public static class WorkCommands
{
    public const string CreateProject = "work.create_project";

    public const string CreateOrder = "work.create_order";

    public const string AgreeOrderPrice = "work.agree_order_price";

    public const string AgreeProjectPrice = "work.agree_project_price";
}

public static class WorkResources
{
    public const string Project = "project";

    public const string Order = "order";

    public const string AgreedPriceVersion = "agreed_price_version";
}

public sealed record OrderCreationMatch(Guid Id, string ReferenceNumber, int Version);

public static class WorkActions
{
    public const string Created = "created";

    public const string Updated = "updated";

    public const string Finished = "finished";

    public const string Reopened = "reopened";

    public const string Cancelled = "cancelled";

    public const string PriceApproved = "price_approved";
}

public sealed record TeamMemberWrite(string? Role, Guid EmployeeId);

public sealed record ProjectWrite(
    string? CustomerKind,
    Guid? CustomerId,
    Guid? RepresentativeContactId,
    string? Title,
    string? Description,
    DateTimeOffset? Deadline,
    bool IsUrgent,
    TeamMemberWrite[]? Team,
    int? Version,
    ImageWrite[]? Images = null,
    FolderLinkWrite[]? Folders = null);

public sealed record FolderLinkWrite(string? Label, string? FolderPath, string? FileName);

public sealed record ImageWrite(Guid FileId);

public sealed record ChecklistItemWrite(
    Guid Id,
    Guid? ParentId,
    string? Text,
    bool Completed,
    string? Notes,
    string? FolderPath,
    string? FileName,
    Guid[]? EmployeeIds);

public sealed record OrderWrite(
    string? Kind,
    Guid? ProjectId,
    string? CustomerKind,
    Guid? CustomerId,
    Guid? RepresentativeContactId,
    Guid? OrderTypeId,
    string? Title,
    string? Description,
    int? Quantity,
    string? WorkState,
    DateTimeOffset? Deadline,
    bool IsUrgent,
    TeamMemberWrite[]? Team,
    int? Version,
    FolderLinkWrite[]? Folders = null,
    ImageWrite[]? Images = null,
    ChecklistItemWrite[]? Checklist = null);

public sealed record ReasonWrite(string? Reason, int Version);

public sealed record OrderTypeWrite(string? Name, bool IsActive, int? Version, Guid? CalculatorTemplateId = null);

public sealed record TeamMemberResponse(
    string Role,
    Guid EmployeeId,
    string EmployeeName,
    bool EmployeeIsActive,
    string Initials,
    string AvatarColor);

public sealed record ActivityResponse(Guid Id, Guid ActorUserId, string Action, string Summary, DateTimeOffset At, string ActorName);

public sealed record FolderLinkResponse(Guid Id, string Label, string FolderPath, string? FileName, int SortOrder);

public sealed record ImageAttachmentResponse(Guid FileId, string MediaType, int Width, int Height, int SortOrder);

/// <summary>Files added to or removed from one order or project. Reordering leaves both arrays empty.</summary>
public sealed record ImageCommit(Guid[] Added, Guid[] Removed)
{
    public static ImageCommit None { get; } = new([], []);

    public bool ChangesLifecycle => Added.Length > 0 || Removed.Length > 0;

    public static ImageCommit Between(IReadOnlyList<Guid> current, IReadOnlyList<Guid> next)
    {
        var currentIds = current as ISet<Guid> ?? current.ToHashSet();
        var nextIds = next as ISet<Guid> ?? next.ToHashSet();
        return new ImageCommit(
            next.Where(id => !currentIds.Contains(id)).ToArray(),
            current.Where(id => !nextIds.Contains(id)).ToArray());
    }
}

public sealed record AssignmentCandidateResponse(Guid Id, string FullName, string Initials, string AvatarColor);

/// <summary>The new order row and the image ids whose lifecycle must change in the same command.</summary>
public sealed record StagedOrderCreate(Guid OrderId, ImageCommit Images);

/// <summary>The new project row and the image ids whose lifecycle must change in the same command.</summary>
public sealed record StagedProjectCreate(Guid ProjectId, ImageCommit Images);

public sealed record CreationClockResponse(string TimeZone, string DefaultDeadlineTime);

public sealed record EligibleProjectResponse(
    Guid Id,
    string ReferenceNumber,
    string Title,
    CustomerResponse Customer,
    bool WorkFinished,
    TeamMemberResponse[] Team);

public sealed record EligibleProjectPageResponse(
    IReadOnlyList<EligibleProjectResponse> Items,
    int Page,
    int PageSize,
    int Total);

public sealed record CustomerResponse(string Kind, Guid Id, string Name);

public sealed record OrderRepresentativeResponse(string Kind, Guid Id, string Name, bool IsActive, bool LinkedToCustomer);

public sealed record CompanyContactResponse(Guid Id, string Name);

public sealed record CompanyContactPageResponse(IReadOnlyList<CompanyContactResponse> Items, int Page, int PageSize, int Total);

public sealed record ProjectResponse(
    Guid Id,
    string ReferenceNumber,
    CustomerResponse Customer,
    CustomerResponse? Representative,
    string Title,
    string? Description,
    DateTimeOffset? Deadline,
    bool IsUrgent,
    DateTimeOffset? WorkFinishedAt,
    DateTimeOffset? CancelledAt,
    string? CancellationReason,
    string SettlementState,
    string DerivedStatus,
    int Version,
    TeamMemberResponse[] Team,
    ActivityResponse[] Activity,
    ImageAttachmentResponse[] Images,
    FolderLinkResponse[] Folders,
    string TimeZone,
    string DefaultDeadlineTime,
    int FinishedChildCount,
    int UnfinishedChildCount,
    int CancelledChildCount,
    bool CanApprovePrice = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AgreedPriceResponse? AgreedPrice = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ReceivableResponse? Receivable = null);

public sealed record ProjectListItemResponse(
    Guid Id,
    string ReferenceNumber,
    string Title,
    string CustomerName,
    DateTimeOffset? Deadline,
    bool IsUrgent,
    string? AssigneeName,
    string? AssigneeInitials,
    string? AssigneeColor,
    int FinishedChildCount,
    int UnfinishedChildCount,
    int CancelledChildCount,
    string DerivedStatus,
    string SettlementState);

public sealed record ProjectListPageResponse(
    IReadOnlyList<ProjectListItemResponse> Items,
    int Page,
    int PageSize,
    int Total);

public sealed record ProjectOrderCardResponse(
    Guid Id,
    string ReferenceNumber,
    string Title,
    string WorkState,
    string DerivedStatus,
    string? AssigneeName,
    string? AssigneeInitials,
    string? AssigneeColor,
    Guid? PreviewFileId);

public sealed record ProjectOrderPageResponse(
    IReadOnlyList<ProjectOrderCardResponse> Items,
    int Page,
    int PageSize,
    int Total,
    int FinishedCount,
    int UnfinishedCount,
    int CancelledCount);

public sealed record OrderResponse(
    Guid Id,
    string ReferenceNumber,
    string Kind,
    Guid? ProjectId,
    string? ProjectReferenceNumber,
    CustomerResponse Customer,
    OrderRepresentativeResponse? Representative,
    Guid OrderTypeId,
    string OrderTypeName,
    string Title,
    string? Description,
    int Quantity,
    string WorkState,
    DateTimeOffset? WorkFinishedAt,
    DateTimeOffset? CancelledAt,
    string? CancellationReason,
    DateTimeOffset? Deadline,
    bool IsUrgent,
    string SettlementState,
    string DerivedStatus,
    int Version,
    TeamMemberResponse[] Team,
    ActivityResponse[] Activity,
    FolderLinkResponse[] Folders,
    string TimeZone,
    string DefaultDeadlineTime,
    ImageAttachmentResponse[] Images,
    ChecklistItemResponse[] Checklist,
    bool CanApprovePrice = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AgreedPriceResponse? AgreedPrice = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ReceivableResponse? Receivable = null);

public sealed record ChecklistAssigneeResponse(
    Guid EmployeeId,
    string FullName,
    string Initials,
    string AvatarColor,
    bool IsActive);

public sealed record ChecklistItemResponse(
    Guid Id,
    Guid? ParentId,
    int SortOrder,
    string Text,
    bool Completed,
    string? Notes,
    string? FolderPath,
    string? FileName,
    ChecklistAssigneeResponse[] Assignees);

public sealed record OrderTypeResponse(Guid Id, string Name, bool IsActive, int Version, Guid? CalculatorTemplateId = null);

public static class OrderListAssignment
{
    public const string Ready = "ready";

    public const string Unlinked = "unlinked";
}

public sealed record OrderListQuery(string? Search, bool InProgress, bool AssignedToMe, int Page, int PageSize, string? GroupBy);

public sealed record OrderAssigneeResponse(string Initials, string AvatarColor, string FullName);

/// <summary>Dashboard row. Settlement is the state code only. There is no price, cost, or amount.</summary>
public sealed record OrderListItemResponse(
    Guid Id,
    string RecordType,
    string ReferenceNumber,
    string Title,
    string ClientName,
    string DerivedStatus,
    DateTimeOffset? Deadline,
    bool IsUrgent,
    OrderAssigneeResponse? Assignee,
    string? ProjectTitle,
    string? ProjectReferenceNumber,
    string SettlementState,
    string? Subsection,
    bool Overdue,
    Guid? PreviewFileId,
    int Version,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? AgreedTotal = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AgreedCurrency = null);

public sealed record OrderListGroupResponse(string Id, int Total, IReadOnlyList<OrderListItemResponse> Items);

/// <summary>
/// Ungrouped pages fill <see cref="OrderListPageResponse.Items"/>.
/// Grouped pages leave items empty and fill <see cref="OrderListPageResponse.Groups"/> (A-ORD-19).
/// </summary>
public sealed record OrderListPageResponse(
    IReadOnlyList<OrderListItemResponse> Items,
    int Page,
    int PageSize,
    int Total,
    string Assignment,
    string? GroupBy,
    IReadOnlyList<OrderListGroupResponse>? Groups,
    DateTimeOffset ServerNow,
    string TimeZone,
    string DefaultDeadlineTime);

public static class PartnerHistorySubjects
{
    public const string Company = "company";

    public const string Contact = "contact";
}

public static class PartnerHistoryViews
{
    public const string Company = "company";

    public const string Handled = "handled";

    public const string Personal = "personal";
}

public static class PartnerHistoryKinds
{
    public const string Project = "project";

    public const string Standalone = "standalone";

    public const string ProjectOrder = "project-order";
}

public sealed record AgreedPriceVersionResponse(
    Guid Id,
    int Sequence,
    decimal Amount,
    string Currency,
    string TaxTreatment,
    string? Reason,
    DateTimeOffset AgreedAt,
    string SourceKind = AgreedPriceRules.Manual,
    Guid? CalculationResultId = null,
    string? OutputFieldId = null);

public sealed record CalculatedPriceAmount(Guid ResultId, string OutputFieldId, decimal Amount);

public sealed record AgreedPriceResponse(
    int Sequence,
    decimal Amount,
    string Currency,
    string TaxTreatment,
    bool CancellationTreatmentPending,
    AgreedPriceVersionResponse[] History);

public sealed record ReceivableAdjustmentResponse(Guid Id, decimal Delta, string Reason, Guid? PriceVersionId);

public sealed record ReceivableResponse(
    Guid ObligationId,
    decimal Amount,
    string Currency,
    string CancellationTreatment,
    ReceivableAdjustmentResponse[] Adjustments);

public sealed record AgreedPriceCommit(Guid VersionId, Guid? OrderId, Guid? ProjectId, int Sequence);

public sealed record PriceVersionLocation(Guid? OrderId, Guid? ProjectId, int Sequence);

public sealed record AgreedPriceCommand(
    int ExpectedSequence,
    int ExpectedOrderVersion,
    decimal Amount,
    string Currency,
    string TaxTreatment,
    string? Reason,
    string? RawReason);

public sealed record RecordedAgreedPrice(
    Guid VersionId,
    Guid OwnerId,
    int Sequence,
    decimal Amount,
    decimal? PreviousAmount,
    string? Reason,
    Guid? CustomerCompanyId,
    Guid? CustomerContactId);

public sealed record PartnerHistoryItemResponse(
    string Kind,
    Guid Id,
    string Title,
    string ReferenceNumber,
    int? Quantity,
    string? Description,
    string? OrderTypeName,
    string DerivedStatus,
    DateTimeOffset RecordedAt,
    DateTimeOffset? Deadline,
    Guid? ProjectId,
    string? ProjectTitle,
    string? ProjectReferenceNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? AgreedTotal = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AgreedCurrency = null);

public sealed record PartnerHistoryPageResponse(
    string SubjectKind,
    Guid SubjectId,
    string SubjectName,
    bool SubjectActive,
    string View,
    Guid? CompanyId,
    string? CompanyName,
    bool CompanyHistoryAvailable,
    string CompanyHistoryNote,
    IReadOnlyList<PartnerHistoryItemResponse> Items,
    int Page,
    int PageSize,
    int Total,
    string TimeZone,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PricingNote);

public sealed record PartnerHistoryChildPageResponse(
    Guid ProjectId,
    IReadOnlyList<PartnerHistoryItemResponse> Items,
    int Page,
    int PageSize,
    int Total);

public sealed record OrderMoveResponse(
    Guid Id,
    int Version,
    DateTimeOffset? Deadline,
    bool IsUrgent,
    string WorkState,
    bool Changed);

public interface IWorkAdministration
{
    Task<OrderTypeResponse> CreateOrderTypeAsync(Caller actor, OrderTypeWrite request, CancellationToken cancellationToken = default);

    Task<OrderTypeResponse[]> ListOrderTypesAsync(CancellationToken cancellationToken = default);

    Task<OrderTypeResponse> UpdateOrderTypeAsync(Caller actor, Guid orderTypeId, OrderTypeWrite request, CancellationToken cancellationToken = default);

    Task<OrderTypeResponse> AssignCalculatorTemplateAsync(
        ICommandContext context,
        Caller actor,
        Guid orderTypeId,
        int expectedVersion,
        Guid? templateId,
        CancellationToken cancellationToken = default);

    string FingerprintProjectCreate(ProjectWrite request);

    Task<StagedProjectCreate> StageProjectCreateAsync(ICommandContext context, Caller actor, ProjectWrite request, CancellationToken cancellationToken = default);

    Task<ProjectResponse> GetProjectAsync(Guid projectId, CancellationToken cancellationToken = default);

    Task<ProjectListPageResponse> ListProjectsAsync(Caller actor, string? search, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<PartnerHistoryPageResponse> ListPartnerHistoryAsync(
        Caller actor,
        string? subjectKind,
        Guid? subjectId,
        string? view,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<PartnerHistoryChildPageResponse> ListPartnerHistoryChildrenAsync(
        Caller actor,
        Guid projectId,
        string? subjectKind,
        Guid? subjectId,
        string? view,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<ProjectOrderPageResponse> ListProjectOrdersAsync(Caller actor, Guid projectId, string? search, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<ImageCommit> ApplyProjectUpdateAsync(ICommandContext context, Caller actor, Guid projectId, ProjectWrite request, CancellationToken cancellationToken = default);

    Task<ProjectResponse> FinishProjectAsync(Caller actor, Guid projectId, ReasonWrite request, CancellationToken cancellationToken = default);

    Task<ProjectResponse> ReopenProjectAsync(Caller actor, Guid projectId, ReasonWrite request, CancellationToken cancellationToken = default);


    string FingerprintOrderCreate(OrderWrite request);

    Task<StagedOrderCreate> StageOrderCreateAsync(ICommandContext context, Caller actor, OrderWrite request, CancellationToken cancellationToken = default);

    Task<OrderResponse> GetOrderAsync(Caller actor, Guid orderId, CancellationToken cancellationToken = default);

    Task<RecordedAgreedPrice> RecordAgreedPriceAsync(
        ICommandContext context,
        Caller actor,
        Guid orderId,
        AgreedPriceCommand command,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<RecordedAgreedPrice> RecordCalculatedAgreedPriceAsync(
        ICommandContext context,
        Caller actor,
        Guid orderId,
        AgreedPriceCommand command,
        Guid idempotencyKey,
        Func<CancellationToken, Task<CalculatedPriceAmount>> calculationPrice,
        CancellationToken cancellationToken = default);

    Task<RecordedAgreedPrice> RecordProjectAgreedPriceAsync(
        ICommandContext context,
        Caller actor,
        Guid projectId,
        AgreedPriceCommand command,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<AgreedPriceResponse?> ReadProjectPriceAsync(Caller actor, Guid projectId, CancellationToken cancellationToken = default);

    Task<PriceVersionLocation> ReadPriceVersionAsync(Guid versionId, CancellationToken cancellationToken = default);

    Task ApplyProjectCancellationAsync(
        ICommandContext context,
        Caller actor,
        Guid projectId,
        ReasonWrite request,
        CancellationToken cancellationToken = default);

    Task<string> ApplyOrderCancellationAsync(
        ICommandContext context,
        Caller actor,
        Guid orderId,
        ReasonWrite request,
        CancellationToken cancellationToken = default);

    Task<EligibleProjectPageResponse> SearchEligibleProjectsAsync(Caller actor, string? search, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<CompanyContactPageResponse> SearchCompanyContactsAsync(Caller actor, Guid companyId, string? search, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<CreationClockResponse> ReadCreationClockAsync(Caller actor, CancellationToken cancellationToken = default);

    Task<AssignmentCandidateResponse[]> ListAssignmentCandidatesAsync(Caller actor, CancellationToken cancellationToken = default);

    Task<OrderListPageResponse> ListOrdersAsync(Caller actor, OrderListQuery query, CancellationToken cancellationToken = default);

    Task<ImageCommit> ApplyOrderUpdateAsync(ICommandContext context, Caller actor, Guid orderId, OrderWrite request, CancellationToken cancellationToken = default);

    Task<OrderResponse> FinishOrderAsync(Caller actor, Guid orderId, ReasonWrite request, CancellationToken cancellationToken = default);

    Task<OrderResponse> ReopenOrderAsync(Caller actor, Guid orderId, ReasonWrite request, CancellationToken cancellationToken = default);

    Task<OrderMoveResponse> MoveOrderAsync(
        Caller actor,
        Guid orderId,
        int version,
        string? mode,
        string? target,
        DateTimeOffset? deadline,
        CancellationToken cancellationToken = default);
}
