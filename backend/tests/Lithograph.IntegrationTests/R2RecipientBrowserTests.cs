using System.Diagnostics;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using Lithograph.Application.Modules.Reporting;
using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Lithograph.IntegrationTests;

// Not part of AccessDatabaseCollection: do not implicitly migrate, reset or start a test host.
public sealed class R2RecipientBrowserTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("R2_BROWSER_ACCEPTANCE") == "1";

    [Fact(SkipUnless = nameof(Enabled), Skip = "Opt-in real Chrome/Testing acceptance; see IMPLEMENTATION_STATUS.md.")]
    public async Task RealRecipientBrowser()
    {
        var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
        Assert.Equal("Testing", environment);
        Assert.Equal(environment, Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"));
        var approved = TestDatabaseGuard.Approve(environment!, TestSettings.TestConnectionString, TestSettings.ApplicationConnectionString);
        var storage = FileStorageRules.NewTestPath();
        try
        {
            await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
            {
                web.UseEnvironment(environment!);
                web.ConfigureLogging(log => log.ClearProviders());
                web.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [TestSettings.ApplicationConnectionKey] = approved,
                    ["Access:SynchronizeOnStartup"] = "false",
                    ["Files:StoragePath"] = storage,
                }));
            });
            factory.UseKestrel(0);
            factory.StartServer();
            var address = factory.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            Assert.True(new Uri(address).IsLoopback);
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            Assert.Equal(TestDatabaseGuard.AllowedDatabase, db.Database.GetDbConnection().Database);
            Assert.Empty(await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));
            await JobCostTests.CheckBrowserFixture(factory.Services, new Uri(address));
        }
        finally
        {
            TestStorageCleanup.DeleteTree(storage);
        }
    }
}

public sealed partial class JobCostTests
{
    // Use the same HTTP writes and synthetic designer grant as the signed-in R2 tests.
    internal static async Task CheckBrowserFixture(IServiceProvider services, Uri api, [CallerFilePath] string source = "")
    {
        HttpClient Client() => new() { BaseAddress = api };
        static string PasswordForRun() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        using var director = Client();
        Assert.True((await director.GetFromJsonAsync<SetupStatusBody>("/api/auth/setup-status", Ct))!.RequiresSetup);
        var password = PasswordForRun();
        (await AuthClient.PostAsync(director, "/api/auth/setup", new { password })).EnsureSuccessStatusCode();
        (await AuthClient.PostAsync(director, "/api/auth/login", new { username = "director", password })).EnsureSuccessStatusCode();
        var designerPassword = PasswordForRun();
        using var designer = await CreateSignedInUser(director, Client, "designer", designerPassword, Work, Cost);
        await GrantSyntheticDesigner(services);
        const string username = "browser-recipient", supplier = "Synthetic paper mill";
        var recipientPassword = PasswordForRun();
        using var reader = await CreateSignedInUser(director, Client, username, recipientPassword, Work, Cost);
        var readerId = (await reader.GetFromJsonAsync<CurrentUserBody>("/api/auth/me", Ct))!.Id;
        var company = await CreateCompanyAsync(director, supplier);
        var project = await CreateProjectAsync(director, company.Id, "Synthetic browser run");
        var designerCheck = Environment.GetEnvironmentVariable("R2_DESIGNER_ACCEPTANCE") == "1";
        var createCheck = Environment.GetEnvironmentVariable("R2_CREATE_ACCEPTANCE") == "1";
        var shareCheck = Environment.GetEnvironmentVariable("R2_SHARE_ACCEPTANCE") == "1";
        var secondPassword = PasswordForRun();
        var restrictedPassword = PasswordForRun();
        using var second = shareCheck ? await CreateSignedInUser(director, Client, "browser-second", secondPassword, Work, Cost) : null;
        using var restricted = shareCheck ? await CreateSignedInUser(director, Client, "browser-restricted", restrictedPassword, Work) : null;
        var secondId = second is null ? (Guid?)null : (await second.GetFromJsonAsync<CurrentUserBody>("/api/auth/me", Ct))!.Id;
        var restrictedId = restricted is null ? (Guid?)null : (await restricted.GetFromJsonAsync<CurrentUserBody>("/api/auth/me", Ct))!.Id;
        string? orderId = null;
        var rows = new List<string[]>();
        if (!createCheck && (designerCheck || shareCheck))
        {
            var type = await CreateOrderTypeAsync(director, "Synthetic browser print");
            var a = await CreateChildAsync(director, project.Id, type.Id, "Child A");
            var b = await CreateChildAsync(director, project.Id, type.Id, "Child B");
            var purchase = await CreatePurchaseAsync(director, company.Id, ("260000", "Synthetic paper"));
            await SaveAsync(director, purchase.Id, 0, Target("project", null, project.Id, "20000"),
                Target("order", a.Id, null, "100000"), Target("order", b.Id, null, "140000"));
            orderId = a.Id.ToString();
        }
        else if (!createCheck) for (var i = 1; i <= 51; i++)
        {
            var amount = (1000 + i).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var purchase = await CreatePurchaseAsync(director, company.Id, (amount, $"Paper {i}"));
            var saved = await SaveAsync(director, purchase.Id, 0, Target("project", null, project.Id, amount));
            rows.Add([Assert.Single(saved.Allocations).Id.ToString(), purchase.Id.ToString(), "2026-10-15",
                company.Id.ToString(), supplier, "project", project.ReferenceNumber, "—", amount, "AMD"]);
        }
        const string title = "Synthetic project allocations";
        DraftState? draft = null;
        if (!createCheck)
        {
            draft = await CreatePilot(designer, new PilotSettings(title, new() { ["projectId"] = project.Id.ToString() }, ["supplierId"], new()));
            draft = await SetRecipients(designer, await Publish(designer, draft), readerId);
        }

        var root = Path.GetFullPath("../../..", Path.GetDirectoryName(source)!);
        using var browser = Process.Start(new ProcessStartInfo("node")
        {
            WorkingDirectory = root, ArgumentList = { "scripts/r2-recipient-browser.mjs" },
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        })!;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        try
        {
            await browser.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { api, username, password = recipientPassword, title,
                designerCheck, createCheck, shareCheck, designerPassword, templateId = draft?.Id, projectId = project.Id, orderId,
                secondId, secondPassword, restrictedId, restrictedPassword,
                rows = rows.OrderBy(r => r[0], StringComparer.Ordinal), total = "52326" }));
            if (createCheck)
            {
                var created = await browser.StandardOutput.ReadLineAsync(timeout.Token);
                Assert.True(Guid.TryParse(created, out var createdId));
                var saved = (await designer.GetFromJsonAsync<DraftState>($"{Design}/{createdId}", Ct))!;
                Assert.Equal((1, 0, "Synthetic created project draft"), (saved.Revision, saved.PublishedVersion, saved.Draft.Settings.Title));
                Assert.Single(saved.Draft.Settings.Constraints);
                Assert.Equal(project.Id.ToString(), saved.Draft.Settings.Constraints["projectId"]);
                Assert.Empty(saved.Draft.Settings.EnabledInputs);
                Assert.Empty(saved.Draft.Settings.ReplaceableDefaults);
                Assert.Empty(saved.Recipients);
                await browser.StandardInput.WriteLineAsync("CHECKED");
                await browser.WaitForExitAsync(timeout.Token);
                Assert.True(browser.ExitCode == 0, await browser.StandardError.ReadToEndAsync(timeout.Token));
                var published = (await designer.GetFromJsonAsync<DraftState>($"{Design}/{createdId}", Ct))!;
                Assert.Equal(1, published.PublishedVersion);
                Assert.Empty(published.Recipients);
                Assert.Empty((await reader.GetFromJsonAsync<ListedPilot[]>(Templates, Ct))!);
                return;
            }
            Assert.NotNull(draft);
            if (shareCheck)
            {
                await browser.WaitForExitAsync(timeout.Token);
                Assert.True(browser.ExitCode == 0, await browser.StandardError.ReadToEndAsync(timeout.Token));
                var saved = (await designer.GetFromJsonAsync<DraftState>($"{Design}/{draft.Id}", Ct))!;
                Assert.Equal(1, saved.PublishedVersion);
                Assert.Equal(new[] { readerId, restrictedId!.Value }.Order(), saved.Recipients.Order());
                Assert.Equal(project.Id.ToString(), saved.Draft.Settings.Constraints["projectId"]);
                Assert.Empty((await restricted!.GetFromJsonAsync<ListedPilot[]>(Templates, Ct))!);
                return;
            }
            if (designerCheck)
            {
                Assert.Equal("DRAFT", await browser.StandardOutput.ReadLineAsync(timeout.Token));
                var saved = (await designer.GetFromJsonAsync<DraftState>($"{Design}/{draft.Id}", Ct))!;
                Assert.Equal("Edited synthetic allocations", saved.Draft.Settings.Title);
                Assert.Equal(orderId, saved.Draft.Settings.Constraints["orderId"]);
                Assert.Equal(project.Id.ToString(), saved.Draft.Settings.Constraints["projectId"]);
                Assert.Equal(new[] { "supplierId" }, saved.Draft.Settings.EnabledInputs);
                Assert.Empty(saved.Draft.Settings.ReplaceableDefaults);
                Assert.Equal(new[] { readerId }, saved.Recipients);
                Assert.Equal(1, saved.PublishedVersion);
                var opened = (await reader.GetFromJsonAsync<PublishedPilot>($"/api/reports/allocated-cost-templates/{draft.Id}", Ct))!;
                Assert.Equal(title, opened.Definition.Settings.Title);
                Assert.Equal(1, opened.Version);
                await browser.StandardInput.WriteLineAsync("CHECKED");
                await browser.WaitForExitAsync(timeout.Token);
                Assert.Equal(0, browser.ExitCode);
                var published = (await designer.GetFromJsonAsync<DraftState>($"{Design}/{draft.Id}", Ct))!;
                Assert.Equal(2, published.PublishedVersion);
                Assert.Equal(new[] { readerId }, published.Recipients);
                return;
            }
            // Private pipes only: no credentials, tokens or session data in arguments, files or test output.
            Assert.Equal("REVOKE", await browser.StandardOutput.ReadLineAsync(timeout.Token));
            await SetRecipients(designer, draft);
            await browser.StandardInput.WriteLineAsync("REVOKED");
            await browser.WaitForExitAsync(timeout.Token);
            Assert.True(browser.ExitCode == 0, await browser.StandardError.ReadToEndAsync(timeout.Token));
        }
        finally
        {
            browser.StandardInput.Close();
            if (!browser.HasExited) browser.Kill(entireProcessTree: true);
        }
    }
}
