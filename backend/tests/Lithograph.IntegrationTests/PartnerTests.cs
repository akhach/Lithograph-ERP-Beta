using System.Net;
using System.Net.Http.Json;
using Lithograph.Domain.Modules.Access;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class PartnerTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";

    [Fact]
    public async Task RolesStageAndActiveState_ChangeIndependently_AndNamesMayRepeat()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();

        var first = await CreateCompanyAsync(director, "Studio North", clientRole: true, supplier: true, stage: "established", active: false);
        var second = await CreateCompanyAsync(director, "Studio North", clientRole: false, supplier: false, stage: "potential", active: true);
        Assert.NotEqual(first.Id, second.Id);
        Assert.True(first.IsClient);
        Assert.True(first.IsSupplier);
        Assert.Equal("established", first.Stage);
        Assert.False(first.IsActive);
        Assert.False(second.IsClient);
        Assert.False(second.IsSupplier);
        Assert.Equal("potential", second.Stage);

        var updated = await UpdateCompanyAsync(director, first with { IsClient = false, Stage = "potential", IsActive = true, Version = first.Version });
        Assert.False(updated.IsClient);
        Assert.True(updated.IsSupplier);
        Assert.Equal("potential", updated.Stage);
        Assert.True(updated.IsActive);
        Assert.Equal(2, updated.Version);

        var activeOnly = await ListCompaniesAsync(director, "");
        Assert.Contains(activeOnly.Items, company => company.Id == first.Id);
        var clients = await ListCompaniesAsync(director, "role=client&active=all");
        Assert.DoesNotContain(clients.Items, company => company.Id == first.Id);
        Assert.DoesNotContain(clients.Items, company => company.Id == second.Id);
    }

    [Fact]
    public async Task Representative_IsNotAPersonalClient_AndStaysLinkedWhenTheCompanyIsDeactivated()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "Արարատ", clientRole: true, supplier: false, stage: "established", active: true, phone: "010 111 222", email: "desk@example.test");
        var representative = await CreateContactAsync(
            director,
            "Անի Պետրոսյան",
            company.Id,
            representative: true,
            clientRole: false,
            supplier: false,
            stage: "potential",
            active: true);
        var personal = await CreateContactAsync(director, "Garen Sargsyan", null, representative: false, clientRole: true, supplier: false, stage: "established", active: true);
        var supplierContact = await CreateContactAsync(director, "Supply Desk", null, representative: false, clientRole: false, supplier: true, stage: "potential", active: false);

        Assert.False(representative.IsClient);
        Assert.True(representative.IsRepresentative);
        Assert.Equal(company.Id, representative.CompanyId);
        Assert.NotEqual(company.IsClient, representative.IsClient);
        Assert.NotEqual(company.Stage, representative.Stage);

        var listed = await GetCompanyAsync(director, company.Id);
        Assert.Equal("Անի Պետրոսյան", listed.MainContactName);
        var selection = await ListSelectionAsync(director, "");
        Assert.Equal(["company", "contact"], selection.Items.Select(item => item.Kind).Order().ToArray());
        Assert.Contains(selection.Items, item => item.Id == company.Id && item.Kind == "company");
        Assert.Contains(selection.Items, item => item.Id == personal.Id && item.Kind == "contact");
        Assert.DoesNotContain(selection.Items, item => item.Id == representative.Id);
        Assert.DoesNotContain(selection.Items, item => item.Id == supplierContact.Id);

        var deactivated = await UpdateCompanyAsync(director, company with { IsActive = false, Version = company.Version });
        var stillThere = await GetContactAsync(director, representative.Id);
        Assert.False(deactivated.IsActive);
        Assert.True(stillThere.IsActive);
        Assert.Equal(company.Id, stillThere.CompanyId);
        Assert.True(stillThere.IsRepresentative);
        Assert.False(stillThere.IsClient);
        Assert.Equal("desk@example.test", company.Email);

        var inactiveClient = await CreateCompanyAsync(director, "Quiet Client", clientRole: true, supplier: true, stage: "potential", active: false);
        selection = await ListSelectionAsync(director, "");
        Assert.Contains(selection.Items, item => item.Id == inactiveClient.Id && item.IsActive == false);
        Assert.Contains(selection.Items, item => item.Id == deactivated.Id && item.IsActive == false);
    }

    [Fact]
    public async Task SelectionPastTheFirstHundred_CanBeSearched_AndAnOutsideLinkStays()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        CompanyItem? pastThePage = null;
        for (var index = 0; index < 101; index++)
        {
            var created = await CreateCompanyAsync(director, $"Picker {index:000}", clientRole: true, supplier: false, stage: "potential", active: true);
            if (index == 100)
            {
                pastThePage = created;
            }
        }

        Assert.NotNull(pastThePage);
        await CreateCompanyAsync(director, "Picker Hidden", clientRole: false, supplier: true, stage: "potential", active: true);

        var secondCompanyPage = await ListCompaniesAsync(director, "active=all&pageSize=100&page=2");
        Assert.Contains(secondCompanyPage.Items, company => company.Id == pastThePage.Id);
        var foundCompany = await ListCompaniesAsync(director, "active=all&search=Picker%20100");
        Assert.Equal([pastThePage.Id], foundCompany.Items.Select(company => company.Id).ToArray());

        var secondSelectionPage = await ListSelectionAsync(director, "pageSize=100&page=2");
        Assert.Equal(101, secondSelectionPage.Total);
        Assert.Contains(secondSelectionPage.Items, item => item.Id == pastThePage.Id && item.Kind == "company");
        var foundSelection = await ListSelectionAsync(director, "search=Picker%20100");
        Assert.Equal([pastThePage.Id], foundSelection.Items.Select(item => item.Id).ToArray());
        var hidden = await ListSelectionAsync(director, "search=Picker%20Hidden");
        Assert.Empty(hidden.Items);
        var tooBig = await director.GetAsync("/api/partners/client-selection?pageSize=101", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(tooBig, HttpStatusCode.BadRequest, "VALIDATION_FAILED");

        var contact = await CreateContactAsync(director, "Outside link", pastThePage.Id, representative: true, clientRole: false, supplier: false, stage: "potential", active: true);
        var deactivated = await UpdateCompanyAsync(director, pastThePage with { IsActive = false });
        var linked = await GetContactAsync(director, contact.Id);
        Assert.Equal(pastThePage.Id, linked.CompanyId);
        Assert.Equal("Picker 100", linked.CompanyName);
        Assert.False(linked.CompanyIsActive);
        Assert.False(deactivated.IsActive);

        var kept = await UpdateContactAsync(director, linked, "Outside link kept");
        Assert.Equal(pastThePage.Id, kept.CompanyId);
        Assert.Equal("Picker 100", kept.CompanyName);
        Assert.False(kept.CompanyIsActive);
        Assert.True(kept.IsRepresentative);
        Assert.False(kept.IsClient);
    }

    [Fact]
    public async Task MalformedEmail_IsRejected_AndTheStoredAddressStays()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "Kept", clientRole: true, supplier: false, stage: "potential", active: true, email: "desk@example.test");
        var rejected = await UpdateRawAsync(director, company.Id, CompanyBody("Renamed", company with { Email = "desk" }, company.Version));
        await AuthClient.AssertErrorAsync(rejected, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        var stored = await GetCompanyAsync(director, company.Id);
        Assert.Equal("Kept", stored.Name);
        Assert.Equal("desk@example.test", stored.Email);
        Assert.Equal(company.Version, stored.Version);

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE partners.companies SET email = {"desk"} WHERE id = {company.Id}",
                TestContext.Current.CancellationToken);
        }

        var loaded = await GetCompanyAsync(director, company.Id);
        Assert.Equal("desk", loaded.Email);
        var blocked = await UpdateRawAsync(director, company.Id, CompanyBody("Renamed", loaded, loaded.Version));
        await AuthClient.AssertErrorAsync(blocked, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        var unchanged = await GetCompanyAsync(director, company.Id);
        Assert.Equal("Kept", unchanged.Name);
        Assert.Equal("desk", unchanged.Email);
        Assert.Equal(loaded.Version, unchanged.Version);

        var created = await PostCompanyAsync(director, CompanyBody("Nope", clientRole: false, supplier: false, stage: "potential", active: true, email: "desk"), Guid.NewGuid());
        await AuthClient.AssertErrorAsync(created, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        var contact = await AuthClient.PostAsync(
            director,
            "/api/partners/contacts",
            new { name = "Nope", email = "desk", isRepresentative = false, isClient = false, isSupplier = false, stage = "potential", isActive = true },
            headers: Key(Guid.NewGuid()));
        await AuthClient.AssertErrorAsync(contact, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        var blank = await CreateCompanyAsync(director, "Blank", clientRole: false, supplier: false, stage: "potential", active: true, email: "   ");
        Assert.Null(blank.Email);
    }

    [Fact]
    public async Task StaleUpdate_DoesNotOverwrite_AndSearchPagesPastTheFirstPage()
    {
        await fixture.ResetAsync();
        using var first = await DirectorClientAsync();
        using var second = await SignedInDirectorAsync();
        var company = await CreateCompanyAsync(first, "Alpha One", clientRole: true, supplier: false, stage: "potential", active: true);
        var results = await Task.WhenAll(
            UpdateRawAsync(first, company.Id, CompanyBody("Alpha Edited", company, version: 1)),
            UpdateRawAsync(second, company.Id, CompanyBody("Alpha Other", company, version: 1)));
        Assert.Equal(1, results.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, results.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        var stored = await GetCompanyAsync(first, company.Id);
        Assert.Equal(2, stored.Version);
        Assert.True(stored.Name is "Alpha Edited" or "Alpha Other");

        var stale = await UpdateRawAsync(first, company.Id, CompanyBody(stored.Name, stored, version: 1));
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT");
        Assert.Equal(stored.Name, (await GetCompanyAsync(first, company.Id)).Name);

        await CreateCompanyAsync(first, "Alpha Three", clientRole: false, supplier: true, stage: "potential", active: true);
        await CreateCompanyAsync(first, "Alpha Two", clientRole: false, supplier: false, stage: "established", active: true);
        await CreateCompanyAsync(first, "Beta", clientRole: true, supplier: false, stage: "potential", active: true);
        var page = await ListCompaniesAsync(first, "search=Alpha&pageSize=2&page=2&active=all");
        Assert.Equal(3, page.Total);
        Assert.Equal("Alpha Two", page.Items.Single().Name);
        await CreateCompanyAsync(first, "Արարատ", clientRole: true, supplier: false, stage: "established", active: true);
        var armenian = await ListCompaniesAsync(first, "search=" + Uri.EscapeDataString("Արարատ") + "&active=all");
        Assert.Equal("Արարատ", armenian.Items.Single().Name);

        var linked = await CreateContactAsync(first, "Unique Person", stored.Id, representative: false, clientRole: false, supplier: false, stage: "potential", active: true);
        var byContact = await ListCompaniesAsync(first, "search=Unique&active=all");
        Assert.Contains(byContact.Items, item => item.Id == stored.Id);
        var byCompany = await ListContactsAsync(first, "search=" + Uri.EscapeDataString(stored.Name) + "&active=all");
        Assert.Contains(byCompany.Items, item => item.Id == linked.Id);
        var literal = await CreateCompanyAsync(first, "A_B", clientRole: false, supplier: false, stage: "potential", active: true);
        var exact = await ListCompaniesAsync(first, "search=" + Uri.EscapeDataString("A_B") + "&active=all");
        var wildcard = await ListCompaniesAsync(first, "search=AXB&active=all");
        Assert.Contains(exact.Items, item => item.Id == literal.Id);
        Assert.DoesNotContain(wildcard.Items, item => item.Id == literal.Id);
    }

    [Fact]
    public async Task IdempotentCreate_ReplaysTheSamePayload_AndRejectsADifferentOne()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var key = Guid.NewGuid();
        var created = await CreateCompanyAsync(director, "Acme ", clientRole: true, supplier: false, stage: "potential", active: true, key: key);
        Assert.Equal("Acme", created.Name);
        var replay = await CreateCompanyAsync(director, "Acme ", clientRole: true, supplier: false, stage: "potential", active: true, key: key);
        Assert.Equal(created.Id, replay.Id);
        var mismatch = await PostCompanyAsync(director, CompanyBody("Acme", created), key);
        await AuthClient.AssertErrorAsync(mismatch, HttpStatusCode.UnprocessableEntity, "IDEMPOTENCY_KEY_REUSED");

        var edited = await UpdateCompanyAsync(director, created with { Name = "Acme Press", Version = created.Version });
        var replayed = await CreateCompanyAsync(director, "Acme ", clientRole: true, supplier: false, stage: "potential", active: true, key: key);
        Assert.Equal(edited.Id, replayed.Id);
        Assert.Equal("Acme Press", replayed.Name);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(1, await db.PartnerCompanies.CountAsync(TestContext.Current.CancellationToken));
        var record = await db.IdempotencyRecords.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(edited.Id, record.ResourceId);
        Assert.Equal("partner_company", record.ResourceType);
        Assert.Equal("other", record.CommandClass);
        Assert.NotNull(record.ExpiresAt);
        Assert.DoesNotContain("Acme", record.Fingerprint, StringComparison.Ordinal);

        var missing = await AuthClient.PostAsync(director, "/api/partners/companies", CompanyBody("Other", created));
        await AuthClient.AssertErrorAsync(missing, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        var body = await missing.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("displayNumber", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CL-", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConcurrentSameKey_CreatesOneCompany_AndAnotherUserDoesNotReplayIt()
    {
        await fixture.ResetAsync();
        using var first = await DirectorClientAsync();
        using var second = await SignedInDirectorAsync();
        var key = Guid.NewGuid();
        var body = CompanyBody("Concurrent North", clientRole: true, supplier: false, stage: "potential", active: true);
        var results = await Task.WhenAll(
            PostCompanyAsync(first, body, key),
            PostCompanyAsync(second, body, key));
        Assert.All(results, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        var created = await Task.WhenAll(results.Select(response => response.Content.ReadFromJsonAsync<CompanyItem>(TestContext.Current.CancellationToken)));
        Assert.Equal(created[0]!.Id, created[1]!.Id);

        var clerkRole = await CreateRoleAsync(first, "Partner clerk", await PermissionIdsAsync(first, "partners.view_partners", "partners.create_partners"));
        await CreateUserAsync(first, "clerk", [clerkRole]);
        using var clerk = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(clerk, "/api/auth/login", new { username = "clerk", password = ClerkPassword })).StatusCode);
        var other = await CreateCompanyAsync(clerk, "Concurrent North", clientRole: false, supplier: true, stage: "established", active: true, key: key);
        Assert.NotEqual(created[0]!.Id, other.Id);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(2, await db.PartnerCompanies.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(2, await db.IdempotencyRecords.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Replay_RechecksCreatePermission_AndAHeldKeyReportsInProgress()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var viewId = (await PermissionIdsAsync(director, "partners.view_partners")).Single();
        var createId = (await PermissionIdsAsync(director, "partners.create_partners")).Single();
        var roleId = await CreateRoleAsync(director, "Partner maker", [viewId, createId]);
        await CreateUserAsync(director, "maker", [roleId]);
        using var maker = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(maker, "/api/auth/login", new { username = "maker", password = ClerkPassword })).StatusCode);
        var key = Guid.NewGuid();
        var created = await CreateCompanyAsync(maker, "Held Name", clientRole: true, supplier: false, stage: "potential", active: true, key: key);
        var narrowed = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/roles/{roleId}", new { name = "Partner maker", permissionIds = new[] { viewId } });
        Assert.Equal(HttpStatusCode.OK, narrowed.StatusCode);
        var denied = await PostCompanyAsync(maker, CompanyBody("Held Name", clientRole: true, supplier: false, stage: "potential", active: true), key);
        await AuthClient.AssertErrorAsync(denied, HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal("Held Name", (await GetCompanyAsync(director, created.Id)).Name);

        var me = await director.GetFromJsonAsync<UserItem>("/api/auth/me", TestContext.Current.CancellationToken);
        var blockedKey = Guid.NewGuid();
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var hold = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await using (var insert = new NpgsqlCommand(
            @"INSERT INTO platform.idempotency_records (
                id, actor_user_id, command_type, idempotency_key, fingerprint, command_class,
                resource_type, resource_id, status_code, created_at, expires_at)
              VALUES (
                @id, @actor, 'partners.create_company', @key, @fingerprint, 'other',
                'pending', @id, 201, now(), now() + interval '7 days')",
            connection,
            hold))
        {
            var id = Guid.NewGuid();
            insert.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Uuid) { Value = id });
            insert.Parameters.Add(new NpgsqlParameter("actor", NpgsqlDbType.Uuid) { Value = me!.Id });
            insert.Parameters.Add(new NpgsqlParameter("key", NpgsqlDbType.Uuid) { Value = blockedKey });
            insert.Parameters.Add(new NpgsqlParameter("fingerprint", NpgsqlDbType.Text) { Value = new string('a', 64) });
            Assert.Equal(1, await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
        }

        var waiting = await PostCompanyAsync(director, CompanyBody("Should Wait", clientRole: false, supplier: false, stage: "potential", active: true), blockedKey);
        await AuthClient.AssertErrorAsync(waiting, HttpStatusCode.Conflict, "IDEMPOTENCY_IN_PROGRESS");
        await hold.RollbackAsync(TestContext.Current.CancellationToken);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(0, await db.PartnerCompanies.CountAsync(company => company.Name == "Should Wait", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ExpiredKey_CanBeClaimedAgain_AndPermissionsSplitEditFromDeactivation()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var key = Guid.NewGuid();
        var first = await CreateCompanyAsync(director, "Expires", clientRole: false, supplier: false, stage: "potential", active: true, key: key);
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE platform.idempotency_records SET expires_at = now() - interval '1 minute'", TestContext.Current.CancellationToken);
        }

        var second = await CreateCompanyAsync(director, "Expires", clientRole: false, supplier: false, stage: "potential", active: true, key: key);
        Assert.NotEqual(first.Id, second.Id);

        var editId = (await PermissionIdsAsync(director, "partners.edit_partners")).Single();
        var deactivateId = (await PermissionIdsAsync(director, "partners.deactivate_partners")).Single();
        var viewId = (await PermissionIdsAsync(director, "partners.view_partners")).Single();
        var editorRole = await CreateRoleAsync(director, "Partner editor", [viewId, editId]);
        var deactivatorRole = await CreateRoleAsync(director, "Partner deactivator", [viewId, deactivateId]);
        await CreateUserAsync(director, "editor", [editorRole]);
        await CreateUserAsync(director, "deactivator", [deactivatorRole]);
        using var editor = fixture.Factory.CreateClient();
        using var deactivator = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(editor, "/api/auth/login", new { username = "editor", password = ClerkPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(deactivator, "/api/auth/login", new { username = "deactivator", password = ClerkPassword })).StatusCode);

        var renamed = await UpdateRawAsync(deactivator, second.Id, CompanyBody("Renamed", second, second.Version));
        await AuthClient.AssertErrorAsync(renamed, HttpStatusCode.Forbidden, "FORBIDDEN");
        var deactivated = await UpdateRawAsync(editor, second.Id, CompanyBody(second.Name, second with { IsActive = false }, second.Version));
        await AuthClient.AssertErrorAsync(deactivated, HttpStatusCode.Forbidden, "FORBIDDEN");
        var allowed = await UpdateCompanyAsync(editor, second with { Name = "Expires Edited" });
        Assert.Equal("Expires Edited", allowed.Name);
        Assert.True(allowed.IsActive);

        using var anonymous = fixture.Factory.CreateClient();
        var hidden = await anonymous.GetAsync("/api/partners/client-selection", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, hidden.StatusCode);
        var viewerOnly = await CreateRoleAsync(director, "Partner viewer", [viewId]);
        await CreateUserAsync(director, "viewer", [viewerOnly]);
        using var viewer = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(viewer, "/api/auth/login", new { username = "viewer", password = ClerkPassword })).StatusCode);
        var forbiddenCreate = await PostCompanyAsync(viewer, CompanyBody("Nope", clientRole: false, supplier: false, stage: "potential", active: true), Guid.NewGuid());
        await AuthClient.AssertErrorAsync(forbiddenCreate, HttpStatusCode.Forbidden, "FORBIDDEN");
        var visible = await viewer.GetAsync("/api/partners/client-selection", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, visible.StatusCode);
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

    private static async Task<Guid[]> PermissionIdsAsync(HttpClient client, params string[] codes)
    {
        var permissions = await client.GetFromJsonAsync<PermissionItem[]>("/api/access/permissions", TestContext.Current.CancellationToken);
        return codes.Select(code => permissions!.Single(permission => permission.Code == code).Id).ToArray();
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
        string? email = null,
        Guid? key = null)
    {
        var response = await PostCompanyAsync(client, CompanyBody(name, clientRole, supplier, stage, active, phone, email), key ?? Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CompanyItem>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PostCompanyAsync(HttpClient client, object body, Guid key) =>
        AuthClient.PostAsync(client, "/api/partners/companies", body, headers: Key(key));

    private static Task<HttpResponseMessage> UpdateRawAsync(HttpClient client, Guid id, object body) =>
        AuthClient.SendAsync(client, HttpMethod.Put, $"/api/partners/companies/{id}", body);

    private static async Task<CompanyItem> UpdateCompanyAsync(HttpClient client, CompanyItem company)
    {
        var response = await UpdateRawAsync(client, company.Id, CompanyBody(company.Name, company, company.Version));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CompanyItem>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<CompanyItem> GetCompanyAsync(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<CompanyItem>($"/api/partners/companies/{id}", TestContext.Current.CancellationToken))!;

    private static async Task<Page<CompanyItem>> ListCompaniesAsync(HttpClient client, string query)
    {
        var path = string.IsNullOrEmpty(query) ? "/api/partners/companies" : $"/api/partners/companies?{query}";
        return (await client.GetFromJsonAsync<Page<CompanyItem>>(path, TestContext.Current.CancellationToken))!;
    }

    private static async Task<Page<ContactItem>> ListContactsAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<Page<ContactItem>>($"/api/partners/contacts?{query}", TestContext.Current.CancellationToken))!;

    private static async Task<Page<ClientItem>> ListSelectionAsync(HttpClient client, string query)
    {
        var path = string.IsNullOrEmpty(query) ? "/api/partners/client-selection" : $"/api/partners/client-selection?{query}";
        return (await client.GetFromJsonAsync<Page<ClientItem>>(path, TestContext.Current.CancellationToken))!;
    }

    private static async Task<ContactItem> CreateContactAsync(
        HttpClient client,
        string name,
        Guid? companyId,
        bool representative,
        bool clientRole,
        bool supplier,
        string stage,
        bool active)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/contacts",
            new
            {
                name,
                companyId,
                isRepresentative = representative,
                isClient = clientRole,
                isSupplier = supplier,
                stage,
                isActive = active,
            },
            headers: Key(Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ContactItem>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<ContactItem> GetContactAsync(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<ContactItem>($"/api/partners/contacts/{id}", TestContext.Current.CancellationToken))!;

    private static async Task<ContactItem> UpdateContactAsync(HttpClient client, ContactItem contact, string name)
    {
        var response = await AuthClient.SendAsync(
            client,
            HttpMethod.Put,
            $"/api/partners/contacts/{contact.Id}",
            new
            {
                name,
                contact.CompanyId,
                contact.IsRepresentative,
                contact.IsClient,
                contact.IsSupplier,
                contact.Stage,
                contact.IsActive,
                version = contact.Version,
            });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ContactItem>(TestContext.Current.CancellationToken))!;
    }

    private static Dictionary<string, string> Key(Guid key) => new() { ["Idempotency-Key"] = key.ToString() };

    private static object CompanyBody(string name, bool clientRole, bool supplier, string stage, bool active, string? phone = null, string? email = null) =>
        new { name, phone, email, isClient = clientRole, isSupplier = supplier, stage, isActive = active };

    private static object CompanyBody(string name, CompanyItem company, int? version = null) =>
        new
        {
            name,
            company.Phone,
            company.Email,
            company.IsClient,
            company.IsSupplier,
            company.Stage,
            company.IsActive,
            version,
        };

    private sealed record PermissionItem(Guid Id, string Code);

    private sealed record RoleItem(Guid Id);

    private sealed record UserItem(Guid Id);

    private sealed record Page<T>(T[] Items, int PageSize, int Total);

    private sealed record CompanyItem(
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

    private sealed record ContactItem(
        Guid Id,
        string Name,
        Guid? CompanyId,
        string? CompanyName,
        bool? CompanyIsActive,
        bool IsRepresentative,
        bool IsClient,
        bool IsSupplier,
        string Stage,
        bool IsActive,
        int Version);

    private sealed record ClientItem(string Kind, Guid Id, string Name, bool IsActive);
}
