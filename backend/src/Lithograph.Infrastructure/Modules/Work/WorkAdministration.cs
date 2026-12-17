using System.Globalization;
using Lithograph.Application.Coordination;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Company;
using Lithograph.Domain.Modules.Partners;
using Lithograph.Domain.Modules.People;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lithograph.Infrastructure.Modules.Work;

internal static class PilotOrders
{
    // Apply before counts, paging, lookup or mutation, including file-owner lookups.
    internal static IQueryable<WorkOrder> Orders(this WorkTrackingPilot pilot, IQueryable<WorkOrder> orders) =>
        pilot.Enabled ? orders.Where(order => order.Kind == WorkKinds.Standalone && order.ProjectId == null) : orders;
}

public sealed partial class WorkAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    TimeProvider clock,
    IOptions<WorkLimitOptions> limits,
    IAgreedPriceFault priceFaults,
    WorkTrackingPilot pilot) : IWorkAdministration
{
    public async Task<OrderTypeResponse> CreateOrderTypeAsync(Caller actor, OrderTypeWrite request, CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.ManageOrderTypes.Code);
        RejectCalculator(request.CalculatorTemplateId);
        var name = WorkFields.CleanOrderTypeName(request.Name);
        var created = await runner.RunAsync(async (context, token) =>
        {
            var orderType = new OrderType
            {
                Id = Guid.CreateVersion7(),
                Name = name,
                IsActive = request.IsActive,
                CalculatorTemplateId = null,
                Version = 1,
                CreatedAt = context.UtcNow,
                UpdatedAt = context.UtcNow,
            };
            db.OrderTypes.Add(orderType);
            await context.FlushAsync(ModuleNames.Work, token);
            return orderType.Id;
        }, cancellationToken);
        return await GetOrderTypeAsync(created, cancellationToken);
    }

    public async Task<OrderTypeResponse[]> ListOrderTypesAsync(CancellationToken cancellationToken = default)
    {
        var types = await db.OrderTypes.AsNoTracking().OrderBy(type => type.Name).ThenBy(type => type.Id).ToListAsync(cancellationToken);
        return types.Select(ToOrderType).ToArray();
    }

    public async Task<OrderTypeResponse> UpdateOrderTypeAsync(Caller actor, Guid orderTypeId, OrderTypeWrite request, CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.ManageOrderTypes.Code);
        RejectCalculator(request.CalculatorTemplateId);
        var name = WorkFields.CleanOrderTypeName(request.Name);
        var version = request.Version ?? throw RequestException.Validation("version", "Reload this record before saving.");
        await SaveAsync(async (context, token) =>
        {
            await context.AcquireAsync(WorkAdvisoryLocks.OrderType(orderTypeId), token);
            var orderType = await db.OrderTypes.SingleOrDefaultAsync(candidate => candidate.Id == orderTypeId, token) ?? throw NotFound("order type");
            if (orderType.Version != version)
            {
                throw Conflict();
            }

            if (orderType.Name == name && orderType.IsActive == request.IsActive)
            {
                return;
            }

            orderType.Name = name;
            orderType.IsActive = request.IsActive;
            orderType.Version += 1;
            orderType.UpdatedAt = context.UtcNow;
            await context.FlushAsync(ModuleNames.Work, token);
        }, cancellationToken);
        return await GetOrderTypeAsync(orderTypeId, cancellationToken);
    }

    public async Task<OrderTypeResponse> AssignCalculatorTemplateAsync(
        ICommandContext context,
        Caller actor,
        Guid orderTypeId,
        int expectedVersion,
        Guid? templateId,
        CancellationToken cancellationToken = default)
    {
        if (!actor.Permissions.Contains(PermissionCatalog.DesignTemplatesCode))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission for this action.", StatusCodes.Status403Forbidden);
        }

        await context.AcquireAsync(WorkAdvisoryLocks.OrderType(orderTypeId), cancellationToken);
        var orderType = await db.OrderTypes.SingleOrDefaultAsync(candidate => candidate.Id == orderTypeId, cancellationToken) ?? throw NotFound("order type");
        if (orderType.Version != expectedVersion)
        {
            throw Conflict();
        }

        if (orderType.CalculatorTemplateId == templateId)
        {
            return ToOrderType(orderType);
        }

        orderType.CalculatorTemplateId = templateId;
        orderType.Version += 1;
        orderType.UpdatedAt = context.UtcNow;
        await context.FlushAsync(ModuleNames.Work, cancellationToken);
        return ToOrderType(orderType);
    }

    public string FingerprintProjectCreate(ProjectWrite request) => ProjectFingerprint(request);

    public async Task<StagedProjectCreate> StageProjectCreateAsync(
        ICommandContext context,
        Caller actor,
        ProjectWrite request,
        CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.CreateWork.Code);
        var draft = WorkFields.CleanProjectWrite(request, creating: true, limits.Value.MaxImages);
        if (draft.Images is { Length: > 0 })
        {
            await LockImagesAsync(context, null, null, draft.Images, cancellationToken);
        }

        await RequireActiveClientAsync(draft.CustomerKind, draft.CustomerId, cancellationToken);
        await RequireRepresentativeAsync(draft.CustomerKind, draft.CustomerId, draft.RepresentativeContactId, null, cancellationToken);
        var team = draft.Team ?? [];
        await RequireEmployeesAsync(team, NoExistingAssignments, cancellationToken);
        var (companyId, contactId) = CustomerColumns.Split(draft.CustomerKind, draft.CustomerId);
        var project = new Project
        {
            Id = Guid.CreateVersion7(),
            ReferenceNumber = await NextReferenceAsync(context, ReferenceKind.Project, cancellationToken),
            CustomerCompanyId = companyId,
            CustomerContactId = contactId,
            RepresentativeContactId = draft.RepresentativeContactId,
            Title = draft.Title,
            Description = draft.Description,
            Deadline = draft.Deadline,
            IsUrgent = draft.IsUrgent,
            Version = 1,
            CreatedAt = context.UtcNow,
            UpdatedAt = context.UtcNow,
            CreatedByUserId = actor.UserId,
        };
        db.Projects.Add(project);
        AddTeam(null, project.Id, team);
        if (draft.Folders is not null)
        {
            AddFolders(null, project.Id, draft.Folders);
        }

        var images = draft.Images is null ? ImageCommit.None : ReplaceImages([], draft.Images, null, project.Id);
        AddActivity(null, project.Id, actor.UserId, WorkActions.Created, $"Created {project.ReferenceNumber}.", context.UtcNow);
        await context.FlushAsync(ModuleNames.Work, cancellationToken);
        return new StagedProjectCreate(project.Id, images);
    }

    public Task<ProjectResponse> GetProjectAsync(Guid projectId, CancellationToken cancellationToken = default) =>
        ReadCoherently(token => ReadProjectAsync(projectId, token), cancellationToken);

    public async Task<ImageCommit> ApplyProjectUpdateAsync(
        ICommandContext context,
        Caller actor,
        Guid projectId,
        ProjectWrite request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            Require(actor, PermissionCatalog.EditWork.Code);
            var draft = WorkFields.CleanProjectWrite(request, creating: false, limits.Value.MaxImages);
            var version = request.Version ?? throw RequestException.Validation("version", "Reload this record before saving.");
            if (draft.Images is not null)
            {
                await LockImagesAsync(context, null, projectId, draft.Images, cancellationToken);
            }

            var project = await db.Projects.SingleOrDefaultAsync(candidate => candidate.Id == projectId, cancellationToken) ?? throw NotFound("project");
            await LockTrackedProjectAsync(context, project, cancellationToken);
            if (project.Version != version)
            {
                throw Conflict();
            }

            var customerKind = project.CustomerCompanyId is not null ? CustomerParty.Company : CustomerParty.Contact;
            var customerId = (project.CustomerCompanyId ?? project.CustomerContactId)!.Value;
            RejectRelationshipEdit(request.CustomerId, request.CustomerKind, customerId, customerKind, null, null, null, null);
            RequireOpen(project.WorkFinishedAt, project.CancelledAt);
            await RequireRepresentativeAsync(customerKind, customerId, draft.RepresentativeContactId, project.RepresentativeContactId, cancellationToken);
            var currentTeam = await LoadSlotsAsync(project.Id, null, cancellationToken);
            var nextTeam = draft.Team ?? currentTeam;
            await RequireEmployeesAsync(nextTeam, currentTeam.Select(slot => (slot.Role, slot.EmployeeId)).ToHashSet(), cancellationToken);
            List<FolderLink> storedFolders = [];
            if (draft.Folders is not null)
            {
                storedFolders = await db.FolderLinks
                    .Where(link => link.ProjectId == project.Id)
                    .OrderBy(link => link.SortOrder)
                    .ThenBy(link => link.Id)
                    .ToListAsync(cancellationToken);
            }

            var currentFolders = storedFolders.Select(link => new FolderSlot(link.Label, link.FolderPath, link.FileName)).ToArray();
            var foldersChanged = draft.Folders is not null && !draft.Folders.SequenceEqual(currentFolders);
            List<ImageAttachment> storedImages = [];
            var imagesChanged = false;
            if (draft.Images is not null)
            {
                storedImages = await LoadImagesAsync(null, project.Id, cancellationToken);
                imagesChanged = !storedImages.Select(image => image.FileId).SequenceEqual(draft.Images);
            }

            if (SameProject(project, draft, currentTeam, nextTeam) && !foldersChanged && !imagesChanged)
            {
                return ImageCommit.None;
            }

            var changes = ProjectChanges(project, draft, currentTeam, nextTeam, foldersChanged, imagesChanged);
            project.Title = draft.Title;
            project.Description = draft.Description;
            project.Deadline = draft.Deadline;
            project.IsUrgent = draft.IsUrgent;
            project.RepresentativeContactId = draft.RepresentativeContactId;
            project.Version += 1;
            project.UpdatedAt = context.UtcNow;
            if (!SameTeam(currentTeam, nextTeam))
            {
                await ReplaceTeamAsync(context, project.Id, null, nextTeam, cancellationToken);
            }

            if (foldersChanged)
            {
                db.FolderLinks.RemoveRange(storedFolders);
                AddFolders(null, project.Id, draft.Folders!);
            }

            var images = imagesChanged ? ReplaceImages(storedImages, draft.Images!, null, project.Id) : ImageCommit.None;
            AddActivity(null, project.Id, actor.UserId, WorkActions.Updated, changes, context.UtcNow);
            await context.FlushAsync(ModuleNames.Work, cancellationToken);
            return images;
        }
        catch (DbUpdateConcurrencyException)
        {
            throw Conflict();
        }
    }

    public async Task<ProjectResponse> FinishProjectAsync(Caller actor, Guid projectId, ReasonWrite request, CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.FinishWork.Code);
        await SaveAsync(async (context, token) =>
        {
            var project = await db.Projects.SingleOrDefaultAsync(candidate => candidate.Id == projectId, token) ?? throw NotFound("project");
            await LockTrackedProjectAsync(context, project, token);
            if (project.Version != request.Version)
            {
                throw Conflict();
            }

            if (project.CancelledAt is not null)
            {
                throw RequestException.Validation("projectId", "Cancelled work cannot be finished.");
            }

            if (project.WorkFinishedAt is not null)
            {
                throw RequestException.Validation("projectId", "This work is already finished.");
            }

            var children = await db.WorkOrders.AsNoTracking()
                .Where(order => order.ProjectId == projectId)
                .Select(order => new { order.WorkFinishedAt, order.CancelledAt })
                .ToListAsync(token);
            if (children.Any(order => order.CancelledAt is null && order.WorkFinishedAt is null))
            {
                throw RequestException.Validation("projectId", WorkText.FinishOpenChildren);
            }

            project.WorkFinishedAt = context.UtcNow;
            project.Version += 1;
            project.UpdatedAt = context.UtcNow;
            AddActivity(null, project.Id, actor.UserId, WorkActions.Finished, "Finished the work.", context.UtcNow);
            await context.FlushAsync(ModuleNames.Work, token);
        }, cancellationToken);
        return await ReadProjectAsync(projectId, cancellationToken);
    }

    public Task<ProjectResponse> ReopenProjectAsync(Caller actor, Guid projectId, ReasonWrite request, CancellationToken cancellationToken = default) =>
        ChangeProjectAsync(actor, projectId, request, PermissionCatalog.ReopenWork.Code, true, static (project, reason, _, _) =>
        {
            if (project.CancelledAt is not null)
            {
                throw RequestException.Validation("projectId", "Cancelled work cannot be reopened.");
            }

            if (project.WorkFinishedAt is null)
            {
                throw RequestException.Validation("projectId", "Only finished work can be reopened.");
            }

            project.WorkFinishedAt = null;
            return (WorkActions.Reopened, $"Reopened the work to In production. {reason}");
        }, cancellationToken);

    public string FingerprintOrderCreate(OrderWrite request) => OrderFingerprint(request);

    public async Task<StagedOrderCreate> StageOrderCreateAsync(
        ICommandContext context,
        Caller actor,
        OrderWrite request,
        CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.CreateWork.Code);
        var draft = WorkFields.CleanOrderWrite(request, creating: true, limits.Value.MaxImages);
        if (draft.Images is { Length: > 0 })
        {
            await LockImagesAsync(context, null, null, draft.Images, cancellationToken);
        }

        await RequireActiveOrderTypeAsync(draft.OrderTypeId, null, cancellationToken);
        Guid? customerCompany = null;
        Guid? customerContact = null;
        Project? parent = null;
        TeamSlot[] team;
        if (draft.Kind == WorkKinds.Project)
        {
            parent = await db.Projects.SingleOrDefaultAsync(candidate => candidate.Id == draft.ProjectId, cancellationToken)
                ?? throw RequestException.Validation("projectId", "Choose a project.");
            if (parent.CancelledAt is not null)
            {
                throw RequestException.Validation("projectId", "Choose an open project.");
            }

            var customerKind = parent.CustomerCompanyId is not null ? CustomerParty.Company : CustomerParty.Contact;
            var customerId = (parent.CustomerCompanyId ?? parent.CustomerContactId)!.Value;
            await RequireRepresentativeAsync(customerKind, customerId, draft.RepresentativeContactId, null, cancellationToken);
            team = draft.Team ?? await ActiveProjectTeamAsync(parent.Id, cancellationToken);
        }
        else
        {
            await RequireActiveClientAsync(draft.CustomerKind!, draft.CustomerId!.Value, cancellationToken);
            await RequireRepresentativeAsync(draft.CustomerKind!, draft.CustomerId!.Value, draft.RepresentativeContactId, null, cancellationToken);
            (customerCompany, customerContact) = CustomerColumns.Split(draft.CustomerKind!, draft.CustomerId!.Value);
            team = draft.Team ?? [];
        }

        await RequireEmployeesAsync(team, NoExistingAssignments, cancellationToken);
        var referenceNumber = await NextReferenceAsync(context, ReferenceKind.Order, cancellationToken);
        if (parent is not null)
        {
            await LockTrackedProjectAsync(context, parent, cancellationToken);
            if (parent.CancelledAt is not null)
            {
                throw RequestException.Validation("projectId", "Choose an open project.");
            }

            if (parent.WorkFinishedAt is not null)
            {
                parent.WorkFinishedAt = null;
                parent.Version += 1;
                parent.UpdatedAt = context.UtcNow;
                AddActivity(null, parent.Id, actor.UserId, WorkActions.Reopened, WorkText.ProjectReopenedForNewOrder, context.UtcNow);
            }
        }

        var order = new WorkOrder
        {
            Id = Guid.CreateVersion7(),
            ReferenceNumber = referenceNumber,
            Kind = draft.Kind,
            ProjectId = draft.ProjectId,
            CustomerCompanyId = customerCompany,
            CustomerContactId = customerContact,
            RepresentativeContactId = draft.RepresentativeContactId,
            OrderTypeId = draft.OrderTypeId,
            Title = draft.Title,
            Description = draft.Description,
            Quantity = draft.Quantity,
            WorkState = draft.WorkState,
            Deadline = draft.Deadline,
            IsUrgent = draft.IsUrgent,
            Version = 1,
            CreatedAt = context.UtcNow,
            UpdatedAt = context.UtcNow,
            CreatedByUserId = actor.UserId,
        };
        db.WorkOrders.Add(order);
        AddTeam(order.Id, null, team);
            if (draft.Folders is not null)
            {
                AddFolders(order.Id, null, draft.Folders);
            }

        var images = draft.Images is null ? ImageCommit.None : ReplaceImages([], draft.Images, order.Id, null);
        if (draft.Checklist is not null)
        {
            var checklist = await PrepareChecklistAsync(order.Id, draft.Checklist, cancellationToken);
            if (checklist.Changed)
            {
                StageChecklist(order.Id, checklist);
            }
        }

        var createdSummary = draft.RepresentativeContactId is null
            ? $"Created {order.ReferenceNumber}."
            : $"Created {order.ReferenceNumber}. Representative set.";
        AddActivity(order.Id, null, actor.UserId, WorkActions.Created, createdSummary, context.UtcNow);
        await context.FlushAsync(ModuleNames.Work, cancellationToken);
        return new StagedOrderCreate(order.Id, images);
    }

    public Task<OrderResponse> GetOrderAsync(Caller actor, Guid orderId, CancellationToken cancellationToken = default) =>
        ReadCoherently(token => ReadOrderForActorAsync(actor, orderId, token), cancellationToken);

    private async Task<OrderResponse> ReadOrderForActorAsync(Caller actor, Guid orderId, CancellationToken cancellationToken)
    {
        var order = await ReadOrderAsync(orderId, cancellationToken);
        if (pilot.Enabled || !FieldProjection.CanSee(actor.Permissions, PermissionCatalog.ViewSellingPrice.SensitivityClass!))
        {
            return order;
        }

        var history = await db.AgreedPriceVersions.AsNoTracking()
            .Where(version => version.OrderId == orderId)
            .OrderBy(version => version.Sequence)
            .Select(version => new AgreedPriceVersionResponse(
                version.Id,
                version.Sequence,
                version.Amount,
                version.Currency,
                version.TaxTreatment,
                version.Reason,
                version.AgreedAt,
                version.SourceKind,
                version.CalculationResultId,
                version.OutputFieldId))
            .ToArrayAsync(cancellationToken);
        if (history.Length == 0)
        {
            return order;
        }

        var current = history[^1];
        return order with
        {
            AgreedPrice = new AgreedPriceResponse(
                current.Sequence,
                current.Amount,
                current.Currency,
                current.TaxTreatment,
                false,
                history),
        };
    }

    public async Task<AssignmentCandidateResponse[]> ListAssignmentCandidatesAsync(Caller actor, CancellationToken cancellationToken = default)
    {
        if (!actor.Permissions.Contains(PermissionCatalog.EditWork.Code)
            && !actor.Permissions.Contains(PermissionCatalog.CreateWork.Code))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission for this action.", StatusCodes.Status403Forbidden);
        }

        return await db.Employees.AsNoTracking()
            .Where(employee => employee.IsActive)
            .OrderBy(employee => employee.FullName)
            .ThenBy(employee => employee.Id)
            .Select(employee => new AssignmentCandidateResponse(employee.Id, employee.FullName, employee.Initials, employee.AvatarColor))
            .ToArrayAsync(cancellationToken);
    }

    public async Task<ImageCommit> ApplyOrderUpdateAsync(
        ICommandContext context,
        Caller actor,
        Guid orderId,
        OrderWrite request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            Require(actor, PermissionCatalog.EditWork.Code);
            pilot.RejectIf(request.Kind is not (null or WorkKinds.Standalone) || request.ProjectId is not null);
            var draft = WorkFields.CleanOrderWrite(request, creating: false, limits.Value.MaxImages);
            var version = request.Version ?? throw RequestException.Validation("version", "Reload this record before saving.");
            if (draft.Images is not null)
            {
                await LockImagesAsync(context, orderId, null, draft.Images, cancellationToken);
            }

            var order = await pilot.Orders(db.WorkOrders).SingleOrDefaultAsync(candidate => candidate.Id == orderId, cancellationToken) ?? throw NotFound("order");
            await LockTrackedOrderAsync(context, order, cancellationToken);
            if (order.Version != version)
            {
                throw Conflict();
            }

            var customerKind = order.Kind == WorkKinds.Project
                ? await ProjectCustomerKindAsync(order.ProjectId!.Value, cancellationToken)
                : order.CustomerCompanyId is not null ? CustomerParty.Company : CustomerParty.Contact;
            var customerId = order.Kind == WorkKinds.Project
                ? await ProjectCustomerIdAsync(order.ProjectId!.Value, cancellationToken)
                : (order.CustomerCompanyId ?? order.CustomerContactId)!.Value;
            RejectRelationshipEdit(
                request.CustomerId,
                request.CustomerKind,
                customerId,
                customerKind,
                request.Kind,
                order.Kind,
                request.ProjectId,
                order.ProjectId);
            RequireOpen(order.WorkFinishedAt, order.CancelledAt);
            await RequireActiveOrderTypeAsync(draft.OrderTypeId, order.OrderTypeId, cancellationToken);
            await RequireRepresentativeAsync(customerKind, customerId, draft.RepresentativeContactId, order.RepresentativeContactId, cancellationToken);
            var currentTeam = await LoadSlotsAsync(null, order.Id, cancellationToken);
            var nextTeam = draft.Team ?? currentTeam;
            await RequireEmployeesAsync(nextTeam, currentTeam.Select(slot => (slot.Role, slot.EmployeeId)).ToHashSet(), cancellationToken);
            List<FolderLink> storedFolders = [];
            if (draft.Folders is not null)
            {
                storedFolders = await db.FolderLinks
                    .Where(link => link.OrderId == order.Id)
                    .OrderBy(link => link.SortOrder)
                    .ThenBy(link => link.Id)
                    .ToListAsync(cancellationToken);
            }

            var currentFolders = storedFolders.Select(link => new FolderSlot(link.Label, link.FolderPath, link.FileName)).ToArray();
            var foldersChanged = draft.Folders is not null && !draft.Folders.SequenceEqual(currentFolders);
            List<ImageAttachment> storedImages = [];
            var imagesChanged = false;
            if (draft.Images is not null)
            {
                storedImages = await LoadImagesAsync(order.Id, null, cancellationToken);
                imagesChanged = !storedImages.Select(image => image.FileId).SequenceEqual(draft.Images);
            }

            var checklist = await PrepareChecklistAsync(order.Id, draft.Checklist, cancellationToken);
            if (SameOrder(order, draft, currentTeam, nextTeam) && !foldersChanged && !imagesChanged && !checklist.Changed)
            {
                return ImageCommit.None;
            }

            var changes = OrderChanges(order, draft, currentTeam, nextTeam, foldersChanged, imagesChanged, checklist.Changed, checklist.Removed);
            order.OrderTypeId = draft.OrderTypeId;
            order.Title = draft.Title;
            order.Description = draft.Description;
            order.Quantity = draft.Quantity;
            order.WorkState = draft.WorkState;
            order.Deadline = draft.Deadline;
            order.IsUrgent = draft.IsUrgent;
            order.RepresentativeContactId = draft.RepresentativeContactId;
            order.Version += 1;
            order.UpdatedAt = context.UtcNow;
            if (!SameTeam(currentTeam, nextTeam))
            {
                await ReplaceTeamAsync(context, null, order.Id, nextTeam, cancellationToken);
            }

            if (foldersChanged)
            {
                db.FolderLinks.RemoveRange(storedFolders);
                AddFolders(order.Id, null, draft.Folders!);
            }

            var images = imagesChanged ? ReplaceImages(storedImages, draft.Images!, order.Id, null) : ImageCommit.None;
            List<ChecklistItem> removedChecklist = checklist.Changed ? StageChecklist(order.Id, checklist) : [];
            AddActivity(order.Id, null, actor.UserId, WorkActions.Updated, changes, context.UtcNow);
            if (removedChecklist.Count > 0)
            {
                await context.FlushAsync(ModuleNames.Work, cancellationToken);
                db.ChecklistItems.RemoveRange(removedChecklist);
            }

            await context.FlushAsync(ModuleNames.Work, cancellationToken);
            return images;
        }
        catch (DbUpdateConcurrencyException)
        {
            throw Conflict();
        }
    }

    public Task<OrderResponse> FinishOrderAsync(Caller actor, Guid orderId, ReasonWrite request, CancellationToken cancellationToken = default) =>
        ChangeOrderAsync(actor, orderId, request, PermissionCatalog.FinishWork.Code, false, static (order, _, now) =>
        {
            if (order.CancelledAt is not null)
            {
                throw RequestException.Validation("orderId", "Cancelled work cannot be finished.");
            }

            if (order.WorkFinishedAt is not null)
            {
                throw RequestException.Validation("orderId", "This work is already finished.");
            }

            order.WorkFinishedAt = now;
            return (WorkActions.Finished, "Finished the work.");
        }, cancellationToken);

    public Task<OrderResponse> ReopenOrderAsync(Caller actor, Guid orderId, ReasonWrite request, CancellationToken cancellationToken = default) =>
        ChangeOrderAsync(actor, orderId, request, PermissionCatalog.ReopenWork.Code, true, static (order, reason, _) =>
        {
            if (order.CancelledAt is not null)
            {
                throw RequestException.Validation("orderId", "Cancelled work cannot be reopened.");
            }

            if (order.WorkFinishedAt is null)
            {
                throw RequestException.Validation("orderId", "Only finished work can be reopened.");
            }

            order.WorkFinishedAt = null;
            order.WorkState = WorkText.ReopenTargetState;
            return (WorkActions.Reopened, $"Reopened the work to In production. {reason}");
        }, guardProject: true, cancellationToken: cancellationToken);

    private async Task<ProjectResponse> ChangeProjectAsync(
        Caller actor,
        Guid projectId,
        ReasonWrite request,
        string permission,
        bool requireReason,
        Func<Project, string, DateTimeOffset, CancellationToken, (string Action, string Summary)> change,
        CancellationToken cancellationToken)
    {
        Require(actor, permission);
        var reason = requireReason ? WorkFields.CleanReason(request.Reason) : string.Empty;
        await SaveAsync(async (context, token) =>
        {
            var project = await db.Projects.SingleOrDefaultAsync(candidate => candidate.Id == projectId, token) ?? throw NotFound("project");
            await LockTrackedProjectAsync(context, project, token);
            if (project.Version != request.Version)
            {
                throw Conflict();
            }

            var (action, summary) = change(project, reason, context.UtcNow, token);
            project.Version += 1;
            project.UpdatedAt = context.UtcNow;
            AddActivity(null, project.Id, actor.UserId, action, summary, context.UtcNow);
            await context.FlushAsync(ModuleNames.Work, token);
        }, cancellationToken);
        return await ReadProjectAsync(projectId, cancellationToken);
    }

    private async Task<OrderResponse> ChangeOrderAsync(
        Caller actor,
        Guid orderId,
        ReasonWrite request,
        string permission,
        bool requireReason,
        Func<WorkOrder, string, DateTimeOffset, (string Action, string Summary)> change,
        CancellationToken cancellationToken,
        bool guardProject = false)
    {
        Require(actor, permission);
        var reason = requireReason ? WorkFields.CleanReason(request.Reason) : string.Empty;
        await SaveAsync(async (context, token) =>
        {
            var order = await pilot.Orders(db.WorkOrders).SingleOrDefaultAsync(candidate => candidate.Id == orderId, token) ?? throw NotFound("order");
            await LockTrackedOrderAsync(context, order, token);
            if (order.Version != request.Version)
            {
                throw Conflict();
            }

            var (action, summary) = change(order, reason, context.UtcNow);
            order.Version += 1;
            order.UpdatedAt = context.UtcNow;
            AddActivity(order.Id, null, actor.UserId, action, summary, context.UtcNow);
            if (guardProject && order.ProjectId is Guid linkedProjectId)
            {
                if (action == WorkActions.Reopened)
                {
                    await ReturnFinishedProjectToOpenAsync(context, linkedProjectId, actor.UserId, WorkText.ProjectReopenedForReopenedOrder, token);
                }
                else if (action == WorkActions.Cancelled)
                {
                    await RejectChildCancelWhenProjectIsFinishedAsync(linkedProjectId, token);
                }
            }

            await context.FlushAsync(ModuleNames.Work, token);
        }, cancellationToken);
        return await ReadOrderAsync(orderId, cancellationToken);
    }

    private async Task ReturnFinishedProjectToOpenAsync(
        ICommandContext context,
        Guid projectId,
        Guid actorUserId,
        string summary,
        CancellationToken cancellationToken)
    {
        var project = await db.Projects.SingleAsync(candidate => candidate.Id == projectId, cancellationToken);
        if (project.CancelledAt is not null || project.WorkFinishedAt is null)
        {
            return;
        }

        project.WorkFinishedAt = null;
        project.Version += 1;
        project.UpdatedAt = context.UtcNow;
        AddActivity(null, project.Id, actorUserId, WorkActions.Reopened, summary, context.UtcNow);
    }

    private async Task RejectChildCancelWhenProjectIsFinishedAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var project = await db.Projects.AsNoTracking().SingleAsync(candidate => candidate.Id == projectId, cancellationToken);
        if (project.CancelledAt is null && project.WorkFinishedAt is not null)
        {
            throw RequestException.Validation("orderId", WorkText.CancelChildOfFinishedProject);
        }
    }

    private async Task<string> NextReferenceAsync(ICommandContext context, string kind, CancellationToken cancellationToken)
    {
        var profile = await db.CompanyProfiles.SingleAsync(cancellationToken);
        int year;
        try
        {
            year = ReferenceNumbers.Year(context.UtcNow, profile.TimeZone);
        }
        catch (TimeZoneNotFoundException)
        {
            throw RequestException.Validation("deadline", "The company time zone cannot be used for reference numbers.");
        }

        await context.AcquireAsync(WorkAdvisoryLocks.Reference(kind, year), cancellationToken);
        var counter = await db.ReferenceCounters.SingleOrDefaultAsync(candidate => candidate.Kind == kind && candidate.Year == year, cancellationToken);
        if (counter is null)
        {
            counter = new ReferenceCounter { Kind = kind, Year = year, LastValue = ReferenceNumbers.First };
            db.ReferenceCounters.Add(counter);
        }
        else
        {
            counter.LastValue += 1;
        }

        var prefix = kind == ReferenceKind.Project ? ReferenceNumbers.ProjectPrefix : ReferenceNumbers.OrderPrefix;
        return ReferenceNumbers.Format(prefix, year, counter.LastValue);
    }

    private async Task RequireActiveClientAsync(string kind, Guid id, CancellationToken cancellationToken)
    {
        if (kind == CustomerParty.Company)
        {
            var companyRow = await db.PartnerCompanies.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
            if (companyRow is not { IsClient: true, IsActive: true })
            {
                throw RequestException.Validation("customerId", "Choose an active client.");
            }

            return;
        }

        var contact = await db.Contacts.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (contact is not { IsClient: true, IsActive: true })
        {
            throw RequestException.Validation("customerId", "Choose an active client.");
        }
    }

    private async Task RequireRepresentativeAsync(
        string customerKind,
        Guid customerId,
        Guid? representativeId,
        Guid? currentRepresentativeId,
        CancellationToken cancellationToken)
    {
        if (representativeId is null)
        {
            return;
        }

        var contact = await db.Contacts.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == representativeId, cancellationToken);
        if (contact is null)
        {
            throw RequestException.Validation("representativeContactId", "Choose a contact of this company.");
        }

        if (representativeId == currentRepresentativeId)
        {
            return;
        }

        if (customerKind != CustomerParty.Company)
        {
            throw RequestException.Validation("representativeContactId", "An individual client has no separate representative.");
        }

        if (contact.CompanyId != customerId)
        {
            throw RequestException.Validation("representativeContactId", "Choose a contact of this company.");
        }

        if (!contact.IsActive)
        {
            throw RequestException.Validation("representativeContactId", "Choose an active contact.");
        }
    }

    private async Task RequireActiveOrderTypeAsync(Guid orderTypeId, Guid? currentOrderTypeId, CancellationToken cancellationToken)
    {
        var orderType = await db.OrderTypes.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == orderTypeId, cancellationToken)
            ?? throw RequestException.Validation("orderTypeId", "Choose an order type.");
        if (!orderType.IsActive && orderTypeId != currentOrderTypeId)
        {
            throw RequestException.Validation("orderTypeId", "Choose an active order type.");
        }
    }

    private async Task RequireEmployeesAsync(
        IReadOnlyList<TeamSlot> slots,
        IReadOnlySet<(string Role, Guid EmployeeId)> already,
        CancellationToken cancellationToken)
    {
        if (slots.Count == 0)
        {
            return;
        }

        var ids = slots.Select(slot => slot.EmployeeId).Distinct().ToArray();
        var employees = await db.Employees.AsNoTracking().Where(employee => ids.Contains(employee.Id)).ToListAsync(cancellationToken);
        if (employees.Count != ids.Length)
        {
            throw RequestException.Validation("team", "Choose an employee.");
        }

        var byId = employees.ToDictionary(employee => employee.Id);
        foreach (var slot in slots)
        {
            if (!already.Contains((slot.Role, slot.EmployeeId)) && !byId[slot.EmployeeId].IsActive)
            {
                throw RequestException.Validation("team", "Choose an active employee.");
            }
        }
    }

    private async Task<TeamSlot[]> ActiveProjectTeamAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var rows = await db.TeamAssignments.AsNoTracking().Where(assignment => assignment.ProjectId == projectId).ToListAsync(cancellationToken);
        var ids = rows.Select(row => row.EmployeeId).Distinct().ToArray();
        var active = await db.Employees.AsNoTracking()
            .Where(employee => employee.IsActive && ids.Contains(employee.Id))
            .Select(employee => employee.Id)
            .ToListAsync(cancellationToken);
        var activeIds = active.ToHashSet();
        return rows.Where(row => activeIds.Contains(row.EmployeeId)).Select(row => new TeamSlot(row.Role, row.EmployeeId)).ToArray();
    }

    private async Task<TeamSlot[]> LoadSlotsAsync(Guid? projectId, Guid? orderId, CancellationToken cancellationToken)
    {
        var rows = await db.TeamAssignments.AsNoTracking()
            .Where(assignment => assignment.ProjectId == projectId && assignment.OrderId == orderId)
            .ToListAsync(cancellationToken);
        return rows.Select(row => new TeamSlot(row.Role, row.EmployeeId)).ToArray();
    }

    private async Task ReplaceTeamAsync(ICommandContext context, Guid? projectId, Guid? orderId, IReadOnlyList<TeamSlot> slots, CancellationToken cancellationToken)
    {
        var existing = await db.TeamAssignments.Where(assignment => assignment.ProjectId == projectId && assignment.OrderId == orderId).ToListAsync(cancellationToken);
        if (existing.Count > 0)
        {
            db.TeamAssignments.RemoveRange(existing);
            await context.FlushAsync(ModuleNames.Work, cancellationToken);
        }

        AddTeam(orderId, projectId, slots);
    }

    private void AddTeam(Guid? orderId, Guid? projectId, IReadOnlyList<TeamSlot> slots)
    {
        foreach (var slot in slots)
        {
            db.TeamAssignments.Add(new TeamAssignment
            {
                Id = Guid.CreateVersion7(),
                OrderId = orderId,
                ProjectId = projectId,
                Role = slot.Role,
                EmployeeId = slot.EmployeeId,
            });
        }
    }

    private void AddActivity(Guid? orderId, Guid? projectId, Guid actorUserId, string action, string summary, DateTimeOffset at)
    {
        db.Activity.Add(new ActivityEntry
        {
            Id = Guid.CreateVersion7(),
            OrderId = orderId,
            ProjectId = projectId,
            ActorUserId = actorUserId,
            Action = action,
            Summary = summary.Length <= 500 ? summary : summary[..500],
            At = at,
        });
    }

    private async Task<string> ProjectCustomerKindAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var project = await db.Projects.AsNoTracking().SingleAsync(candidate => candidate.Id == projectId, cancellationToken);
        return project.CustomerCompanyId is not null ? CustomerParty.Company : CustomerParty.Contact;
    }

    private async Task<Guid> ProjectCustomerIdAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var project = await db.Projects.AsNoTracking().SingleAsync(candidate => candidate.Id == projectId, cancellationToken);
        return (project.CustomerCompanyId ?? project.CustomerContactId)!.Value;
    }

    private Task<T> ReadCoherently<T>(Func<CancellationToken, Task<T>> read, CancellationToken cancellationToken) =>
        db.Database.CurrentTransaction is null
            ? runner.ReadSnapshotAsync(read, cancellationToken)
            : read(cancellationToken);

    private async Task SaveAsync(Func<ICommandContext, CancellationToken, Task> command, CancellationToken cancellationToken)
    {
        try
        {
            await runner.RunAsync(command, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw Conflict();
        }
    }

    private async Task<OrderTypeResponse> GetOrderTypeAsync(Guid id, CancellationToken cancellationToken) =>
        ToOrderType(await db.OrderTypes.AsNoTracking().SingleAsync(type => type.Id == id, cancellationToken));

    private async Task<ProjectResponse> ReadProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == projectId, cancellationToken)
            ?? throw NotFound("project");
        var customer = await ReadCustomerAsync(project.CustomerCompanyId, project.CustomerContactId, cancellationToken);
        var representative = await ReadContactAsync(project.RepresentativeContactId, cancellationToken);
        var team = await ReadTeamAsync(project.Id, null, cancellationToken);
        var activity = await ReadActivityAsync(project.Id, null, cancellationToken);
        var state = await CustomerSettlement.ForOwnerAsync(db, project.Id, false, cancellationToken);
        var clock = await ReadCompanyClockAsync(cancellationToken);
        var counts = await CountChildrenAsync(project.Id, cancellationToken);
        return new ProjectResponse(
            project.Id,
            project.ReferenceNumber,
            customer,
            representative,
            project.Title,
            project.Description,
            project.Deadline,
            project.IsUrgent,
            project.WorkFinishedAt,
            project.CancelledAt,
            project.CancellationReason,
            state,
            DerivedWorkStatus.For(false, project.WorkFinishedAt is not null, project.CancelledAt is not null, null, state),
            project.Version,
            team,
            activity,
            await ReadImagesAsync(null, project.Id, cancellationToken),
            await ReadFoldersAsync(null, project.Id, cancellationToken),
            clock.TimeZone,
            clock.DefaultDeadlineTime,
            counts.Finished,
            counts.Unfinished,
            counts.Cancelled);
    }

    private async Task<OrderResponse> ReadOrderAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var order = await pilot.Orders(db.WorkOrders.AsNoTracking()).SingleOrDefaultAsync(candidate => candidate.Id == orderId, cancellationToken)
            ?? throw NotFound("order");
        Project? project = null;
        if (order.ProjectId is Guid projectId)
        {
            project = await db.Projects.AsNoTracking().SingleAsync(candidate => candidate.Id == projectId, cancellationToken);
        }

        var companyId = order.Kind == WorkKinds.Project ? project!.CustomerCompanyId : order.CustomerCompanyId;
        var contactId = order.Kind == WorkKinds.Project ? project!.CustomerContactId : order.CustomerContactId;
        var customer = await ReadCustomerAsync(companyId, contactId, cancellationToken);
        var representative = await ReadOrderRepresentativeAsync(order.RepresentativeContactId, companyId, cancellationToken);
        var orderType = await db.OrderTypes.AsNoTracking().SingleAsync(type => type.Id == order.OrderTypeId, cancellationToken);
        var team = await ReadTeamAsync(null, order.Id, cancellationToken);
        var activity = await ReadActivityAsync(null, order.Id, cancellationToken);
        var folders = await ReadFoldersAsync(order.Id, null, cancellationToken);
        var (timeZone, defaultDeadlineTime) = await ReadCompanyClockAsync(cancellationToken);
        var child = order.Kind == WorkKinds.Project;
        var state = pilot.Enabled ? SettlementStates.NotApplicable
            : await CustomerSettlement.ForOwnerAsync(db, order.Id, child, cancellationToken);
        return new OrderResponse(
            order.Id,
            order.ReferenceNumber,
            order.Kind,
            order.ProjectId,
            project?.ReferenceNumber,
            customer,
            representative,
            order.OrderTypeId,
            orderType.Name,
            order.Title,
            order.Description,
            order.Quantity,
            order.WorkState,
            order.WorkFinishedAt,
            order.CancelledAt,
            order.CancellationReason,
            order.Deadline,
            order.IsUrgent,
            state,
            DerivedWorkStatus.For(child, order.WorkFinishedAt is not null, order.CancelledAt is not null, order.WorkState, state),
            order.Version,
            team,
            activity,
            folders,
            timeZone,
            defaultDeadlineTime,
            await ReadImagesAsync(order.Id, null, cancellationToken),
            await ReadChecklistAsync(order.Id, cancellationToken));
    }

    private async Task<CustomerResponse> ReadCustomerAsync(Guid? companyId, Guid? contactId, CancellationToken cancellationToken)
    {
        if (companyId is Guid company)
        {
            var row = await db.PartnerCompanies.AsNoTracking().SingleAsync(candidate => candidate.Id == company, cancellationToken);
            return new CustomerResponse(CustomerParty.Company, row.Id, row.Name);
        }

        var contact = await db.Contacts.AsNoTracking().SingleAsync(candidate => candidate.Id == contactId, cancellationToken);
        return new CustomerResponse(CustomerParty.Contact, contact.Id, contact.Name);
    }

    private async Task<OrderRepresentativeResponse?> ReadOrderRepresentativeAsync(
        Guid? contactId,
        Guid? customerCompanyId,
        CancellationToken cancellationToken)
    {
        if (contactId is not Guid id)
        {
            return null;
        }

        var contact = await db.Contacts.AsNoTracking().SingleAsync(candidate => candidate.Id == id, cancellationToken);
        var linked = customerCompanyId is Guid companyId && contact.CompanyId == companyId;
        return new OrderRepresentativeResponse(CustomerParty.Contact, contact.Id, contact.Name, contact.IsActive, linked);
    }

    private async Task<CustomerResponse?> ReadContactAsync(Guid? contactId, CancellationToken cancellationToken)
    {
        if (contactId is not Guid id)
        {
            return null;
        }

        var contact = await db.Contacts.AsNoTracking().SingleAsync(candidate => candidate.Id == id, cancellationToken);
        return new CustomerResponse(CustomerParty.Contact, contact.Id, contact.Name);
    }

    private async Task<TeamMemberResponse[]> ReadTeamAsync(Guid? projectId, Guid? orderId, CancellationToken cancellationToken)
    {
        var rows = await db.TeamAssignments.AsNoTracking()
            .Where(assignment => assignment.ProjectId == projectId && assignment.OrderId == orderId)
            .ToListAsync(cancellationToken);
        var ids = rows.Select(row => row.EmployeeId).Distinct().ToArray();
        var employees = await db.Employees.AsNoTracking().Where(employee => ids.Contains(employee.Id)).ToDictionaryAsync(employee => employee.Id, cancellationToken);
        return rows
            .OrderBy(row => row.Role, StringComparer.Ordinal)
            .ThenBy(row => employees[row.EmployeeId].FullName, StringComparer.Ordinal)
            .Select(row =>
            {
                var employee = employees[row.EmployeeId];
                return new TeamMemberResponse(row.Role, row.EmployeeId, employee.FullName, employee.IsActive, employee.Initials, employee.AvatarColor);
            })
            .ToArray();
    }

    private async Task<ActivityResponse[]> ReadActivityAsync(Guid? projectId, Guid? orderId, CancellationToken cancellationToken)
    {
        var rows = await db.Activity.AsNoTracking()
            .Where(entry => entry.ProjectId == projectId && entry.OrderId == orderId)
            .Where(entry => !pilot.Enabled || entry.Action == WorkActions.Created || entry.Action == WorkActions.Updated
                || entry.Action == WorkActions.Finished || entry.Action == WorkActions.Reopened || entry.Action == WorkActions.Cancelled)
            .OrderBy(entry => entry.At)
            .ThenBy(entry => entry.Id)
            .ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            return [];
        }

        var userIds = rows.Select(entry => entry.ActorUserId).Distinct().ToArray();
        var users = await db.Users.AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, cancellationToken);
        var linked = await db.Employees.AsNoTracking()
            .Where(employee => employee.UserId != null && userIds.Contains(employee.UserId.Value))
            .ToListAsync(cancellationToken);
        var names = linked
            .GroupBy(employee => employee.UserId!.Value)
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(employee => employee.FullName, StringComparer.Ordinal).First().FullName);
        return rows.Select(entry =>
        {
            var actorName = names.TryGetValue(entry.ActorUserId, out var fullName)
                ? fullName
                : users.TryGetValue(entry.ActorUserId, out var user) ? user.Username : "Unknown user";
            return new ActivityResponse(entry.Id, entry.ActorUserId, entry.Action, entry.Summary, entry.At, actorName);
        }).ToArray();
    }

    private async Task<ChecklistPlan> PrepareChecklistAsync(Guid orderId, ChecklistSlot[]? next, CancellationToken cancellationToken)
    {
        if (next is null)
        {
            return ChecklistPlan.Unchanged;
        }

        var stored = await db.ChecklistItems.Where(item => item.OrderId == orderId).ToListAsync(cancellationToken);
        var storedIds = stored.Select(item => item.Id).ToArray();
        var assignments = storedIds.Length == 0
            ? []
            : await db.ChecklistAssignments.Where(assignment => storedIds.Contains(assignment.ChecklistItemId)).ToListAsync(cancellationToken);
        var submitted = next.Select(slot => slot.Id).ToArray();
        if (await db.ChecklistItems.AsNoTracking().AnyAsync(item => submitted.Contains(item.Id) && item.OrderId != orderId, cancellationToken))
        {
            throw RequestException.Validation("checklist", "That checklist item belongs to another order.");
        }

        await RequireChecklistEmployeesAsync(next, assignments, cancellationToken);
        if (SameChecklist(stored, assignments, next))
        {
            return ChecklistPlan.Unchanged;
        }

        var removed = stored.Any(item => !submitted.Contains(item.Id));
        return new ChecklistPlan(true, removed, next, stored, assignments);
    }

    private async Task RequireChecklistEmployeesAsync(
        ChecklistSlot[] slots,
        List<ChecklistAssignment> existing,
        CancellationToken cancellationToken)
    {
        var requested = slots.SelectMany(slot => slot.EmployeeIds).Distinct().ToArray();
        if (requested.Length == 0)
        {
            return;
        }

        var employees = await db.Employees.AsNoTracking().Where(employee => requested.Contains(employee.Id)).ToListAsync(cancellationToken);
        if (employees.Count != requested.Length)
        {
            throw RequestException.Validation("checklist", "Choose an employee.");
        }

        var byId = employees.ToDictionary(employee => employee.Id);
        var already = existing.Select(assignment => (assignment.ChecklistItemId, assignment.EmployeeId)).ToHashSet();
        foreach (var slot in slots)
        {
            foreach (var employeeId in slot.EmployeeIds)
            {
                if (!already.Contains((slot.Id, employeeId)) && !byId[employeeId].IsActive)
                {
                    throw RequestException.Validation("checklist", "Choose an active employee.");
                }
            }
        }
    }

    private static bool SameChecklist(List<ChecklistItem> stored, List<ChecklistAssignment> assignments, ChecklistSlot[] next)
    {
        if (stored.Count != next.Length)
        {
            return false;
        }

        var byId = stored.ToDictionary(item => item.Id);
        var assigned = assignments
            .GroupBy(assignment => assignment.ChecklistItemId)
            .ToDictionary(
                group => group.Key,
                group => group.Select(assignment => assignment.EmployeeId).OrderBy(id => id).ToArray());
        foreach (var slot in next)
        {
            if (!byId.TryGetValue(slot.Id, out var item))
            {
                return false;
            }

            var currentEmployees = assigned.GetValueOrDefault(slot.Id) ?? [];
            var nextEmployees = slot.EmployeeIds.OrderBy(id => id).ToArray();
            if (item.ParentId != slot.ParentId
                || item.SortOrder != slot.SortOrder
                || item.Text != slot.Text
                || item.Completed != slot.Completed
                || item.Notes != slot.Notes
                || item.FolderPath != slot.FolderPath
                || item.FileName != slot.FileName
                || !currentEmployees.SequenceEqual(nextEmployees))
            {
                return false;
            }
        }

        return true;
    }

    private List<ChecklistItem> StageChecklist(Guid orderId, ChecklistPlan plan)
    {
        var nextIds = plan.Next.Select(slot => slot.Id).ToHashSet();
        var storedById = plan.Stored.ToDictionary(item => item.Id);
        var removed = plan.Stored.Where(item => !nextIds.Contains(item.Id)).ToList();
        var nextPairs = plan.Next.SelectMany(slot => slot.EmployeeIds.Select(employeeId => (slot.Id, employeeId))).ToHashSet();
        foreach (var assignment in plan.Assignments)
        {
            if (!nextPairs.Contains((assignment.ChecklistItemId, assignment.EmployeeId)))
            {
                db.ChecklistAssignments.Remove(assignment);
            }
        }

        foreach (var item in removed)
        {
            item.ParentId = null;
        }

        foreach (var slot in plan.Next)
        {
            if (!storedById.TryGetValue(slot.Id, out var item))
            {
                continue;
            }

            item.ParentId = slot.ParentId;
            item.SortOrder = slot.SortOrder;
            item.Text = slot.Text;
            item.Completed = slot.Completed;
            item.Notes = slot.Notes;
            item.FolderPath = slot.FolderPath;
            item.FileName = slot.FileName;
        }

        foreach (var slot in plan.Next.Where(slot => !storedById.ContainsKey(slot.Id)).OrderBy(slot => ChecklistDepth(slot, plan.Next)))
        {
            db.ChecklistItems.Add(new ChecklistItem
            {
                Id = slot.Id,
                OrderId = orderId,
                ParentId = slot.ParentId,
                SortOrder = slot.SortOrder,
                Text = slot.Text,
                Completed = slot.Completed,
                Notes = slot.Notes,
                FolderPath = slot.FolderPath,
                FileName = slot.FileName,
            });
        }

        var existingPairs = plan.Assignments.Select(assignment => (assignment.ChecklistItemId, assignment.EmployeeId)).ToHashSet();
        foreach (var slot in plan.Next)
        {
            foreach (var employeeId in slot.EmployeeIds)
            {
                if (existingPairs.Contains((slot.Id, employeeId)))
                {
                    continue;
                }

                db.ChecklistAssignments.Add(new ChecklistAssignment
                {
                    Id = Guid.CreateVersion7(),
                    ChecklistItemId = slot.Id,
                    EmployeeId = employeeId,
                });
            }
        }

        return removed;
    }

    private static int ChecklistDepth(ChecklistSlot slot, IReadOnlyList<ChecklistSlot> all)
    {
        var depth = 1;
        var parent = slot.ParentId;
        var guard = 0;
        while (parent is Guid parentId && guard < ChecklistRules.MaxDepth)
        {
            depth++;
            guard++;
            parent = all.First(candidate => candidate.Id == parentId).ParentId;
        }

        return depth;
    }

    private async Task<ChecklistItemResponse[]> ReadChecklistAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var items = await db.ChecklistItems.AsNoTracking()
            .Where(item => item.OrderId == orderId)
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.Id)
            .ToListAsync(cancellationToken);
        if (items.Count == 0)
        {
            return [];
        }

        var ids = items.Select(item => item.Id).ToArray();
        var rows = await (
            from assignment in db.ChecklistAssignments.AsNoTracking()
            join employee in db.Employees.AsNoTracking() on assignment.EmployeeId equals employee.Id
            where ids.Contains(assignment.ChecklistItemId)
            select new
            {
                assignment.ChecklistItemId,
                employee.Id,
                employee.FullName,
                employee.Initials,
                employee.AvatarColor,
                employee.IsActive,
            }).ToListAsync(cancellationToken);
        var grouped = rows
            .GroupBy(row => row.ChecklistItemId)
            .ToDictionary(
                group => group.Key,
                group => group
                    .OrderBy(row => row.FullName, StringComparer.Ordinal)
                    .Select(row => new ChecklistAssigneeResponse(row.Id, row.FullName, row.Initials, row.AvatarColor, row.IsActive))
                    .ToArray());
        return items.Select(item => new ChecklistItemResponse(
            item.Id,
            item.ParentId,
            item.SortOrder,
            item.Text,
            item.Completed,
            item.Notes,
            item.FolderPath,
            item.FileName,
            grouped.GetValueOrDefault(item.Id) ?? [])).ToArray();
    }

    private sealed record ChecklistPlan(
        bool Changed,
        bool Removed,
        ChecklistSlot[] Next,
        List<ChecklistItem> Stored,
        List<ChecklistAssignment> Assignments)
    {
        public static ChecklistPlan Unchanged { get; } = new(false, false, [], [], []);
    }

    private async Task<FolderLinkResponse[]> ReadFoldersAsync(Guid? orderId, Guid? projectId, CancellationToken cancellationToken)
    {
        var rows = await db.FolderLinks.AsNoTracking()
            .Where(link => link.OrderId == orderId && link.ProjectId == projectId)
            .OrderBy(link => link.SortOrder)
            .ThenBy(link => link.Id)
            .ToListAsync(cancellationToken);
        return rows.Select(link => new FolderLinkResponse(link.Id, link.Label, link.FolderPath, link.FileName, link.SortOrder)).ToArray();
    }

    private async Task<(string TimeZone, string DefaultDeadlineTime)> ReadCompanyClockAsync(CancellationToken cancellationToken)
    {
        var profile = await db.CompanyProfiles.AsNoTracking()
            .Select(row => new { row.TimeZone, row.DefaultDeadline })
            .SingleOrDefaultAsync(cancellationToken);
        if (profile is null)
        {
            return (CompanyRules.DefaultTimeZone, CompanyRules.DefaultDeadline.ToString("HH:mm", CultureInfo.InvariantCulture));
        }

        return (profile.TimeZone, profile.DefaultDeadline.ToString("HH:mm", CultureInfo.InvariantCulture));
    }

    private void AddFolders(Guid? orderId, Guid? projectId, IReadOnlyList<FolderSlot> folders)
    {
        for (var index = 0; index < folders.Count; index++)
        {
            var folder = folders[index];
            db.FolderLinks.Add(new FolderLink
            {
                Id = Guid.CreateVersion7(),
                OrderId = orderId,
                ProjectId = projectId,
                Label = folder.Label,
                FolderPath = folder.FolderPath,
                FileName = folder.FileName,
                SortOrder = index,
            });
        }
    }

    private static void RejectRelationshipEdit(
        Guid? requestedCustomerId,
        string? requestedCustomerKind,
        Guid currentCustomerId,
        string currentCustomerKind,
        string? requestedKind,
        string? currentKind,
        Guid? requestedProjectId,
        Guid? currentProjectId)
    {
        var customerMoved = requestedCustomerId is Guid customer && customer != currentCustomerId;
        var customerKindMoved = !string.IsNullOrWhiteSpace(requestedCustomerKind) && requestedCustomerKind != currentCustomerKind;
        var kindMoved = !string.IsNullOrWhiteSpace(requestedKind) && currentKind is not null && requestedKind != currentKind;
        var projectMoved = requestedProjectId is Guid project && project != currentProjectId;
        var projectCleared = currentProjectId is not null && requestedProjectId is null && requestedKind == WorkKinds.Standalone;
        if (customerMoved || customerKindMoved || kindMoved || projectMoved || projectCleared)
        {
            throw RequestException.Validation("customerId", "The client and the standalone or project relationship cannot be changed here.");
        }
    }

    private static void RejectCalculator(Guid? calculatorTemplateId)
    {
        if (calculatorTemplateId is not null)
        {
            throw RequestException.Validation("calculatorTemplateId", "Calculator binding is not available yet.");
        }
    }

    private static bool SameProject(Project project, CleanProject draft, TeamSlot[] current, TeamSlot[] next) =>
        project.Title == draft.Title
        && project.Description == draft.Description
        && project.Deadline == draft.Deadline
        && project.IsUrgent == draft.IsUrgent
        && project.RepresentativeContactId == draft.RepresentativeContactId
        && SameTeam(current, next);

    private static bool SameOrder(WorkOrder order, CleanOrder draft, TeamSlot[] current, TeamSlot[] next) =>
        order.Title == draft.Title
        && order.Description == draft.Description
        && order.Quantity == draft.Quantity
        && order.WorkState == draft.WorkState
        && order.Deadline == draft.Deadline
        && order.IsUrgent == draft.IsUrgent
        && order.OrderTypeId == draft.OrderTypeId
        && order.RepresentativeContactId == draft.RepresentativeContactId
        && SameTeam(current, next);

    private static bool SameTeam(TeamSlot[] current, TeamSlot[] next) =>
        current.OrderBy(slot => slot.Role).ThenBy(slot => slot.EmployeeId).SequenceEqual(
            next.OrderBy(slot => slot.Role).ThenBy(slot => slot.EmployeeId));

    private static string ProjectChanges(Project project, CleanProject draft, TeamSlot[] current, TeamSlot[] next, bool foldersChanged, bool imagesChanged)
    {
        var changes = new List<string>();
        if (project.Title != draft.Title)
        {
            changes.Add("title");
        }

        if (project.Description != draft.Description)
        {
            changes.Add("description");
        }

        if (project.Deadline != draft.Deadline)
        {
            changes.Add("deadline");
        }

        if (project.IsUrgent != draft.IsUrgent)
        {
            changes.Add("urgency");
        }

        if (project.RepresentativeContactId != draft.RepresentativeContactId)
        {
            changes.Add("representative");
        }

        if (!SameTeam(current, next))
        {
            changes.Add("team");
        }

        if (foldersChanged)
        {
            changes.Add("folder links");
        }

        if (imagesChanged)
        {
            changes.Add("images");
        }

        return "Updated " + string.Join(", ", changes) + ".";
    }

    private static string OrderChanges(
        WorkOrder order,
        CleanOrder draft,
        TeamSlot[] current,
        TeamSlot[] next,
        bool foldersChanged,
        bool imagesChanged,
        bool checklistChanged,
        bool checklistRemoved)
    {
        var changes = new List<string>();
        if (order.Title != draft.Title)
        {
            changes.Add("title");
        }

        if (order.Description != draft.Description)
        {
            changes.Add("description");
        }

        if (order.Quantity != draft.Quantity)
        {
            changes.Add("quantity");
        }

        if (order.WorkState != draft.WorkState)
        {
            changes.Add("work state");
        }

        if (order.Deadline != draft.Deadline)
        {
            changes.Add("deadline");
        }

        if (order.IsUrgent != draft.IsUrgent)
        {
            changes.Add("urgency");
        }

        if (order.OrderTypeId != draft.OrderTypeId)
        {
            changes.Add("order type");
        }

        if (order.RepresentativeContactId != draft.RepresentativeContactId)
        {
            changes.Add("representative");
        }

        if (!SameTeam(current, next))
        {
            changes.Add("team");
        }

        if (foldersChanged)
        {
            changes.Add("folder links");
        }

        if (imagesChanged)
        {
            changes.Add("images");
        }

        if (checklistChanged)
        {
            changes.Add("checklist");
        }

        if (checklistRemoved)
        {
            changes.Add("removed checklist items");
        }

        return "Updated " + string.Join(", ", changes) + ".";
    }

    private static string ProjectFingerprint(ProjectWrite request) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["customerKind"] = request.CustomerKind,
            ["customerId"] = request.CustomerId?.ToString("N"),
            ["representativeContactId"] = request.RepresentativeContactId?.ToString("N"),
            ["title"] = request.Title,
            ["description"] = request.Description,
            ["deadline"] = request.Deadline?.UtcDateTime.ToString("o"),
            ["isUrgent"] = request.IsUrgent ? "true" : "false",
            ["team"] = TeamFingerprint(request.Team),
            ["folders"] = FolderFingerprint(request.Folders),
            ["images"] = request.Images is null ? null : string.Join('|', request.Images.Select(image => image.FileId.ToString("N"))),
        });

    private static string OrderFingerprint(OrderWrite request) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["kind"] = request.Kind,
            ["projectId"] = request.ProjectId?.ToString("N"),
            ["customerKind"] = request.CustomerKind,
            ["customerId"] = request.CustomerId?.ToString("N"),
            ["representativeContactId"] = request.RepresentativeContactId?.ToString("N"),
            ["orderTypeId"] = request.OrderTypeId?.ToString("N"),
            ["title"] = request.Title,
            ["description"] = request.Description,
            ["quantity"] = request.Quantity?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["workState"] = request.WorkState,
            ["deadline"] = request.Deadline?.UtcDateTime.ToString("o"),
            ["isUrgent"] = request.IsUrgent ? "true" : "false",
            ["team"] = TeamFingerprint(request.Team),
            ["folders"] = FolderFingerprint(request.Folders),
            ["images"] = request.Images is null ? null : string.Join('|', request.Images.Select(image => image.FileId.ToString("N"))),
            ["checklist"] = ChecklistFingerprint(request.Checklist),
        });

    private static string? ChecklistFingerprint(ChecklistItemWrite[]? items) =>
        items is null
            ? null
            : string.Join(
                '|',
                items.Select(item => string.Join(
                    '\u001f',
                    item.Id.ToString("N"),
                    item.ParentId?.ToString("N"),
                    item.Text,
                    item.Completed ? "true" : "false",
                    item.Notes,
                    item.FolderPath,
                    item.FileName,
                    item.EmployeeIds is null ? null : string.Join(',', item.EmployeeIds.Select(id => id.ToString("N"))))));

    private static string? TeamFingerprint(TeamMemberWrite[]? team) =>
        team is null
            ? null
            : string.Join(
                '|',
                team.OrderBy(member => member.Role, StringComparer.Ordinal).ThenBy(member => member.EmployeeId)
                    .Select(member => $"{member.Role}:{member.EmployeeId:N}"));

    private static string? FolderFingerprint(FolderLinkWrite[]? folders) =>
        folders is null
            ? null
            : string.Join('|', folders.Select(folder => $"{folder.Label}\u001f{folder.FolderPath}\u001f{folder.FileName}"));

    private OrderTypeResponse ToOrderType(OrderType type) =>
        new(type.Id, type.Name, type.IsActive, type.Version, pilot.Enabled ? null : type.CalculatorTemplateId);

    private static void Require(Caller actor, string permission)
    {
        if (!actor.Permissions.Contains(permission))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission to do that.", StatusCodes.Status403Forbidden);
        }
    }

    private static void RequireOpen(DateTimeOffset? finished, DateTimeOffset? cancelled)
    {
        if (cancelled is not null)
        {
            throw RequestException.Validation("version", "This work is cancelled.");
        }

        if (finished is not null)
        {
            throw RequestException.Validation("version", "Reopen this work before editing it.");
        }
    }

    private static RequestException Conflict() =>
        new(ErrorCodes.ConcurrencyConflict, "This record was changed by someone else. Reload and try again.", StatusCodes.Status409Conflict);

    private static RequestException NotFound(string record) =>
        new(ErrorCodes.NotFound, $"The {record} was not found.", StatusCodes.Status404NotFound);

    private static readonly HashSet<(string Role, Guid EmployeeId)> NoExistingAssignments = [];

    private static class ReferenceKind
    {
        public const string Order = "order";

        public const string Project = "project";
    }
}
