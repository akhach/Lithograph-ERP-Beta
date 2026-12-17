using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Partners;
using Lithograph.Domain.Modules.Partners;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Partners;

[ApiController]
[Route("api/partners")]
public sealed class PartnersController(IPartnerAdministration partners, ICallerAccess callers) : ControllerBase
{
    [HttpGet("companies")]
    [Authorize(Policy = PartnerPolicies.View)]
    public async Task<PartnerPage<PartnerCompanyResponse>> ListCompanies(
        [FromQuery] string? search,
        [FromQuery] string? role,
        [FromQuery] string? stage,
        [FromQuery] string? active,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await partners.ListCompaniesAsync(new PartnerListQuery(search, role, stage, active, page, pageSize, null, false), cancellationToken);

    [HttpGet("companies/{companyId:guid}")]
    [Authorize(Policy = PartnerPolicies.View)]
    public async Task<PartnerCompanyResponse> GetCompany(Guid companyId, CancellationToken cancellationToken) =>
        await partners.GetCompanyAsync(companyId, cancellationToken);

    [PilotOperation]
    [HttpPost("companies")]
    [Authorize(Policy = PartnerPolicies.Create)]
    public async Task<ActionResult<PartnerCompanyResponse>> CreateCompany([FromBody] CompanyBody request, CancellationToken cancellationToken)
    {
        var created = await partners.CreateCompanyAsync(await RequireCallerAsync(cancellationToken), request.ToWrite(), RequireKey(), cancellationToken);
        return Created($"/api/partners/companies/{created.Id}", created);
    }

    [HttpPut("companies/{companyId:guid}")]
    [Authorize(Policy = PartnerPolicies.Maintain)]
    public async Task<PartnerCompanyResponse> UpdateCompany(Guid companyId, [FromBody] CompanyBody request, CancellationToken cancellationToken) =>
        await partners.UpdateCompanyAsync(await RequireCallerAsync(cancellationToken), companyId, request.ToWrite(), cancellationToken);

    [HttpGet("contacts")]
    [Authorize(Policy = PartnerPolicies.View)]
    public async Task<PartnerPage<PartnerContactResponse>> ListContacts(
        [FromQuery] string? search,
        [FromQuery] string? role,
        [FromQuery] string? stage,
        [FromQuery] string? active,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        [FromQuery] Guid? companyId = null,
        [FromQuery] bool independent = false,
        CancellationToken cancellationToken = default) =>
        await partners.ListContactsAsync(new PartnerListQuery(search, role, stage, active, page, pageSize, companyId, independent), cancellationToken);

    [HttpGet("contacts/{contactId:guid}")]
    [Authorize(Policy = PartnerPolicies.View)]
    public async Task<PartnerContactResponse> GetContact(Guid contactId, CancellationToken cancellationToken) =>
        await partners.GetContactAsync(contactId, cancellationToken);

    [PilotOperation]
    [HttpPost("contacts")]
    [Authorize(Policy = PartnerPolicies.Create)]
    public async Task<ActionResult<PartnerContactResponse>> CreateContact([FromBody] ContactBody request, CancellationToken cancellationToken)
    {
        var created = await partners.CreateContactAsync(await RequireCallerAsync(cancellationToken), request.ToWrite(), RequireKey(), cancellationToken);
        return Created($"/api/partners/contacts/{created.Id}", created);
    }

    [HttpPut("contacts/{contactId:guid}")]
    [Authorize(Policy = PartnerPolicies.Maintain)]
    public async Task<PartnerContactResponse> UpdateContact(Guid contactId, [FromBody] ContactBody request, CancellationToken cancellationToken) =>
        await partners.UpdateContactAsync(await RequireCallerAsync(cancellationToken), contactId, request.ToWrite(), cancellationToken);

    [PilotOperation("search", "eligible", "page", "pageSize")]
    [HttpGet("client-selection")]
    [Authorize(Policy = PartnerPolicies.View)]
    public async Task<PartnerPage<ClientSelectionItem>> ClientSelection(
        [FromQuery] string? search,
        [FromQuery] string? eligible,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await partners.ListClientSelectionAsync(new ClientSelectionQuery(search, page, pageSize, eligible), cancellationToken);

    [PilotOperation]
    [HttpPost("quick-clients")]
    [Authorize(Policy = PartnerPolicies.QuickCreate)]
    public async Task<ActionResult> QuickCreate([FromBody] QuickClientBody request, CancellationToken cancellationToken)
    {
        var result = await partners.QuickCreateAsync(await RequireCallerAsync(cancellationToken), request.ToWrite(), RequireKey(), cancellationToken);
        if (result is QuickClientConfirmationResult confirmation)
        {
            return Conflict(new QuickClientConfirmationBody(
                ErrorCodes.DuplicateConfirmationRequired,
                "A similar partner already exists. Select an eligible client or confirm a separate record.",
                confirmation.Matches,
                confirmation.Truncated));
        }

        var created = (QuickClientCreatedResult)result;
        var location = created.Party.Kind == CustomerParty.Company
            ? $"/api/partners/companies/{created.Party.Id}"
            : $"/api/partners/contacts/{created.Party.Id}";
        return Created(location, created);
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

    public sealed class CompanyBody
    {
        public string? Name { get; set; }

        public string? Phone { get; set; }

        public string? Email { get; set; }

        public bool IsClient { get; set; }

        public bool IsSupplier { get; set; }

        public string? Stage { get; set; }

        public bool IsActive { get; set; }

        public int? Version { get; set; }

        public CompanyWrite ToWrite() => new(Name, Phone, Email, IsClient, IsSupplier, Stage, IsActive, Version);
    }

    public sealed class ContactBody
    {
        public string? Name { get; set; }

        public string? Phone { get; set; }

        public string? Email { get; set; }

        public Guid? CompanyId { get; set; }

        public bool IsRepresentative { get; set; }

        public bool IsClient { get; set; }

        public bool IsSupplier { get; set; }

        public string? Stage { get; set; }

        public bool IsActive { get; set; }

        public int? Version { get; set; }

        public ContactWrite ToWrite() => new(Name, Phone, Email, CompanyId, IsRepresentative, IsClient, IsSupplier, Stage, IsActive, Version);
    }

    public sealed class QuickClientBody
    {
        public string? Kind { get; set; }

        public string? Name { get; set; }

        public string? Phone { get; set; }

        public string? Email { get; set; }

        public string? Stage { get; set; }

        public string? RepresentativeName { get; set; }

        public string? RepresentativePhone { get; set; }

        public string? RepresentativeEmail { get; set; }

        public bool ConfirmSeparate { get; set; }

        public QuickClientWrite ToWrite() =>
            new(Kind, Name, Phone, Email, Stage, RepresentativeName, RepresentativePhone, RepresentativeEmail, ConfirmSeparate);
    }

    public sealed record QuickClientConfirmationBody(string Code, string Message, QuickClientMatch[] Matches, bool Truncated);
}
