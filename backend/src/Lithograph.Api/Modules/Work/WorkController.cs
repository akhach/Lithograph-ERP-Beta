using Lithograph.Api.Authentication;
using Lithograph.Application.Coordination;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Work;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Work;

[ApiController]
[Route("api/work")]
public sealed class WorkController(
    IWorkAdministration work,
    SaveWorkDetailsWorkflow details,
    CreateOrderWorkflow creates,
    CreateProjectWorkflow projectCreates,
    OrderPriceWorkflow prices,
    ProjectPriceWorkflow projectPrices,
    OrderTypeTemplateWorkflow templates,
    OrderView views,
    ProjectView projectViews,
    ICallerAccess callers) : ControllerBase
{
    [PilotOperation]
    [HttpGet("order-types")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    public async Task<OrderTypeResponse[]> ListOrderTypes(CancellationToken cancellationToken) =>
        await work.ListOrderTypesAsync(cancellationToken);

    [PilotOperation]
    [HttpPost("order-types")]
    [Authorize(Policy = PermissionCatalog.ManageOrderTypesCode)]
    public async Task<ActionResult<OrderTypeResponse>> CreateOrderType([FromBody] OrderTypeBody request, CancellationToken cancellationToken)
    {
        var created = await work.CreateOrderTypeAsync(await RequireCallerAsync(cancellationToken), request.ToWrite(), cancellationToken);
        return Created($"/api/work/order-types/{created.Id}", created);
    }

    [PilotOperation]
    [HttpPut("order-types/{orderTypeId:guid}")]
    [Authorize(Policy = PermissionCatalog.ManageOrderTypesCode)]
    public async Task<OrderTypeResponse> UpdateOrderType(Guid orderTypeId, [FromBody] OrderTypeBody request, CancellationToken cancellationToken) =>
        await work.UpdateOrderTypeAsync(await RequireCallerAsync(cancellationToken), orderTypeId, request.ToWrite(), cancellationToken);

    [HttpPut("order-types/{orderTypeId:guid}/calculator-template")]
    [Authorize(Policy = PermissionCatalog.DesignTemplatesCode)]
    public async Task<OrderTypeResponse> AssignCalculatorTemplate(Guid orderTypeId, [FromBody] CalculatorTemplateLinkBody request, CancellationToken cancellationToken) =>
        await templates.AssignAsync(await RequireCallerAsync(cancellationToken), orderTypeId, request.Version, request.TemplateId, cancellationToken);

    [PilotOperation]
    [HttpGet("creation-clock")]
    [Authorize(Policy = PermissionCatalog.CreateWorkCode)]
    public async Task<CreationClockResponse> ReadCreationClock(CancellationToken cancellationToken) =>
        await work.ReadCreationClockAsync(await RequireCallerAsync(cancellationToken), cancellationToken);

    [PilotOperation("companyId", "search", "page", "pageSize")]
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

    [HttpGet("partner-history")]
    public async Task<PartnerHistoryPageResponse> PartnerHistory(
        [FromQuery] string? subject,
        [FromQuery] Guid? id,
        [FromQuery] string? view,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        await work.ListPartnerHistoryAsync(await RequireCallerAsync(cancellationToken), subject, id, view, search, page, pageSize, cancellationToken);

    [HttpGet("partner-history/projects/{projectId:guid}/orders")]
    public async Task<PartnerHistoryChildPageResponse> PartnerHistoryChildren(
        Guid projectId,
        [FromQuery] string? subject,
        [FromQuery] Guid? id,
        [FromQuery] string? view,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        await work.ListPartnerHistoryChildrenAsync(
            await RequireCallerAsync(cancellationToken),
            projectId,
            subject,
            id,
            view,
            search,
            page,
            pageSize,
            cancellationToken);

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
        var caller = await RequireCallerAsync(cancellationToken);
        var created = await projectCreates.CreateAsync(caller, request.ToWrite(), RequireKey(), cancellationToken);
        return Created($"/api/work/projects/{created.Id}", await projectViews.ReadAsync(caller, created.Id, cancellationToken));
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
        await projectViews.ReadAsync(await RequireCallerAsync(cancellationToken), projectId, cancellationToken);

    [HttpPut("projects/{projectId:guid}")]
    [Authorize(Policy = PermissionCatalog.EditWorkCode)]
    public async Task<ProjectResponse> UpdateProject(Guid projectId, [FromBody] ProjectBody request, CancellationToken cancellationToken)
    {
        var caller = await RequireCallerAsync(cancellationToken);
        await details.SaveProjectAsync(caller, projectId, request.ToWrite(), cancellationToken);
        return await projectViews.ReadAsync(caller, projectId, cancellationToken);
    }

    [HttpPost("projects/{projectId:guid}/finish")]
    [Authorize(Policy = PermissionCatalog.FinishWorkCode)]
    public async Task<ProjectResponse> FinishProject(Guid projectId, [FromBody] ReasonBody request, CancellationToken cancellationToken)
    {
        var caller = await RequireCallerAsync(cancellationToken);
        await work.FinishProjectAsync(caller, projectId, request.ToWrite(), cancellationToken);
        return await projectViews.ReadAsync(caller, projectId, cancellationToken);
    }

    [HttpPost("projects/{projectId:guid}/reopen")]
    [Authorize(Policy = PermissionCatalog.ReopenWorkCode)]
    public async Task<ProjectResponse> ReopenProject(Guid projectId, [FromBody] ReasonBody request, CancellationToken cancellationToken)
    {
        var caller = await RequireCallerAsync(cancellationToken);
        await work.ReopenProjectAsync(caller, projectId, request.ToWrite(), cancellationToken);
        return await projectViews.ReadAsync(caller, projectId, cancellationToken);
    }

    [HttpPost("projects/{projectId:guid}/cancel")]
    [Authorize(Policy = PermissionCatalog.CancelWorkCode)]
    public async Task<ProjectResponse> CancelProject(Guid projectId, [FromBody] ReasonBody request, CancellationToken cancellationToken) =>
        await projectPrices.CancelAsync(await RequireCallerAsync(cancellationToken), projectId, request.ToWrite(), cancellationToken);

    [HttpPost("projects/{projectId:guid}/agreed-price/credit-preview")]
    public async Task<CreditReleasePreview> PreviewProjectCredit(Guid projectId, [FromBody] ProjectAgreedPriceBody request, CancellationToken cancellationToken) =>
        await projectPrices.PreviewAsync(
            await RequireCallerAsync(cancellationToken),
            projectId,
            request.ExpectedSequence,
            request.ExpectedProjectVersion,
            request.Amount,
            request.Currency,
            request.TaxTreatment,
            request.Reason,
            cancellationToken);

    [HttpPost("projects/{projectId:guid}/agreed-price")]
    public async Task<ProjectResponse> AgreeProjectPrice(Guid projectId, [FromBody] ProjectAgreedPriceBody request, CancellationToken cancellationToken) =>
        await projectPrices.AgreeAsync(
            await RequireCallerAsync(cancellationToken),
            projectId,
            request.ExpectedSequence,
            request.ExpectedProjectVersion,
            request.Amount,
            request.Currency,
            request.TaxTreatment,
            request.Reason,
            RequireKey(),
            request.CreditConfirmation,
            cancellationToken);

    [PilotOperation]
    [HttpGet("assignment-candidates")]
    [Authorize(Policy = WorkPolicies.AssignTeam)]
    public async Task<AssignmentCandidateResponse[]> ListAssignmentCandidates(CancellationToken cancellationToken) =>
        await work.ListAssignmentCandidatesAsync(await RequireCallerAsync(cancellationToken), cancellationToken);

    [PilotOperation("search", "inProgress", "assignedToMe", "page", "pageSize", "groupBy")]
    [HttpGet("orders")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    public async Task<OrderListPageResponse> ListOrders(
        [FromQuery] string? search,
        [FromQuery] bool? inProgress,
        [FromQuery] bool? assignedToMe,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        [FromQuery] string? groupBy = null,
        [FromQuery] string? sort = null,
        [FromQuery] string? price = null,
        CancellationToken cancellationToken = default)
    {
        var caller = await RequireCallerAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(sort) || price is not null)
        {
            FieldQueryGuard.RejectHidden(caller.Permissions, "price", PermissionCatalog.ViewSellingPrice.SensitivityClass!);
            throw RequestException.Validation("price", "Prices cannot be used to sort or filter this list.");
        }

        return await work.ListOrdersAsync(
            caller,
            new OrderListQuery(search, inProgress ?? true, assignedToMe ?? false, page, pageSize, groupBy),
            cancellationToken);
    }

    [PilotOperation]
    [HttpGet("order-creations/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    public async Task<OrderCreationMatch> ResolveOrderCreation(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await creates.ResolveCreatedOrderAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [PilotOperation]
    [HttpPost("orders")]
    [Authorize(Policy = PermissionCatalog.CreateWorkCode)]
    public async Task<ActionResult<OrderResponse>> CreateOrder([FromBody] OrderBody request, CancellationToken cancellationToken)
    {
        var created = await creates.CreateAsync(await RequireCallerAsync(cancellationToken), request.ToWrite(), RequireKey(), cancellationToken);
        return Created($"/api/work/orders/{created.Id}", created);
    }

    [PilotOperation]
    [HttpGet("orders/{orderId:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    public async Task<OrderResponse> GetOrder(Guid orderId, CancellationToken cancellationToken) =>
        await views.ReadAsync(await RequireCallerAsync(cancellationToken), orderId, cancellationToken);

    [PilotOperation]
    [HttpPut("orders/{orderId:guid}")]
    [Authorize(Policy = PermissionCatalog.EditWorkCode)]
    public async Task<OrderResponse> UpdateOrder(Guid orderId, [FromBody] OrderBody request, CancellationToken cancellationToken) =>
        await details.SaveOrderAsync(await RequireCallerAsync(cancellationToken), orderId, request.ToWrite(), cancellationToken);

    [PilotOperation]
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

    [PilotOperation]
    [HttpPost("orders/{orderId:guid}/finish")]
    [Authorize(Policy = PermissionCatalog.FinishWorkCode)]
    public async Task<OrderResponse> FinishOrder(Guid orderId, [FromBody] ReasonBody request, CancellationToken cancellationToken)
    {
        var caller = await RequireCallerAsync(cancellationToken);
        await work.FinishOrderAsync(caller, orderId, request.ToWrite(), cancellationToken);
        return await views.ReadAsync(caller, orderId, cancellationToken);
    }

    [HttpPost("orders/{orderId:guid}/reopen")]
    [Authorize(Policy = PermissionCatalog.ReopenWorkCode)]
    public async Task<OrderResponse> ReopenOrder(Guid orderId, [FromBody] ReasonBody request, CancellationToken cancellationToken)
    {
        var caller = await RequireCallerAsync(cancellationToken);
        await work.ReopenOrderAsync(caller, orderId, request.ToWrite(), cancellationToken);
        return await views.ReadAsync(caller, orderId, cancellationToken);
    }

    [HttpPost("orders/{orderId:guid}/cancel")]
    [Authorize(Policy = PermissionCatalog.CancelWorkCode)]
    public async Task<OrderResponse> CancelOrder(Guid orderId, [FromBody] ReasonBody request, CancellationToken cancellationToken) =>
        await prices.CancelAsync(await RequireCallerAsync(cancellationToken), orderId, request.ToWrite(), cancellationToken);

    [HttpPost("orders/{orderId:guid}/agreed-price/credit-preview")]
    public async Task<CreditReleasePreview> PreviewOrderCredit(Guid orderId, [FromBody] AgreedPriceBody request, CancellationToken cancellationToken) =>
        await prices.PreviewAsync(
            await RequireCallerAsync(cancellationToken),
            orderId,
            request.ExpectedSequence,
            request.ExpectedOrderVersion,
            request.Amount,
            request.Currency,
            request.TaxTreatment,
            request.Reason,
            cancellationToken);

    [HttpPost("orders/{orderId:guid}/agreed-price")]
    public async Task<OrderResponse> AgreePrice(Guid orderId, [FromBody] AgreedPriceBody request, CancellationToken cancellationToken) =>
        await prices.AgreeAsync(
            await RequireCallerAsync(cancellationToken),
            orderId,
            request.ExpectedSequence,
            request.ExpectedOrderVersion,
            request.Amount,
            request.Currency,
            request.TaxTreatment,
            request.Reason,
            RequireKey(),
            request.CreditConfirmation,
            cancellationToken);

    [HttpPost("orders/{orderId:guid}/agreed-price/calculation/credit-preview")]
    public async Task<CreditReleasePreview> PreviewCalculationCredit(Guid orderId, [FromBody] AcceptCalculationBody request, CancellationToken cancellationToken) =>
        await prices.PreviewCalculationAsync(
            await RequireCallerAsync(cancellationToken),
            orderId,
            request.ExpectedSequence,
            request.ExpectedOrderVersion,
            request.CalculationResultId,
            request.OutputFieldId,
            request.TaxTreatment,
            request.Reason,
            cancellationToken);

    [HttpPost("orders/{orderId:guid}/agreed-price/calculation")]
    public async Task<OrderResponse> AcceptCalculation(Guid orderId, [FromBody] AcceptCalculationBody request, CancellationToken cancellationToken) =>
        await prices.AcceptCalculationAsync(
            await RequireCallerAsync(cancellationToken),
            orderId,
            request.ExpectedSequence,
            request.ExpectedOrderVersion,
            request.CalculationResultId,
            request.OutputFieldId,
            request.TaxTreatment,
            request.Reason,
            RequireKey(),
            request.CreditConfirmation,
            cancellationToken);

    [HttpGet("price-approvals/{idempotencyKey:guid}")]
    public async Task<AgreedPriceCommit> ResolvePriceApproval(Guid idempotencyKey, CancellationToken cancellationToken)
    {
        var caller = await RequireCallerAsync(cancellationToken);
        try
        {
            return await prices.ResolveAsync(caller, idempotencyKey, cancellationToken);
        }
        catch (RequestException exception) when (exception.StatusCode == StatusCodes.Status404NotFound)
        {
            return await projectPrices.ResolveAsync(caller, idempotencyKey, cancellationToken);
        }
    }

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

    public sealed class CalculatorTemplateLinkBody
    {
        public int Version { get; set; }

        public Guid? TemplateId { get; set; }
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

    public sealed class AcceptCalculationBody
    {
        public int ExpectedSequence { get; set; }

        public int ExpectedOrderVersion { get; set; }

        public Guid CalculationResultId { get; set; }

        public string? OutputFieldId { get; set; }

        public string? TaxTreatment { get; set; }

        public string? Reason { get; set; }

        public string? CreditConfirmation { get; set; }
    }

    public sealed class AgreedPriceBody
    {
        public int ExpectedSequence { get; set; }

        public int ExpectedOrderVersion { get; set; }

        public decimal Amount { get; set; }

        public string? Currency { get; set; }

        public string? TaxTreatment { get; set; }

        public string? Reason { get; set; }

        public string? CreditConfirmation { get; set; }
    }

    public sealed class ProjectAgreedPriceBody
    {
        public int ExpectedSequence { get; set; }

        public int ExpectedProjectVersion { get; set; }

        public decimal Amount { get; set; }

        public string? Currency { get; set; }

        public string? TaxTreatment { get; set; }

        public string? Reason { get; set; }

        public string? CreditConfirmation { get; set; }
    }

    public sealed class ReasonBody
    {
        public string? Reason { get; set; }

        public int Version { get; set; }

        public ReasonWrite ToWrite() => new(Reason, Version);
    }
}
