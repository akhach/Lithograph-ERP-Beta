using System.Diagnostics;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

public sealed class Z1BusinessDay
{
    [Fact(Explicit = true)]
    public async Task ConnectedDay()
    {
        Assert.Equal("reserved", Environment.GetEnvironmentVariable("Z1_TEST_WINDOW"));
        await new Z1DatabasePreflight().CheckIdleTestingTarget();
        await using var fixture = new AccessDatabaseFixture();
        await fixture.InitializeAsync(browser: true);
        try
        {
            var api = new Uri(fixture.Factory.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!.Addresses.Single());
            Assert.True(api.IsLoopback);
            using var director = new HttpClient { BaseAddress = api };
            await new WorkTests(fixture).RunDay(director, api);
        }
        finally
        {
            fixture.RequireUnchangedTarget();
            await fixture.ResetAsync();
            using var client = fixture.Factory.CreateClient();
            Assert.True((await client.GetFromJsonAsync<SetupStatusBody>("/api/auth/setup-status",
                TestContext.Current.CancellationToken))!.RequiresSetup);
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            Assert.Empty(await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));
            Assert.False(await db.InstallationStates.AnyAsync(s => s.InitialLocalDirectorId != null
                || s.LocalFinanceEmployeeId != null, TestContext.Current.CancellationToken));
            Assert.False(await db.Permissions.AnyAsync(p => p.Module == "salary_test", TestContext.Current.CancellationToken));
            Assert.False(await db.Users.AnyAsync(TestContext.Current.CancellationToken));
            Assert.False(await db.Movements.AnyAsync(TestContext.Current.CancellationToken));
            Assert.False(await db.SupplierPayments.AnyAsync(TestContext.Current.CancellationToken));
            Assert.False(await db.ReceiptAllocations.AnyAsync(TestContext.Current.CancellationToken));
            Assert.False(await db.OpeningRevisions.AnyAsync(TestContext.Current.CancellationToken));
            Assert.False(await db.WorkOrders.AnyAsync(TestContext.Current.CancellationToken));
        }
    }
}

public sealed partial class WorkTests
{
    internal async Task RunDay(HttpClient director, Uri api, [CallerFilePath] string source = "")
    {
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        (await AuthClient.PostAsync(director, "/api/auth/setup", new { password })).EnsureSuccessStatusCode();
        (await AuthClient.PostAsync(director, "/api/auth/login", new { username = "director", password })).EnsureSuccessStatusCode();
        var profile = (await director.GetFromJsonAsync<JsonObject>("/api/company/profile", OpeningCt))!;
        profile["name"] = "Synthetic Z1 Press";
        profile.Remove("id");
        profile.Remove("updatedAt");
        (await AuthClient.SendAsync(director, HttpMethod.Put, "/api/company/profile", profile)).EnsureSuccessStatusCode();
        var draft = await EmployeeExample(director);
        var restricted = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var type = await JobCostTests.PrepareDay(director, api, restricted, draft.Sales[1].OwnerId);
        var start = new ProcessStartInfo("node")
        {
            WorkingDirectory = Path.GetFullPath("../../..", Path.GetDirectoryName(source)!),
            ArgumentList = { "scripts/z1-day.mjs" },
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
        };
        using var driver = Process.Start(start)!;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(OpeningCt);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            await driver.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { api, password, restricted, type }));
            Assert.Equal("confirmed", await driver.StandardOutput.ReadLineAsync(timeout.Token));
            try
            {
                await SettleOpening(director);
                await driver.StandardInput.WriteLineAsync("continue");
            }
            catch
            {
                // Let the driver close its browser, profile and Vite before fallback termination.
                await driver.StandardInput.WriteLineAsync("abort");
                await driver.WaitForExitAsync(timeout.Token);
                throw;
            }
            Assert.Equal("verified", await driver.StandardOutput.ReadLineAsync(timeout.Token));
            driver.StandardInput.Close();
            await driver.WaitForExitAsync(timeout.Token);
            Assert.Equal(0, driver.ExitCode);
            await ReconcileDay(director);
        }
        finally { if (!driver.HasExited) driver.Kill(entireProcessTree: true); }
    }

    private async Task SettleOpening(HttpClient client)
    {
        var r = await OpeningResult(await client.GetAsync(OpeningPath, OpeningCt));
        Assert.Equal(("completed", 3, 3), (r.Stage, r.Revision, r.History.Length));
        Assert.Equal(new OpeningTotals(300000, 1200000, 950000, 600000, 440000, 40000,
            240000, 200000, 200000, 150000, 150000, 20000, 50000, 30000, 40000, 180000, 800000), r.Totals);
        Assert.Equal(0, await MovementCountAsync());
        Assert.Equal("300000", await AccountBalanceAsync(client, "Desk"));
        Assert.Equal("1200000", await AccountBalanceAsync(client, "City"));
        var bank = Source(r, "Bank statement").SourceId;
        var invoice = r.Documents.Single(d => d.Reference == "Board invoice");
        var debt = Source(r, "Prior customer invoice");
        await ReadReceiptAsync(await PostAllocateAsync(client, Source(r, "customer deposit").SourceId,
            "allocate", debt.ObligationId!.Value, "40000", Guid.NewGuid()));
        (await AuthClient.PostAsync(client, "/api/finance/supplier-advance-applications", new
        {
            idempotencyKey = Guid.NewGuid(), advanceId = Source(r, "supplier deposit").SourceId,
            purchaseId = invoice.OwnerId, amount = "20000",
        })).EnsureSuccessStatusCode();
        var held = Source(r, "Held cash").SourceId;
        var applied = await OpeningResponse<ExpenseAdvanceApplicationResponse>(AuthClient.PostAsync(client,
            "/api/finance/expense-advances/applications", new
            {
                advanceId = held, purchaseId = invoice.OwnerId, amount = "30000", idempotencyKey = Guid.NewGuid(),
            }));
        Assert.Equal(("20000", "40000"), (applied.Held, applied.PayableRemaining));
        Assert.Equal(0, await MovementCountAsync());
        (await OpeningPayment(client, invoice.OwnerId, bank, "40000")).EnsureSuccessStatusCode();
        Assert.Equal(1, await MovementCountAsync());
        Assert.Equal(60000, Source(r, "Prior supplier invoice").Remaining);
        Assert.Equal("1160000", await AccountBalanceAsync(client, "City"));
    }

    private async Task ReconcileDay(HttpClient client)
    {
        var r = await OpeningResult(await client.GetAsync(OpeningPath, OpeningCt));
        Assert.Equal(3, r.Revision);
        Assert.Equal(3, r.Documents.Length);
        Assert.Equal(50000, r.Documents.Single(d => d.Reference == "Poster contract").Remaining);
        Assert.Equal(0, r.Documents.Single(d => d.Reference == "Season contract").Remaining);
        Assert.Equal(0, r.Documents.Single(d => d.Reference == "Board invoice").Remaining);
        foreach (var (reference, remaining) in new (string, decimal)[]
        {
            ("Prior customer invoice", 30000), ("Prior supplier invoice", 30000),
            ("customer deposit", 0), ("supplier deposit", 0), ("Held cash", 15000),
            ("Travel voucher", 20000), ("Wage advance", 15000), ("September arrears", 35000),
            ("Contract A", 600000), ("Contract B", 100000),
        }) Assert.Equal(remaining, Source(r, reference).Remaining);

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var movements = await db.Movements.AsNoTracking().ToListAsync(OpeningCt);
        Assert.Equal(13, movements.Count);
        var debt = Source(r, "Prior supplier invoice");
        Assert.Equal(60000, debt.Amount);
        var payment = await db.SupplierPayments.SingleAsync(p => p.PurchaseId == debt.SourceId, OpeningCt);
        Assert.Equal(debt.ObligationId, payment.ObligationId);
        var application = await db.SupplierPaymentApplications.SingleAsync(a => a.PaymentId == payment.Id, OpeningCt);
        Assert.Equal(30000, application.Amount);
        var movement = Assert.Single(movements, m => m.SupplierPaymentId == payment.Id);
        Assert.Equal(("out", 30000m, Source(r, "Bank statement").SourceId), (movement.Direction, movement.Amount, movement.AccountId));
        var replay = await OpeningResponse<SupplierPaymentResponse>(AuthClient.PostAsync(client, "/api/finance/supplier-payments", new
        {
            payment.IdempotencyKey, payment.PurchaseId, payment.AccountId, amount = "30000", businessOn = AllocationDay,
        }));
        Assert.Equal(payment.Id, replay.Id);
        Assert.Equal(13, await MovementCountAsync());
        var accounts = await db.Accounts.AsNoTracking().ToListAsync(OpeningCt);
        Assert.Equal(2, accounts.Count);
        async Task CheckAccount(string name, decimal opening, params decimal[] legs)
        {
            var account = accounts.Single(a => a.Name == name);
            Assert.Equal(opening, account.OpeningAmount);
            var posted = movements.Where(m => m.AccountId == account.Id).Select(m =>
                m.Direction switch { "in" => m.Amount, "out" => -m.Amount, _ => throw new InvalidOperationException() });
            Assert.Equal(legs.Order(), posted.Order());
            Assert.Equal((opening + legs.Sum()).ToString("0"), await AccountBalanceAsync(client, name));
        }
        await CheckAccount("Desk", 300000, 5000, -8000, -10000, -120000, -12000);
        await CheckAccount("City", 1200000, -40000, -30000, 20000, 40000, -15000, 80000, -110000, 300000);
        var loan = await db.LoanEvents.SingleAsync(OpeningCt);
        Assert.Equal(Source(r, "Contract A").SourceId, loan.LoanId);
        Assert.Equal(100000m, loan.PrincipalPaid);
        Assert.Equal(10000m, loan.InterestPaid);
        var costs = await (from allocation in db.CostAllocations
                           join version in db.CostAllocationVersions on allocation.Id equals version.AllocationId
                           join order in db.WorkOrders on allocation.OrderId equals order.Id
                           select new { order.Title, version.Amount, version.Removed }).ToListAsync(OpeningCt);
        Assert.Equal(2, costs.Count);
        Assert.Equal(2, await db.CostAllocationVersions.CountAsync(OpeningCt));
        Assert.Contains(costs, c => c.Title == "Poster" && c.Amount == 200000 && !c.Removed);
        Assert.Contains(costs, c => c.Title == "Z1 cards" && c.Amount == 45000 && !c.Removed);
        Assert.Equal(2, await db.Purchases.CountAsync(OpeningCt));
        var purchase = await db.Purchases.SingleAsync(p => p.SupplierTotal == 45000, OpeningCt);
        var detail = await client.GetFromJsonAsync<PurchaseDetailResponse>($"/api/purchasing/purchases/{purchase.Id}", OpeningCt);
        Assert.Equal(("45000", "0", "15000", "30000"),
            (detail!.AllocatedAmount, detail.UnallocatedAmount, detail.AppliedAmount, detail.RemainingAmount));
        Assert.Equal(3, await db.AgreedPriceVersions.CountAsync(OpeningCt));
        Assert.Equal(1, await db.SalaryPayments.CountAsync(OpeningCt));
        Assert.Equal(2, await db.ExpenseAdvances.CountAsync(OpeningCt));
        Assert.Equal(2, await db.SalaryAdvances.CountAsync(OpeningCt));
    }
}

public sealed partial class JobCostTests
{
    internal static async Task<Guid> PrepareDay(HttpClient director, Uri api, string restricted, Guid project)
    {
        using var worker = await CreateSignedInUser(director, () => new HttpClient { BaseAddress = api },
            "z1-worker", restricted, "work.view_work");
        var user = (await worker.GetFromJsonAsync<CurrentUserBody>("/api/auth/me", TestContext.Current.CancellationToken))!;
        (await AuthClient.PostAsync(director, "/api/people/employees", new
        {
            fullName = "Synthetic worker", initials = "SW", avatarColor = "teal", isActive = true, userId = user.Id,
        })).EnsureSuccessStatusCode();
        await CreateCompanyAsync(director, "New print client");
        var type = await CreateOrderTypeAsync(director, "Z1 print");
        var response = await AuthClient.PostAsync(director, "/api/calculation/templates", new
        {
            name = "Z1 print quote",
            elements = new object[]
            {
                new { key = "copies", label = "Copies", role = "input", kind = "number", inputDecimalPlaces = 0, sortOrder = 0 },
                new { key = "rate", label = "Unit price", role = "constant", kind = "number", unit = "AMD", constantValue = "1200", sortOrder = 1 },
                new { key = "price", label = "Selling price", role = "calculated", kind = "number", unit = "AMD",
                    formula = "copies * rate", sensitivityClass = "selling_price", sortOrder = 2 },
            },
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, json);
        var created = Read<TemplateDraft>(json);
        var released = await AuthClient.PostAsync(director, $"/api/calculation/templates/{created.Id}/releases",
            new { token = created.Token, fieldId = created.Elements.Single(e => e.Key == "price").FieldId });
        var published = await PublishAsync(director, await released.EnsureSuccessStatusCode().Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        await LinkAsync(director, type, published.Id);
        await CreateChildAsync(director, project, type.Id, "Season insert");
        return type.Id;
    }
}
