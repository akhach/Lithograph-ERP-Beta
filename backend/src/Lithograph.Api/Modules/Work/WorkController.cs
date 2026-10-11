using Lithograph.Api.Authentication;
using Lithograph.Application.Coordination;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Work;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Work;

[ApiController]
[Route("api/work")]
public sealed class WorkController(IWorkAdministration work, SaveWorkDetailsWorkflow details, CreateOrderWorkflow creates, CreateProjectWorkflow projectCreates, ICallerAccess callers) : ControllerBase
{
    [HttpGet("order-types")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    public async Task<OrderTypeResponse[]> ListOrderTypes(CancellationToken cancellationToken) =>
        await work.ListOrderTypesAsync(cancellationToken);

    [HttpPost("order-types")]
    [Authorize(Policy = PermissionCatalog.ManageOrderTypesCode)]
    public async Task<ActionResult<OrderTypeResponse>> CreateOrderType([FromBody] OrderTypeBody request, CancellationToken cancellationToken)
    {
        var created = await work.CreateOrderTypeAsync(await RequireCallerAsync(cancellationToken), request.ToWrite(), cancellationToken);
        return Created($"/api/work/order-types/{created.Id}", created);
    }

    [HttpPut("order-types/{orderTypeId:guid}")]
    [Authorize(Policy = PermissionCatalog.ManageOrderTypesCode)]
    public async Task<OrderTypeResponse> UpdateOrderType(Guid orderTypeId, [FromBody] OrderTypeBody request, CancellationToken cancellationToken) =>
        await work.UpdateOrderTypeAsync(await RequireCallerAsync(cancellationToken), orderTypeId, request.ToWrite(), cancellationToken);

    [HttpGet("creation-clock")]
    [Authorize(Policy = PermissionCatalog.CreateWorkCode)]
    public async Task<CreationClockResponse> ReadCreationClock(CancellationToken cancellationToken) =>
        await work.ReadCreationClockAsync(await RequireCallerAsync(cancellationToken), cancellationToken);

    [HttpGet("company-contacts")]
    [Authorize(Policy = WorkPolicies.AssignTeam)]
    public async Task<CompanyContactPageResponse> SearchCompanyContacts(
        [FromQuery] Guid companyId,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        await work.SearchCompanyContactsAsync(await RequireCallerAsync(cancellationToken), companyId, search, page, pageSize, cancellationToken);

    [HttpGet("eligible-projects")]
    [Authorize(Policy = PermissionCatalog.CreateWorkCode)]
    public async Task<EligibleProjectPageResponse> SearchEligibleProjects(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        await work.SearchEligibleProjectsAsync(await RequireCallerAsync(cancellationToken), search, page, pageSize, cancellationToken);

    [HttpGet("projects")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    public async Task<ProjectListPageResponse> ListProjects(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        await work.ListProjectsAsync(await RequireCallerAsync(cancellationToken), search, page, pageSize, cancellationToken);

    [HttpGet("project-creations/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    public async Task<OrderCreationMatch> ResolveProjectCreation(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await projectCreates.ResolveCreatedProjectAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpPost("projects")]
    [Authorize(Policy = PermissionCatalog.CreateWorkCode)]
    public async Task<ActionResult<ProjectResponse>> CreateProject([FromBody] ProjectBody request, CancellationToken cancellationToken)
    {
        var created = await projectCreates.CreateAsync(await RequireCallerAsync(cancellationToken), request.ToWrite(), RequireKey(), cancellationToken);
        return Created($"/api/work/projects/{created.Id}", created);
    }

    [HttpGet("projects/{projectId:guid}/orders")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    public async Task<ProjectOrderPageResponse> ListProjectOrders(
        Guid projectId,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        await work.ListProjectOrdersAsync(await RequireCallerAsync(cancellationToken), projectId, search, page, pageSize, cancellationToken);

    [HttpGet("projects/{projectId:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    public async Task<ProjectResponse> GetProject(Guid projectId, CancellationToken cancellationToken) =>
        await work.GetProjectAsync(projectId, cancellationToken);

    [HttpPut("projects/{projectId:guid}")]
    [Authorize(Policy = PermissionCatalog.EditWorkCode)]
    public async Task<ProjectResponse> UpdateProject(Guid projectId, [FromBody] ProjectBody request, CancellationToken cancellationToken) =>
        await details.SaveProjectAsync(await RequireCallerAsync(cancellationToken), projectId, request.ToWrite(), cancellationToken);

    [HttpPost("projects/{projectId:guid}/finish")]
    [Authorize(Policy = PermissionCatalog.FinishWorkCode)]
    public async Task<ProjectResponse> FinishProject(Guid projectId, [FromBody] ReasonBody request, CancellationToken cancellationToken) =>
        await work.FinishProjectAsync(await RequireCallerAsync(cancellationToken), projectId, request.ToWrite(), cancellationToken);

    [HttpPost("projects/{projectId:guid}/reopen")]
    [Authorize(Policy = PermissionCatalog.ReopenWorkCode)]
    public async Task<ProjectResponse> ReopenProject(Guid projectId, [FromBody] ReasonBody request, CancellationToken cancellationToken) =>
        await work.ReopenProjectAsync(await RequireCallerAsync(cancellationToken), projectId, request.ToWrite(), cancellationToken);

    [HttpPost("projects/{projectId:guid}/cancel")]
    [Authorize(Policy = PermissionCatalog.CancelWorkCode)]
    public async Task<ProjectResponse> CancelProject(Guid projectId, [FromBody] ReasonBody request, CancellationToken cancellationToken) =>
        await work.CancelProjectAsync(await RequireCallerAsync(cancellationToken), projectId, request.ToWrite(), cancellationToken);

    [HttpGet("assignment-candidates")]
    [Authorize(Policy = WorkPolicies.AssignTeam)]
    public async Task<AssignmentCandidateResponse[]> ListAssignmentCandidates(CancellationToken cancellationToken) =>
        await work.ListAssignmentCandidatesAsync(await RequireCallerAsync(cancellationToken), cancellationToken);

    [HttpGet("orders")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    public async Task<OrderListPageResponse> ListOrders(
        [FromQuery] string? search,
        [FromQuery] bool? inProgress,
        [FromQuery] bool? assignedToMe,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        [FromQuery] string? groupBy = null,
        CancellationToken cancellationToken = default) =>
        await work.ListOrdersAsync(
            await RequireCallerAsync(cancellationToken),
            new OrderListQuery(search, inProgress ?? true, assignedToMe ?? false, page, pageSize, groupBy),
            cancellationToken);

    [HttpGet("order-creations/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    public async Task<OrderCreationMatch> ResolveOrderCreation(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await creates.ResolveCreatedOrderAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpPost("orders")]
    [Authorize(Policy = PermissionCatalog.CreateWorkCode)]
    public async Task<ActionResult<OrderResponse>> CreateOrder([FromBody] OrderBody request, CancellationToken cancellationToken)
    {
        var created = await creates.CreateAsync(await RequireCallerAsync(cancellationToken), request.ToWrite(), RequireKey(), cancellationToken);
        return Created($"/api/work/orders/{created.Id}", created);
    }

    [HttpGet("orders/{orderId:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    public async Task<OrderResponse> GetOrder(Guid orderId, CancellationToken cancellationToken) =>
        await work.GetOrderAsync(orderId, cancellationToken);

    [HttpPut("orders/{orderId:guid}")]
    [Authorize(Policy = PermissionCatalog.EditWorkCode)]
    public async Task<OrderResponse> UpdateOrder(Guid orderId, [FromBody] OrderBody request, CancellationToken cancellationToken) =>
        await details.SaveOrderAsync(await RequireCallerAsync(cancellationToken), orderId, request.ToWrite(), cancellationToken);

    [HttpPost("orders/{orderId:guid}/move")]
    [Authorize(Policy = PermissionCatalog.EditWorkCode)]
    public async Task<OrderMoveResponse> MoveOrder(Guid orderId, [FromBody] OrderMoveBody request, CancellationToken cancellationToken) =>
        await work.MoveOrderAsync(
            await RequireCallerAsync(cancellationToken),
            orderId,
            request.Version,
            request.Mode,
            request.Target,
            request.Deadline,
            cancellationToken);

    [HttpPost("orders/{orderId:guid}/finish")]
    [Authorize(Policy = PermissionCatalog.FinishWorkCode)]
    public async Task<OrderResponse> FinishOrder(Guid orderId, [FromBody] ReasonBody request, CancellationToken cancellationToken) =>
        await work.FinishOrderAsync(await RequireCallerAsync(cancellationToken), orderId, request.ToWrite(), cancellationToken);

    [HttpPost("orders/{orderId:guid}/reopen")]
    [Authorize(Policy = PermissionCatalog.ReopenWorkCode)]
    public async Task<OrderResponse> ReopenOrder(Guid orderId, [FromBody] ReasonBody request, CancellationToken cancellationToken) =>
        await work.ReopenOrderAsync(await RequireCallerAsync(cancellationToken), orderId, request.ToWrite(), cancellationToken);

    [HttpPost("orders/{orderId:guid}/cancel")]
    [Authorize(Policy = PermissionCatalog.CancelWorkCode)]
    public async Task<OrderResponse> CancelOrder(Guid orderId, [FromBody] ReasonBody request, CancellationToken cancellationToken) =>
        await work.CancelOrderAsync(await RequireCallerAsync(cancellationToken), orderId, request.ToWrite(), cancellationToken);

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    private Guid RequireKey()
    {
        if (!Request.Headers.TryGetValue("Idempotency-Key", out var values)
            || values.Count != 1
            || !Guid.TryParse(values[0], out var key)
            || key == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return key;
    }

    public sealed class OrderTypeBody
    {
        public string? Name { get; set; }

        public bool IsActive { get; set; }

        public int? Version { get; set; }

        public Guid? CalculatorTemplateId { get; set; }

        public OrderTypeWrite ToWrite() => new(Name, IsActive, Version, CalculatorTemplateId);
    }

    public sealed class TeamMemberBody
    {
        public string? Role { get; set; }

        public Guid EmployeeId { get; set; }
    }

    public sealed class FolderLinkBody
    {
        public string? Label { get; set; }

        public string? FolderPath { get; set; }

        public string? FileName { get; set; }
    }

    public sealed class ProjectBody
    {
        public string? CustomerKind { get; set; }

        public Guid? CustomerId { get; set; }

        public Guid? RepresentativeContactId { get; set; }

        public string? Title { get; set; }

        public string? Description { get; set; }

        public DateTimeOffset? Deadline { get; set; }

        public bool IsUrgent { get; set; }

        public TeamMemberBody[]? Team { get; set; }

        public int? Version { get; set; }

        public ImageBody[]? Images { get; set; }

        public FolderLinkBody[]? Folders { get; set; }

        public ProjectWrite ToWrite() => new(
            CustomerKind,
            CustomerId,
            RepresentativeContactId,
            Title,
            Description,
            Deadline,
            IsUrgent,
            Team?.Select(member => new TeamMemberWrite(member.Role, member.EmployeeId)).ToArray(),
            Version,
            Images?.Select(image => new ImageWrite(image.FileId)).ToArray(),
            Folders?.Select(folder => new FolderLinkWrite(folder.Label, folder.FolderPath, folder.FileName)).ToArray());
    }

    public sealed class OrderMoveBody
    {
        public int Version { get; set; }

        public string? Mode { get; set; }

        public string? Target { get; set; }

        public DateTimeOffset? Deadline { get; set; }
    }

    public sealed class OrderBody
    {
        public string? Kind { get; set; }

        public Guid? ProjectId { get; set; }

        public string? CustomerKind { get; set; }

        public Guid? CustomerId { get; set; }

        public Guid? RepresentativeContactId { get; set; }

        public Guid? OrderTypeId { get; set; }

        public string? Title { get; set; }

        public string? Description { get; set; }

        public int? Quantity { get; set; }

        public string? WorkState { get; set; }

        public DateTimeOffset? Deadline { get; set; }

        public bool IsUrgent { get; set; }

        public TeamMemberBody[]? Team { get; set; }

        public int? Version { get; set; }

        public FolderLinkBody[]? Folders { get; set; }

        public ImageBody[]? Images { get; set; }

        public ChecklistItemBody[]? Checklist { get; set; }

        public OrderWrite ToWrite() => new(
            Kind,
            ProjectId,
            CustomerKind,
            CustomerId,
            RepresentativeContactId,
            OrderTypeId,
            Title,
            Description,
            Quantity,
            WorkState,
            Deadline,
            IsUrgent,
            Team?.Select(member => new TeamMemberWrite(member.Role, member.EmployeeId)).ToArray(),
            Version,
            Folders?.Select(folder => new FolderLinkWrite(folder.Label, folder.FolderPath, folder.FileName)).ToArray(),
            Images?.Select(image => new ImageWrite(image.FileId)).ToArray(),
            Checklist?.Select(item => new ChecklistItemWrite(
                item.Id,
                item.ParentId,
                item.Text,
                item.Completed,
                item.Notes,
                item.FolderPath,
                item.FileName,
                item.EmployeeIds)).ToArray());
    }

    public sealed class ChecklistItemBody
    {
        public Guid Id { get; set; }

        public Guid? ParentId { get; set; }

        public string? Text { get; set; }

        public bool Completed { get; set; }

        public string? Notes { get; set; }

        public string? FolderPath { get; set; }

        public string? FileName { get; set; }

        public Guid[]? EmployeeIds { get; set; }
    }

    public sealed class ImageBody
    {
        public Guid FileId { get; set; }
    }

    public sealed class ReasonBody
    {
        public string? Reason { get; set; }

        public int Version { get; set; }

        public ReasonWrite ToWrite() => new(Reason, Version);
    }
}
