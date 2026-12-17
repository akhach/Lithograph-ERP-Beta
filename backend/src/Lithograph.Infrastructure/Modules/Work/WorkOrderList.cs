using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Work;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Work;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Work;

public sealed partial class WorkAdministration
{
    public Task<OrderListPageResponse> ListOrdersAsync(Caller actor, OrderListQuery query, CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.ViewWork.Code);
        return ReadCoherently(token => ListOrdersInsideAsync(actor, query, token), cancellationToken);
    }

    private async Task<OrderListPageResponse> ListOrdersInsideAsync(Caller actor, OrderListQuery query, CancellationToken cancellationToken)
    {
        var includePrice = !pilot.Enabled && FieldProjection.CanSee(actor.Permissions, PermissionCatalog.ViewSellingPrice.SensitivityClass!);
        if (query.Page < 1)
        {
            throw RequestException.Validation("page", "Page must be 1 or greater.");
        }

        if (query.PageSize is not (50 or 100))
        {
            throw RequestException.Validation("pageSize", "Page size must be 50 or 100.");
        }

        string? groupBy = null;
        if (query.InProgress)
        {
            if (query.GroupBy is not null && !OrderGrouping.IsKnownMode(query.GroupBy))
            {
                throw RequestException.Validation("groupBy", "Group by must be deadline or status.");
            }

            groupBy = query.GroupBy ?? OrderGrouping.ByDeadline;
        }

        if (query.AssignedToMe)
        {
            var employeeId = await db.Employees.AsNoTracking()
                .Where(employee => employee.UserId == actor.UserId)
                .Select(employee => (Guid?)employee.Id)
                .SingleOrDefaultAsync(cancellationToken);
            if (employeeId is null)
            {
                var unlinked = await DashboardClockAsync(cancellationToken);
                return new OrderListPageResponse([], 1, query.PageSize, 0, OrderListAssignment.Unlinked, groupBy, groupBy is null ? null : EmptyGroups(groupBy), unlinked.Now, unlinked.TimeZone, unlinked.DefaultDeadlineTime);
            }

            return await ReadOrderPageAsync(query, employeeId.Value, groupBy, includePrice, cancellationToken);
        }

        return await ReadOrderPageAsync(query, null, groupBy, includePrice, cancellationToken);
    }

    private async Task<OrderListPageResponse> ReadOrderPageAsync(
        OrderListQuery query,
        Guid? assigneeId,
        string? groupBy,
        bool includePrice,
        CancellationToken cancellationToken)
    {
        if (groupBy is null)
        {
            return await ReadFlatPageAsync(query, assigneeId, includePrice, cancellationToken);
        }

        return await ReadGroupedPageAsync(query, assigneeId, groupBy, includePrice, cancellationToken);
    }

    private async Task<OrderListPageResponse> ReadGroupedPageAsync(
        OrderListQuery query,
        Guid? assigneeId,
        string groupBy,
        bool includePrice,
        CancellationToken cancellationToken)
    {
        var dashboardClock = await DashboardClockAsync(cancellationToken);
        var now = dashboardClock.Now;
        var window = OrderGrouping.Window(now, dashboardClock.TimeZone);
        var orders = ClassifyOrders(FilteredOrders(query, assigneeId), groupBy, window);
        var orderCounts = await orders
            .GroupBy(row => row.Column)
            .Select(group => new ColumnCount(group.Key, group.Count()))
            .ToListAsync(cancellationToken);

        IQueryable<DashboardRow>? projects = null;
        var projectTotal = 0;
        if (!pilot.Enabled && groupBy == OrderGrouping.ByStatus)
        {
            projects = ClassifyProjects(FilteredProjects(query, assigneeId))
                .Where(row => row.Settlement != SettlementStates.Settled);
            projectTotal = await projects.CountAsync(cancellationToken);
        }

        var columns = Columns(groupBy);
        var totals = columns.ToDictionary(
            column => column,
            column => orderCounts.Where(count => count.Column == column).Sum(count => count.Total));
        if (projects is not null)
        {
            totals[DerivedWorkStatus.AwaitingPayment] += projectTotal;
        }

        var page = VisiblePage(query.Page, totals.Values.DefaultIfEmpty(0).Max(), query.PageSize);
        var skip = (page - 1) * query.PageSize;
        var groups = new OrderListGroupResponse[columns.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            var column = columns[index];
            var total = totals[column];
            if (total <= skip)
            {
                groups[index] = new OrderListGroupResponse(column, total, []);
                continue;
            }

            var source = orders.Where(row => row.Column == column);
            if (projects is not null && column == DerivedWorkStatus.AwaitingPayment)
            {
                source = source.Concat(projects);
            }

            var rows = await Sorted(source, column).Skip(skip).Take(query.PageSize).ToListAsync(cancellationToken);
            var items = rows.Select(row => ToItem(row, row.Settlement, now, includePrice)).ToArray();
            groups[index] = new OrderListGroupResponse(column, total, items);
        }

        return new OrderListPageResponse([], page, query.PageSize, totals.Values.Sum(), OrderListAssignment.Ready, groupBy, groups, dashboardClock.Now, dashboardClock.TimeZone, dashboardClock.DefaultDeadlineTime);
    }

    private async Task<OrderListPageResponse> ReadFlatPageAsync(OrderListQuery query, Guid? assigneeId, bool includePrice, CancellationToken cancellationToken)
    {
        var flatClock = await DashboardClockAsync(cancellationToken);
        var now = flatClock.Now;
        var ordered = FilteredOrders(query, assigneeId).OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id);
        var total = await ordered.CountAsync(cancellationToken);
        var page = VisiblePage(query.Page, total, query.PageSize);
        var pageRows = await ordered.Skip((page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(cancellationToken);
        var items = pageRows.Select(row => ToItem(row, row.Settlement, now, includePrice)).ToArray();
        return new OrderListPageResponse(items, page, query.PageSize, total, OrderListAssignment.Ready, null, null, flatClock.Now, flatClock.TimeZone, flatClock.DefaultDeadlineTime);
    }

    private async Task<(DateTimeOffset Now, string TimeZone, string DefaultDeadlineTime)> DashboardClockAsync(CancellationToken cancellationToken)
    {
        var company = await ReadCompanyClockAsync(cancellationToken);
        return (clock.GetUtcNow(), company.TimeZone, company.DefaultDeadlineTime);
    }

    private static IQueryable<DashboardRow> ClassifyOrders(
        IQueryable<DashboardRow> rows,
        string groupBy,
        DeadlineWindow window)
    {
        var now = window.Now;
        var tomorrowStart = window.TomorrowStart;
        var laterStart = window.DayAfterNextSevenStart;
        var byStatus = groupBy == OrderGrouping.ByStatus;
        return rows.Select(row => new DashboardRow
        {
            Id = row.Id,
            RecordType = row.RecordType,
            ReferenceNumber = row.ReferenceNumber,
            Title = row.Title,
            ClientName = row.ClientName,
            ProjectChild = row.ProjectChild,
            WorkState = row.WorkState,
            WorkFinishedAt = row.WorkFinishedAt,
            CancelledAt = row.CancelledAt,
            Deadline = row.Deadline,
            IsUrgent = row.IsUrgent,
            CreatedAt = row.CreatedAt,
            AssigneeInitials = row.AssigneeInitials,
            AssigneeColor = row.AssigneeColor,
            AssigneeName = row.AssigneeName,
            ProjectTitle = row.ProjectTitle,
            ProjectReferenceNumber = row.ProjectReferenceNumber,
            PreviewFileId = row.PreviewFileId,
            Version = row.Version,
            AgreedAmount = row.AgreedAmount,
            Settlement = row.Settlement,
            Column = row.WorkFinishedAt != null
                && !row.ProjectChild
                && row.Settlement != SettlementStates.Settled
                && row.Settlement != SettlementStates.NotApplicable
                ? byStatus ? DerivedWorkStatus.AwaitingPayment : OrderGrouping.NoDeadline
                : byStatus
                    ? row.WorkState ?? string.Empty
                    : row.IsUrgent
                        ? OrderGrouping.Urgent
                        : row.Deadline == null
                            ? OrderGrouping.NoDeadline
                            : row.Deadline < now
                                ? OrderGrouping.PastDeadline
                                : row.Deadline < tomorrowStart
                                    ? OrderGrouping.Today
                                    : row.Deadline < laterStart
                                        ? OrderGrouping.NextSevenDays
                                        : OrderGrouping.Later,
        });
    }

    private static IQueryable<DashboardRow> ClassifyProjects(IQueryable<DashboardRow> rows) =>
        rows.Select(row => new DashboardRow
        {
            Id = row.Id,
            RecordType = row.RecordType,
            ReferenceNumber = row.ReferenceNumber,
            Title = row.Title,
            ClientName = row.ClientName,
            ProjectChild = row.ProjectChild,
            WorkState = row.WorkState,
            WorkFinishedAt = row.WorkFinishedAt,
            CancelledAt = row.CancelledAt,
            Deadline = row.Deadline,
            IsUrgent = row.IsUrgent,
            CreatedAt = row.CreatedAt,
            AssigneeInitials = row.AssigneeInitials,
            AssigneeColor = row.AssigneeColor,
            AssigneeName = row.AssigneeName,
            ProjectTitle = row.ProjectTitle,
            ProjectReferenceNumber = row.ProjectReferenceNumber,
            PreviewFileId = null,
            Version = row.Version,
            AgreedAmount = row.AgreedAmount,
            Settlement = row.Settlement,
            Column = DerivedWorkStatus.AwaitingPayment,
        });

    private static IQueryable<DashboardRow> Sorted(IQueryable<DashboardRow> rows, string column)
    {
        if (column == OrderGrouping.Urgent)
        {
            return rows.OrderBy(row => row.Deadline == null).ThenBy(row => row.Deadline).ThenBy(row => row.Id);
        }

        if (column is OrderGrouping.PastDeadline or OrderGrouping.Today or OrderGrouping.NextSevenDays or OrderGrouping.Later)
        {
            return rows.OrderBy(row => row.Deadline).ThenBy(row => row.Id);
        }

        if (column == OrderGrouping.NoDeadline)
        {
            return rows.OrderBy(row => row.WorkFinishedAt != null).ThenByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id);
        }

        return rows.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id);
    }

    private static int VisiblePage(int requested, int largestTotal, int pageSize)
    {
        if (largestTotal <= 0)
        {
            return 1;
        }

        var last = (int)Math.Ceiling(largestTotal / (double)pageSize);
        return requested > last ? last : requested;
    }

    internal IQueryable<DashboardRow> FilteredOrders(OrderListQuery query, Guid? assigneeId)
    {
        var orders = pilot.Orders(db.WorkOrders.AsNoTracking());
        if (assigneeId is Guid employeeId)
        {
            orders = orders.Where(order => db.TeamAssignments.Any(slot =>
                slot.OrderId == order.Id && slot.Role == TeamRoles.Assignee && slot.EmployeeId == employeeId));
        }

        if (query.InProgress && pilot.Enabled)
        {
            orders = orders.Where(order => order.CancelledAt == null && order.WorkFinishedAt == null);
        }
        else if (query.InProgress)
        {
            var states = CustomerSettlement.ForReceivables(db);
            orders = orders.Where(order =>
                order.CancelledAt == null
                && (order.WorkFinishedAt == null
                    || (order.Kind == WorkKinds.Standalone
                        && (states.Where(state => state.OwnerId == order.Id).Select(state => state.State).FirstOrDefault()
                            ?? SettlementStates.NotPriced) != SettlementStates.Settled)));
        }

        var statesForRows = CustomerSettlement.ForReceivables(db);
        var rows =
            from order in orders
            join project in db.Projects.AsNoTracking() on order.ProjectId equals project.Id into projects
            from project in projects.DefaultIfEmpty()
            join orderCompany in db.PartnerCompanies.AsNoTracking() on order.CustomerCompanyId equals orderCompany.Id into orderCompanies
            from orderCompany in orderCompanies.DefaultIfEmpty()
            join orderContact in db.Contacts.AsNoTracking() on order.CustomerContactId equals orderContact.Id into orderContacts
            from orderContact in orderContacts.DefaultIfEmpty()
            join projectCompany in db.PartnerCompanies.AsNoTracking() on project.CustomerCompanyId equals projectCompany.Id into projectCompanies
            from projectCompany in projectCompanies.DefaultIfEmpty()
            join projectContact in db.Contacts.AsNoTracking() on project.CustomerContactId equals projectContact.Id into projectContacts
            from projectContact in projectContacts.DefaultIfEmpty()
            join assignment in db.TeamAssignments.AsNoTracking().Where(slot => slot.OrderId != null && slot.Role == TeamRoles.Assignee)
                on order.Id equals assignment.OrderId into assignments
            from assignment in assignments.DefaultIfEmpty()
            join employee in db.Employees.AsNoTracking() on assignment.EmployeeId equals employee.Id into employees
            from employee in employees.DefaultIfEmpty()
            select new DashboardRow
            {
                Id = order.Id,
                RecordType = OrderGrouping.Order,
                ReferenceNumber = order.ReferenceNumber,
                Title = order.Title,
                ClientName = order.Kind == WorkKinds.Standalone
                    ? orderCompany != null ? orderCompany.Name : orderContact.Name
                    : projectCompany != null ? projectCompany.Name : projectContact.Name,
                ProjectChild = order.Kind == WorkKinds.Project,
                WorkState = order.WorkState,
                WorkFinishedAt = order.WorkFinishedAt,
                CancelledAt = order.CancelledAt,
                Deadline = order.Deadline,
                IsUrgent = order.IsUrgent,
                CreatedAt = order.CreatedAt,
                AssigneeInitials = employee != null ? employee.Initials : null,
                AssigneeColor = employee != null ? employee.AvatarColor : null,
                AssigneeName = employee != null ? employee.FullName : null,
                ProjectTitle = project != null ? project.Title : null,
                ProjectReferenceNumber = project != null ? project.ReferenceNumber : null,
                Version = order.Version,
                Settlement = pilot.Enabled || order.Kind == WorkKinds.Project
                    ? SettlementStates.NotApplicable
                    : statesForRows.Where(state => state.OwnerId == order.Id).Select(state => state.State).FirstOrDefault()
                        ?? SettlementStates.NotPriced,
                PreviewFileId = db.ImageAttachments
                    .Where(image => image.OrderId == order.Id)
                    .OrderBy(image => image.SortOrder)
                    .ThenBy(image => image.Id)
                    .Select(image => (Guid?)image.FileId)
                    .FirstOrDefault(),
                AgreedAmount = pilot.Enabled ? null : db.AgreedPriceVersions
                    .Where(price => price.OrderId == order.Id && order.Kind == WorkKinds.Standalone)
                    .OrderByDescending(price => price.Sequence)
                    .Select(price => (decimal?)price.Amount)
                    .FirstOrDefault(),
            };
        return ApplySearch(rows, query.Search);
    }

    private IQueryable<DashboardRow> FilteredProjects(OrderListQuery query, Guid? assigneeId)
    {
        var projects = db.Projects.AsNoTracking().Where(project => project.CancelledAt == null);
        if (assigneeId is Guid employeeId)
        {
            projects = projects.Where(project => db.TeamAssignments.Any(slot =>
                slot.ProjectId == project.Id && slot.Role == TeamRoles.Assignee && slot.EmployeeId == employeeId));
        }

        var states = CustomerSettlement.ForReceivables(db);
        var rows =
            from project in projects
            join projectCompany in db.PartnerCompanies.AsNoTracking() on project.CustomerCompanyId equals projectCompany.Id into projectCompanies
            from projectCompany in projectCompanies.DefaultIfEmpty()
            join projectContact in db.Contacts.AsNoTracking() on project.CustomerContactId equals projectContact.Id into projectContacts
            from projectContact in projectContacts.DefaultIfEmpty()
            join assignment in db.TeamAssignments.AsNoTracking().Where(slot => slot.ProjectId != null && slot.Role == TeamRoles.Assignee)
                on project.Id equals assignment.ProjectId into assignments
            from assignment in assignments.DefaultIfEmpty()
            join employee in db.Employees.AsNoTracking() on assignment.EmployeeId equals employee.Id into employees
            from employee in employees.DefaultIfEmpty()
            select new DashboardRow
            {
                Id = project.Id,
                RecordType = OrderGrouping.Project,
                ReferenceNumber = project.ReferenceNumber,
                Title = project.Title,
                ClientName = projectCompany != null ? projectCompany.Name : projectContact.Name,
                ProjectChild = false,
                WorkState = null,
                WorkFinishedAt = project.WorkFinishedAt,
                CancelledAt = project.CancelledAt,
                Deadline = project.Deadline,
                IsUrgent = project.IsUrgent,
                CreatedAt = project.CreatedAt,
                AssigneeInitials = employee != null ? employee.Initials : null,
                AssigneeColor = employee != null ? employee.AvatarColor : null,
                AssigneeName = employee != null ? employee.FullName : null,
                ProjectTitle = null,
                ProjectReferenceNumber = null,
                PreviewFileId = null,
                Version = project.Version,
                Settlement = states.Where(state => state.OwnerId == project.Id).Select(state => state.State).FirstOrDefault()
                    ?? SettlementStates.NotPriced,
                AgreedAmount = db.AgreedPriceVersions
                    .Where(price => price.ProjectId == project.Id)
                    .OrderByDescending(price => price.Sequence)
                    .Select(price => (decimal?)price.Amount)
                    .FirstOrDefault(),
            };
        return ApplySearch(rows, query.Search);
    }

    private static IQueryable<DashboardRow> ApplySearch(IQueryable<DashboardRow> rows, string? search)
    {
        var pattern = LikePattern(search);
        if (pattern is null)
        {
            return rows;
        }

        return rows.Where(row =>
            EF.Functions.ILike(row.Title, pattern, "\\")
            || EF.Functions.ILike(row.ReferenceNumber, pattern, "\\")
            || EF.Functions.ILike(row.ClientName, pattern, "\\"));
    }

    private static ListedWork ToListed(DashboardRow row, string settlement) => new(
        row.RecordType,
        row.Id,
        row.ProjectChild,
        row.WorkFinishedAt is not null,
        row.CancelledAt is not null,
        row.IsUrgent,
        row.Deadline,
        row.CreatedAt,
        row.WorkState,
        settlement);

    private static OrderListItemResponse ToItem(DashboardRow row, string settlement, DateTimeOffset now, bool includePrice)
    {
        var listed = ToListed(row, settlement);
        OrderAssigneeResponse? assignee = row.AssigneeName is null
            ? null
            : new OrderAssigneeResponse(row.AssigneeInitials!, row.AssigneeColor!, row.AssigneeName);
        return new OrderListItemResponse(
            row.Id,
            row.RecordType,
            row.ReferenceNumber,
            row.Title,
            row.ClientName,
            DerivedWorkStatus.For(row.ProjectChild, listed.Finished, listed.Cancelled, row.WorkState, settlement),
            row.Deadline,
            row.IsUrgent,
            assignee,
            row.ProjectTitle,
            row.ProjectReferenceNumber,
            settlement,
            OrderGrouping.Subsection(listed),
            OrderGrouping.IsProductionOverdue(listed.Finished, listed.Cancelled, row.Deadline, now),
            row.RecordType == OrderGrouping.Order ? row.PreviewFileId : null,
            row.Version,
            includePrice ? row.AgreedAmount : null,
            includePrice && row.AgreedAmount is not null ? AgreedPriceRules.Amd : null);
    }

    private string[] Columns(string groupBy) => groupBy == OrderGrouping.ByStatus
        ? pilot.Enabled ? WorkStates.Active : OrderGrouping.StatusColumns
        : OrderGrouping.DeadlineColumns;

    private OrderListGroupResponse[] EmptyGroups(string groupBy)
    {
        var columns = Columns(groupBy);
        return columns.Select(column => new OrderListGroupResponse(column, 0, [])).ToArray();
    }

    private static string? LikePattern(string? search)
    {
        var term = search?.Trim();
        if (string.IsNullOrEmpty(term))
        {
            return null;
        }

        return "%" + term.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
    }

    private sealed record ColumnCount(string Column, int Total);

    internal sealed class DashboardRow
    {
        public Guid Id { get; set; }

        public string RecordType { get; set; } = OrderGrouping.Order;

        public string ReferenceNumber { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        public string ClientName { get; set; } = string.Empty;

        public bool ProjectChild { get; set; }

        public string? WorkState { get; set; }

        public DateTimeOffset? WorkFinishedAt { get; set; }

        public DateTimeOffset? CancelledAt { get; set; }

        public DateTimeOffset? Deadline { get; set; }

        public bool IsUrgent { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public string? AssigneeInitials { get; set; }

        public string? AssigneeColor { get; set; }

        public string? AssigneeName { get; set; }

        public string? ProjectTitle { get; set; }

        public string? ProjectReferenceNumber { get; set; }

        public Guid? PreviewFileId { get; set; }

        public int Version { get; set; }

        public decimal? AgreedAmount { get; set; }

        public string Settlement { get; set; } = SettlementStates.NotPriced;

        public string Column { get; set; } = string.Empty;
    }
}
