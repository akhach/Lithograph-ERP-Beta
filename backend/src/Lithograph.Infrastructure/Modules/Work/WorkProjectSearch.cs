using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Work;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Partners;
using Lithograph.Domain.Modules.Work;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Work;

public sealed partial class WorkAdministration
{
    public async Task<CreationClockResponse> ReadCreationClockAsync(Caller actor, CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.CreateWork.Code);
        var clock = await ReadCompanyClockAsync(cancellationToken);
        return new CreationClockResponse(clock.TimeZone, clock.DefaultDeadlineTime);
    }

    public async Task<EligibleProjectPageResponse> SearchEligibleProjectsAsync(
        Caller actor,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.CreateWork.Code);
        if (page < 1)
        {
            throw RequestException.Validation("page", "Enter a page number from 1.");
        }

        if (pageSize is < 1 or > 50)
        {
            throw RequestException.Validation("pageSize", "Page size must be from 1 to 50.");
        }

        var pattern = LikePattern(search);
        var rows = EligibleProjects();
        if (pattern is not null)
        {
            rows = rows.Where(row =>
                EF.Functions.ILike(row.Title, pattern, "\\")
                || EF.Functions.ILike(row.ReferenceNumber, pattern, "\\")
                || EF.Functions.ILike(row.ClientName, pattern, "\\"));
        }

        var ordered = rows.OrderBy(row => row.ReferenceNumber).ThenBy(row => row.Id);
        var total = await ordered.CountAsync(cancellationToken);
        var pageRows = await ordered.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        var ids = pageRows.Select(row => row.Id).ToArray();
        var teams = await ReadProjectTeamsAsync(ids, cancellationToken);
        var items = pageRows.Select(row => new EligibleProjectResponse(
            row.Id,
            row.ReferenceNumber,
            row.Title,
            new CustomerResponse(row.CustomerKind, row.CustomerId, row.ClientName),
            row.WorkFinished,
            teams.TryGetValue(row.Id, out var team) ? team : [])).ToArray();
        return new EligibleProjectPageResponse(items, page, pageSize, total);
    }

    private IQueryable<EligibleProjectRow> EligibleProjects() =>
        from project in db.Projects.AsNoTracking()
        where project.CancelledAt == null
        join company in db.PartnerCompanies.AsNoTracking() on project.CustomerCompanyId equals company.Id into companies
        from company in companies.DefaultIfEmpty()
        join contact in db.Contacts.AsNoTracking() on project.CustomerContactId equals contact.Id into contacts
        from contact in contacts.DefaultIfEmpty()
        select new EligibleProjectRow
        {
            Id = project.Id,
            ReferenceNumber = project.ReferenceNumber,
            Title = project.Title,
            WorkFinished = project.WorkFinishedAt != null,
            CustomerKind = project.CustomerCompanyId != null ? CustomerParty.Company : CustomerParty.Contact,
            CustomerId = project.CustomerCompanyId ?? project.CustomerContactId ?? Guid.Empty,
            ClientName = company != null ? company.Name : contact.Name,
        };

    public async Task<CompanyContactPageResponse> SearchCompanyContactsAsync(
        Caller actor,
        Guid companyId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (!actor.Permissions.Contains(PermissionCatalog.EditWork.Code)
            && !actor.Permissions.Contains(PermissionCatalog.CreateWorkCode))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission for this action.", StatusCodes.Status403Forbidden);
        }

        if (companyId == Guid.Empty)
        {
            throw RequestException.Validation("companyId", "Choose a company.");
        }

        if (page < 1)
        {
            throw RequestException.Validation("page", "Enter a page number from 1.");
        }

        if (pageSize is < 1 or > 50)
        {
            throw RequestException.Validation("pageSize", "Page size must be from 1 to 50.");
        }

        var companyExists = await db.PartnerCompanies.AsNoTracking()
            .AnyAsync(company => company.Id == companyId && (!pilot.Enabled || company.IsClient), cancellationToken);
        if (!companyExists)
        {
            throw RequestException.Validation("companyId", "Choose a company.");
        }

        var pattern = LikePattern(search);
        var rows = db.Contacts.AsNoTracking().Where(contact => contact.CompanyId == companyId && contact.IsActive);
        if (pattern is not null)
        {
            rows = rows.Where(contact => EF.Functions.ILike(contact.Name, pattern, "\\"));
        }

        var ordered = rows.OrderBy(contact => contact.Name).ThenBy(contact => contact.Id);
        var total = await ordered.CountAsync(cancellationToken);
        var items = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(contact => new CompanyContactResponse(contact.Id, contact.Name))
            .ToListAsync(cancellationToken);
        return new CompanyContactPageResponse(items, page, pageSize, total);
    }

    private async Task<Dictionary<Guid, TeamMemberResponse[]>> ReadProjectTeamsAsync(Guid[] projectIds, CancellationToken cancellationToken)
    {
        if (projectIds.Length == 0)
        {
            return [];
        }

        var rows = await (
            from assignment in db.TeamAssignments.AsNoTracking()
            join employee in db.Employees.AsNoTracking() on assignment.EmployeeId equals employee.Id
            where assignment.ProjectId != null && projectIds.Contains(assignment.ProjectId.Value)
            select new
            {
                ProjectId = assignment.ProjectId!.Value,
                assignment.Role,
                employee.Id,
                employee.FullName,
                employee.IsActive,
                employee.Initials,
                employee.AvatarColor,
            }).ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => row.ProjectId)
            .ToDictionary(
                group => group.Key,
                group => group
                    .OrderBy(row => row.Role, StringComparer.Ordinal)
                    .ThenBy(row => row.FullName, StringComparer.Ordinal)
                    .Select(row => new TeamMemberResponse(row.Role, row.Id, row.FullName, row.IsActive, row.Initials, row.AvatarColor))
                    .ToArray());
    }

    private sealed class EligibleProjectRow
    {
        public Guid Id { get; set; }

        public string ReferenceNumber { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        public bool WorkFinished { get; set; }

        public string CustomerKind { get; set; } = string.Empty;

        public Guid CustomerId { get; set; }

        public string ClientName { get; set; } = string.Empty;
    }
}
