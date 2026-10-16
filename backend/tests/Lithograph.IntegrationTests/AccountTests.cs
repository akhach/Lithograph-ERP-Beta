using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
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
public sealed class AccountTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";

    [Fact]
    public async Task Creation_AcceptsCashAndBankOpenings_AndLeavesOtherMoneyUnchanged()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
        using var anonymous = fixture.Factory.CreateClient();
        await AuthClient.AssertErrorAsync(await anonymous.GetAsync("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        using var director = await DirectorClientAsync();
        var profile = await director.GetFromJsonAsync<ProfileBody>("/api/company/profile", TestContext.Current.CancellationToken);
        Assert.Equal("Asia/Yerevan", profile!.TimeZone);

            await AuthClient.AssertErrorAsync(await PostAsync(director, "Desk", "cash", "2026-10-17", "0", Guid.NewGuid()), HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            foreach (var amount in new[] { "-1", "1.5", "1.0", "01", "1000000000000", "" })
            {
                var rejected = await AuthClient.AssertErrorAsync(await PostAsync(director, "Desk", "cash", "2026-10-16", amount, Guid.NewGuid()), HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
                Assert.Equal("openingAmount", rejected.Errors!.Keys.Single());
                Assert.Contains("not rounded", rejected.Errors["openingAmount"][0], StringComparison.Ordinal);
            }

            await AuthClient.AssertErrorAsync(await PostAsync(director, "Desk", "wallet", "2026-10-16", "0", Guid.NewGuid()), HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            var currency = await AuthClient.AssertErrorAsync(await PostAsync(director, "Desk", "cash", "2026-10-16", "0", Guid.NewGuid(), currency: "USD"), HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal("currency", currency.Errors!.Keys.Single());
            Assert.Equal(0, await CountAsync("finance.accounts"));

            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            Guid IdOf(string code) => permissions.Single(permission => permission.Code == code).Id;
            var view = IdOf(PermissionCatalog.ViewAccountsCode);
            var manage = IdOf(PermissionCatalog.ManageAccountsCode);
            var employees = IdOf(PermissionCatalog.ViewEmployees.Code);
            var purchases = IdOf(PermissionCatalog.RecordPurchasesCode);
            var customerMoney = IdOf(PermissionCatalog.ViewCustomerMoney.Code);
            var actual = IdOf(PermissionCatalog.ViewActualCostCode);
            await CreateUserAsync(director, "viewer", [await CreateRoleAsync(director, "Account viewer", [view])]);
            await CreateUserAsync(director, "manageronly", [await CreateRoleAsync(director, "Account manager only", [manage])]);
            await CreateUserAsync(director, "keeper", [await CreateRoleAsync(director, "Account keeper", [view, manage])]);
            await CreateUserAsync(director, "staff", [await CreateRoleAsync(director, "Staff without accounts", [employees])]);
            await CreateUserAsync(director, "buyer", [await CreateRoleAsync(director, "Buyer without accounts", [purchases, customerMoney, actual])]);
            using var viewer = await SignedInAsync("viewer");
            using var managerOnly = await SignedInAsync("manageronly");
            using var keeper = await SignedInAsync("keeper");
            using var staff = await SignedInAsync("staff");
            using var buyer = await SignedInAsync("buyer");

            Guid staffId;
            await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                staffId = await db.Users.Where(user => user.Username == "staff").Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
            }

            var employee = await CreateEmployeeAsync(director, "Nareh Petrosyan", true, staffId);
            var inactive = await CreateEmployeeAsync(director, "Inactive Keeper", false, null);
            await AuthClient.AssertErrorAsync(await PostAsync(keeper, "Named", "cash", "2026-10-16", "10", Guid.NewGuid(), employee.Id), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            var staffDenied = await staff.GetAsync("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken);
            var staffBody = await staffDenied.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, staffDenied.StatusCode);
            Assert.DoesNotContain("Nareh", staffBody, StringComparison.Ordinal);
            await AuthClient.AssertErrorAsync(await buyer.GetAsync("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await managerOnly.GetAsync("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await PostAsync(viewer, "Viewer cash", "cash", "2026-10-16", "0", Guid.NewGuid()), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await PostAsync(managerOnly, "Hidden cash", "cash", "2026-10-16", "0", Guid.NewGuid()), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

            var cash = await CreateAsync(director, "100% desk cash", "cash", "2026-10-01", "0", Guid.NewGuid(), employee.Id);
            Assert.Equal("0", cash.OpeningAmount);
            Assert.Equal("0", cash.Balance);
            Assert.Equal("cash", cash.Kind);
            Assert.Equal("AMD", cash.Currency);
            Assert.Equal("2026-10-01", cash.OpeningOn);
            Assert.Equal(employee.Id, cash.ResponsibleEmployee!.Id);
            Assert.Equal("Nareh Petrosyan", cash.ResponsibleEmployee.FullName);
            var cashJson = await director.GetStringAsync($"/api/finance/accounts/{cash.Id}", TestContext.Current.CancellationToken);
            Assert.Contains("\"openingAmount\":\"0\"", cashJson, StringComparison.Ordinal);
            Assert.Contains("\"balance\":\"0\"", cashJson, StringComparison.Ordinal);
            Assert.DoesNotContain("payment", cashJson, StringComparison.OrdinalIgnoreCase);

            var hidden = await viewer.GetStringAsync($"/api/finance/accounts/{cash.Id}", TestContext.Current.CancellationToken);
            Assert.Contains("\"openingAmount\":\"0\"", hidden, StringComparison.Ordinal);
            Assert.DoesNotContain("Nareh", hidden, StringComparison.Ordinal);
            Assert.DoesNotContain("responsibleEmployee\":{", hidden, StringComparison.Ordinal);

            var bank = await CreateAsync(director, "City bank", "bank", "2026-10-16", "999999999999", Guid.NewGuid(), inactive.Id);
            Assert.Equal("999999999999", bank.OpeningAmount);
            Assert.Equal("999999999999", bank.Balance);
            Assert.Equal("bank", bank.Kind);
            Assert.Equal("Inactive Keeper", bank.ResponsibleEmployee!.FullName);
            Assert.False(bank.ResponsibleEmployee.IsActive);
            var bankJson = await keeper.GetStringAsync($"/api/finance/accounts/{bank.Id}", TestContext.Current.CancellationToken);
            Assert.DoesNotContain("Inactive Keeper", bankJson, StringComparison.Ordinal);
            Assert.Contains("\"openingAmount\":\"999999999999\"", bankJson, StringComparison.Ordinal);

            var listed = await director.GetFromJsonAsync<AccountPage>("/api/finance/accounts?pageSize=50&search=100%25", TestContext.Current.CancellationToken);
            Assert.Equal(1, listed!.TotalCount);
            Assert.Equal("0", listed.BalanceTotal);
            Assert.Equal("100% desk cash", listed.Accounts.Single().Name);
            var all = await director.GetFromJsonAsync<AccountPage>("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken);
            Assert.Equal(2, all!.TotalCount);
            Assert.Equal("999999999999", all.BalanceTotal);
            Assert.Equal("AMD", all.Currency);

            fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 20, 0, 0, TimeSpan.Zero));
            var nextDay = await CreateAsync(director, "After midnight", "cash", "2026-10-17", "5", Guid.NewGuid());
            Assert.Equal("2026-10-17", nextDay.OpeningOn);
            await AuthClient.AssertErrorAsync(await PostAsync(director, "Too late", "cash", "2026-10-18", "5", Guid.NewGuid()), HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            var utc = await AuthClient.SendAsync(director, HttpMethod.Put, "/api/company/profile", new
            {
                name = profile.Name,
                primaryColor = profile.PrimaryColor,
                accentColor = profile.AccentColor,
                timeZone = "UTC",
                defaultDeadline = profile.DefaultDeadline,
                logoFileId = profile.LogoFileId,
                version = profile.Version,
            });
            Assert.Equal(HttpStatusCode.OK, utc.StatusCode);
            var utcRejected = await AuthClient.AssertErrorAsync(await PostAsync(director, "Utc future", "bank", "2026-10-17", "5", Guid.NewGuid()), HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(AccountRules.FutureDateMessage, utcRejected.Errors!["openingOn"][0]);

            Assert.Equal(3, await CountAsync("finance.accounts"));
            Assert.Equal(0, await CountAsync("finance.obligations"));
            Assert.Equal(0, await CountAsync("finance.obligation_adjustments"));
            Assert.Equal(0, await CountAsync("purchasing.purchases"));
            Assert.Equal(0, await CountAsync("work.orders"));
            Assert.True(await MoneyPostingsStayEmptyAsync());
            await AssertSealedAsync(cash.Id);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Creation_RollsBack_Replays_AndRecoversTheSameAccount()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
        using var director = await DirectorClientAsync();
        using var second = await SignedInAsync("director");
            var failedKey = Guid.NewGuid();
            fixture.Factory.AccountFault.AfterAccount = 1;
            var failed = await PostAsync(director, "Desk cash", "cash", "2026-10-16", "25", failedKey);
            await AuthClient.AssertErrorAsync(failed, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            fixture.Factory.AccountFault.Clear();
            Assert.Equal(0, await CountAsync("finance.accounts"));
            Assert.Equal(0, await CountAsync("platform.idempotency_records", failedKey));

            var saved = await CreateAsync(director, "Desk cash", "cash", "2026-10-16", "25", failedKey);
            var replay = await CreateAsync(director, "Desk cash", "cash", "2026-10-16", "25", failedKey);
            Assert.Equal(saved.Id, replay.Id);
            Assert.Equal("25", replay.Balance);
            var changed = await PostAsync(director, "Desk cash", "bank", "2026-10-16", "25", failedKey);
            await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
            Assert.Equal(1, await CountAsync("finance.accounts"));

            var recovered = await director.GetFromJsonAsync<AccountBody>($"/api/finance/accounts/recoveries/{failedKey}", TestContext.Current.CancellationToken);
            Assert.Equal(saved.Id, recovered!.Id);
            await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                var row = await db.IdempotencyRecords.SingleAsync(
                    record => record.CommandType == AccountRules.CreateCommand && record.IdempotencyKey == failedKey,
                    TestContext.Current.CancellationToken);
                Assert.Equal("financial", row.CommandClass);
                Assert.Null(row.ExpiresAt);
                Assert.Equal(saved.Id, row.ResourceId);
                Assert.Equal(25m, await db.Accounts.Where(account => account.Id == saved.Id).Select(account => account.OpeningAmount).SingleAsync(TestContext.Current.CancellationToken));
            }

            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            var view = permissions.Single(permission => permission.Code == PermissionCatalog.ViewAccountsCode).Id;
            var manage = permissions.Single(permission => permission.Code == PermissionCatalog.ManageAccountsCode).Id;
            var keeperRole = await CreateRoleAsync(director, "Keeper", [view, manage]);
            var viewerRole = await CreateRoleAsync(director, "Viewer", [view]);
            await CreateUserAsync(director, "keeper", [keeperRole]);
            using var keeper = await SignedInAsync("keeper");
            using var other = await SignedInAsync("keeper");
            var keeperKey = Guid.NewGuid();
            var keeperAccount = await CreateAsync(keeper, "Keeper cash", "cash", "2026-10-16", "8", keeperKey);
            var foreign = await director.GetAsync($"/api/finance/accounts/recoveries/{keeperKey}", TestContext.Current.CancellationToken);
            var foreignBody = await foreign.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
            Assert.DoesNotContain("Keeper cash", foreignBody, StringComparison.Ordinal);

            Guid keeperId;
            await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                keeperId = await db.Users.Where(user => user.Username == "keeper").Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
            }

            var demote = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/users/{keeperId}", new { username = "keeper", isActive = true, roleIds = new[] { viewerRole } });
            Assert.Equal(HttpStatusCode.OK, demote.StatusCode);
            await AuthClient.AssertErrorAsync(await PostAsync(keeper, "Keeper cash", "cash", "2026-10-16", "8", keeperKey), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await keeper.GetAsync($"/api/finance/accounts/recoveries/{keeperKey}", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            var stillThere = await director.GetFromJsonAsync<AccountBody>($"/api/finance/accounts/{keeperAccount.Id}", TestContext.Current.CancellationToken);
            Assert.Equal("8", stillThere!.OpeningAmount);

            var raceKey = Guid.NewGuid();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.AccountFault.ArmLock(entered, release.Task);
            try
            {
                var first = PostAsync(director, "Race cash", "bank", "2026-10-16", "3", raceKey);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
                var waiting = await PostAsync(second, "Race cash", "bank", "2026-10-16", "3", raceKey);
                await AuthClient.AssertErrorAsync(waiting, HttpStatusCode.Conflict, ErrorCodes.IdempotencyInProgress);
                release.TrySetResult();
                var committed = await ReadAsync(await first);
                var resolved = await director.GetFromJsonAsync<AccountBody>($"/api/finance/accounts/recoveries/{raceKey}", TestContext.Current.CancellationToken);
                Assert.Equal(committed.Id, resolved!.Id);
                Assert.Equal("3", resolved.Balance);
            }
            finally
            {
                release.TrySetResult();
                fixture.Factory.AccountFault.Clear();
            }

            Assert.Equal(3, await CountAsync("finance.accounts"));
            Assert.Equal(0, await CountAsync("finance.obligations"));
            Assert.Equal(0, await CountAsync("purchasing.purchases"));
            Assert.True(await MoneyPostingsStayEmptyAsync());
        }
        finally
        {
            fixture.Factory.Clock.Reset();
            fixture.Factory.AccountFault.Clear();
        }
    }

    private async Task AssertSealedAsync(Guid accountId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var updated = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
            "UPDATE finance.accounts SET opening_amount = 1 WHERE id = {0}",
            [accountId]));
        Assert.Contains("cannot be changed", updated.MessageText, StringComparison.Ordinal);
        var deleted = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
            "DELETE FROM finance.accounts WHERE id = {0}",
            [accountId]));
        Assert.Contains("cannot be changed", deleted.MessageText, StringComparison.Ordinal);
        Assert.Equal(0m, await db.Accounts.Where(account => account.Id == accountId).Select(account => account.OpeningAmount).SingleAsync(TestContext.Current.CancellationToken));
    }

    private async Task<HttpClient> DirectorClientAsync()
    {
        var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.NoContent, (await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password })).StatusCode);
        return client;
    }

    private async Task<HttpClient> SignedInAsync(string username)
    {
        var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username, password = username == "director" ? Password : ClerkPassword })).StatusCode);
        return client;
    }

    private static async Task<AccountBody> CreateAsync(HttpClient client, string name, string kind, string openingOn, string amount, Guid key, Guid? employeeId = null)
    {
        var response = await PostAsync(client, name, kind, openingOn, amount, key, employeeId);
        return await ReadAsync(response);
    }

    private static async Task<AccountBody> ReadAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<AccountBody>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        string name,
        string kind,
        string openingOn,
        string amount,
        Guid key,
        Guid? employeeId = null,
        string currency = "AMD") =>
        AuthClient.PostAsync(client, "/api/finance/accounts", new
        {
            idempotencyKey = key,
            name,
            kind,
            currency,
            openingAmount = amount,
            openingOn,
            responsibleEmployeeId = employeeId,
        });

    private static async Task<EmployeeBody> CreateEmployeeAsync(HttpClient client, string fullName, bool active, Guid? userId)
    {
        var response = await AuthClient.PostAsync(client, "/api/people/employees", new
        {
            fullName,
            initials = "NP",
            avatarColor = "blue",
            isActive = active,
            userId,
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return (await response.Content.ReadFromJsonAsync<EmployeeBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<Guid> CreateRoleAsync(HttpClient client, string name, Guid[] permissionIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/roles", new { name, permissionIds });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return (await response.Content.ReadFromJsonAsync<IdBody>(TestContext.Current.CancellationToken))!.Id;
    }

    private static async Task CreateUserAsync(HttpClient client, string username, Guid[] roleIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/users", new { username, password = ClerkPassword, isActive = true, roleIds });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        Assert.DoesNotContain(ClerkPassword, json, StringComparison.Ordinal);
    }

    private Task<int> CountAsync(string table) => CountAsync(table, null);

    private async Task<int> CountAsync(string table, Guid? idempotencyKey)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = idempotencyKey is null
            ? $"SELECT COUNT(*) FROM {table}"
            : $"SELECT COUNT(*) FROM {table} WHERE idempotency_key = @key";
        if (idempotencyKey is Guid key)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = "key";
            parameter.Value = key;
            command.Parameters.Add(parameter);
        }

        return Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<bool> MoneyPostingsStayEmptyAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT to_regclass('finance.payments') IS NULL
               AND to_regclass('finance.movements') IS NOT NULL
               AND to_regclass('finance.transfers') IS NOT NULL
               AND (SELECT COUNT(*) FROM finance.movements) = 0
               AND (SELECT COUNT(*) FROM finance.transfers) = 0
            """;
        return Convert.ToBoolean(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed record AccountBody(
        Guid Id,
        string Name,
        string Kind,
        string Currency,
        string OpeningAmount,
        string OpeningOn,
        string Balance,
        AccountEmployeeBody? ResponsibleEmployee);

    private sealed record AccountEmployeeBody(Guid Id, string FullName, bool IsActive);

    private sealed record AccountPage(AccountBody[] Accounts, string Currency, string BalanceTotal, int TotalCount);

    private sealed record EmployeeBody(Guid Id, string FullName);

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record ProfileBody(
        Guid Id,
        string Name,
        string PrimaryColor,
        string AccentColor,
        string TimeZone,
        string DefaultDeadline,
        Guid? LogoFileId,
        int Version);

    private sealed record IdBody(Guid Id);
}
