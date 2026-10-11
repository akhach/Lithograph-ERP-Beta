using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class QuickClientTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task QuickCreate_AssignsClientAndActive_AndSavesTheRepresentativeAtomically()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();

        var missingStage = await PostAsync(director, QuickBody("company", "North Press", stage: null), Guid.NewGuid());
        await AuthClient.AssertErrorAsync(missingStage, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        var badEmail = await PostAsync(director, QuickBody("company", "North Press", "potential", email: "desk"), Guid.NewGuid());
        await AuthClient.AssertErrorAsync(badEmail, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        var individualRepresentative = await PostAsync(
            director,
            QuickBody("individual", "Ani", "potential", representativeName: "Ani"),
            Guid.NewGuid());
        await AuthClient.AssertErrorAsync(individualRepresentative, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        await AssertCountsAsync(0, 0);

        var companyKey = Guid.NewGuid();
        var company = await CreateAsync(director, QuickBody("company", " North Press ", "potential"), companyKey);
        Assert.Equal("company", company.Party.Kind);
        Assert.Equal("North Press", company.Party.Name);
        Assert.True(company.Party.IsActive);
        var replay = await CreateAsync(director, QuickBody("company", " North Press ", "potential"), companyKey);
        Assert.Equal(company.Party.Id, replay.Party.Id);

        var representativeKey = Guid.NewGuid();
        var withRepresentative = await CreateAsync(
            director,
            QuickBody("company", "Արարատ տպարան", "established", representativeName: "Անի Պետրոսյան", representativePhone: "055 111 222", representativeEmail: "ani@example.test"),
            representativeKey);
        var individual = await CreateAsync(director, QuickBody("individual", "Լիլիթ Սարգսյան", "potential", email: "lilit@example.test"), Guid.NewGuid());
        Assert.Equal("contact", individual.Party.Kind);

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var companies = await db.PartnerCompanies.OrderBy(item => item.Name).ToListAsync(TestContext.Current.CancellationToken);
        var contacts = await db.Contacts.OrderBy(item => item.Name).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, companies.Count);
        Assert.Equal(2, contacts.Count);

        var north = companies.Single(item => item.Id == company.Party.Id);
        Assert.True(north.IsClient);
        Assert.False(north.IsSupplier);
        Assert.True(north.IsActive);
        Assert.Equal("potential", north.Stage);
        Assert.DoesNotContain(contacts, contact => contact.CompanyId == north.Id);

        var press = companies.Single(item => item.Id == withRepresentative.Party.Id);
        Assert.Equal("Արարատ տպարան", press.Name);
        Assert.True(press.IsClient);
        Assert.False(press.IsSupplier);
        Assert.True(press.IsActive);
        Assert.Equal("established", press.Stage);
        var representative = contacts.Single(contact => contact.CompanyId == press.Id);
        Assert.Equal("Անի Պետրոսյան", representative.Name);
        Assert.Equal("055 111 222", representative.Phone);
        Assert.Equal("ani@example.test", representative.Email);
        Assert.True(representative.IsRepresentative);
        Assert.False(representative.IsClient);
        Assert.False(representative.IsSupplier);
        Assert.True(representative.IsActive);
        Assert.Equal("established", representative.Stage);
        Assert.Equal(representative.Id, withRepresentative.Representative!.Id);
        Assert.Equal("Անի Պետրոսյան", withRepresentative.Representative.Name);
        Assert.Null(company.Representative);
        Assert.Null(individual.Representative);
        var replayedRepresentative = await CreateAsync(
            director,
            QuickBody("company", "Արարատ տպարան", "established", representativeName: "Անի Պետրոսյան", representativePhone: "055 111 222", representativeEmail: "ani@example.test"),
            representativeKey);
        Assert.Equal(representative.Id, replayedRepresentative.Representative!.Id);

        var person = contacts.Single(contact => contact.Id == individual.Party.Id);
        Assert.Null(person.CompanyId);
        Assert.False(person.IsRepresentative);
        Assert.True(person.IsClient);
        Assert.False(person.IsSupplier);
        Assert.True(person.IsActive);
        Assert.Equal("potential", person.Stage);
        Assert.Equal("Լիլիթ Սարգսյան", person.Name);

        var quickRecords = await db.IdempotencyRecords
            .Where(record => record.CommandType == "partners.quick_create_client")
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(3, quickRecords.Count);
        Assert.All(quickRecords, record => Assert.Equal("other", record.CommandClass));
        Assert.All(quickRecords, record => Assert.NotNull(record.ExpiresAt));
        Assert.Contains(quickRecords, record => record.ResourceId == press.Id && record.ResourceType == "partner_company");
        Assert.Contains(quickRecords, record => record.ResourceId == person.Id && record.ResourceType == "partner_contact");
    }

    [Fact]
    public async Task InjectedFailure_RollsBackTheCompanyAndRepresentative()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var key = Guid.NewGuid();
        var body = QuickBody("company", "Rollback Press", "potential", representativeName: "Rollback Person");
        fixture.Factory.QuickClientFault.Remaining = 1;
        try
        {
            var failed = await PostAsync(director, body, key);
            var text = await failed.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
            Assert.Contains("An unexpected error occurred.", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Injected", text, StringComparison.Ordinal);
            await AssertCountsAsync(0, 0, 0);
        }
        finally
        {
            fixture.Factory.QuickClientFault.Remaining = 0;
        }

        var created = await CreateAsync(director, body, key);
        var replay = await CreateAsync(director, body, key);
        Assert.Equal(created.Party.Id, replay.Party.Id);
        await AssertCountsAsync(1, 1, 1);

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var contact = await db.Contacts.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(created.Party.Id, contact.CompanyId);
        Assert.False(contact.IsClient);
        Assert.True(contact.IsRepresentative);
    }

    [Fact]
    public async Task ConcurrentRetryAndConfirmation_CreateOneIntendedResult()
    {
        await fixture.ResetAsync();
        using var first = await DirectorClientAsync();
        using var second = await SignedInDirectorAsync();
        var key = Guid.NewGuid();
        var body = QuickBody("company", "Concurrent Press", "potential", representativeName: "Concurrent Person");
        var results = await Task.WhenAll(PostAsync(first, body, key), PostAsync(second, body, key));
        Assert.All(results, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        var created = await Task.WhenAll(results.Select(ReadCreatedAsync));
        Assert.Equal(created[0].Party.Id, created[1].Party.Id);
        await AssertCountsAsync(1, 1);

        var replay = await CreateAsync(first, body, key);
        Assert.Equal(created[0].Party.Id, replay.Party.Id);

        await CreateCompanyAsync(first, "Acme Press", clientRole: true, supplier: false, stage: "potential", active: true);
        var warningKey = Guid.NewGuid();
        var warned = await PostAsync(first, QuickBody("company", "Acme Press", "established"), warningKey);
        var warning = await ReadConfirmationAsync(warned);
        Assert.Contains(warning.Matches, match => match.MatchedName == "Acme Press" && match.Selectable);
        await AssertCountsAsync(2, 1);
        var quickRowsBeforeConfirm = await CountQuickRecordsAsync();
        Assert.Equal(1, quickRowsBeforeConfirm);

        var confirmed = await CreateAsync(first, QuickBody("company", "Acme Press", "established", confirm: true), warningKey);
        Assert.NotEqual(created[0].Party.Id, confirmed.Party.Id);
        var confirmedAgain = await CreateAsync(first, QuickBody("company", "Acme Press", "established", confirm: true), warningKey);
        Assert.Equal(confirmed.Party.Id, confirmedAgain.Party.Id);
        await AssertCountsAsync(3, 1);

        var stillWarning = await PostAsync(first, QuickBody("company", "Acme Press", "established"), warningKey);
        await ReadConfirmationAsync(stillWarning);
        var changed = await PostAsync(first, QuickBody("company", "Acme Press Changed", "established", confirm: true), warningKey);
        await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, "IDEMPOTENCY_KEY_REUSED");
        await AssertCountsAsync(3, 1);

        var spacedKey = Guid.NewGuid();
        var spaced = await CreateAsync(first, QuickBody("individual", "Spaced ", "potential"), spacedKey);
        var spacedReplay = await CreateAsync(first, QuickBody("individual", "Spaced ", "potential"), spacedKey);
        Assert.Equal(spaced.Party.Id, spacedReplay.Party.Id);
        Assert.Equal("Spaced", spaced.Party.Name);
        var trimmed = await ReadConfirmationAsync(await PostAsync(first, QuickBody("individual", "Spaced", "potential"), spacedKey));
        Assert.Contains(trimmed.Matches, match => match.PartyId == spaced.Party.Id && match.Selectable);
        var trimmedConfirm = await PostAsync(first, QuickBody("individual", "Spaced", "potential", confirm: true), spacedKey);
        await AuthClient.AssertErrorAsync(trimmedConfirm, HttpStatusCode.UnprocessableEntity, "IDEMPOTENCY_KEY_REUSED");
    }

    [Fact]
    public async Task DuplicateWarning_DoesNotMergeOrPromote_AndSelectionStaysExplicit()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var press = await CreateCompanyAsync(director, "Արարատ տպարան", clientRole: true, supplier: false, stage: "potential", active: true, phone: "010111222", email: "desk@example.test");
        var supplier = await CreateCompanyAsync(director, "Paper Mill", clientRole: false, supplier: true, stage: "established", active: true);
        var dormant = await CreateCompanyAsync(director, "Old Client", clientRole: true, supplier: false, stage: "potential", active: true);
        await DeactivateCompanyAsync(director, dormant.Id, dormant.Name);
        await CreateContactAsync(director, "Ani Rep", press.Id, representative: true, clientRole: false, supplier: false, stage: "potential", active: true, phone: "055111222");
        var individual = await CreateContactAsync(director, "Lone Person", null, representative: false, clientRole: true, supplier: false, stage: "established", active: true);
        var supplierPerson = await CreateContactAsync(director, "Supplier Person", null, representative: false, clientRole: false, supplier: true, stage: "potential", active: true);

        var armenian = await ReadConfirmationAsync(await PostAsync(director, QuickBody("company", "Արարատ", "potential"), Guid.NewGuid()));
        var pressMatch = Assert.Single(armenian.Matches, match => match.PartyId == press.Id && match.MatchKind == "company");
        Assert.True(pressMatch.Selectable);
        Assert.True(pressMatch.IsClient);
        Assert.True(pressMatch.IsActive);
        Assert.Equal("Company", pressMatch.Context);

        var representative = await ReadConfirmationAsync(await PostAsync(director, QuickBody("individual", "Ani Rep", "potential"), Guid.NewGuid()));
        var representativeMatch = Assert.Single(representative.Matches, match => match.MatchKind == "representative");
        Assert.Equal("Ani Rep", representativeMatch.MatchedName);
        Assert.Equal("Representative at Արարատ տպարան", representativeMatch.Context);
        Assert.False(representativeMatch.IsClient);
        Assert.True(representativeMatch.Selectable);
        Assert.Equal("company", representativeMatch.PartyKind);
        Assert.Equal(press.Id, representativeMatch.PartyId);

        var supplierMatch = Assert.Single(
            (await ReadConfirmationAsync(await PostAsync(director, QuickBody("company", "Paper Mill", "potential"), Guid.NewGuid()))).Matches,
            match => match.PartyId == supplier.Id);
        Assert.False(supplierMatch.Selectable);
        Assert.False(supplierMatch.IsClient);
        Assert.True(supplierMatch.IsSupplier);

        var dormantMatch = Assert.Single(
            (await ReadConfirmationAsync(await PostAsync(director, QuickBody("company", "Old Client", "potential"), Guid.NewGuid()))).Matches,
            match => match.MatchedName == "Old Client" && match.MatchKind == "company");
        Assert.False(dormantMatch.Selectable);
        Assert.False(dormantMatch.IsActive);
        Assert.True(dormantMatch.IsClient);

        var lone = Assert.Single(
            (await ReadConfirmationAsync(await PostAsync(director, QuickBody("individual", "Lone Person", "potential"), Guid.NewGuid()))).Matches,
            match => match.PartyId == individual.Id);
        Assert.Equal("individual", lone.MatchKind);
        Assert.Equal("Individual", lone.Context);
        Assert.True(lone.Selectable);

        var supplierIndividual = Assert.Single(
            (await ReadConfirmationAsync(await PostAsync(director, QuickBody("individual", "Supplier Person", "potential"), Guid.NewGuid()))).Matches,
            match => match.PartyId == supplierPerson.Id);
        Assert.False(supplierIndividual.Selectable);
        Assert.False(supplierIndividual.IsClient);

        var byPhone = await ReadConfirmationAsync(await PostAsync(director, QuickBody("company", "Different Name", "potential", phone: "010111222"), Guid.NewGuid()));
        Assert.Contains(byPhone.Matches, match => match.PartyId == press.Id);
        var byEmail = await ReadConfirmationAsync(await PostAsync(director, QuickBody("company", "Another Name", "potential", email: "desk@example.test"), Guid.NewGuid()));
        Assert.Contains(byEmail.Matches, match => match.PartyId == press.Id);
        await AssertCountsAsync(3, 3);

        var separateSupplier = await CreateAsync(director, QuickBody("company", "Paper Mill", "potential", confirm: true), Guid.NewGuid());
        var separateInactive = await CreateAsync(director, QuickBody("company", "Old Client", "established", confirm: true), Guid.NewGuid());
        var separatePerson = await CreateAsync(director, QuickBody("individual", "Supplier Person", "potential", confirm: true), Guid.NewGuid());
        Assert.NotEqual(supplier.Id, separateSupplier.Party.Id);
        Assert.NotEqual(dormant.Id, separateInactive.Party.Id);
        Assert.NotEqual(supplierPerson.Id, separatePerson.Party.Id);

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var storedSupplier = await db.PartnerCompanies.SingleAsync(company => company.Id == supplier.Id, TestContext.Current.CancellationToken);
        var storedDormant = await db.PartnerCompanies.SingleAsync(company => company.Id == dormant.Id, TestContext.Current.CancellationToken);
        var storedSupplierPerson = await db.Contacts.SingleAsync(contact => contact.Id == supplierPerson.Id, TestContext.Current.CancellationToken);
        var createdPerson = await db.Contacts.SingleAsync(contact => contact.Id == separatePerson.Party.Id, TestContext.Current.CancellationToken);
        Assert.False(storedSupplier.IsClient);
        Assert.True(storedSupplier.IsSupplier);
        Assert.False(storedDormant.IsActive);
        Assert.True(storedDormant.IsClient);
        Assert.False(storedSupplierPerson.IsClient);
        Assert.True(createdPerson.IsClient);
        Assert.Null(createdPerson.CompanyId);
        Assert.True((await db.PartnerCompanies.SingleAsync(company => company.Id == separateInactive.Party.Id, TestContext.Current.CancellationToken)).IsActive);

        for (var index = 0; index < 21; index++)
        {
            await CreateCompanyAsync(director, $"Match {index:00}", clientRole: true, supplier: false, stage: "potential", active: true);
        }

        var bounded = await ReadConfirmationAsync(await PostAsync(director, QuickBody("company", "Match", "potential"), Guid.NewGuid()));
        Assert.Equal(20, bounded.Matches.Length);
        Assert.True(bounded.Truncated);
        Assert.Equal(3 + 21 + 2, await db.PartnerCompanies.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PermissionsAndNewClientSelection_DoNotChangeExistingFilters()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        await CreateCompanyAsync(director, "Hidden Partner", clientRole: true, supplier: false, stage: "potential", active: true);
        var visible = await CreateCompanyAsync(director, "Visible Client", clientRole: true, supplier: true, stage: "established", active: true);
        var dormant = await CreateCompanyAsync(director, "Dormant Client", clientRole: true, supplier: false, stage: "potential", active: true);
        await DeactivateCompanyAsync(director, dormant.Id, dormant.Name);
        await CreateCompanyAsync(director, "Only Supply", clientRole: false, supplier: true, stage: "potential", active: true);
        var linked = await CreateContactAsync(director, "Kept Contact", dormant.Id, representative: false, clientRole: false, supplier: false, stage: "potential", active: true);

        var viewId = await PermissionIdAsync(director, "partners.view_partners");
        var createId = await PermissionIdAsync(director, "partners.create_partners");
        var viewerRole = await CreateRoleAsync(director, "Quick viewer", [viewId]);
        var makerRole = await CreateRoleAsync(director, "Quick maker", [createId]);
        var bothRole = await CreateRoleAsync(director, "Quick both", [viewId, createId]);
        await CreateUserAsync(director, "viewer", [viewerRole]);
        await CreateUserAsync(director, "maker", [makerRole]);
        await CreateUserAsync(director, "clerk", [bothRole]);

        using var viewer = await SignedInAsync("viewer");
        using var maker = await SignedInAsync("maker");
        using var clerk = await SignedInAsync("clerk");
        using var anonymous = fixture.Factory.CreateClient();

        var viewerDenied = await PostAsync(viewer, QuickBody("company", "Hidden Partner", "potential"), Guid.NewGuid());
        var makerDenied = await PostAsync(maker, QuickBody("company", "Hidden Partner", "potential"), Guid.NewGuid());
        await AssertForbiddenWithoutNameAsync(viewerDenied, "Hidden Partner");
        await AssertForbiddenWithoutNameAsync(makerDenied, "Hidden Partner");
        var unsigned = await AuthClient.PostAsync(anonymous, "/api/partners/quick-clients", QuickBody("company", "Hidden Partner", "potential"));
        await AuthClient.AssertErrorAsync(unsigned, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        var missingKey = await AuthClient.PostAsync(director, "/api/partners/quick-clients", QuickBody("company", "No Key Press", "potential"));
        await AuthClient.AssertErrorAsync(missingKey, HttpStatusCode.BadRequest, "VALIDATION_FAILED");

        var allowed = await CreateAsync(clerk, QuickBody("individual", "Clerk Client", "potential"), Guid.NewGuid());
        Assert.Equal("Clerk Client", allowed.Party.Name);
        Assert.True(allowed.Party.IsActive);

        var all = await ListSelectionAsync(director, "");
        Assert.Contains(all.Items, item => item.Id == visible.Id);
        Assert.Contains(all.Items, item => item.Id == dormant.Id && item.IsActive == false);
        Assert.DoesNotContain(all.Items, item => item.Name == "Only Supply");
        var newer = await ListSelectionAsync(director, "eligible=new&pageSize=100");
        Assert.Contains(newer.Items, item => item.Id == visible.Id && item.IsActive);
        Assert.DoesNotContain(newer.Items, item => item.Id == dormant.Id);
        Assert.DoesNotContain(newer.Items, item => item.Name == "Only Supply");
        var inactive = await ListSelectionAsync(director, "eligible=inactive");
        Assert.Contains(inactive.Items, item => item.Id == dormant.Id && item.IsActive == false);
        Assert.DoesNotContain(inactive.Items, item => item.Id == visible.Id);
        var invalid = await director.GetAsync("/api/partners/client-selection?eligible=nope", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(invalid, HttpStatusCode.BadRequest, "VALIDATION_FAILED");

        var companies = await director.GetFromJsonAsync<Page<CompanyItem>>("/api/partners/companies?active=all&pageSize=100", TestContext.Current.CancellationToken);
        Assert.Contains(companies!.Items, item => item.Id == dormant.Id && item.IsActive == false);
        var suppliers = await director.GetFromJsonAsync<Page<CompanyItem>>("/api/partners/companies?role=supplier&active=all", TestContext.Current.CancellationToken);
        Assert.Contains(suppliers!.Items, item => item.Name == "Only Supply");
        var contact = await director.GetFromJsonAsync<ContactItem>($"/api/partners/contacts/{linked.Id}", TestContext.Current.CancellationToken);
        Assert.Equal(dormant.Id, contact!.CompanyId);
        Assert.False(contact.CompanyIsActive);
    }

    private async Task AssertCountsAsync(int companies, int contacts, int? quickRecords = null)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(companies, await db.PartnerCompanies.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(contacts, await db.Contacts.CountAsync(TestContext.Current.CancellationToken));
        if (quickRecords is int expected)
        {
            Assert.Equal(
                expected,
                await db.IdempotencyRecords.CountAsync(record => record.CommandType == "partners.quick_create_client", TestContext.Current.CancellationToken));
        }
    }

    private async Task<int> CountQuickRecordsAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.IdempotencyRecords.CountAsync(record => record.CommandType == "partners.quick_create_client", TestContext.Current.CancellationToken);
    }

    private async Task<HttpClient> DirectorClientAsync()
    {
        var client = fixture.Factory.CreateClient();
        var setup = await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password });
        Assert.Equal(HttpStatusCode.NoContent, setup.StatusCode);
        return await SignedInDirectorAsync(client);
    }

    private async Task<HttpClient> SignedInDirectorAsync(HttpClient? client = null)
    {
        client ??= fixture.Factory.CreateClient();
        var login = await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private async Task<HttpClient> SignedInAsync(string username)
    {
        var client = fixture.Factory.CreateClient();
        var login = await AuthClient.PostAsync(client, "/api/auth/login", new { username, password = ClerkPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private static async Task<Guid> PermissionIdAsync(HttpClient client, string code)
    {
        var permissions = await client.GetFromJsonAsync<PermissionItem[]>("/api/access/permissions", TestContext.Current.CancellationToken);
        return permissions!.Single(permission => permission.Code == code).Id;
    }

    private static async Task<Guid> CreateRoleAsync(HttpClient client, string name, Guid[] permissionIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/roles", new { name, permissionIds });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RoleItem>(TestContext.Current.CancellationToken))!.Id;
    }

    private static async Task CreateUserAsync(HttpClient client, string username, Guid[] roleIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/users", new { username, password = ClerkPassword, isActive = true, roleIds });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task<CompanyItem> CreateCompanyAsync(
        HttpClient client,
        string name,
        bool clientRole,
        bool supplier,
        string stage,
        bool active,
        string? phone = null,
        string? email = null)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/companies",
            new { name, phone, email, isClient = clientRole, isSupplier = supplier, stage, isActive = active },
            headers: Key(Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CompanyItem>(TestContext.Current.CancellationToken))!;
    }

    private static async Task DeactivateCompanyAsync(HttpClient client, Guid id, string name)
    {
        var response = await AuthClient.SendAsync(
            client,
            HttpMethod.Put,
            $"/api/partners/companies/{id}",
            new { name, isClient = true, isSupplier = false, stage = "potential", isActive = false, version = 1 });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<ContactItem> CreateContactAsync(
        HttpClient client,
        string name,
        Guid? companyId,
        bool representative,
        bool clientRole,
        bool supplier,
        string stage,
        bool active,
        string? phone = null)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/contacts",
            new { name, phone, companyId, isRepresentative = representative, isClient = clientRole, isSupplier = supplier, stage, isActive = active },
            headers: Key(Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ContactItem>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, object body, Guid key) =>
        AuthClient.PostAsync(client, "/api/partners/quick-clients", body, headers: Key(key));

    private static async Task<CreatedBody> CreateAsync(HttpClient client, object body, Guid key)
    {
        var response = await PostAsync(client, body, key);
        return await ReadCreatedAsync(response);
    }

    private static async Task<CreatedBody> ReadCreatedAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return JsonSerializer.Deserialize<CreatedBody>(json, JsonOptions)!;
    }

    private static async Task<ConfirmationBody> ReadConfirmationAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Conflict, json);
        var body = JsonSerializer.Deserialize<ConfirmationBody>(json, JsonOptions);
        Assert.NotNull(body);
        Assert.Equal("DUPLICATE_CONFIRMATION_REQUIRED", body.Code);
        return body;
    }

    private static async Task AssertForbiddenWithoutNameAsync(HttpResponseMessage response, string name)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Forbidden, json);
        Assert.Contains("FORBIDDEN", json, StringComparison.Ordinal);
        Assert.DoesNotContain(name, json, StringComparison.Ordinal);
    }

    private static async Task<Page<ClientItem>> ListSelectionAsync(HttpClient client, string query)
    {
        var path = string.IsNullOrEmpty(query) ? "/api/partners/client-selection" : $"/api/partners/client-selection?{query}";
        return (await client.GetFromJsonAsync<Page<ClientItem>>(path, TestContext.Current.CancellationToken))!;
    }

    private static object QuickBody(
        string kind,
        string name,
        string? stage,
        bool confirm = false,
        string? phone = null,
        string? email = null,
        string? representativeName = null,
        string? representativePhone = null,
        string? representativeEmail = null) =>
        new
        {
            kind,
            name,
            phone,
            email,
            stage,
            representativeName,
            representativePhone,
            representativeEmail,
            confirmSeparate = confirm,
        };

    private static Dictionary<string, string> Key(Guid key) => new() { ["Idempotency-Key"] = key.ToString() };

    private sealed record PermissionItem(Guid Id, string Code);

    private sealed record RoleItem(Guid Id);

    private sealed record Page<T>(T[] Items, int PageSize, int Total);

    private sealed record CompanyItem(Guid Id, string Name, bool IsClient, bool IsSupplier, bool IsActive);

    private sealed record ContactItem(Guid Id, string Name, Guid? CompanyId, bool? CompanyIsActive, bool IsClient, bool IsRepresentative);

    private sealed record ClientItem(string Kind, Guid Id, string Name, bool IsActive);

    private sealed record CreatedBody(PartyBody Party, PartyBody? Representative);

    private sealed record PartyBody(string Kind, Guid Id, string Name, bool IsActive);

    private sealed record ConfirmationBody(string Code, string Message, MatchBody[] Matches, bool Truncated);

    private sealed record MatchBody(
        string MatchKind,
        string MatchedName,
        string PartyKind,
        Guid PartyId,
        string PartyName,
        string Context,
        bool IsClient,
        bool IsSupplier,
        bool IsActive,
        string Stage,
        bool Selectable);
}
