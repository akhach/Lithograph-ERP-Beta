using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed partial class SalaryPeriodTests(AccessDatabaseFixture fixture)
{
    private const string Route = "/api/finance/salary-periods";
    private static readonly string[] PeriodGrants = [SalaryAccess.View, SalaryAccess.Prepare, SalaryAccess.Approve];
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static SalaryComponents Components => new("250000", "2.5", "8000", "25000", "10000", "5000");
    private sealed record Row(Guid Id);

    [Fact]
    public async Task Nareh_ExactApproval_NoCashOrM7_AndCurrentAuthorityRequiredOnRecovery()
    {
        using var s = await Setup();
        var create = s.Input("2026-11");
        var draft = await Ok(AuthClient.PostAsync(s.Actor, Route, create));
        Assert.Equal(("Nareh", "draft", "300000", 1), (draft.EmployeeName, draft.Status, draft.Net, draft.Version));
        Assert.Null(draft.Approval);
        Assert.Equal(draft, await Ok(AuthClient.PostAsync(s.Actor, Route, create)));
        Assert.Equal(draft, await Ok(s.Actor.GetAsync($"{Route}/draft-recoveries/{create.IdempotencyKey}", Ct)));
        Assert.Equal(0, await s.Db.SalaryObligations.CountAsync(Ct));
        var path = $"{Route}/{draft.Id}";
        var approval = new ApproveSalary(draft.Version, Guid.NewGuid());
        var recover = $"{Route}/approval-recoveries/{approval.IdempotencyKey}";
        using var anonymous = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(path, Ct)).StatusCode);
        await Denied(s.Director.GetAsync(path, Ct), draft);
        Assert.Equal(await Body(s.Director.GetAsync(path, Ct)), await Body(s.Director.GetAsync($"{Route}/{Guid.NewGuid()}", Ct)));

        foreach (var grants in new[] { Array.Empty<string>(), new[] { SalaryAccess.Prepare }, new[] { SalaryAccess.Approve }, new[] { SalaryAccess.Prepare, SalaryAccess.Approve },
            new[] { SalaryAccess.View }, new[] { SalaryAccess.View, SalaryAccess.Approve }, new[] { SalaryAccess.View, SalaryAccess.Prepare } })
        {
            await s.Grants(grants);
            if (!grants.Contains(SalaryAccess.View)) await Denied(s.Actor.GetAsync(path, Ct), draft);
            else Assert.Equal(draft, await Ok(s.Actor.GetAsync(path, Ct)));
            if (!grants.Contains(SalaryAccess.View) || !grants.Contains(SalaryAccess.Prepare))
            {
                await Denied(AuthClient.PostAsync(s.Actor, Route, create), draft);
                await Denied(s.Actor.GetAsync($"{Route}/draft-recoveries/{create.IdempotencyKey}", Ct), draft);
                await Denied(AuthClient.SendAsync(s.Actor, HttpMethod.Put, path, new EditSalary(1, Components)), draft);
            }
            if (!grants.Contains(SalaryAccess.View) || !grants.Contains(SalaryAccess.Approve))
            {
                await Denied(AuthClient.PostAsync(s.Actor, path + "/approval", approval), draft);
                await Denied(s.Actor.GetAsync(recover, Ct), draft);
            }
        }
        await s.Grants(PeriodGrants);
        await s.Link(null);
        await Denied(AuthClient.PostAsync(s.Actor, path + "/approval", approval), draft);
        await s.Link(s.Subject);
        await Denied(AuthClient.PostAsync(s.Actor, path + "/approval", approval), draft);
        var spoof = await AuthClient.PostAsync(s.Actor, path + "/approval", new
        {
            approval.ExpectedVersion, approval.IdempotencyKey, approverEmployeeId = s.Other,
        });
        Assert.Equal(HttpStatusCode.BadRequest, spoof.StatusCode);
        Assert.Equal(0, await s.Db.SalaryObligations.CountAsync(Ct));
        Assert.Equal(draft, await Ok(s.Actor.GetAsync(path, Ct)));

        await s.Link(s.Other);
        var approved = await Ok(AuthClient.PostAsync(s.Actor, path + "/approval", approval));
        Assert.Equal(("approved", "300000", draft.Version, s.User, s.Other),
            (approved.Status, approved.Approval!.Amount, approved.Approval.ReviewedVersion, approved.Approval.ActorUserId, approved.Approval.ApproverEmployeeId));
        Assert.Equal(approved, await Ok(s.Actor.GetAsync(recover, Ct)));
        Assert.Equal(approved, await Ok(AuthClient.PostAsync(s.Actor, path + "/approval", approval)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await AuthClient.PostAsync(s.Actor, path + "/approval", approval with { ExpectedVersion = 2 })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await AuthClient.SendAsync(s.Actor, HttpMethod.Put, path, new EditSalary(approved.Version, Components))).StatusCode);
        await s.Link(s.Subject);
        await Denied(s.Actor.GetAsync(recover, Ct), draft);
        await Denied(AuthClient.PostAsync(s.Actor, path + "/approval", approval), draft);
        await s.Link(s.Other);
        await s.Grants([SalaryAccess.View]);
        await Denied(s.Actor.GetAsync(recover, Ct), draft);
        await Denied(AuthClient.PostAsync(s.Actor, path + "/approval", approval), draft);
        Assert.Equal(300000m, (await s.Db.SalaryObligations.SingleAsync(Ct)).Amount);
        await Assert.ThrowsAsync<PostgresException>(() => s.Db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE finance.salary_periods SET bonus=bonus+1, net=net+1, version=version+1 WHERE id={draft.Id}", Ct));
        await Assert.ThrowsAsync<PostgresException>(() => s.Db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM finance.salary_obligations WHERE period_id={draft.Id}", Ct));
        Assert.Equal(0, await s.Db.Movements.CountAsync(Ct));
        Assert.Equal(0, await s.Db.ExpenseAdvances.CountAsync(Ct));
        Assert.Equal(0, await s.Db.ApprovedReimbursements.CountAsync(Ct));
    }

    [Fact]
    public async Task FractionalNetAndIneligiblePeriodsRejected_StaleApprovalAndFailedInsertRollBack()
    {
        using var s = await Setup();
        var input = s.Input("2026-10");
        await s.Grants([SalaryAccess.View, SalaryAccess.Prepare]);
        foreach (var invalid in new[] { input with { Month = "2026-12" }, input with { Month = "2026" },
            input with { EmployeeId = Guid.NewGuid() }, input with { Components = Components with { OvertimeHours = "0.5", OvertimeRate = "1" } },
            input with { Components = Components with { OvertimeHours = "0.00000000000000000001", OvertimeRate = "0.00000000000000000001" } },
            input with { Components = Components with { Deductions = "305000" } } })
            Assert.Equal(HttpStatusCode.BadRequest, (await AuthClient.PostAsync(s.Actor, Route, invalid)).StatusCode);
        await s.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE people.employees SET is_active=false WHERE id={s.Subject}", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, (await AuthClient.PostAsync(s.Actor, Route, input)).StatusCode);
        await s.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE people.employees SET is_active=true WHERE id={s.Subject}", Ct);
        var draft = await Ok(AuthClient.PostAsync(s.Actor, Route, input));
        var path = $"{Route}/{draft.Id}";
        var edited = await Ok(AuthClient.SendAsync(s.Actor, HttpMethod.Put, path, new EditSalary(1, Components with { Bonus = "20000" })));
        Assert.Equal("310000", edited.Net);
        await s.Grants([SalaryAccess.View, SalaryAccess.Approve]);
        var key = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await AuthClient.PostAsync(s.Actor, path + "/approval", new ApproveSalary(1, key))).StatusCode);
        // A real database rejection *after* the version bump must unwind both that update and the runner claim.
        await s.Db.Database.ExecuteSqlRawAsync("ALTER TABLE finance.salary_obligations ADD CONSTRAINT synthetic_reject CHECK (false) NOT VALID", Ct);
        try
        {
            Assert.Equal(HttpStatusCode.InternalServerError, (await AuthClient.PostAsync(s.Actor, path + "/approval", new ApproveSalary(edited.Version, key))).StatusCode);
        }
        finally
        {
            await s.Db.Database.ExecuteSqlRawAsync("ALTER TABLE finance.salary_obligations DROP CONSTRAINT synthetic_reject", Ct);
        }
        Assert.Equal(edited, await Ok(s.Actor.GetAsync(path, Ct)));
        Assert.False(await s.Db.SalaryObligations.AnyAsync(Ct));
        Assert.False(await s.Db.IdempotencyRecords.AnyAsync(i => i.IdempotencyKey == key, Ct));
        Assert.Equal(HttpStatusCode.NotFound, (await s.Actor.GetAsync($"{Route}/approval-recoveries/{key}", Ct)).StatusCode);
        var approved = await Ok(AuthClient.PostAsync(s.Actor, path + "/approval", new ApproveSalary(edited.Version, key)));
        Assert.Equal("310000", approved.Approval!.Amount);
    }

    [Fact]
    public async Task PostgresWaiters_SerializeDuplicateCreate_CompetingApprovals_AndEditVersusApproval()
    {
        using var s = await Setup();
        var input = s.Input("2026-10");
        var create = await Race(s, () => AuthClient.PostAsync(s.Actor, Route, input),
            () => AuthClient.PostAsync(s.Actor, Route, input with { IdempotencyKey = Guid.NewGuid() }));
        var draft = await Winner(create);
        Assert.Equal(1, await s.Db.SalaryPeriods.CountAsync(Ct));
        var duplicate = await Assert.ThrowsAsync<PostgresException>(() => s.Db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO finance.salary_periods (id, employee_id, month, version, base_pay, overtime_hours, overtime_rate, job_pay, bonus, deductions, net)
            SELECT {Guid.NewGuid()}, employee_id, month, 1, 1, 0, 0, 0, 0, 0, 1 FROM finance.salary_periods WHERE id={draft.Id}
            """, Ct));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
        Task<HttpResponseMessage> Approve(HttpClient actor, SalaryDetail d) => AuthClient.PostAsync(actor, $"{Route}/{d.Id}/approval", new ApproveSalary(d.Version, Guid.NewGuid()));
        var posted = await Winner(await Race(s, () => Approve(s.Actor, draft), () => Approve(s.Peer, draft)));
        Assert.Equal("300000", posted.Approval!.Amount);
        var next = await Ok(AuthClient.PostAsync(s.Actor, Route, s.Input("2026-09")));
        var race = await Race(s,
            () => AuthClient.SendAsync(s.Actor, HttpMethod.Put, $"{Route}/{next.Id}", new EditSalary(1, Components with { Bonus = "0" })),
            () => Approve(s.Peer, next));
        var won = await Winner(race);
        var saved = await Ok(s.Actor.GetAsync($"{Route}/{next.Id}", Ct));
        Assert.Equal(won, saved);
        if (won.Status == "draft")
        {
            Assert.Equal("290000", won.Net);
            Assert.False(await s.Db.SalaryObligations.AnyAsync(o => o.PeriodId == next.Id, Ct));
        }
        else Assert.Equal("300000", won.Approval!.Amount);
    }

    // Release only after PostgreSQL confirms that both independent HTTP commands are waiting.
    private async Task<HttpResponseMessage[]> Race(Scenario s, Func<Task<HttpResponseMessage>> first, Func<Task<HttpResponseMessage>> second,
        bool queueFirst = false)
    {
        var runner = s.Services.GetRequiredService<ICommandRunner>();
        Task<HttpResponseMessage[]>? requests = null;
        await runner.RunAsync(async (ctx, ct) =>
        {
            await ctx.AcquireAsync(PeopleAdvisoryLocks.Employee(s.Subject), ct);
            var firstRequest = first();
            if (queueFirst) await WaitFor(1, ct);
            requests = Task.WhenAll(firstRequest, second());
            await WaitFor(2, ct);
        }, Ct);
        return await requests!;

        async Task WaitFor(int count, CancellationToken ct)
        {
            var until = DateTime.UtcNow.AddSeconds(4);
            while (true)
            {
                var waiting = await s.Db.Database.SqlQueryRaw<int>("""
                    SELECT count(*)::int AS "Value" FROM pg_locks WHERE locktype='advisory' AND NOT granted
                      AND classid=1300001 AND database=(SELECT oid FROM pg_database WHERE datname=current_database())
                    """).SingleAsync(ct);
                if (waiting == count) break;
                Assert.True(DateTime.UtcNow < until, "Both salary commands must overlap at PostgreSQL locks.");
                await Task.Delay(10, ct);
            }
        }
    }

    private static async Task<SalaryDetail> Winner(HttpResponseMessage[] responses)
    {
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        return await Ok(Task.FromResult(Assert.Single(responses, r => r.IsSuccessStatusCode)));
    }

    private static async Task<string> Body(Task<HttpResponseMessage> response) => await (await response).Content.ReadAsStringAsync(Ct);
    private static async Task Denied(Task<HttpResponseMessage> response, SalaryDetail secret)
    {
        var result = await response;
        Assert.Equal(HttpStatusCode.Forbidden, result.StatusCode);
        var raw = await result.Content.ReadAsStringAsync(Ct);
        foreach (var value in new[] { secret.Id.ToString(), secret.EmployeeId.ToString(), secret.EmployeeName, secret.Net, secret.Month, "overtime", "approvedAt" })
            Assert.DoesNotContain(value, raw, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<SalaryDetail> Ok(Task<HttpResponseMessage> response)
    {
        var result = await response;
        Assert.True(result.IsSuccessStatusCode, await result.Content.ReadAsStringAsync(Ct));
        return (await result.Content.ReadFromJsonAsync<SalaryDetail>(Ct))!;
    }

    private async Task<Scenario> Setup(bool separateApprover = false)
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 8, 0, 0, TimeSpan.Zero));
        var director = fixture.Factory.CreateClient();
        var actor = fixture.Factory.CreateClient();
        var password = Guid.NewGuid().ToString("N") + "aA9!";
        (await AuthClient.PostAsync(director, "/api/auth/setup", new { password })).EnsureSuccessStatusCode();
        (await AuthClient.PostAsync(director, "/api/auth/login", new { username = "director", password })).EnsureSuccessStatusCode();
        async Task<Guid> Add(string path, object input)
        {
            var r = await AuthClient.PostAsync(director, path, input);
            Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync(Ct));
            return (await r.Content.ReadFromJsonAsync<Row>(Ct))!.Id;
        }
        var role = await Add("/api/access/roles", new { name = "Synthetic salary", permissionIds = Array.Empty<Guid>() });
        var user = await Add("/api/access/users", new { username = "synthetic", password, isActive = true, roleIds = new[] { role } });
        var peerRole = separateApprover
            ? await Add("/api/access/roles", new { name = "Synthetic salary approver", permissionIds = Array.Empty<Guid>() })
            : role;
        var peerId = await Add("/api/access/users", new { username = "second-approver", password, isActive = true, roleIds = new[] { peerRole } });
        var subject = await Add("/api/people/employees", new { fullName = "Nareh", initials = "NA", avatarColor = "teal", isActive = true });
        var other = await Add("/api/people/employees", new { fullName = "Synthetic approver", initials = "SA", avatarColor = "teal", isActive = true, userId = user });
        await Add("/api/people/employees", new { fullName = "Second approver", initials = "SE", avatarColor = "teal", isActive = true, userId = peerId });
        var peer = fixture.Factory.CreateClient();
        (await AuthClient.PostAsync(peer, "/api/auth/login", new { username = "second-approver", password })).EnsureSuccessStatusCode();
        (await AuthClient.PostAsync(actor, "/api/auth/login", new { username = "synthetic", password })).EnsureSuccessStatusCode();
        var s = new Scenario(fixture.Factory.Services.CreateScope(), director, actor, peer, user, role, subject, other);
        await s.InstallTestCapabilities();
        if (separateApprover)
        {
            await s.Grants([SalaryAccess.View, SalaryAccess.Prepare]);
            await s.Grants([SalaryAccess.View, SalaryAccess.Approve], peerRole);
        }
        return s;
    }

    private sealed class Scenario(IServiceScope scope, HttpClient director, HttpClient actor, HttpClient peer, Guid user, Guid role, Guid subject, Guid other) : IDisposable
    {
        public HttpClient Director => director;
        public HttpClient Actor => actor;
        public HttpClient Peer => peer;
        public Guid User => user;
        public Guid Subject => subject;
        public Guid Other => other;
        public IServiceProvider Services => scope.ServiceProvider;
        public LithographDbContext Db => Services.GetRequiredService<LithographDbContext>();
        public CreateSalary Input(string month) => new(subject, month, Components, Guid.NewGuid());

        public async Task InstallTestCapabilities()
        {
            await Services.GetRequiredService<ICommandRunner>().RunAsync(async (ctx, ct) =>
            {
                foreach (var code in SalaryAccess.Capabilities)
                    Db.Permissions.Add(new Permission { Id = Guid.NewGuid(), Code = code, Name = code, Module = "salary_test", Enforced = true, CreatedAt = ctx.UtcNow });
                await ctx.FlushAsync(ModuleNames.Access, ct);
            }, Ct);
            await Services.GetRequiredService<IAccessCatalog>().SynchronizeAsync(Ct);
            Assert.False(await Db.RolePermissions.AnyAsync(g => g.Permission.Module == "salary_test", Ct));
            await Grants(PeriodGrants);
        }

        public async Task Grants(IReadOnlyList<string> grants, Guid? selectedRole = null)
        {
            var target = selectedRole ?? role;
            Db.ChangeTracker.Clear();
            await Services.GetRequiredService<ICommandRunner>().RunAsync(async (ctx, ct) =>
            {
                Db.RolePermissions.RemoveRange(await Db.RolePermissions.Where(g => g.RoleId == target).ToListAsync(ct));
                await ctx.FlushAsync(ModuleNames.Access, ct);
                foreach (var id in await Db.Permissions.Where(p => grants.Contains(p.Code)).Select(p => p.Id).ToListAsync(ct))
                    Db.RolePermissions.Add(new RolePermission { RoleId = target, PermissionId = id, AssignedAt = ctx.UtcNow });
                await ctx.FlushAsync(ModuleNames.Access, ct);
            }, Ct);
        }

        public async Task Link(Guid? employee)
        {
            await Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE people.employees SET user_id=NULL WHERE user_id={user}", Ct);
            if (employee.HasValue)
                await Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE people.employees SET user_id={user} WHERE id={employee.Value}", Ct);
        }

        public void Dispose() { peer.Dispose(); actor.Dispose(); director.Dispose(); scope.Dispose(); }
    }
}
