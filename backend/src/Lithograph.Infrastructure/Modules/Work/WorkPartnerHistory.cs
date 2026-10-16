using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Work;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Partners;
using Lithograph.Domain.Modules.Work;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Work;

public sealed partial class WorkAdministration
{
    public Task<PartnerHistoryPageResponse> ListPartnerHistoryAsync(
        Caller actor,
        string? subjectKind,
        Guid? subjectId,
        string? view,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        RequireHistory(actor);
        RequirePage(page, pageSize);
        var includePrice = FieldProjection.CanSee(actor.Permissions, PermissionCatalog.ViewSellingPrice.SensitivityClass!);
        return ReadCoherently(
            token => ReadPartnerHistoryAsync(subjectKind, subjectId, view, search, page, pageSize, includePrice, token),
            cancellationToken);
    }

    private async Task<PartnerHistoryPageResponse> ReadPartnerHistoryAsync(
        string? subjectKind,
        Guid? subjectId,
        string? view,
        string? search,
        int page,
        int pageSize,
        bool includePrice,
        CancellationToken cancellationToken)
    {
        var scope = await ResolveHistoryAsync(subjectKind, subjectId, view, cancellationToken);
        var (timeZone, _) = await ReadCompanyClockAsync(cancellationToken);
        string? pricingNote = null;
        if (scope.View == PartnerHistoryViews.Company && !scope.CompanyHistoryAvailable)
        {
            return EmptyHistory(scope, page, pageSize, timeZone, pricingNote);
        }

        var (pattern, quantity) = Search(search);
        var projects = WhereProjectSearch(ScopedProjects(scope), pattern, quantity);
        var standalone = WhereOrderSearch(ScopedStandaloneOrders(scope), pattern, quantity);
        var combined = ProjectRows(projects, includePrice).Concat(StandaloneRows(standalone, includePrice));
        if (scope.View == PartnerHistoryViews.Handled)
        {
            var orphans = WhereOrderSearch(ScopedOrphanOrders(scope), pattern, quantity);
            combined = combined.Concat(ProjectOrderRows(orphans));
        }

        var ordered = combined.OrderByDescending(row => row.RecordedAt).ThenByDescending(row => row.Id);
        var total = await ordered.CountAsync(cancellationToken);
        var visible = VisiblePage(page, total, pageSize);
        var rows = await ordered.Skip((visible - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return HistoryPage(scope, rows.Select(ToItem).ToArray(), visible, pageSize, total, timeZone, pricingNote);
    }

    public Task<PartnerHistoryChildPageResponse> ListPartnerHistoryChildrenAsync(
        Caller actor,
        Guid projectId,
        string? subjectKind,
        Guid? subjectId,
        string? view,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        RequireHistory(actor);
        RequirePage(page, pageSize);
        return ReadCoherently(
            token => ReadPartnerHistoryChildrenAsync(projectId, subjectKind, subjectId, view, search, page, pageSize, token),
            cancellationToken);
    }

    private async Task<PartnerHistoryChildPageResponse> ReadPartnerHistoryChildrenAsync(
        Guid projectId,
        string? subjectKind,
        Guid? subjectId,
        string? view,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var scope = await ResolveHistoryAsync(subjectKind, subjectId, view, cancellationToken);
        if (scope.View == PartnerHistoryViews.Company && !scope.CompanyHistoryAvailable)
        {
            throw NotFound("project");
        }

        if (!await ScopedProjects(scope).AnyAsync(project => project.Id == projectId, cancellationToken))
        {
            throw NotFound("project");
        }

        var (pattern, quantity) = Search(search);
        var projectMatches = pattern is null || await db.Projects.AsNoTracking().AnyAsync(
            project => project.Id == projectId && (
                EF.Functions.ILike(project.Title, pattern, "\\")
                || EF.Functions.ILike(project.ReferenceNumber, pattern, "\\")
                || (project.Description != null && EF.Functions.ILike(project.Description, pattern, "\\"))),
            cancellationToken);
        var children = db.WorkOrders.AsNoTracking().Where(order => order.ProjectId == projectId);
        if (!projectMatches)
        {
            children = WhereOrderSearch(children, pattern, quantity);
        }

        var ordered = ProjectOrderRows(children).OrderByDescending(row => row.RecordedAt).ThenByDescending(row => row.Id);
        var total = await ordered.CountAsync(cancellationToken);
        var visible = VisiblePage(page, total, pageSize);
        var rows = await ordered.Skip((visible - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return new PartnerHistoryChildPageResponse(projectId, rows.Select(ToItem).ToArray(), visible, pageSize, total);
    }

    private static void RequireHistory(Caller actor)
    {
        Require(actor, PermissionCatalog.ViewPartners.Code);
        Require(actor, PermissionCatalog.ViewWork.Code);
    }

    private async Task<HistoryScope> ResolveHistoryAsync(
        string? subjectKind,
        Guid? subjectId,
        string? view,
        CancellationToken cancellationToken)
    {
        if (subjectId is not Guid id || id == Guid.Empty)
        {
            throw RequestException.Validation("id", "Choose a company or contact.");
        }

        if (subjectKind == PartnerHistorySubjects.Company)
        {
            if (view is not null && view != PartnerHistoryViews.Company)
            {
                throw RequestException.Validation("view", "Company details show that company's history.");
            }

            var selected = await db.PartnerCompanies.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
                ?? throw NotFound("company");
            return HistoryScope.ForCompany(selected);
        }

        if (subjectKind != PartnerHistorySubjects.Contact)
        {
            throw RequestException.Validation("subject", "Choose a company or a contact.");
        }

        if (view is not (PartnerHistoryViews.Company or PartnerHistoryViews.Handled or PartnerHistoryViews.Personal))
        {
            throw RequestException.Validation("view", "Choose company history, handled by this contact, or personal orders.");
        }

        var contact = await db.Contacts.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            ?? throw NotFound("contact");
        PartnerCompany? company = null;
        if (contact.CompanyId is Guid companyId)
        {
            company = await db.PartnerCompanies.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == companyId, cancellationToken);
        }

        return HistoryScope.ForContact(contact, company, view);
    }

    private IQueryable<Project> ScopedProjects(HistoryScope scope) => scope.View switch
    {
        PartnerHistoryViews.Company => db.Projects.AsNoTracking().Where(project => project.CustomerCompanyId == scope.CompanyId),
        PartnerHistoryViews.Personal => db.Projects.AsNoTracking().Where(project =>
            project.CustomerContactId == scope.ContactId && project.CustomerCompanyId == null),
        _ => db.Projects.AsNoTracking().Where(project => project.RepresentativeContactId == scope.ContactId),
    };

    private IQueryable<WorkOrder> ScopedStandaloneOrders(HistoryScope scope) => scope.View switch
    {
        PartnerHistoryViews.Company => db.WorkOrders.AsNoTracking().Where(order =>
            order.CustomerCompanyId == scope.CompanyId && order.ProjectId == null),
        PartnerHistoryViews.Personal => db.WorkOrders.AsNoTracking().Where(order =>
            order.CustomerContactId == scope.ContactId && order.CustomerCompanyId == null && order.ProjectId == null),
        _ => db.WorkOrders.AsNoTracking().Where(order =>
            order.RepresentativeContactId == scope.ContactId && order.ProjectId == null),
    };

    private IQueryable<WorkOrder> ScopedOrphanOrders(HistoryScope scope) =>
        db.WorkOrders.AsNoTracking().Where(order =>
            order.RepresentativeContactId == scope.ContactId
            && order.ProjectId != null
            && !db.Projects.Any(project => project.Id == order.ProjectId && project.RepresentativeContactId == scope.ContactId));

    private IQueryable<Project> WhereProjectSearch(IQueryable<Project> projects, string? pattern, int? quantity)
    {
        if (pattern is null)
        {
            return projects;
        }

        return projects.Where(project =>
            EF.Functions.ILike(project.Title, pattern, "\\")
            || EF.Functions.ILike(project.ReferenceNumber, pattern, "\\")
            || (project.Description != null && EF.Functions.ILike(project.Description, pattern, "\\"))
            || db.WorkOrders.Any(order => order.ProjectId == project.Id && (
                EF.Functions.ILike(order.Title, pattern, "\\")
                || EF.Functions.ILike(order.ReferenceNumber, pattern, "\\")
                || (order.Description != null && EF.Functions.ILike(order.Description, pattern, "\\"))
                || db.OrderTypes.Any(type => type.Id == order.OrderTypeId && EF.Functions.ILike(type.Name, pattern, "\\"))
                || (quantity != null && order.Quantity == quantity))));
    }

    private IQueryable<WorkOrder> WhereOrderSearch(IQueryable<WorkOrder> orders, string? pattern, int? quantity)
    {
        if (pattern is null)
        {
            return orders;
        }

        return orders.Where(order =>
            EF.Functions.ILike(order.Title, pattern, "\\")
            || EF.Functions.ILike(order.ReferenceNumber, pattern, "\\")
            || (order.Description != null && EF.Functions.ILike(order.Description, pattern, "\\"))
            || db.OrderTypes.Any(type => type.Id == order.OrderTypeId && EF.Functions.ILike(type.Name, pattern, "\\"))
            || (quantity != null && order.Quantity == quantity));
    }

    private IQueryable<HistoryRow> ProjectRows(IQueryable<Project> projects, bool includePrice)
    {
        var states = CustomerSettlement.ForReceivables(db);
        return projects.Select(project => new HistoryRow
        {
            Settlement = states.Where(state => state.OwnerId == project.Id).Select(state => state.State).FirstOrDefault()
                ?? SettlementStates.NotPriced,
            AgreedAmount = includePrice
                ? db.AgreedPriceVersions
                    .Where(price => price.ProjectId == project.Id)
                    .OrderByDescending(price => price.Sequence)
                    .Select(price => (decimal?)price.Amount)
                    .FirstOrDefault()
                : null,
            Kind = PartnerHistoryKinds.Project,
            Id = project.Id,
            Title = project.Title,
            ReferenceNumber = project.ReferenceNumber,
            Quantity = null,
            Description = project.Description,
            OrderTypeName = null,
            WorkState = null,
            Finished = project.WorkFinishedAt != null,
            Cancelled = project.CancelledAt != null,
            ProjectChild = false,
            RecordedAt = project.CreatedAt,
            Deadline = project.Deadline,
            ProjectId = null,
            ProjectTitle = null,
            ProjectReferenceNumber = null,
        });
    }

    private IQueryable<HistoryRow> StandaloneRows(IQueryable<WorkOrder> orders, bool includePrice)
    {
        var states = CustomerSettlement.ForReceivables(db);
        return
        from order in orders
        join type in db.OrderTypes.AsNoTracking() on order.OrderTypeId equals type.Id
        select new HistoryRow
        {
            Settlement = states.Where(state => state.OwnerId == order.Id).Select(state => state.State).FirstOrDefault()
                ?? SettlementStates.NotPriced,
            AgreedAmount = includePrice
                ? db.AgreedPriceVersions
                    .Where(price => price.OrderId == order.Id)
                    .OrderByDescending(price => price.Sequence)
                    .Select(price => (decimal?)price.Amount)
                    .FirstOrDefault()
                : null,
            Kind = PartnerHistoryKinds.Standalone,
            Id = order.Id,
            Title = order.Title,
            ReferenceNumber = order.ReferenceNumber,
            Quantity = order.Quantity,
            Description = order.Description,
            OrderTypeName = type.Name,
            WorkState = order.WorkState,
            Finished = order.WorkFinishedAt != null,
            Cancelled = order.CancelledAt != null,
            ProjectChild = false,
            RecordedAt = order.CreatedAt,
            Deadline = order.Deadline,
            ProjectId = null,
            ProjectTitle = null,
            ProjectReferenceNumber = null,
        };
    }

    private IQueryable<HistoryRow> ProjectOrderRows(IQueryable<WorkOrder> orders) =>
        from order in orders
        join type in db.OrderTypes.AsNoTracking() on order.OrderTypeId equals type.Id
        join project in db.Projects.AsNoTracking() on order.ProjectId equals project.Id into projects
        from project in projects.DefaultIfEmpty()
        select new HistoryRow
        {
            Settlement = SettlementStates.NotApplicable,
            AgreedAmount = null,
            Kind = PartnerHistoryKinds.ProjectOrder,
            Id = order.Id,
            Title = order.Title,
            ReferenceNumber = order.ReferenceNumber,
            Quantity = order.Quantity,
            Description = order.Description,
            OrderTypeName = type.Name,
            WorkState = order.WorkState,
            Finished = order.WorkFinishedAt != null,
            Cancelled = order.CancelledAt != null,
            ProjectChild = true,
            RecordedAt = order.CreatedAt,
            Deadline = order.Deadline,
            ProjectId = order.ProjectId,
            ProjectTitle = project == null ? null : project.Title,
            ProjectReferenceNumber = project == null ? null : project.ReferenceNumber,
        };

    private static (string? Pattern, int? Quantity) Search(string? search)
    {
        var pattern = LikePattern(search);
        if (pattern is null)
        {
            return (null, null);
        }

        var term = search!.Trim();
        var quantity = int.TryParse(term, out var parsed) && parsed > 0 ? parsed : (int?)null;
        return (pattern, quantity);
    }

    private static PartnerHistoryItemResponse ToItem(HistoryRow row)
    {
        var settlement = row.Settlement;
        return new PartnerHistoryItemResponse(
            row.Kind,
            row.Id,
            row.Title,
            row.ReferenceNumber,
            row.Quantity,
            row.Description,
            row.OrderTypeName,
            DerivedWorkStatus.For(row.ProjectChild, row.Finished, row.Cancelled, row.WorkState, settlement),
            row.RecordedAt,
            row.Deadline,
            row.ProjectId,
            row.ProjectTitle,
            row.ProjectReferenceNumber,
            row.AgreedAmount,
            row.AgreedAmount is null ? null : AgreedPriceRules.Amd);
    }

    private static PartnerHistoryPageResponse EmptyHistory(HistoryScope scope, int page, int pageSize, string timeZone, string? pricingNote) =>
        HistoryPage(scope, [], 1, pageSize, 0, timeZone, pricingNote);

    private static PartnerHistoryPageResponse HistoryPage(
        HistoryScope scope,
        IReadOnlyList<PartnerHistoryItemResponse> items,
        int page,
        int pageSize,
        int total,
        string timeZone,
        string? pricingNote) =>
        new(
            scope.SubjectKind,
            scope.SubjectId,
            scope.SubjectName,
            scope.SubjectActive,
            scope.View,
            scope.CompanyId,
            scope.CompanyName,
            scope.CompanyHistoryAvailable,
            scope.CompanyHistoryNote,
            items,
            page,
            pageSize,
            total,
            timeZone,
            pricingNote);

    private sealed class HistoryRow
    {
        public string Settlement { get; set; } = SettlementStates.NotPriced;

        public string Kind { get; set; } = string.Empty;

        public Guid Id { get; set; }

        public string Title { get; set; } = string.Empty;

        public string ReferenceNumber { get; set; } = string.Empty;

        public int? Quantity { get; set; }

        public string? Description { get; set; }

        public string? OrderTypeName { get; set; }

        public string? WorkState { get; set; }

        public bool Finished { get; set; }

        public bool Cancelled { get; set; }

        public bool ProjectChild { get; set; }

        public DateTimeOffset RecordedAt { get; set; }

        public DateTimeOffset? Deadline { get; set; }

        public Guid? ProjectId { get; set; }

        public string? ProjectTitle { get; set; }

        public string? ProjectReferenceNumber { get; set; }

        public decimal? AgreedAmount { get; set; }
    }

    private sealed record HistoryScope(
        string SubjectKind,
        Guid SubjectId,
        string SubjectName,
        bool SubjectActive,
        string View,
        Guid? CompanyId,
        string? CompanyName,
        Guid? ContactId,
        bool CompanyHistoryAvailable,
        string CompanyHistoryNote)
    {
        public static HistoryScope ForCompany(PartnerCompany company) =>
            new(
                PartnerHistorySubjects.Company,
                company.Id,
                company.Name,
                company.IsActive,
                PartnerHistoryViews.Company,
                company.Id,
                company.Name,
                null,
                true,
                CompanyNote(company.Name, company.IsActive));

        public static HistoryScope ForContact(Contact contact, PartnerCompany? company, string view)
        {
            var available = company is not null;
            return new HistoryScope(
                PartnerHistorySubjects.Contact,
                contact.Id,
                contact.Name,
                contact.IsActive,
                view,
                company?.Id,
                company?.Name,
                contact.Id,
                available,
                available ? CompanyNote(company!.Name, company.IsActive) : "This contact is not linked to a company, so there is no company history.");
        }

        private static string CompanyNote(string name, bool active) =>
            active
                ? $"Company history is the work for {name}."
                : $"Company history is the work for {name}. This company is inactive.";
    }
}
