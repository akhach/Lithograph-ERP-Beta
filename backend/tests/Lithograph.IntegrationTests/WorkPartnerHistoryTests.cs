using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Work;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Work;

namespace Lithograph.IntegrationTests;

public sealed partial class WorkTests
{
    [Fact]
    public async Task PartnerHistory_SeparatesCompanyPersonalAndRepresentativeWork()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var north = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var south = await CreateCompanyAsync(director, "South Press", clientRole: true);
        var nareh = await CreateContactAsync(director, "Nareh Desk", north.Id, clientRole: false);
        var garen = await CreateContactAsync(director, "Garen Sargsyan", null, clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var lobby = await CreateProjectAsync(director, north.Id, "Lobby refresh", null, nareh.Id);
        var cover = await CreateOrderAsync(director, ProjectOrder(lobby.Id, orderType.Id, "Cover", nareh.Id));
        var insert = await CreateOrderAsync(director, ProjectOrder(lobby.Id, orderType.Id, "Insert"));
        var directory = await CreateOrderAsync(director, ProjectOrder(lobby.Id, orderType.Id, "Directory"));
        await FinishOrderAsync(director, insert.Id, insert.Version, "Insert is printed.");
        await CancelOrderAsync(director, directory.Id, directory.Version, "The client removed this piece.");
        var window = await CreateOrderAsync(director, StandaloneOrder(north.Id, "company", orderType.Id, "Window graphic", nareh.Id, quantity: 3));
        var garenCard = await CreateOrderAsync(director, StandaloneOrder(garen.Id, "contact", orderType.Id, "Garen card", quantity: 2));
        var garenProjectResponse = await AuthClient.PostAsync(
            director,
            "/api/work/projects",
            new { customerKind = "contact", customerId = garen.Id, title = "Garen project" },
            headers: Key(Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, garenProjectResponse.StatusCode);
        var garenProject = (await garenProjectResponse.Content.ReadFromJsonAsync<ProjectBody>(TestContext.Current.CancellationToken))!;
        var southProject = await CreateProjectAsync(director, south.Id, "South signs", null, null);
        var side = await CreateProjectAsync(director, north.Id, "Side signs", null, null);
        var handledPiece = await CreateOrderAsync(director, ProjectOrder(side.Id, orderType.Id, "Handled piece", nareh.Id));

        var northHistory = await HistoryAsync(director, "company", north.Id, "company");
        Assert.Equal("Company history is the work for North Press.", northHistory.CompanyHistoryNote);
        Assert.Null(northHistory.PricingNote);
        Assert.Equal(
            new[] { lobby.Id, window.Id, side.Id }.OrderBy(id => id).ToArray(),
            northHistory.Items.Select(item => item.Id).OrderBy(id => id).ToArray());
        Assert.Contains(northHistory.Items, item => item.Id == lobby.Id && item.Kind == PartnerHistoryKinds.Project);
        Assert.Contains(northHistory.Items, item => item.Id == window.Id && item.Kind == PartnerHistoryKinds.Standalone && item.Quantity == 3);
        Assert.DoesNotContain(northHistory.Items, item => item.Id == cover.Id || item.Id == insert.Id || item.Id == directory.Id || item.Id == garenCard.Id || item.Id == handledPiece.Id || item.Id == garenProject.Id);
        var northJson = await director.GetStringAsync(HistoryPath("company", north.Id, "company"), TestContext.Current.CancellationToken);
        Assert.DoesNotContain("\"paid\"", northJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("balance", northJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("0.00", northJson, StringComparison.Ordinal);

        var children = await HistoryChildrenAsync(director, lobby.Id, "company", north.Id, "company", page: 1, pageSize: 20);
        Assert.Equal(3, children.Total);
        Assert.Equal(
            new[] { cover.Id, insert.Id, directory.Id }.OrderBy(id => id).ToArray(),
            children.Items.Select(item => item.Id).OrderBy(id => id).ToArray());
        Assert.Contains(children.Items, item => item.Id == insert.Id && item.DerivedStatus == DerivedWorkStatus.Finished);
        Assert.Contains(children.Items, item => item.Id == directory.Id && item.DerivedStatus == DerivedWorkStatus.Cancelled);
        var secondChild = await HistoryChildrenAsync(director, lobby.Id, "company", north.Id, "company", page: 2, pageSize: 1);
        Assert.Equal(3, secondChild.Total);
        Assert.Single(secondChild.Items);
        Assert.DoesNotContain(northHistory.Items.Select(item => item.Id), id => id == secondChild.Items[0].Id);

        var searched = await HistoryAsync(director, "company", north.Id, "company", "Insert");
        Assert.Equal([lobby.Id], searched.Items.Select(item => item.Id).ToArray());
        var searchedChildren = await HistoryChildrenAsync(director, lobby.Id, "company", north.Id, "company", "Insert");
        Assert.Equal([insert.Id], searchedChildren.Items.Select(item => item.Id).ToArray());

        var narehPersonal = await HistoryAsync(director, "contact", nareh.Id, "personal");
        Assert.Empty(narehPersonal.Items);
        var garenPersonal = await HistoryAsync(director, "contact", garen.Id, "personal");
        Assert.Equal(
            new[] { garenCard.Id, garenProject.Id }.OrderBy(id => id).ToArray(),
            garenPersonal.Items.Select(item => item.Id).OrderBy(id => id).ToArray());
        Assert.DoesNotContain(garenPersonal.Items, item => item.Id == window.Id || item.Id == lobby.Id || item.Id == handledPiece.Id);

        var handled = await HistoryAsync(director, "contact", nareh.Id, "handled");
        Assert.Contains(handled.Items, item => item.Id == lobby.Id && item.Kind == PartnerHistoryKinds.Project);
        Assert.Contains(handled.Items, item => item.Id == window.Id && item.Kind == PartnerHistoryKinds.Standalone);
        Assert.Contains(handled.Items, item => item.Id == handledPiece.Id && item.Kind == PartnerHistoryKinds.ProjectOrder && item.ProjectTitle == "Side signs");
        Assert.DoesNotContain(handled.Items, item => item.Id == cover.Id || item.Id == garenCard.Id || item.Id == southProject.Id || item.Id == side.Id);

        var linked = await director.GetFromJsonAsync<ContactDetail>($"/api/partners/contacts/{nareh.Id}", TestContext.Current.CancellationToken);
        var moved = await UpdateContactAsync(director, linked!, south.Id, active: true);
        var movedCompany = await HistoryAsync(director, "contact", nareh.Id, "company");
        Assert.Equal("Company history is the work for South Press.", movedCompany.CompanyHistoryNote);
        Assert.Contains(movedCompany.Items, item => item.Id == southProject.Id);
        Assert.DoesNotContain(movedCompany.Items, item => item.Id == lobby.Id || item.Id == window.Id || item.Id == handledPiece.Id);
        var stillHandled = await HistoryAsync(director, "contact", nareh.Id, "handled");
        Assert.Contains(stillHandled.Items, item => item.Id == window.Id);
        Assert.Contains(stillHandled.Items, item => item.Id == handledPiece.Id);

        var inactive = await UpdateContactAsync(director, moved, south.Id, active: false);
        Assert.False(inactive.IsActive);
        var afterInactive = await HistoryAsync(director, "contact", nareh.Id, "handled");
        Assert.False(afterInactive.SubjectActive);
        Assert.Contains(afterInactive.Items, item => item.Id == window.Id);

        var unlinked = await HistoryAsync(director, "contact", garen.Id, "company");
        Assert.False(unlinked.CompanyHistoryAvailable);
        Assert.Equal("This contact is not linked to a company, so there is no company history.", unlinked.CompanyHistoryNote);
        Assert.Empty(unlinked.Items);

        await CreateOrderAsync(director, StandaloneOrder(north.Id, "company", orderType.Id, "Alpha piece"));
        await CreateOrderAsync(director, StandaloneOrder(north.Id, "company", orderType.Id, "Beta piece"));
        var gamma = await CreateOrderAsync(director, StandaloneOrder(north.Id, "company", orderType.Id, "Gamma piece"));
        var pageTwo = await HistoryAsync(director, "company", north.Id, "company", page: 2, pageSize: 1);
        Assert.True(pageTwo.Total > 2);
        Assert.Single(pageTwo.Items);
        var foundGamma = await HistoryAsync(director, "company", north.Id, "company", "Gamma piece", page: 1, pageSize: 1);
        Assert.Equal(gamma.Id, foundGamma.Items.Single().Id);
        Assert.Equal(1, foundGamma.Total);

        var wrongView = await director.GetAsync(HistoryPath("company", north.Id, "personal"), TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(wrongView, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var otherProject = await director.GetAsync(
            $"/api/work/partner-history/projects/{southProject.Id}/orders?subject=company&id={north.Id}&view=company",
            TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(otherProject, HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task PartnerHistory_RequiresBothPermissions_AndOmitsPricingWithoutIt()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var north = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var window = await CreateOrderAsync(director, StandaloneOrder(north.Id, "company", orderType.Id, "Window graphic"));
        var partnersId = await PermissionIdAsync(director, PermissionCatalog.ViewPartnersCode);
        var workId = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
        await CreateUserAsync(director, "partners-only", [await CreateRoleAsync(director, "Partners only", [partnersId])]);
        await CreateUserAsync(director, "work-only", [await CreateRoleAsync(director, "Work only", [workId])]);
        await CreateUserAsync(director, "both", [await CreateRoleAsync(director, "Both", [partnersId, workId])]);
        using var partnersOnly = await SignedInAsync("partners-only");
        using var workOnly = await SignedInAsync("work-only");
        using var both = await SignedInAsync("both");

        var partnersDenied = await partnersOnly.GetAsync(HistoryPath("company", north.Id, "company"), TestContext.Current.CancellationToken);
        var partnersBody = await AuthClient.AssertErrorAsync(partnersDenied, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.DoesNotContain(window.Title, partnersBody.Message, StringComparison.Ordinal);
        var workDenied = await workOnly.GetAsync(HistoryPath("company", north.Id, "company"), TestContext.Current.CancellationToken);
        var workBody = await AuthClient.AssertErrorAsync(workDenied, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.DoesNotContain(window.Title, workBody.Message, StringComparison.Ordinal);
        var childDenied = await partnersOnly.GetAsync(
            $"/api/work/partner-history/projects/{Guid.NewGuid()}/orders?subject=company&id={north.Id}&view=company",
            TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(childDenied, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

        var hidden = await both.GetStringAsync(HistoryPath("company", north.Id, "company"), TestContext.Current.CancellationToken);
        Assert.Contains(window.Title, hidden, StringComparison.Ordinal);
        Assert.DoesNotContain("pricingNote", hidden, StringComparison.Ordinal);
        Assert.DoesNotContain("Pricing not available yet", hidden, StringComparison.Ordinal);
        Assert.DoesNotContain("agreedTotal", hidden, StringComparison.Ordinal);
        var shown = await director.GetStringAsync(HistoryPath("company", north.Id, "company"), TestContext.Current.CancellationToken);
        Assert.DoesNotContain("Pricing not available yet", shown, StringComparison.Ordinal);
        Assert.DoesNotContain("agreedTotal", shown, StringComparison.Ordinal);
        var badPage = await director.GetAsync($"/api/work/partner-history?subject=company&id={north.Id}&view=company&page=1&pageSize=51", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(badPage, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
    }

    private static string HistoryPath(string subject, Guid id, string view, string? search = null, int page = 1, int pageSize = 20)
    {
        var path = $"/api/work/partner-history?subject={subject}&id={id}&view={view}&page={page}&pageSize={pageSize}";
        return search is null ? path : path + "&search=" + Uri.EscapeDataString(search);
    }

    private static async Task<HistoryPageBody> HistoryAsync(
        HttpClient client,
        string subject,
        Guid id,
        string view,
        string? search = null,
        int page = 1,
        int pageSize = 20) =>
        (await client.GetFromJsonAsync<HistoryPageBody>(HistoryPath(subject, id, view, search, page, pageSize), TestContext.Current.CancellationToken))!;

    private static async Task<HistoryChildPageBody> HistoryChildrenAsync(
        HttpClient client,
        Guid projectId,
        string subject,
        Guid id,
        string view,
        string? search = null,
        int page = 1,
        int pageSize = 20)
    {
        var path = $"/api/work/partner-history/projects/{projectId}/orders?subject={subject}&id={id}&view={view}&page={page}&pageSize={pageSize}";
        if (search is not null)
        {
            path += "&search=" + Uri.EscapeDataString(search);
        }

        return (await client.GetFromJsonAsync<HistoryChildPageBody>(path, TestContext.Current.CancellationToken))!;
    }

    private static async Task<ContactDetail> UpdateContactAsync(HttpClient client, ContactDetail contact, Guid? companyId, bool active)
    {
        var response = await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/partners/contacts/{contact.Id}", new
        {
            contact.Name,
            companyId,
            isRepresentative = companyId is not null,
            isClient = false,
            isSupplier = false,
            stage = "potential",
            isActive = active,
            contact.Version,
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ContactDetail>(TestContext.Current.CancellationToken))!;
    }

    private sealed record ContactDetail(Guid Id, string Name, bool IsActive, int Version);

    private sealed record HistoryItemBody(
        string Kind,
        Guid Id,
        string Title,
        int? Quantity,
        string DerivedStatus,
        string? ProjectTitle);

    private sealed record HistoryPageBody(
        string CompanyHistoryNote,
        bool CompanyHistoryAvailable,
        bool SubjectActive,
        HistoryItemBody[] Items,
        int Total,
        string? PricingNote);

    private sealed record HistoryChildPageBody(HistoryItemBody[] Items, int Total);
}
