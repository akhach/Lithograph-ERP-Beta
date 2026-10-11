using Lithograph.Application.Modules.Access;

namespace Lithograph.Application.Modules.Partners;

public static class PartnerCommands
{
    public const string CreateCompany = "partners.create_company";

    public const string CreateContact = "partners.create_contact";

    public const string QuickCreateClient = "partners.quick_create_client";
}

public static class QuickClientKinds
{
    public const string Company = "company";

    public const string Individual = "individual";
}

public static class QuickClientMatchKinds
{
    public const string Company = "company";

    public const string Representative = "representative";

    public const string Individual = "individual";

    public const string Contact = "contact";
}

public static class ClientSelectionEligible
{
    public const string New = "new";

    public const string Inactive = "inactive";
}

public static class QuickClientLimits
{
    public const int MatchLimit = 20;
}

public static class PartnerResources
{
    public const string Company = "partner_company";

    public const string Contact = "partner_contact";
}

public sealed record CompanyWrite(
    string? Name,
    string? Phone,
    string? Email,
    bool IsClient,
    bool IsSupplier,
    string? Stage,
    bool IsActive,
    int? Version);

public sealed record ContactWrite(
    string? Name,
    string? Phone,
    string? Email,
    Guid? CompanyId,
    bool IsRepresentative,
    bool IsClient,
    bool IsSupplier,
    string? Stage,
    bool IsActive,
    int? Version);

public sealed record PartnerCompanyResponse(
    Guid Id,
    string Name,
    string? Phone,
    string? Email,
    bool IsClient,
    bool IsSupplier,
    string Stage,
    bool IsActive,
    int Version,
    string? MainContactName);

public sealed record PartnerContactResponse(
    Guid Id,
    string Name,
    string? Phone,
    string? Email,
    Guid? CompanyId,
    string? CompanyName,
    bool? CompanyIsActive,
    bool IsRepresentative,
    bool IsClient,
    bool IsSupplier,
    string Stage,
    bool IsActive,
    int Version);

public sealed record PartnerPage<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

public sealed record ClientSelectionItem(string Kind, Guid Id, string Name, bool IsActive);

public sealed record QuickClientWrite(
    string? Kind,
    string? Name,
    string? Phone,
    string? Email,
    string? Stage,
    string? RepresentativeName,
    string? RepresentativePhone,
    string? RepresentativeEmail,
    bool ConfirmSeparate);

public sealed record QuickClientDraft(
    string Kind,
    string Name,
    string? Phone,
    string? Email,
    string Stage,
    string? RepresentativeName,
    string? RepresentativePhone,
    string? RepresentativeEmail,
    bool ConfirmSeparate);

public sealed record QuickClientParty(string Kind, Guid Id, string Name, bool IsActive);

public sealed record QuickClientMatch(
    string MatchKind,
    string MatchedName,
    string PartyKind,
    Guid PartyId,
    string PartyName,
    string Context,
    string? Phone,
    string? Email,
    bool IsClient,
    bool IsSupplier,
    bool IsActive,
    string Stage,
    bool Selectable);

public abstract record QuickClientResult;

public sealed record QuickClientCreatedResult(QuickClientParty Party, QuickClientParty? Representative = null) : QuickClientResult;

public sealed record QuickClientConfirmationResult(QuickClientMatch[] Matches, bool Truncated) : QuickClientResult;

public sealed record PartnerListQuery(
    string? Search,
    string? Role,
    string? Stage,
    string? Active,
    int Page,
    int PageSize,
    Guid? CompanyId,
    bool Independent);

public sealed record ClientSelectionQuery(string? Search, int Page, int PageSize, string? Eligible = null);

public interface IPartnerAdministration
{
    Task<PartnerPage<PartnerCompanyResponse>> ListCompaniesAsync(PartnerListQuery query, CancellationToken cancellationToken = default);

    Task<PartnerCompanyResponse> GetCompanyAsync(Guid companyId, CancellationToken cancellationToken = default);

    Task<PartnerCompanyResponse> CreateCompanyAsync(Caller actor, CompanyWrite request, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<PartnerCompanyResponse> UpdateCompanyAsync(Caller actor, Guid companyId, CompanyWrite request, CancellationToken cancellationToken = default);

    Task<PartnerPage<PartnerContactResponse>> ListContactsAsync(PartnerListQuery query, CancellationToken cancellationToken = default);

    Task<PartnerContactResponse> GetContactAsync(Guid contactId, CancellationToken cancellationToken = default);

    Task<PartnerContactResponse> CreateContactAsync(Caller actor, ContactWrite request, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<PartnerContactResponse> UpdateContactAsync(Caller actor, Guid contactId, ContactWrite request, CancellationToken cancellationToken = default);

    Task<PartnerPage<ClientSelectionItem>> ListClientSelectionAsync(ClientSelectionQuery query, CancellationToken cancellationToken = default);

    Task<QuickClientResult> QuickCreateAsync(Caller actor, QuickClientWrite request, Guid idempotencyKey, CancellationToken cancellationToken = default);
}
