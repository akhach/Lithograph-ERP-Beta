using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Partners;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Partners;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Lithograph.Infrastructure.Modules.Partners;

public sealed partial class PartnerAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    IQuickClientFault fault,
    WorkTrackingPilot pilot,
    ILogger<PartnerAdministration> logger)
    : IPartnerAdministration
{
    public async Task<PartnerPage<PartnerCompanyResponse>> ListCompaniesAsync(PartnerListQuery query, CancellationToken cancellationToken = default)
    {
        var list = Normalize(query, contacts: false);
        var filtered = ApplyCompanyFilters(db.PartnerCompanies.AsNoTracking(), list);
        var pattern = list.Pattern;
        if (pattern is not null)
        {
            filtered = filtered.Where(company =>
                EF.Functions.ILike(company.Name, pattern, "\\")
                || EF.Functions.ILike(company.Phone ?? "", pattern, "\\")
                || EF.Functions.ILike(company.Email ?? "", pattern, "\\")
                || db.Contacts.Any(contact => contact.CompanyId == company.Id && EF.Functions.ILike(contact.Name, pattern, "\\")));
        }

        var ordered = filtered.OrderBy(company => company.Name).ThenBy(company => company.Id);
        var total = await ordered.CountAsync(cancellationToken);
        var rows = await ordered.Skip((list.Page - 1) * list.PageSize).Take(list.PageSize).ToListAsync(cancellationToken);
        var mains = await MainContactsAsync(rows.Select(company => company.Id).ToArray(), cancellationToken);
        var items = rows.Select(company => ToCompany(company, mains.GetValueOrDefault(company.Id))).ToArray();
        return new PartnerPage<PartnerCompanyResponse>(items, list.Page, list.PageSize, total);
    }

    public async Task<PartnerCompanyResponse> GetCompanyAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        var company = await db.PartnerCompanies.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == companyId, cancellationToken)
            ?? throw CompanyNotFound();
        pilot.RejectIf(!company.IsClient);
        var mains = await MainContactsAsync([company.Id], cancellationToken);
        return ToCompany(company, mains.GetValueOrDefault(company.Id));
    }

    public async Task<PartnerCompanyResponse> CreateCompanyAsync(Caller actor, CompanyWrite request, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        Require(actor, [PermissionCatalog.CreatePartners.Code]);
        pilot.RejectIf(!request.IsClient || request.IsSupplier);
        var scope = new IdempotencyScope(actor.UserId, PartnerCommands.CreateCompany, idempotencyKey, CompanyFingerprint(request));
        return await runner.RunIdempotentAsync(
            scope,
            async (context, token) =>
            {
                Require(actor, [PermissionCatalog.CreatePartners.Code]);
                var draft = PartnerFields.CleanCompany(request);
                var company = new PartnerCompany
                {
                    Id = Guid.CreateVersion7(),
                    Name = draft.Name,
                    Phone = draft.Phone,
                    Email = draft.Email,
                    IsClient = draft.IsClient,
                    IsSupplier = draft.IsSupplier,
                    Stage = draft.Stage,
                    IsActive = draft.IsActive,
                    Version = 1,
                    CreatedAt = context.UtcNow,
                };
                db.PartnerCompanies.Add(company);
                await context.FlushAsync(ModuleNames.Partners, token);
                LogCreated(logger, "company", company.Id, actor.UserId);
                return new IdempotencyOutcome(PartnerResources.Company, company.Id);
            },
            GetCompanyAsync,
            cancellationToken);
    }

    public async Task<PartnerCompanyResponse> UpdateCompanyAsync(Caller actor, Guid companyId, CompanyWrite request, CancellationToken cancellationToken = default)
    {
        var draft = PartnerFields.CleanCompany(request);
        var version = request.Version ?? throw RequestException.Validation("version", "Reload this record before saving.");
        try
        {
            await runner.RunAsync(async (context, token) =>
            {
                var company = await db.PartnerCompanies.SingleOrDefaultAsync(candidate => candidate.Id == companyId, token) ?? throw CompanyNotFound();
                if (company.Version != version)
                {
                    throw Conflict();
                }

                var current = new CompanyState(company.Name, company.Phone, company.Email, company.IsClient, company.IsSupplier, company.Stage, company.IsActive);
                Require(actor, PartnerAccess.Required(current, draft));
                if (current == draft)
                {
                    return;
                }

                company.Name = draft.Name;
                company.Phone = draft.Phone;
                company.Email = draft.Email;
                company.IsClient = draft.IsClient;
                company.IsSupplier = draft.IsSupplier;
                company.Stage = draft.Stage;
                company.IsActive = draft.IsActive;
                company.Version += 1;
                company.UpdatedAt = context.UtcNow;
                await context.FlushAsync(ModuleNames.Partners, token);
            }, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw Conflict();
        }

        LogUpdated(logger, "company", companyId, actor.UserId);
        return await GetCompanyAsync(companyId, cancellationToken);
    }

    public async Task<PartnerPage<PartnerContactResponse>> ListContactsAsync(PartnerListQuery query, CancellationToken cancellationToken = default)
    {
        var list = Normalize(query, contacts: true);
        var filtered = ApplyContactFilters(db.Contacts.AsNoTracking(), list);
        var pattern = list.Pattern;
        if (pattern is not null)
        {
            filtered = filtered.Where(contact =>
                EF.Functions.ILike(contact.Name, pattern, "\\")
                || EF.Functions.ILike(contact.Phone ?? "", pattern, "\\")
                || EF.Functions.ILike(contact.Email ?? "", pattern, "\\")
                || db.PartnerCompanies.Any(company => company.Id == contact.CompanyId && EF.Functions.ILike(company.Name, pattern, "\\")));
        }

        var ordered = filtered.OrderBy(contact => contact.Name).ThenBy(contact => contact.Id);
        var total = await ordered.CountAsync(cancellationToken);
        var rows = await ordered.Skip((list.Page - 1) * list.PageSize).Take(list.PageSize).ToListAsync(cancellationToken);
        var names = await LinkedCompaniesAsync(rows.Where(contact => contact.CompanyId is not null).Select(contact => contact.CompanyId!.Value).Distinct().ToArray(), cancellationToken);
        var items = rows.Select(contact => ToContact(contact, contact.CompanyId is Guid companyId ? names.GetValueOrDefault(companyId) : null)).ToArray();
        return new PartnerPage<PartnerContactResponse>(items, list.Page, list.PageSize, total);
    }

    public async Task<PartnerContactResponse> GetContactAsync(Guid contactId, CancellationToken cancellationToken = default)
    {
        var contact = await db.Contacts.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == contactId, cancellationToken)
            ?? throw ContactNotFound();
        pilot.RejectIf(!contact.IsClient && !contact.IsRepresentative);
        if (pilot.Enabled) await RequireCompanyAsync(contact.CompanyId, cancellationToken);
        return ToContact(contact, await LinkedCompanyAsync(contact.CompanyId, cancellationToken));
    }

    public async Task<PartnerContactResponse> CreateContactAsync(Caller actor, ContactWrite request, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        Require(actor, [PermissionCatalog.CreatePartners.Code]);
        pilot.RejectIf(request.IsSupplier || (!request.IsClient && !request.IsRepresentative));
        var scope = new IdempotencyScope(actor.UserId, PartnerCommands.CreateContact, idempotencyKey, ContactFingerprint(request));
        return await runner.RunIdempotentAsync(
            scope,
            async (context, token) =>
            {
                Require(actor, [PermissionCatalog.CreatePartners.Code]);
                var draft = PartnerFields.CleanContact(request);
                await RequireCompanyAsync(draft.CompanyId, token);
                var contact = new Contact
                {
                    Id = Guid.CreateVersion7(),
                    Name = draft.Name,
                    Phone = draft.Phone,
                    Email = draft.Email,
                    CompanyId = draft.CompanyId,
                    IsRepresentative = draft.IsRepresentative,
                    IsClient = draft.IsClient,
                    IsSupplier = draft.IsSupplier,
                    Stage = draft.Stage,
                    IsActive = draft.IsActive,
                    Version = 1,
                    CreatedAt = context.UtcNow,
                };
                db.Contacts.Add(contact);
                await context.FlushAsync(ModuleNames.Partners, token);
                LogCreated(logger, "contact", contact.Id, actor.UserId);
                return new IdempotencyOutcome(PartnerResources.Contact, contact.Id);
            },
            GetContactAsync,
            cancellationToken);
    }

    public async Task<PartnerContactResponse> UpdateContactAsync(Caller actor, Guid contactId, ContactWrite request, CancellationToken cancellationToken = default)
    {
        var draft = PartnerFields.CleanContact(request);
        var version = request.Version ?? throw RequestException.Validation("version", "Reload this record before saving.");
        try
        {
            await runner.RunAsync(async (context, token) =>
            {
                var contact = await db.Contacts.SingleOrDefaultAsync(candidate => candidate.Id == contactId, token) ?? throw ContactNotFound();
                if (contact.Version != version)
                {
                    throw Conflict();
                }

                var current = new ContactState(
                    contact.Name,
                    contact.Phone,
                    contact.Email,
                    contact.CompanyId,
                    contact.IsRepresentative,
                    contact.IsClient,
                    contact.IsSupplier,
                    contact.Stage,
                    contact.IsActive);
                Require(actor, PartnerAccess.Required(current, draft));
                if (current == draft)
                {
                    return;
                }

                await RequireCompanyAsync(draft.CompanyId, token);
                contact.Name = draft.Name;
                contact.Phone = draft.Phone;
                contact.Email = draft.Email;
                contact.CompanyId = draft.CompanyId;
                contact.IsRepresentative = draft.IsRepresentative;
                contact.IsClient = draft.IsClient;
                contact.IsSupplier = draft.IsSupplier;
                contact.Stage = draft.Stage;
                contact.IsActive = draft.IsActive;
                contact.Version += 1;
                contact.UpdatedAt = context.UtcNow;
                await context.FlushAsync(ModuleNames.Partners, token);
            }, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw Conflict();
        }

        LogUpdated(logger, "contact", contactId, actor.UserId);
        return await GetContactAsync(contactId, cancellationToken);
    }

    public async Task<PartnerPage<ClientSelectionItem>> ListClientSelectionAsync(ClientSelectionQuery query, CancellationToken cancellationToken = default)
    {
        if (query.Page < 1)
        {
            throw RequestException.Validation("page", "Page must be 1 or greater.");
        }

        if (query.PageSize is < 1 or > 100)
        {
            throw RequestException.Validation("pageSize", "Page size must be from 1 to 100.");
        }

        var companies = db.PartnerCompanies.AsNoTracking()
            .Where(company => company.IsClient)
            .Select(company => new { Kind = CustomerParty.Company, company.Id, company.Name, company.IsActive });
        var contacts = db.Contacts.AsNoTracking()
            .Where(contact => contact.IsClient)
            .Select(contact => new { Kind = CustomerParty.Contact, contact.Id, contact.Name, contact.IsActive });
        var combined = companies.Concat(contacts);
        var pattern = LikePattern(query.Search);
        var filtered = pattern is null
            ? combined
            : combined.Where(item => EF.Functions.ILike(item.Name, pattern, "\\"));
        var eligible = query.Eligible?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(eligible))
        {
            if (eligible == ClientSelectionEligible.New)
            {
                filtered = filtered.Where(item => item.IsActive);
            }
            else if (eligible == ClientSelectionEligible.Inactive)
            {
                filtered = filtered.Where(item => !item.IsActive);
            }
            else
            {
                throw RequestException.Validation("eligible", "Use new or inactive, or omit eligible.");
            }
        }

        var ordered = filtered.OrderBy(item => item.Name).ThenBy(item => item.Id);
        var total = await ordered.CountAsync(cancellationToken);
        var rows = await ordered.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(cancellationToken);
        var items = rows.Select(row => new ClientSelectionItem(row.Kind, row.Id, row.Name, row.IsActive)).ToArray();
        return new PartnerPage<ClientSelectionItem>(items, query.Page, query.PageSize, total);
    }

    public async Task<QuickClientResult> QuickCreateAsync(Caller actor, QuickClientWrite request, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        Require(actor, [PermissionCatalog.ViewPartners.Code, PermissionCatalog.CreatePartners.Code]);
        var draft = PartnerFields.CleanQuickClient(request);
        var scope = new IdempotencyScope(actor.UserId, PartnerCommands.QuickCreateClient, idempotencyKey, QuickFingerprint(request));
        var reusable = await runner.HasReusableResultAsync(scope, cancellationToken);
        if (!draft.ConfirmSeparate && !reusable)
        {
            var found = await FindMatchesAsync(draft, cancellationToken);
            if (found.Items.Count > 0)
            {
                return new QuickClientConfirmationResult(found.Items.ToArray(), found.Truncated);
            }
        }

        return await runner.RunIdempotentAsync(
            scope,
            async (context, token) =>
            {
                Require(actor, [PermissionCatalog.ViewPartners.Code, PermissionCatalog.CreatePartners.Code]);
                if (draft.Kind == QuickClientKinds.Company)
                {
                    var createdAt = context.UtcNow;
                    var company = new PartnerCompany
                    {
                        Id = Guid.CreateVersion7(),
                        Name = draft.Name,
                        Phone = draft.Phone,
                        Email = draft.Email,
                        IsClient = true,
                        IsSupplier = false,
                        Stage = draft.Stage,
                        IsActive = true,
                        Version = 1,
                        CreatedAt = createdAt,
                    };
                    db.PartnerCompanies.Add(company);
                    if (draft.RepresentativeName is not null)
                    {
                        db.Contacts.Add(new Contact
                        {
                            Id = Guid.CreateVersion7(),
                            Name = draft.RepresentativeName,
                            Phone = draft.RepresentativePhone,
                            Email = draft.RepresentativeEmail,
                            CompanyId = company.Id,
                            IsRepresentative = true,
                            IsClient = false,
                            IsSupplier = false,
                            Stage = draft.Stage,
                            IsActive = true,
                            Version = 1,
                            CreatedAt = createdAt,
                        });
                    }

                    await context.FlushAsync(ModuleNames.Partners, token);
                    fault.ThrowIfArmed();
                    LogCreated(logger, "company", company.Id, actor.UserId);
                    return new IdempotencyOutcome(PartnerResources.Company, company.Id);
                }

                var contact = new Contact
                {
                    Id = Guid.CreateVersion7(),
                    Name = draft.Name,
                    Phone = draft.Phone,
                    Email = draft.Email,
                    CompanyId = null,
                    IsRepresentative = false,
                    IsClient = true,
                    IsSupplier = false,
                    Stage = draft.Stage,
                    IsActive = true,
                    Version = 1,
                    CreatedAt = context.UtcNow,
                };
                db.Contacts.Add(contact);
                await context.FlushAsync(ModuleNames.Partners, token);
                fault.ThrowIfArmed();
                LogCreated(logger, "contact", contact.Id, actor.UserId);
                return new IdempotencyOutcome(PartnerResources.Contact, contact.Id);
            },
            ReplayQuickClientAsync,
            cancellationToken);
    }

    private async Task<QuickClientCreatedResult> ReplayQuickClientAsync(Guid resourceId, CancellationToken cancellationToken)
    {
        var company = await db.PartnerCompanies.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == resourceId, cancellationToken);
        if (company is not null)
        {
            pilot.RejectIf(!company.IsClient);
            var representative = await db.Contacts.AsNoTracking()
                .Where(contact => contact.CompanyId == company.Id
                    && contact.IsRepresentative
                    && contact.CreatedAt == company.CreatedAt)
                .OrderBy(contact => contact.Id)
                .FirstOrDefaultAsync(cancellationToken);
            var representativeParty = representative is null
                ? null
                : new QuickClientParty(CustomerParty.Contact, representative.Id, representative.Name, representative.IsActive);
            return new QuickClientCreatedResult(
                new QuickClientParty(CustomerParty.Company, company.Id, company.Name, company.IsActive),
                representativeParty);
        }

        var contact = await db.Contacts.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == resourceId, cancellationToken)
            ?? throw ContactNotFound();
        pilot.RejectIf(!contact.IsClient);
        return new QuickClientCreatedResult(new QuickClientParty(CustomerParty.Contact, contact.Id, contact.Name, contact.IsActive));
    }

    private async Task<(IReadOnlyList<QuickClientMatch> Items, bool Truncated)> FindMatchesAsync(QuickClientDraft draft, CancellationToken cancellationToken)
    {
        var namePattern = LikePattern(draft.Name)!;
        var phonePattern = LikePattern(draft.Phone);
        var emailPattern = LikePattern(draft.Email);
        var representativeNamePattern = LikePattern(draft.RepresentativeName);
        var representativePhonePattern = LikePattern(draft.RepresentativePhone);
        var representativeEmailPattern = LikePattern(draft.RepresentativeEmail);
        var take = QuickClientLimits.MatchLimit + 1;

        IQueryable<PartnerCompany> companies = db.PartnerCompanies.AsNoTracking()
            .Where(company => EF.Functions.ILike(company.Name, namePattern, "\\"));
        companies = UnionCompanyPhone(companies, phonePattern);
        companies = UnionCompanyPhone(companies, representativePhonePattern);
        companies = UnionCompanyEmail(companies, emailPattern);
        companies = UnionCompanyEmail(companies, representativeEmailPattern);
        companies = UnionCompanyByContactName(companies, representativeNamePattern);
        companies = UnionCompanyByContactPhone(companies, representativePhonePattern);
        companies = UnionCompanyByContactEmail(companies, representativeEmailPattern);
        if (pilot.Enabled) companies = companies.Where(company => company.IsClient);
        var companyRows = await companies.OrderBy(company => company.Name).ThenBy(company => company.Id).Take(take).ToListAsync(cancellationToken);

        IQueryable<Contact> contacts = db.Contacts.AsNoTracking()
            .Where(contact => EF.Functions.ILike(contact.Name, namePattern, "\\"));
        contacts = UnionContactName(contacts, representativeNamePattern);
        contacts = UnionContactPhone(contacts, phonePattern);
        contacts = UnionContactPhone(contacts, representativePhonePattern);
        contacts = UnionContactEmail(contacts, emailPattern);
        contacts = UnionContactEmail(contacts, representativeEmailPattern);
        if (pilot.Enabled)
        {
            contacts = contacts.Where(contact => contact.IsClient || (contact.IsRepresentative
                && db.PartnerCompanies.Any(company => company.Id == contact.CompanyId && company.IsClient)));
        }

        var contactRows = await contacts.OrderBy(contact => contact.Name).ThenBy(contact => contact.Id).Take(take).ToListAsync(cancellationToken);

        var companyIds = contactRows.Where(contact => contact.CompanyId is not null).Select(contact => contact.CompanyId!.Value).Distinct().ToArray();
        var linkedRows = companyIds.Length == 0
            ? []
            : await db.PartnerCompanies.AsNoTracking()
                .Where(company => companyIds.Contains(company.Id) && (!pilot.Enabled || company.IsClient))
                .Select(company => new { company.Id, company.Name, company.IsClient, company.IsActive })
                .ToListAsync(cancellationToken);
        var linked = linkedRows.ToDictionary(
            company => company.Id,
            company => new MatchCompany(company.Id, company.Name, company.IsClient, company.IsActive));

        var combined = companyRows.Select(CompanyMatch)
            .Concat(contactRows.Select(contact => ContactMatch(contact, contact.CompanyId is Guid companyId ? linked.GetValueOrDefault(companyId) : null)))
            .OrderBy(match => match.MatchedName, StringComparer.Ordinal)
            .ThenBy(match => match.MatchKind, StringComparer.Ordinal)
            .ThenBy(match => match.PartyId)
            .ToArray();
        var truncated = companyRows.Count > QuickClientLimits.MatchLimit
            || contactRows.Count > QuickClientLimits.MatchLimit
            || combined.Length > QuickClientLimits.MatchLimit;
        if (combined.Length > QuickClientLimits.MatchLimit)
        {
            combined = combined.Take(QuickClientLimits.MatchLimit).ToArray();
        }

        return (combined, truncated);
    }

    private IQueryable<PartnerCompany> UnionCompanyPhone(IQueryable<PartnerCompany> query, string? pattern)
    {
        if (pattern is null)
        {
            return query;
        }

        var value = pattern;
        return query.Union(db.PartnerCompanies.AsNoTracking().Where(company => company.Phone != null && EF.Functions.ILike(company.Phone, value, "\\")));
    }

    private IQueryable<PartnerCompany> UnionCompanyEmail(IQueryable<PartnerCompany> query, string? pattern)
    {
        if (pattern is null)
        {
            return query;
        }

        var value = pattern;
        return query.Union(db.PartnerCompanies.AsNoTracking().Where(company => company.Email != null && EF.Functions.ILike(company.Email, value, "\\")));
    }

    private IQueryable<PartnerCompany> UnionCompanyByContactName(IQueryable<PartnerCompany> query, string? pattern)
    {
        if (pattern is null)
        {
            return query;
        }

        var value = pattern;
        return query.Union(db.PartnerCompanies.AsNoTracking().Where(company =>
            db.Contacts.Any(contact => contact.CompanyId == company.Id && EF.Functions.ILike(contact.Name, value, "\\"))));
    }

    private IQueryable<PartnerCompany> UnionCompanyByContactPhone(IQueryable<PartnerCompany> query, string? pattern)
    {
        if (pattern is null)
        {
            return query;
        }

        var value = pattern;
        return query.Union(db.PartnerCompanies.AsNoTracking().Where(company =>
            db.Contacts.Any(contact => contact.CompanyId == company.Id && contact.Phone != null && EF.Functions.ILike(contact.Phone, value, "\\"))));
    }

    private IQueryable<PartnerCompany> UnionCompanyByContactEmail(IQueryable<PartnerCompany> query, string? pattern)
    {
        if (pattern is null)
        {
            return query;
        }

        var value = pattern;
        return query.Union(db.PartnerCompanies.AsNoTracking().Where(company =>
            db.Contacts.Any(contact => contact.CompanyId == company.Id && contact.Email != null && EF.Functions.ILike(contact.Email, value, "\\"))));
    }

    private IQueryable<Contact> UnionContactName(IQueryable<Contact> query, string? pattern)
    {
        if (pattern is null)
        {
            return query;
        }

        var value = pattern;
        return query.Union(db.Contacts.AsNoTracking().Where(contact => EF.Functions.ILike(contact.Name, value, "\\")));
    }

    private IQueryable<Contact> UnionContactPhone(IQueryable<Contact> query, string? pattern)
    {
        if (pattern is null)
        {
            return query;
        }

        var value = pattern;
        return query.Union(db.Contacts.AsNoTracking().Where(contact => contact.Phone != null && EF.Functions.ILike(contact.Phone, value, "\\")));
    }

    private IQueryable<Contact> UnionContactEmail(IQueryable<Contact> query, string? pattern)
    {
        if (pattern is null)
        {
            return query;
        }

        var value = pattern;
        return query.Union(db.Contacts.AsNoTracking().Where(contact => contact.Email != null && EF.Functions.ILike(contact.Email, value, "\\")));
    }

    private static QuickClientMatch CompanyMatch(PartnerCompany company) =>
        new(
            QuickClientMatchKinds.Company,
            company.Name,
            CustomerParty.Company,
            company.Id,
            company.Name,
            "Company",
            company.Phone,
            company.Email,
            company.IsClient,
            company.IsSupplier,
            company.IsActive,
            company.Stage,
            company.IsClient && company.IsActive);

    private static QuickClientMatch ContactMatch(Contact contact, MatchCompany? company)
    {
        if (contact.IsRepresentative && company is not null)
        {
            var companySelectable = company.IsClient && company.IsActive;
            var contactSelectable = contact.IsClient && contact.IsActive;
            var partyIsCompany = companySelectable || !contactSelectable;
            return new QuickClientMatch(
                QuickClientMatchKinds.Representative,
                contact.Name,
                partyIsCompany ? CustomerParty.Company : CustomerParty.Contact,
                partyIsCompany ? company.Id : contact.Id,
                partyIsCompany ? company.Name : contact.Name,
                $"Representative at {company.Name}",
                contact.Phone,
                contact.Email,
                contact.IsClient,
                contact.IsSupplier,
                contact.IsActive,
                contact.Stage,
                companySelectable || contactSelectable);
        }

        if (contact.CompanyId is null)
        {
            return new QuickClientMatch(
                QuickClientMatchKinds.Individual,
                contact.Name,
                CustomerParty.Contact,
                contact.Id,
                contact.Name,
                "Individual",
                contact.Phone,
                contact.Email,
                contact.IsClient,
                contact.IsSupplier,
                contact.IsActive,
                contact.Stage,
                contact.IsClient && contact.IsActive);
        }

        var context = company is null ? "Contact" : $"Contact at {company.Name}";
        return new QuickClientMatch(
            QuickClientMatchKinds.Contact,
            contact.Name,
            CustomerParty.Contact,
            contact.Id,
            contact.Name,
            context,
            contact.Phone,
            contact.Email,
            contact.IsClient,
            contact.IsSupplier,
            contact.IsActive,
            contact.Stage,
            contact.IsClient && contact.IsActive);
    }

    private async Task<IReadOnlyDictionary<Guid, string>> MainContactsAsync(IReadOnlyCollection<Guid> companyIds, CancellationToken cancellationToken)
    {
        if (companyIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var rows = await db.Contacts.AsNoTracking()
            .Where(contact => contact.CompanyId != null && contact.IsRepresentative && companyIds.Contains(contact.CompanyId.Value))
            .Select(contact => new { CompanyId = contact.CompanyId!.Value, contact.Name, contact.Id })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => row.CompanyId)
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(row => row.Name, StringComparer.Ordinal).ThenBy(row => row.Id).First().Name);
    }

    private async Task<IReadOnlyDictionary<Guid, LinkedCompany>> LinkedCompaniesAsync(IReadOnlyCollection<Guid> companyIds, CancellationToken cancellationToken)
    {
        if (companyIds.Count == 0)
        {
            return new Dictionary<Guid, LinkedCompany>();
        }

        return await db.PartnerCompanies.AsNoTracking()
            .Where(company => companyIds.Contains(company.Id))
            .Select(company => new LinkedCompany(company.Id, company.Name, company.IsActive))
            .ToDictionaryAsync(company => company.Id, cancellationToken);
    }

    private async Task<LinkedCompany?> LinkedCompanyAsync(Guid? companyId, CancellationToken cancellationToken)
    {
        if (companyId is not Guid id)
        {
            return null;
        }

        return await db.PartnerCompanies.AsNoTracking()
            .Where(company => company.Id == id)
            .Select(company => new LinkedCompany(company.Id, company.Name, company.IsActive))
            .SingleOrDefaultAsync(cancellationToken);
    }

    private async Task RequireCompanyAsync(Guid? companyId, CancellationToken cancellationToken)
    {
        if (companyId is null)
        {
            return;
        }

        var exists = await db.PartnerCompanies.AnyAsync(company => company.Id == companyId && (!pilot.Enabled || company.IsClient), cancellationToken);
        if (!exists)
        {
            throw RequestException.Validation("companyId", "Choose a company that exists.");
        }
    }

    private static IQueryable<PartnerCompany> ApplyCompanyFilters(IQueryable<PartnerCompany> query, NormalizedList list)
    {
        query = list.Role switch
        {
            "all" => query,
            "client" => query.Where(company => company.IsClient),
            "supplier" => query.Where(company => company.IsSupplier),
            _ => throw RequestException.Validation("role", "Role must be all, client, or supplier."),
        };
        if (list.Stage is "potential" or "established")
        {
            var stage = list.Stage;
            query = query.Where(company => company.Stage == stage);
        }
        else if (list.Stage != "all")
        {
            throw RequestException.Validation("stage", "Stage must be all, potential, or established.");
        }
        return list.Active switch
        {
            "active" => query.Where(company => company.IsActive),
            "inactive" => query.Where(company => !company.IsActive),
            "all" => query,
            _ => throw RequestException.Validation("active", "Active must be active, inactive, or all."),
        };
    }

    private static IQueryable<Contact> ApplyContactFilters(IQueryable<Contact> query, NormalizedList list)
    {
        query = list.Role switch
        {
            "all" => query,
            "client" => query.Where(contact => contact.IsClient),
            "supplier" => query.Where(contact => contact.IsSupplier),
            _ => throw RequestException.Validation("role", "Role must be all, client, or supplier."),
        };
        if (list.Stage is "potential" or "established")
        {
            var stage = list.Stage;
            query = query.Where(contact => contact.Stage == stage);
        }
        else if (list.Stage != "all")
        {
            throw RequestException.Validation("stage", "Stage must be all, potential, or established.");
        }
        query = list.Active switch
        {
            "active" => query.Where(contact => contact.IsActive),
            "inactive" => query.Where(contact => !contact.IsActive),
            "all" => query,
            _ => throw RequestException.Validation("active", "Active must be active, inactive, or all."),
        };
        if (list.Independent)
        {
            query = query.Where(contact => contact.CompanyId == null);
        }
        else if (list.CompanyId is Guid companyId)
        {
            query = query.Where(contact => contact.CompanyId == companyId);
        }

        return query;
    }

    private readonly record struct NormalizedList(string? Pattern, string Role, string Stage, string Active, int Page, int PageSize, Guid? CompanyId, bool Independent);

    private static NormalizedList Normalize(PartnerListQuery query, bool contacts)
    {
        if (query.Page < 1)
        {
            throw RequestException.Validation("page", "Page must be 1 or greater.");
        }

        if (query.PageSize is < 1 or > 100)
        {
            throw RequestException.Validation("pageSize", "Page size must be from 1 to 100.");
        }

        if (contacts && query.Independent && query.CompanyId is not null)
        {
            throw RequestException.Validation("companyId", "Choose either one company or independent contacts.");
        }

        return new NormalizedList(
            LikePattern(query.Search),
            Token(query.Role, "all"),
            Token(query.Stage, "all"),
            Token(query.Active, "active"),
            query.Page,
            query.PageSize,
            contacts ? query.CompanyId : null,
            contacts && query.Independent);
    }

    private static string Token(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim().ToLowerInvariant();

    private static string? LikePattern(string? search)
    {
        var term = search?.Trim();
        if (string.IsNullOrEmpty(term))
        {
            return null;
        }

        return "%" + term.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
    }

    private static string CompanyFingerprint(CompanyWrite request) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["email"] = request.Email,
            ["isActive"] = Bool(request.IsActive),
            ["isClient"] = Bool(request.IsClient),
            ["isSupplier"] = Bool(request.IsSupplier),
            ["name"] = request.Name,
            ["phone"] = request.Phone,
            ["stage"] = request.Stage,
        });

    private static string QuickFingerprint(QuickClientWrite request) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["confirmSeparate"] = Bool(request.ConfirmSeparate),
            ["email"] = request.Email,
            ["kind"] = request.Kind,
            ["name"] = request.Name,
            ["phone"] = request.Phone,
            ["representativeEmail"] = request.RepresentativeEmail,
            ["representativeName"] = request.RepresentativeName,
            ["representativePhone"] = request.RepresentativePhone,
            ["stage"] = request.Stage,
        });

    private static string ContactFingerprint(ContactWrite request) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["companyId"] = request.CompanyId?.ToString("D"),
            ["email"] = request.Email,
            ["isActive"] = Bool(request.IsActive),
            ["isClient"] = Bool(request.IsClient),
            ["isRepresentative"] = Bool(request.IsRepresentative),
            ["isSupplier"] = Bool(request.IsSupplier),
            ["name"] = request.Name,
            ["phone"] = request.Phone,
            ["stage"] = request.Stage,
        });

    private static string Bool(bool value) => value ? "true" : "false";

    private static PartnerCompanyResponse ToCompany(PartnerCompany company, string? mainContact) =>
        new(
            company.Id,
            company.Name,
            company.Phone,
            company.Email,
            company.IsClient,
            company.IsSupplier,
            company.Stage,
            company.IsActive,
            company.Version,
            mainContact);

    private static PartnerContactResponse ToContact(Contact contact, LinkedCompany? company) =>
        new(
            contact.Id,
            contact.Name,
            contact.Phone,
            contact.Email,
            contact.CompanyId,
            company?.Name,
            company?.IsActive,
            contact.IsRepresentative,
            contact.IsClient,
            contact.IsSupplier,
            contact.Stage,
            contact.IsActive,
            contact.Version);

    private sealed record LinkedCompany(Guid Id, string Name, bool IsActive);

    private sealed record MatchCompany(Guid Id, string Name, bool IsClient, bool IsActive);

    private static void Require(Caller actor, IReadOnlyList<string> required)
    {
        if (required.Any(code => !actor.Permissions.Contains(code)))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission for this action.", StatusCodes.Status403Forbidden);
        }
    }

    private static RequestException CompanyNotFound() =>
        new(ErrorCodes.NotFound, "That company was not found.", StatusCodes.Status404NotFound);

    private static RequestException ContactNotFound() =>
        new(ErrorCodes.NotFound, "That contact was not found.", StatusCodes.Status404NotFound);

    private static RequestException Conflict() =>
        new(ErrorCodes.ConcurrencyConflict, "This record was changed by someone else. Reload and try again.", StatusCodes.Status409Conflict);

    [LoggerMessage(Level = LogLevel.Information, Message = "Partner {Kind} {PartnerId} created by {ActorId}.")]
    private static partial void LogCreated(ILogger logger, string kind, Guid partnerId, Guid actorId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Partner {Kind} {PartnerId} updated by {ActorId}.")]
    private static partial void LogUpdated(ILogger logger, string kind, Guid partnerId, Guid actorId);
}
