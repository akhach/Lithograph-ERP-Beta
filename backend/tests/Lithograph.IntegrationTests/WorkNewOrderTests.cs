using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Files;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

public sealed partial class WorkTests
{
    [Fact]
    public async Task CreateOrder_SavesChecklistImagesAndTeam_WithoutFinishing()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var owner = await CreateEmployeeAsync(director, "Ani Owner", "AO", "orange");
        var parent = Guid.CreateVersion7();
        var child = Guid.CreateVersion7();
        var image = await UploadPngAsync(director, EncodePng(wide: true), "cover.png");
        var created = await CreateRichOrderAsync(director, new
        {
            kind = WorkKinds.Standalone,
            customerKind = "company",
            customerId = company.Id,
            orderTypeId = orderType.Id,
            title = "Reception cover",
            quantity = 4,
            workState = WorkStates.NeedsClarification,
            isUrgent = false,
            team = Team(owner, TeamRoles.Owner),
            folders = new[] { new { label = "Art", folderPath = @"\\SERVER\Jobs", fileName = "cover.cdr" } },
            images = new[] { new { fileId = image.Id } },
            checklist = new object[]
            {
                new { id = parent, text = "Prepare plates", completed = false, notes = "Cyan\nBlack", folderPath = @"\\SERVER\Jobs", fileName = "cover.cdr", employeeIds = new[] { owner.Id } },
                new { id = child, parentId = parent, text = "Print the proof", completed = true, employeeIds = Array.Empty<Guid>() },
            },
        });

        Assert.Equal("Reception cover", created.Title);
        Assert.Equal(WorkStates.NeedsClarification, created.WorkState);
        Assert.Null(created.WorkFinishedAt);
        Assert.Equal("unavailable", created.SettlementState);
        Assert.Equal(owner.Id, created.Team.Single().EmployeeId);
        Assert.Equal(@"\\SERVER\Jobs", created.Folders.Single().FolderPath);
        Assert.Equal("cover.cdr", created.Folders.Single().FileName);
        Assert.Equal(image.Id, created.Images.Single().FileId);
        Assert.Equal(FileLifecycle.Attached, await ImageLifecycleAsync(image.Id));
        Assert.False(created.Checklist.Single(item => item.Id == parent).Completed);
        Assert.True(created.Checklist.Single(item => item.Id == child).Completed);
        Assert.Equal(parent, created.Checklist.Single(item => item.Id == child).ParentId);
        Assert.Contains(created.Activity, entry => entry.Summary.StartsWith("Created ", StringComparison.Ordinal));
        Assert.DoesNotContain(created.Activity, entry => entry.Summary.Contains("checklist", StringComparison.Ordinal));
        Assert.Equal(1, await CountOrdersAsync());
    }

    [Fact]
    public async Task CreateOrder_RollsBackChecklistAndImageFailures()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var image = await UploadPngAsync(director, EncodePng(wide: false), "proof.png");
        fixture.Factory.FileFault.LifecycleFaults = 1;
        var checklistFailed = await PostOrderAsync(director, new
        {
            kind = WorkKinds.Standalone,
            customerKind = "company",
            customerId = company.Id,
            orderTypeId = orderType.Id,
            title = "Checklist rollback",
            quantity = 1,
            workState = WorkStates.NeedsClarification,
            checklist = new[] { new { id = Guid.CreateVersion7(), text = "Pack it", completed = false, employeeIds = Array.Empty<Guid>() } },
        });
        await AuthClient.AssertErrorAsync(checklistFailed, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        Assert.Equal(0, await CountOrdersAsync());
        Assert.Equal(0, await CountChecklistItemsAsync());

        fixture.Factory.FileFault.LifecycleFaults = 1;
        var imageFailed = await PostOrderAsync(director, new
        {
            kind = WorkKinds.Standalone,
            customerKind = "company",
            customerId = company.Id,
            orderTypeId = orderType.Id,
            title = "Image rollback",
            quantity = 1,
            workState = WorkStates.NeedsClarification,
            images = new[] { new { fileId = image.Id } },
        });
        await AuthClient.AssertErrorAsync(imageFailed, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        Assert.Equal(0, await CountOrdersAsync());
        Assert.Equal(0, await CountImagesAsync());
        Assert.Equal(FileLifecycle.Temporary, await ImageLifecycleAsync(image.Id));
    }

    [Fact]
    public async Task CreateOrder_RetriesOneReference_AndRejectsADifferentPayload()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var body = StandaloneOrder(company.Id, "company", orderType.Id, "Poster");
        var key = Guid.NewGuid();
        var firstTask = PostOrderAsync(director, body, key);
        var secondTask = PostOrderAsync(director, body, key);
        var responses = await Task.WhenAll(firstTask, secondTask);
        Assert.All(responses, response => Assert.True(
            response.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict,
            response.StatusCode.ToString()));
        var replay = await CreateOrderAsync(director, body, key);
        Assert.Equal(1, await CountOrdersAsync());
        var again = await CreateOrderAsync(director, body, key);
        Assert.Equal(replay.Id, again.Id);
        Assert.Equal(replay.ReferenceNumber, again.ReferenceNumber);

        var changed = await PostOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster revised"), key);
        await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        Assert.Equal(1, await CountOrdersAsync());
        Assert.Equal("Poster", (await GetOrderAsync(director, replay.Id)).Title);
    }

    [Fact]
    public async Task EligibleProjects_PagePastTheFirst_AndOmitCancelled()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var owner = await CreateEmployeeAsync(director, "Ani Owner", "AO", "orange");
        var former = await CreateEmployeeAsync(director, "Davit Former", "DF", "pink");
        var first = await CreateProjectAsync(director, company.Id, "Alpha", Team(owner, TeamRoles.Owner, former, TeamRoles.Assignee), null);
        await DeactivateEmployeeAsync(director, former);
        var second = await CreateProjectAsync(director, company.Id, "Beta", null, null);
        var third = await CreateProjectAsync(director, company.Id, "Gamma", null, null);
        var cancelled = await CreateProjectAsync(director, company.Id, "Stopped", null, null);
        await CancelProjectAsync(director, cancelled.Id, cancelled.Version, "The project stopped.");
        var finished = await FinishProjectAsync(director, third.Id, third.Version, "Project work is done.");

        var viewId = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
        var createId = await PermissionIdAsync(director, PermissionCatalog.CreateWorkCode);
        await CreateUserAsync(director, "maker", [await CreateRoleAsync(director, "Maker", [viewId, createId])]);
        await CreateUserAsync(director, "viewer-projects", [await CreateRoleAsync(director, "Viewer only", [viewId])]);
        using var maker = await SignedInAsync("maker");
        using var reader = await SignedInAsync("viewer-projects");

        await AuthClient.AssertErrorAsync(
            await reader.GetAsync("/api/work/eligible-projects?pageSize=1", TestContext.Current.CancellationToken),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        var candidates = await maker.GetFromJsonAsync<CandidateBody[]>("/api/work/assignment-candidates", TestContext.Current.CancellationToken);
        Assert.Contains(candidates!, candidate => candidate.Id == owner.Id);
        Assert.DoesNotContain(candidates!, candidate => candidate.Id == former.Id);

        var page = await maker.GetFromJsonAsync<EligiblePage>("/api/work/eligible-projects?page=2&pageSize=1", TestContext.Current.CancellationToken);
        Assert.Equal(3, page!.Total);
        Assert.Equal(second.ReferenceNumber, page.Items.Single().ReferenceNumber);
        var found = await maker.GetFromJsonAsync<EligiblePage>("/api/work/eligible-projects?search=Alpha&pageSize=20", TestContext.Current.CancellationToken);
        var alpha = found!.Items.Single();
        Assert.Equal(first.Id, alpha.Id);
        Assert.Equal("North Press", alpha.Customer.Name);
        Assert.Equal(owner.Id, alpha.Team.Single(member => member.Role == TeamRoles.Owner).EmployeeId);
        Assert.False(alpha.Team.Single(member => member.EmployeeId == former.Id).EmployeeIsActive);
        var none = await maker.GetFromJsonAsync<EligiblePage>("/api/work/eligible-projects?search=No%20such%20project", TestContext.Current.CancellationToken);
        Assert.Empty(none!.Items);
        var open = await maker.GetFromJsonAsync<EligiblePage>("/api/work/eligible-projects?pageSize=20", TestContext.Current.CancellationToken);
        Assert.Contains(open!.Items, item => item.Id == finished.Id && item.WorkFinished);
        Assert.DoesNotContain(open.Items, item => item.Id == cancelled.Id);

        var clock = await maker.GetFromJsonAsync<ClockBody>("/api/work/creation-clock", TestContext.Current.CancellationToken);
        Assert.Equal("Asia/Yerevan", clock!.TimeZone);
        Assert.Equal("18:00", clock.DefaultDeadlineTime);
    }

    [Fact]
    public async Task CreateOrder_RejectsUnauthorizedCreateAndForeignImages()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var viewId = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
        var createId = await PermissionIdAsync(director, PermissionCatalog.CreateWorkCode);
        var uploadId = await PermissionIdAsync(director, PermissionCatalog.UploadFilesCode);
        await CreateUserAsync(director, "viewer", [await CreateRoleAsync(director, "Viewer", [viewId])]);
        await CreateUserAsync(director, "clerk", [await CreateRoleAsync(director, "Clerk", [viewId, createId, uploadId])]);
        using var viewer = await SignedInAsync("viewer");
        using var clerk = await SignedInAsync("clerk");
        var denied = await PostOrderAsync(viewer, StandaloneOrder(company.Id, "company", orderType.Id, "Hidden"));
        await AuthClient.AssertErrorAsync(denied, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.Equal(0, await CountOrdersAsync());

        var foreign = await UploadPngAsync(clerk, EncodePng(wide: true), "clerk.png");
        var attached = await PostOrderAsync(director, new
        {
            kind = WorkKinds.Standalone,
            customerKind = "company",
            customerId = company.Id,
            orderTypeId = orderType.Id,
            title = "Foreign image",
            quantity = 1,
            workState = WorkStates.NeedsClarification,
            images = new[] { new { fileId = foreign.Id } },
        });
        await AuthClient.AssertErrorAsync(attached, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.Equal(0, await CountOrdersAsync());
        Assert.Equal(FileLifecycle.Temporary, await ImageLifecycleAsync(foreign.Id));
    }

    [Fact]
    public async Task CreateOrder_ReusesTheKeyAfterARejectedCreate()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var key = Guid.NewGuid();
        var rejected = await PostOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "  "), key);
        await AuthClient.AssertErrorAsync(rejected, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var created = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Reception cover"), key);
        var replay = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Reception cover"), key);
        Assert.Equal(created.Id, replay.Id);
        Assert.Equal(created.ReferenceNumber, replay.ReferenceNumber);
        Assert.Equal(1, await CountOrdersAsync());
    }

    [Fact]
    public async Task CreateOrder_ResolvesAReusedKeyWithoutRevealingAnotherActorsOrder()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var viewId = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
        var createId = await PermissionIdAsync(director, PermissionCatalog.CreateWorkCode);
        await CreateUserAsync(director, "viewer-resolve", [await CreateRoleAsync(director, "Resolve viewer", [viewId])]);
        await CreateUserAsync(director, "maker-resolve", [await CreateRoleAsync(director, "Resolve maker", [createId])]);
        using var viewer = await SignedInAsync("viewer-resolve");
        using var maker = await SignedInAsync("maker-resolve");

        var unusedKey = Guid.NewGuid();
        var rejected = await PostOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "  "), unusedKey);
        await AuthClient.AssertErrorAsync(rejected, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        var key = Guid.NewGuid();
        var created = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "One job"), key);
        var mismatch = await AuthClient.AssertErrorAsync(
            await PostOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Other job"), key),
            HttpStatusCode.UnprocessableEntity,
            ErrorCodes.IdempotencyKeyReused);
        Assert.DoesNotContain(created.ReferenceNumber, mismatch.Message, StringComparison.Ordinal);

        var matched = await director.GetFromJsonAsync<CreationMatch>(
            $"/api/work/order-creations/{key}",
            TestContext.Current.CancellationToken);
        Assert.Equal(created.Id, matched!.Id);
        Assert.Equal(created.ReferenceNumber, matched.ReferenceNumber);
        Assert.Equal(created.Version, matched.Version);

        var hidden = await AuthClient.AssertErrorAsync(
            await viewer.GetAsync($"/api/work/order-creations/{key}", TestContext.Current.CancellationToken),
            HttpStatusCode.NotFound,
            ErrorCodes.NotFound);
        Assert.Equal("This save could not be matched to an order.", hidden.Message);
        Assert.DoesNotContain(created.ReferenceNumber, hidden.Message, StringComparison.Ordinal);

        var makerKey = Guid.NewGuid();
        var makerOrder = await CreateOrderAsync(maker, StandaloneOrder(company.Id, "company", orderType.Id, "Maker job"), makerKey);
        var makerDenied = await AuthClient.AssertErrorAsync(
            await maker.GetAsync($"/api/work/order-creations/{makerKey}", TestContext.Current.CancellationToken),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        Assert.DoesNotContain(makerOrder.ReferenceNumber, makerDenied.Message, StringComparison.Ordinal);
        var makerHidden = await AuthClient.AssertErrorAsync(
            await director.GetAsync($"/api/work/order-creations/{makerKey}", TestContext.Current.CancellationToken),
            HttpStatusCode.NotFound,
            ErrorCodes.NotFound);
        Assert.DoesNotContain(makerOrder.ReferenceNumber, makerHidden.Message, StringComparison.Ordinal);

        using var anonymous = fixture.Factory.CreateClient();
        await AuthClient.AssertErrorAsync(
            await anonymous.GetAsync($"/api/work/order-creations/{key}", TestContext.Current.CancellationToken),
            HttpStatusCode.Unauthorized,
            ErrorCodes.Unauthenticated);

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(2, await db.WorkOrders.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(2, await db.WorkOrders.Select(order => order.ReferenceNumber).Distinct().CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(2, (await db.ReferenceCounters.SingleAsync(counter => counter.Kind == "order", TestContext.Current.CancellationToken)).LastValue);
    }

    private sealed record CreationMatch(Guid Id, string ReferenceNumber, int Version);

    [Fact]
    public async Task Representative_SelectsACompanyContact_AndKeepsAnOldSelection()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var other = await CreateCompanyAsync(director, "South Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var desk = await CreateContactAsync(director, "Nareh Desk", company.Id, clientRole: false);
        var outsider = await CreateContactAsync(director, "Other Person", other.Id, clientRole: false);
        var kept = await CreateContactAsync(director, "Old Desk", company.Id, clientRole: false);
        var moved = await CreateContactAsync(director, "Moved Person", company.Id, clientRole: false);
        for (var number = 1; number <= 21; number += 1)
        {
            await CreateContactAsync(director, $"Contact {number:00}", company.Id, clientRole: false);
        }

        var viewId = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
        var editId = await PermissionIdAsync(director, PermissionCatalog.EditWork.Code);
        await CreateUserAsync(director, "viewer-contacts", [await CreateRoleAsync(director, "Viewer contacts", [viewId])]);
        await CreateUserAsync(director, "editor-contacts", [await CreateRoleAsync(director, "Editor contacts", [viewId, editId])]);
        using var viewer = await SignedInAsync("viewer-contacts");
        using var editor = await SignedInAsync("editor-contacts");
        await AuthClient.AssertErrorAsync(
            await viewer.GetAsync($"/api/work/company-contacts?companyId={company.Id}&pageSize=20", TestContext.Current.CancellationToken),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        var secondPage = await editor.GetFromJsonAsync<ContactPage>(
            $"/api/work/company-contacts?companyId={company.Id}&page=2&pageSize=20",
            TestContext.Current.CancellationToken);
        Assert.Equal(24, secondPage!.Total);
        Assert.Contains(secondPage.Items, item => item.Name == "Contact 21");
        Assert.Equal(4, secondPage.Items.Length);
        var found = await editor.GetFromJsonAsync<ContactPage>(
            $"/api/work/company-contacts?companyId={company.Id}&search=Nareh",
            TestContext.Current.CancellationToken);
        Assert.Equal(desk.Id, found!.Items.Single().Id);
        var empty = await editor.GetFromJsonAsync<ContactPage>(
            $"/api/work/company-contacts?companyId={company.Id}&search=No%20such%20contact",
            TestContext.Current.CancellationToken);
        Assert.Empty(empty!.Items);

        var created = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Reception cover", desk.Id));
        Assert.Equal(desk.Id, created.Representative!.Id);
        Assert.Contains(created.Activity, entry => entry.Summary.Contains("Representative", StringComparison.Ordinal));
        var storedDesk = await director.GetFromJsonAsync<ContactRecord>($"/api/partners/contacts/{desk.Id}", TestContext.Current.CancellationToken);
        Assert.False(storedDesk!.IsClient);
        var wrongCompany = await PostOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Wrong contact", outsider.Id));
        await AuthClient.AssertErrorAsync(wrongCompany, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        var keptOrder = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Kept contact", kept.Id));
        await UpdateContactAsync(director, kept.Id, company.Id, active: false);
        var inactive = await GetRepresentativeOrderAsync(director, keptOrder.Id);
        Assert.Equal("Old Desk", inactive.Representative!.Name);
        Assert.False(inactive.Representative.IsActive);
        Assert.True(inactive.Representative.LinkedToCustomer);
        var savedInactive = await ReadRepresentativeOrderAsync(await PutRepresentativeAsync(director, inactive, kept.Id, "Kept contact revised"));
        Assert.Equal(kept.Id, savedInactive.Representative!.Id);
        Assert.Contains(savedInactive.Activity, entry => entry.Summary.Contains("title", StringComparison.Ordinal));
        var changedContact = await ReadRepresentativeOrderAsync(await PutRepresentativeAsync(director, savedInactive, desk.Id, "Kept contact revised"));
        Assert.Equal(desk.Id, changedContact.Representative!.Id);
        Assert.Contains(changedContact.Activity, entry => entry.Summary.Contains("representative", StringComparison.Ordinal));

        var movedOrder = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Moved contact", moved.Id));
        await UpdateContactAsync(director, moved.Id, other.Id, active: true);
        var relinked = await GetRepresentativeOrderAsync(director, movedOrder.Id);
        Assert.Equal("Moved Person", relinked.Representative!.Name);
        Assert.False(relinked.Representative.LinkedToCustomer);
        var savedRelinked = await ReadRepresentativeOrderAsync(await PutRepresentativeAsync(director, relinked, moved.Id, "Moved contact revised"));
        Assert.Equal(moved.Id, savedRelinked.Representative!.Id);
        var replaced = await PutRepresentativeAsync(director, savedRelinked, outsider.Id, "Moved contact replaced");
        await AuthClient.AssertErrorAsync(replaced, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
    }

    private static async Task<RepresentativeOrder> GetRepresentativeOrderAsync(HttpClient client, Guid orderId) =>
        (await client.GetFromJsonAsync<RepresentativeOrder>($"/api/work/orders/{orderId}", TestContext.Current.CancellationToken))!;

    private static async Task<RepresentativeOrder> ReadRepresentativeOrderAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RepresentativeOrder>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PutRepresentativeAsync(HttpClient client, RepresentativeOrder order, Guid representativeId, string title) =>
        AuthClient.SendAsync(client, HttpMethod.Put, $"/api/work/orders/{order.Id}", new
        {
            order.OrderTypeId,
            title,
            order.Description,
            order.Quantity,
            order.WorkState,
            order.Deadline,
            order.IsUrgent,
            representativeContactId = representativeId,
            order.Version,
        });

    private static async Task UpdateContactAsync(HttpClient client, Guid contactId, Guid companyId, bool active)
    {
        var stored = await client.GetFromJsonAsync<ContactRecord>($"/api/partners/contacts/{contactId}", TestContext.Current.CancellationToken);
        var response = await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/partners/contacts/{contactId}", new
        {
            stored!.Name,
            companyId,
            isRepresentative = true,
            stored.IsClient,
            isSupplier = false,
            stored.Stage,
            isActive = active,
            stored.Version,
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<int> CountOrdersAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.WorkOrders.CountAsync(TestContext.Current.CancellationToken);
    }

    private async Task<int> CountChecklistItemsAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.ChecklistItems.CountAsync(TestContext.Current.CancellationToken);
    }

    private async Task<int> CountImagesAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.ImageAttachments.CountAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<CreatedOrder> CreateRichOrderAsync(HttpClient client, object body)
    {
        var response = await PostOrderAsync(client, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CreatedOrder>(TestContext.Current.CancellationToken))!;
    }

    private sealed record CreatedOrder(
        Guid Id,
        string ReferenceNumber,
        string Title,
        string WorkState,
        DateTimeOffset? WorkFinishedAt,
        string SettlementState,
        TeamBody[] Team,
        ActivityBody[] Activity,
        FolderBody[] Folders,
        CreatedImage[] Images,
        CreatedChecklistItem[] Checklist);

    private sealed record CreatedImage(Guid FileId);

    private sealed record CreatedChecklistItem(Guid Id, Guid? ParentId, bool Completed, string Text);

    private sealed record EligiblePage(EligibleItem[] Items, int Page, int PageSize, int Total);

    private sealed record EligibleItem(Guid Id, string ReferenceNumber, string Title, CustomerBody Customer, bool WorkFinished, TeamBody[] Team);

    private sealed record ClockBody(string TimeZone, string DefaultDeadlineTime);

    private sealed record ContactPage(ContactName[] Items, int Page, int PageSize, int Total);

    private sealed record ContactName(Guid Id, string Name);

    private sealed record ContactRecord(Guid Id, string Name, bool IsClient, string Stage, int Version);

    private sealed record RepresentativeOrder(
        Guid Id,
        Guid OrderTypeId,
        string? Description,
        int Quantity,
        string WorkState,
        DateTimeOffset? Deadline,
        bool IsUrgent,
        int Version,
        RepresentativeBody? Representative,
        ActivityBody[] Activity);

    private sealed record RepresentativeBody(Guid Id, string Name, bool IsActive, bool LinkedToCustomer);
}
