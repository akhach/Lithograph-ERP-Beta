using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

public sealed partial class SalaryPeriodTests
{
    private const string Picker = Route + "/employees";

    [Fact]
    public async Task SalaryLookups_SeparateApproverDiscoversAndOpensReviewedPeriod_WithoutARecoveryKey()
    {
        using var s = await Setup(separateApprover: true);
        var found = await Lookup(s.Actor, Picker + "?search=%20aReH%20");
        var employee = Assert.Single(found.GetProperty("items").EnumerateArray());
        Fields(employee, "employeeId", "employeeName");
        Assert.Equal("Nareh", employee.GetProperty("employeeName").GetString());
        var employeeId = employee.GetProperty("employeeId").GetGuid();
        var draft = await Ok(AuthClient.PostAsync(s.Actor, Route, new CreateSalary(employeeId, "2026-11", Components, Guid.NewGuid())));
        await Ok(AuthClient.PostAsync(s.Actor, Route, new CreateSalary(employeeId, "2026-10", Components, Guid.NewGuid())));

        var path = Route + "?search=narEH&month=2026-11";
        var matches = await Lookup(s.Peer, path);
        Assert.Equal(1, matches.GetProperty("total").GetInt32());
        var selected = Assert.Single(matches.GetProperty("items").EnumerateArray());
        Fields(selected, "id", "employeeId", "employeeName", "month", "status");
        Assert.Equal("draft", selected.GetProperty("status").GetString());
        var detailPath = $"{Route}/{selected.GetProperty("id").GetGuid()}";
        var reviewed = await Ok(s.Peer.GetAsync(detailPath, Ct));
        Assert.Equal(("Nareh", "2026-11", "300000"), (reviewed.EmployeeName, reviewed.Month, reviewed.Net));
        await Ok(AuthClient.PostAsync(s.Peer, detailPath + "/approval", new ApproveSalary(reviewed.Version, Guid.NewGuid())));

        await s.Grants([SalaryAccess.View]);
        var list = await Lookup(s.Actor, Route + "?search=nareh");
        Assert.Equal(new[] { ("2026-11", "approved"), ("2026-10", "draft") }, list.GetProperty("items").EnumerateArray()
            .Select(i => (i.GetProperty("month").GetString()!, i.GetProperty("status").GetString()!)).ToArray());
        await AssertNoDiscovery(s.Actor, Picker, draft); // View only.
        await AssertNoDiscovery(s.Peer, Picker, draft); // Approval isn't preparation.
        foreach (var endpoint in new[] { Picker, Route })
        {
            await AssertNoDiscovery(s.Director, endpoint, draft); // Includes People, account and M7 grants.
            using var anonymous = fixture.Factory.CreateClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(endpoint + "?search=Nareh", Ct)).StatusCode);
        }
        await s.Grants([SalaryAccess.Prepare, SalaryAccess.Approve]); // Visibility revoked; keep the signed-in client.
        await AssertNoDiscovery(s.Actor, Route, draft);
        await AssertNoDiscovery(s.Actor, Picker, draft);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Actor.GetAsync(Route + "?month=wrong&page=0", Ct)).StatusCode);

        await s.Grants([SalaryAccess.View, SalaryAccess.Prepare]);
        await s.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE people.employees SET is_active=false WHERE id={employeeId}", Ct);
        await EmptyLookup(s.Actor, Picker + "?search=Nareh");
        await EmptyLookup(s.Peer, path);
    }

    [Fact]
    public async Task SalaryLookups_PageEqualNamesStablyAndEscapeSearchPatterns()
    {
        using var s = await Setup();
        // Equal names stress the tie-break on the page boundary; '%' and '_' are literal input.
        const string name = "Sample %_";
        var ids = Enumerable.Range(0, 51).Select(_ => Guid.NewGuid()).Order().ToArray();
        await s.Services.GetRequiredService<ICommandRunner>().RunAsync(async (ctx, ct) =>
        {
            s.Db.Employees.AddRange(ids.Select(id => new Employee
            {
                Id = id, FullName = name, Initials = "SA", AvatarColor = "teal", IsActive = true, CreatedAt = ctx.UtcNow,
            }));
            await ctx.FlushAsync(ModuleNames.People, ct);
        }, Ct);
        foreach (var id in ids)
            await Ok(AuthClient.PostAsync(s.Actor, Route, new CreateSalary(id, "2026-10", Components, Guid.NewGuid())));
        await Ok(AuthClient.PostAsync(s.Actor, Route, s.Input("2026-10"))); // Would match an unescaped wildcard.

        foreach (var endpoint in new[] { Picker, Route })
        {
            var path = endpoint + "?search=%25_";
            var first = await Lookup(s.Actor, path);
            var second = await Lookup(s.Actor, path + "&page=2");
            Assert.Equal(1, first.GetProperty("page").GetInt32());
            Assert.Equal(2, second.GetProperty("page").GetInt32());
            Assert.Equal(50, first.GetProperty("pageSize").GetInt32());
            Assert.Equal(51, second.GetProperty("total").GetInt32());
            Assert.Equal(ids[..50], first.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("employeeId").GetGuid()));
            Assert.Equal(ids[50], Assert.Single(second.GetProperty("items").EnumerateArray()).GetProperty("employeeId").GetGuid());
            var beyond = await Lookup(s.Actor, path + "&page=2147483647&pageSize=100");
            Assert.Empty(beyond.GetProperty("items").EnumerateArray());
            Assert.Equal(51, beyond.GetProperty("total").GetInt32());
            await EmptyLookup(s.Actor, endpoint + "?search=absent");
            foreach (var invalid in new[] { "?page=0", "?pageSize=500", "?search=" + new string('a', 201) })
                Assert.Equal(HttpStatusCode.BadRequest, (await s.Actor.GetAsync(endpoint + invalid, Ct)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Actor.GetAsync(Route + "?month=2026-13", Ct)).StatusCode);
        await EmptyLookup(s.Actor, Route + "?month=2025-01");
    }

    private static async Task<JsonElement> Lookup(HttpClient client, string path)
    {
        var result = await client.GetFromJsonAsync<JsonElement>(path, Ct);
        Fields(result, "items", "page", "pageSize", "total");
        return result;
    }

    private static void Fields(JsonElement item, params string[] expected) =>
        Assert.Equal(expected.Order(), item.EnumerateObject().Select(p => p.Name).Order());

    private static async Task EmptyLookup(HttpClient client, string path)
    {
        var page = await Lookup(client, path);
        Assert.Empty(page.GetProperty("items").EnumerateArray());
        Assert.Equal(0, page.GetProperty("total").GetInt32());
    }

    private static async Task AssertNoDiscovery(HttpClient client, string endpoint, SalaryDetail secret)
    {
        string? firstBody = null;
        foreach (var query in new[] { "?search=Nareh", "?search=absent" })
        {
            using var response = await client.GetAsync(endpoint + query, Ct);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync(Ct);
            foreach (var value in new[] { "items", "page", "total", "count", "draft", "approved", secret.Net, secret.Month,
                secret.EmployeeName, secret.Id.ToString(), secret.EmployeeId.ToString() })
                Assert.DoesNotContain(value, body, StringComparison.OrdinalIgnoreCase);
            firstBody ??= body;
            Assert.Equal(firstBody, body);
        }
    }
}
