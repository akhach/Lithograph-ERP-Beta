using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Partners;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Partners;

namespace Lithograph.UnitTests.Partners;

public sealed class PartnerRulesTests
{
    [Fact]
    public void Fingerprint_KeepsStringContentAndIgnoresPropertyOrder()
    {
        var spaced = RequestFingerprint.Of(new Dictionary<string, string?> { ["note"] = "Paid 50 000", ["name"] = "Acme" });
        var tight = RequestFingerprint.Of(new Dictionary<string, string?> { ["name"] = "Acme", ["note"] = "Paid 50000" });
        var trailing = RequestFingerprint.Of(new Dictionary<string, string?> { ["name"] = "Acme ", ["note"] = "Paid 50 000" });
        var reordered = RequestFingerprint.Of(new Dictionary<string, string?> { ["name"] = "Acme", ["note"] = "Paid 50 000" });
        var wordNull = RequestFingerprint.Of(new Dictionary<string, string?> { ["name"] = "null" });
        var realNull = RequestFingerprint.Of(new Dictionary<string, string?> { ["name"] = null });

        Assert.Equal(64, spaced.Length);
        Assert.Equal(spaced, reordered);
        Assert.NotEqual(spaced, tight);
        Assert.NotEqual(spaced, trailing);
        Assert.NotEqual(wordNull, realNull);
        Assert.Matches("^[0-9a-f]{64}$", spaced);
    }

    [Fact]
    public void CompanyPermissions_StayIndependentOfUnchangedFields()
    {
        var current = new CompanyState("North", null, null, true, false, PartnerStage.Potential, true);
        Assert.Equal([PermissionCatalog.CreatePartners.Code], PartnerAccess.Required(null, current));
        Assert.Empty(PartnerAccess.Required(current, current));
        Assert.Equal([PermissionCatalog.EditPartners.Code], PartnerAccess.Required(current, current with { IsSupplier = true, Stage = PartnerStage.Established }));
        Assert.Equal([PermissionCatalog.DeactivatePartners.Code], PartnerAccess.Required(current, current with { IsActive = false }));
    }

    [Fact]
    public void ContactLink_DoesNotCopyCompanyRoles()
    {
        var company = new CompanyState("North", null, null, true, true, PartnerStage.Established, true);
        var contact = new ContactState("Ani", null, null, Guid.NewGuid(), true, false, false, PartnerStage.Potential, true);
        Assert.True(company.IsClient);
        Assert.False(contact.IsClient);
        Assert.NotEqual(company.Stage, contact.Stage);
        Assert.Equal([PermissionCatalog.EditPartners.Code], PartnerAccess.Required(contact, contact with { IsClient = true }));
    }

    [Fact]
    public void Fields_KeepArmenianText_AndRejectControlCharacters()
    {
        var cleaned = PartnerFields.CleanCompany(new CompanyWrite("  Արարատ  ", "  ", "desk@example.test", false, false, PartnerStage.Potential, true, null));
        Assert.Equal("Արարատ", cleaned.Name);
        Assert.Null(cleaned.Phone);
        Assert.Equal("desk@example.test", cleaned.Email);

        var control = Assert.Throws<RequestException>(() => PartnerFields.RequireName("A\u0001"));
        Assert.Equal(ErrorCodes.ValidationFailed, control.Code);
        var representative = Assert.Throws<RequestException>(() =>
            PartnerFields.CleanContact(new ContactWrite("Ani", null, null, null, true, true, false, PartnerStage.Potential, true, null)));
        Assert.Equal("isRepresentative", representative.Errors!.Keys.Single());
    }

    [Fact]
    public void Email_AllowsEmpty_AndRejectsMalformedText()
    {
        var blank = PartnerFields.CleanCompany(new CompanyWrite("North", null, "   ", false, false, PartnerStage.Potential, true, null));
        Assert.Null(blank.Email);
        var kept = PartnerFields.CleanContact(new ContactWrite("Ani", null, "Desk@Example.Test", null, false, false, false, PartnerStage.Potential, true, null));
        Assert.Equal("Desk@Example.Test", kept.Email);

        var company = Assert.Throws<RequestException>(() =>
            PartnerFields.CleanCompany(new CompanyWrite("North", null, "desk", false, false, PartnerStage.Potential, true, null)));
        var contact = Assert.Throws<RequestException>(() =>
            PartnerFields.CleanContact(new ContactWrite("Ani", null, "desk", null, false, false, false, PartnerStage.Potential, true, null)));
        Assert.Equal("email", company.Errors!.Keys.Single());
        Assert.Equal("Enter a valid email address.", company.Errors["email"].Single());
        Assert.Equal("email", contact.Errors!.Keys.Single());
    }

    [Fact]
    public void QuickClient_RequiresTheChosenParty_AndDoesNotInferEstablished()
    {
        var missingStage = Assert.Throws<RequestException>(() =>
            PartnerFields.CleanQuickClient(new QuickClientWrite("company", "North", null, null, null, null, null, null, false)));
        Assert.Equal("stage", missingStage.Errors!.Keys.Single());
        Assert.Equal("Choose Potential or Established.", missingStage.Errors["stage"].Single());

        var company = PartnerFields.CleanQuickClient(new QuickClientWrite(
            " Company ",
            " North ",
            " 010 ",
            "  ",
            PartnerStage.Potential,
            " Ani ",
            null,
            "  ",
            false));
        Assert.Equal(QuickClientKinds.Company, company.Kind);
        Assert.Equal("North", company.Name);
        Assert.Equal("010", company.Phone);
        Assert.Null(company.Email);
        Assert.Equal(PartnerStage.Potential, company.Stage);
        Assert.Equal("Ani", company.RepresentativeName);
        Assert.Null(company.RepresentativeEmail);
        Assert.NotEqual(PartnerStage.Established, company.Stage);

        var individual = PartnerFields.CleanQuickClient(new QuickClientWrite(
            "individual",
            "Ani",
            null,
            null,
            PartnerStage.Established,
            "  ",
            null,
            null,
            false));
        Assert.Equal(QuickClientKinds.Individual, individual.Kind);
        Assert.Equal(PartnerStage.Established, individual.Stage);
        Assert.Null(individual.RepresentativeName);

        var person = Assert.Throws<RequestException>(() =>
            PartnerFields.CleanQuickClient(new QuickClientWrite("individual", "  ", null, null, PartnerStage.Potential, null, null, null, false)));
        var companyName = Assert.Throws<RequestException>(() =>
            PartnerFields.CleanQuickClient(new QuickClientWrite("company", null, null, null, PartnerStage.Potential, null, null, null, false)));
        Assert.Equal("name", person.Errors!.Keys.Single());
        Assert.Equal("name", companyName.Errors!.Keys.Single());

        var badEmail = Assert.Throws<RequestException>(() =>
            PartnerFields.CleanQuickClient(new QuickClientWrite("company", "North", null, "desk", PartnerStage.Potential, null, null, null, false)));
        var badRepresentativeEmail = Assert.Throws<RequestException>(() =>
            PartnerFields.CleanQuickClient(new QuickClientWrite("company", "North", null, null, PartnerStage.Potential, "Ani", null, "desk", false)));
        Assert.Equal("Enter a valid email address.", badEmail.Errors!["email"].Single());
        Assert.Equal("representativeEmail", badRepresentativeEmail.Errors!.Keys.Single());

        var nameless = Assert.Throws<RequestException>(() =>
            PartnerFields.CleanQuickClient(new QuickClientWrite("company", "North", null, null, PartnerStage.Potential, " ", "010", null, false)));
        var individualRepresentative = Assert.Throws<RequestException>(() =>
            PartnerFields.CleanQuickClient(new QuickClientWrite("individual", "Ani", null, null, PartnerStage.Potential, "Ani", null, null, false)));
        var kind = Assert.Throws<RequestException>(() =>
            PartnerFields.CleanQuickClient(new QuickClientWrite("supplier", "Ani", null, null, PartnerStage.Potential, null, null, null, false)));
        Assert.Equal("representativeName", nameless.Errors!.Keys.Single());
        Assert.Equal("Enter the representative's name.", nameless.Errors["representativeName"].Single());
        Assert.Equal("representativeName", individualRepresentative.Errors!.Keys.Single());
        Assert.Equal("kind", kind.Errors!.Keys.Single());
    }

    [Fact]
    public void CustomerParty_DistinguishesCompanyFromContact()
    {
        var companyId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var company = new CustomerParty(CustomerPartyKind.Company, companyId);
        var contact = new CustomerParty(CustomerPartyKind.Contact, contactId);
        Assert.Equal(CustomerParty.Company, company.KindCode);
        Assert.Equal(CustomerParty.Contact, contact.KindCode);
        Assert.NotEqual(company, contact);
    }
}
