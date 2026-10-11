using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Partners;

namespace Lithograph.Application.Modules.Partners;

public static class PartnerFields
{
    public static CompanyState CleanCompany(CompanyWrite request) =>
        new(
            RequireName(request.Name),
            Optional(request.Phone, "phone", PartnerText.PhoneMax, "phone"),
            Email(request.Email),
            request.IsClient,
            request.IsSupplier,
            RequireStage(request.Stage),
            request.IsActive);

    public static ContactState CleanContact(ContactWrite request)
    {
        if (request.CompanyId is null && request.IsRepresentative)
        {
            throw RequestException.Validation("isRepresentative", "Choose a company before marking a representative.");
        }

        return new ContactState(
            RequireName(request.Name),
            Optional(request.Phone, "phone", PartnerText.PhoneMax, "phone"),
            Email(request.Email),
            request.CompanyId,
            request.IsRepresentative,
            request.IsClient,
            request.IsSupplier,
            RequireStage(request.Stage),
            request.IsActive);
    }

    public static string RequireName(string? value)
    {
        if (value is null || PartnerText.HasControlCharacter(value))
        {
            throw value is null
                ? RequestException.Validation("name", "Enter the name.")
                : RequestException.Validation("name", "The name cannot contain control characters.");
        }

        var trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            throw RequestException.Validation("name", "Enter the name.");
        }

        if (trimmed.Length > PartnerText.NameMax)
        {
            throw RequestException.Validation("name", "Use 200 characters or fewer.");
        }

        return trimmed;
    }

    public static QuickClientDraft CleanQuickClient(QuickClientWrite request)
    {
        var kind = request.Kind?.Trim().ToLowerInvariant();
        if (kind is not (QuickClientKinds.Company or QuickClientKinds.Individual))
        {
            throw RequestException.Validation("kind", "Choose Company or Individual.");
        }

        var representativeName = Optional(request.RepresentativeName, "representativeName", PartnerText.NameMax, "name");
        var representativePhone = Optional(request.RepresentativePhone, "representativePhone", PartnerText.PhoneMax, "phone");
        var representativeEmail = Email(request.RepresentativeEmail, "representativeEmail");
        if (kind == QuickClientKinds.Individual && (representativeName is not null || representativePhone is not null || representativeEmail is not null))
        {
            throw RequestException.Validation("representativeName", "An individual is one contact, not a company with a representative.");
        }

        if (representativeName is null && (representativePhone is not null || representativeEmail is not null))
        {
            throw RequestException.Validation("representativeName", "Enter the representative's name.");
        }

        return new QuickClientDraft(
            kind,
            RequireName(request.Name),
            Optional(request.Phone, "phone", PartnerText.PhoneMax, "phone"),
            Email(request.Email),
            RequireStage(request.Stage),
            representativeName,
            representativePhone,
            representativeEmail,
            request.ConfirmSeparate);
    }

    public static string RequireStage(string? value)
    {
        if (!PartnerStage.IsKnown(value))
        {
            throw RequestException.Validation("stage", "Choose Potential or Established.");
        }

        return value!;
    }

    private static string? Optional(string? value, string field, int max, string label)
    {
        if (value is null)
        {
            return null;
        }

        if (PartnerText.HasControlCharacter(value))
        {
            throw RequestException.Validation(field, $"The {label} cannot contain control characters.");
        }

        var trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        if (trimmed.Length > max)
        {
            throw RequestException.Validation(field, $"Use {max} characters or fewer.");
        }

        return trimmed;
    }

    private static string? Email(string? value, string field = "email")
    {
        var email = Optional(value, field, PartnerText.EmailMax, "email");
        if (email is not null && !PartnerText.IsEmailAddress(email))
        {
            throw RequestException.Validation(field, "Enter a valid email address.");
        }

        return email;
    }
}
