using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Work;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Work;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Work;

public sealed partial class WorkAdministration
{
    public Task<ProjectListPageResponse> ListProjectsAsync(
        Caller actor,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.ViewWork.Code);
        RequirePage(page, pageSize);
        return ReadCoherently(token => ListProjectsInsideAsync(search, page, pageSize, token), cancellationToken);
    }

    private async Task<ProjectListPageResponse> ListProjectsInsideAsync(
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var pattern = LikePattern(search);
        var rows = ProjectRows();
        if (pattern is not null)
        {
            rows = rows.Where(row =>
                EF.Functions.ILike(row.Title, pattern, "\\")
                || EF.Functions.ILike(row.ReferenceNumber, pattern, "\\")
                || EF.Functions.ILike(row.CustomerName, pattern, "\\"));
        }

        var ordered = rows.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id);
        var total = await ordered.CountAsync(cancellationToken);
        var visible = VisiblePage(page, total, pageSize);
        var pageRows = await ordered.Skip((visible - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        var assignees = await ReadAssigneesAsync(pageRows.Select(row => row.Id).ToArray(), projectAssignments: true, cancellationToken);
        var items = pageRows.Select(row =>
        {
            assignees.TryGetValue(row.Id, out var assignee);
            return new ProjectListItemResponse(
                row.Id,
                row.ReferenceNumber,
                row.Title,
                row.CustomerName,
                row.Deadline,
                row.IsUrgent,
                assignee?.Name,
                assignee?.Initials,
                assignee?.Color,
                row.FinishedChildCount,
                row.UnfinishedChildCount,
                row.CancelledChildCount,
                DerivedWorkStatus.For(false, row.WorkFinished, row.Cancelled, null, row.Settlement),
                row.Settlement);
        }).ToArray();
        return new ProjectListPageResponse(items, visible, pageSize, total);
    }

    public Task<ProjectOrderPageResponse> ListProjectOrdersAsync(
        Caller actor,
        Guid projectId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.ViewWork.Code);
        RequirePage(page, pageSize);
        return ReadCoherently(token => ListProjectOrdersInsideAsync(projectId, search, page, pageSize, token), cancellationToken);
    }

    private async Task<ProjectOrderPageResponse> ListProjectOrdersInsideAsync(
        Guid projectId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (!await db.Projects.AsNoTracking().AnyAsync(project => project.Id == projectId, cancellationToken))
        {
            throw NotFound("project");
        }

        var pattern = LikePattern(search);
        var orders = db.WorkOrders.AsNoTracking().Where(order => order.ProjectId == projectId);
        if (pattern is not null)
        {
            orders = orders.Where(order =>
                EF.Functions.ILike(order.Title, pattern, "\\")
                || EF.Functions.ILike(order.ReferenceNumber, pattern, "\\"));
        }

        var counts = await CountChildrenAsync(projectId, cancellationToken);
        var total = await orders.CountAsync(cancellationToken);
        var visible = VisiblePage(page, total, pageSize);
        var pageRows = await orders
            .OrderByDescending(order => order.CreatedAt)
            .ThenByDescending(order => order.Id)
            .Skip((visible - 1) * pageSize)
            .Take(pageSize)
            .Select(order => new
            {
                order.Id,
                order.ReferenceNumber,
                order.Title,
                order.WorkState,
                order.WorkFinishedAt,
                order.CancelledAt,
            })
            .ToListAsync(cancellationToken);
        var ids = pageRows.Select(row => row.Id).ToArray();
        var assignees = await ReadAssigneesAsync(ids, projectAssignments: false, cancellationToken);
        var previews = await FirstPreviewsAsync(ids, cancellationToken);
        var items = pageRows.Select(row =>
        {
            assignees.TryGetValue(row.Id, out var assignee);
            return new ProjectOrderCardResponse(
                row.Id,
                row.ReferenceNumber,
                row.Title,
                row.WorkState,
                DerivedWorkStatus.For(true, row.WorkFinishedAt is not null, row.CancelledAt is not null, row.WorkState, SettlementStates.NotApplicable),
                assignee?.Name,
                assignee?.Initials,
                assignee?.Color,
                previews.TryGetValue(row.Id, out var preview) ? preview : null);
        }).ToArray();
        return new ProjectOrderPageResponse(items, visible, pageSize, total, counts.Finished, counts.Unfinished, counts.Cancelled);
    }

    private async Task<ChildCounts> CountChildrenAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var counts = await db.WorkOrders.AsNoTracking()
            .Where(order => order.ProjectId == projectId)
            .GroupBy(_ => 1)
            .Select(group => new
            {
                Finished = group.Count(order => order.CancelledAt == null && order.WorkFinishedAt != null),
                Unfinished = group.Count(order => order.CancelledAt == null && order.WorkFinishedAt == null),
                Cancelled = group.Count(order => order.CancelledAt != null),
            })
            .FirstOrDefaultAsync(cancellationToken);
        return counts is null
            ? new ChildCounts(0, 0, 0)
            : new ChildCounts(counts.Finished, counts.Unfinished, counts.Cancelled);
    }

    private IQueryable<ProjectListRow> ProjectRows()
    {
        var states = CustomerSettlement.ForReceivables(db);
        return
        from project in db.Projects.AsNoTracking()
        join company in db.PartnerCompanies.AsNoTracking() on project.CustomerCompanyId equals company.Id into companies
        from company in companies.DefaultIfEmpty()
        join contact in db.Contacts.AsNoTracking() on project.CustomerContactId equals contact.Id into contacts
        from contact in contacts.DefaultIfEmpty()
        select new ProjectListRow
        {
            Id = project.Id,
            ReferenceNumber = project.ReferenceNumber,
            Title = project.Title,
            CustomerName = company != null ? company.Name : contact != null ? contact.Name : string.Empty,
            Deadline = project.Deadline,
            IsUrgent = project.IsUrgent,
            WorkFinished = project.WorkFinishedAt != null,
            Cancelled = project.CancelledAt != null,
            CreatedAt = project.CreatedAt,
            FinishedChildCount = db.WorkOrders.Count(order => order.ProjectId == project.Id && order.CancelledAt == null && order.WorkFinishedAt != null),
            UnfinishedChildCount = db.WorkOrders.Count(order => order.ProjectId == project.Id && order.CancelledAt == null && order.WorkFinishedAt == null),
            CancelledChildCount = db.WorkOrders.Count(order => order.ProjectId == project.Id && order.CancelledAt != null),
            Settlement = states.Where(state => state.OwnerId == project.Id).Select(state => state.State).FirstOrDefault()
                ?? SettlementStates.NotPriced,
        };
    }

    private async Task<Dictionary<Guid, AssigneeFace>> ReadAssigneesAsync(Guid[] ownerIds, bool projectAssignments, CancellationToken cancellationToken)
    {
        if (ownerIds.Length == 0)
        {
            return [];
        }

        var rows = await (
            from assignment in db.TeamAssignments.AsNoTracking()
            join employee in db.Employees.AsNoTracking() on assignment.EmployeeId equals employee.Id
            where assignment.Role == TeamRoles.Assignee
                && (projectAssignments
                    ? assignment.ProjectId != null && ownerIds.Contains(assignment.ProjectId.Value)
                    : assignment.OrderId != null && ownerIds.Contains(assignment.OrderId.Value))
            select new
            {
                OwnerId = projectAssignments ? assignment.ProjectId!.Value : assignment.OrderId!.Value,
                employee.FullName,
                employee.Initials,
                employee.AvatarColor,
            }).ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => row.OwnerId)
            .ToDictionary(group => group.Key, group => new AssigneeFace(group.First().FullName, group.First().Initials, group.First().AvatarColor));
    }

    private async Task<Dictionary<Guid, Guid>> FirstPreviewsAsync(Guid[] orderIds, CancellationToken cancellationToken)
    {
        if (orderIds.Length == 0)
        {
            return [];
        }

        var rows = await db.ImageAttachments.AsNoTracking()
            .Where(image => image.OrderId != null && orderIds.Contains(image.OrderId.Value))
            .OrderBy(image => image.SortOrder)
            .ThenBy(image => image.Id)
            .Select(image => new { OrderId = image.OrderId!.Value, image.FileId })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => row.OrderId)
            .ToDictionary(group => group.Key, group => group.First().FileId);
    }

    private static void RequirePage(int page, int pageSize)
    {
        if (page < 1)
        {
            throw RequestException.Validation("page", "Enter a page number from 1.");
        }

        if (pageSize is < 1 or > 50)
        {
            throw RequestException.Validation("pageSize", "Page size must be from 1 to 50.");
        }
    }

    private sealed class ProjectListRow
    {
        public Guid Id { get; set; }

        public string ReferenceNumber { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        public string CustomerName { get; set; } = string.Empty;

        public DateTimeOffset? Deadline { get; set; }

        public bool IsUrgent { get; set; }

        public bool WorkFinished { get; set; }

        public bool Cancelled { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public int FinishedChildCount { get; set; }

        public int UnfinishedChildCount { get; set; }

        public int CancelledChildCount { get; set; }

        public string Settlement { get; set; } = SettlementStates.NotPriced;
    }

    private sealed record AssigneeFace(string Name, string Initials, string Color);

    private sealed record ChildCounts(int Finished, int Unfinished, int Cancelled);
}
