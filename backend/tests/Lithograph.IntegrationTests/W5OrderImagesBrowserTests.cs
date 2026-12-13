using System.Diagnostics;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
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

// Deliberately outside AccessDatabaseCollection: no automatic migration or initial reset.
public sealed class W5OrderImagesBrowserTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("W5_BROWSER_ACCEPTANCE") == "1";

    [Fact(SkipUnless = nameof(Enabled), Skip = "Opt-in Chrome W5 check on the existing guarded Testing schema.")]
    public async Task PasteTwiceAddAndReopen() => await RunAsync(false);

    public static bool OptionAEnabled => Environment.GetEnvironmentVariable("OPTION_A_BROWSER_ACCEPTANCE") == "1";

    [Fact(SkipUnless = nameof(OptionAEnabled), Skip = "Opt-in Option A Chrome check on guarded Testing.")]
    public async Task CreateFindFinishAndFindAgain() => await RunAsync(true);

    private static async Task RunAsync(bool optionA)
    {
        var env = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
        Assert.Equal("Testing", env);
        Assert.Equal(env, Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"));
        var approved = TestDatabaseGuard.Approve(env!, TestSettings.TestConnectionString, TestSettings.ApplicationConnectionString);
        await DriverAsync(null); // Prove Chrome, clipboard, picker and frontend build before database access.
        var files = FileStorageRules.NewTestPath();
        var needsReset = false;
        try
        {
            await using var host = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
            {
                web.UseEnvironment(env!);
                web.ConfigureLogging(logging => logging.ClearProviders());
                web.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [TestSettings.ApplicationConnectionKey] = approved,
                    ["Access:SynchronizeOnStartup"] = "false",
                    ["Files:StoragePath"] = files,
                }));
            });
            host.UseKestrel(0);
            host.StartServer();
            var api = new Uri(host.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single());
            Assert.True(api.IsLoopback);
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            Assert.Equal(TestDatabaseGuard.AllowedDatabase, db.Database.GetDbConnection().Database);
            Assert.Empty(await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));
            using var director = new HttpClient { BaseAddress = api };
            Assert.True((await director.GetFromJsonAsync<SetupStatusBody>("/api/auth/setup-status", TestContext.Current.CancellationToken))!.RequiresSetup);
            Assert.False(await db.Users.AnyAsync(TestContext.Current.CancellationToken));
            needsReset = true;
            var seed = optionA
                ? await JobCostTests.CreateOptionABrowserSeedAsync(director, api)
                : await JobCostTests.CreateW5BrowserOrderAsync(director, api);
            await DriverAsync(seed);
        }
        finally
        {
            try { if (needsReset) await AccessDatabaseFixture.ResetExistingBrowserDatabaseAsync(); }
            finally { TestStorageCleanup.DeleteTree(files); }
        }
    }

    private static async Task DriverAsync(object? seed, [CallerFilePath] string source = "")
    {
        var start = new ProcessStartInfo("node")
        {
            WorkingDirectory = Path.GetFullPath("../../..", Path.GetDirectoryName(source)!),
            ArgumentList = { "scripts/w5-order-images-browser.mjs" },
            UseShellExecute = false, RedirectStandardInput = true,
        };
        if (seed is null) start.ArgumentList.Add("--preflight");
        using var driver = Process.Start(start)!;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        try
        {
            if (seed is not null) await driver.StandardInput.WriteLineAsync(JsonSerializer.Serialize(seed));
            driver.StandardInput.Close();
            await driver.WaitForExitAsync(timeout.Token);
            Assert.Equal(0, driver.ExitCode);
        }
        finally { if (!driver.HasExited) driver.Kill(entireProcessTree: true); }
    }
}

public sealed partial class JobCostTests
{
    internal static async Task<object> CreateOptionABrowserSeedAsync(HttpClient director, Uri api)
    {
        var directorPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        (await AuthClient.PostAsync(director, "/api/auth/setup", new { password = directorPassword })).EnsureSuccessStatusCode();
        (await AuthClient.PostAsync(director, "/api/auth/login", new { username = "director", password = directorPassword })).EnsureSuccessStatusCode();
        var company = await CreateCompanyAsync(director, "Synthetic Option A customer");
        var type = await CreateOrderTypeAsync(director, "Synthetic Option A type");
        const string username = "option-a-editor";
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        using var editor = await CreateSignedInUser(director, () => new HttpClient { BaseAddress = api },
            username, password, "partners.view_partners", "work.view_work", "work.create_work",
            "work.edit_work", "work.finish_work", "files.upload");
        return new { api, username, password, optionA = true, customer = "Synthetic Option A customer", typeId = type.Id, companyId = company.Id };
    }

    // Only ordinary HTTP setup, order and least-privilege user helpers; no reporting fixture.
    internal static async Task<object> CreateW5BrowserOrderAsync(HttpClient director, Uri api)
    {
        var directorPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        (await AuthClient.PostAsync(director, "/api/auth/setup", new { password = directorPassword })).EnsureSuccessStatusCode();
        (await AuthClient.PostAsync(director, "/api/auth/login", new { username = "director", password = directorPassword })).EnsureSuccessStatusCode();
        var company = await CreateCompanyAsync(director, "Synthetic W5 customer");
        var type = await CreateOrderTypeAsync(director, "Synthetic print");
        var order = await CreateOrderAsync(director, company.Id, type.Id, "Synthetic artwork check");
        const string username = "w5-editor";
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        using var editor = await CreateSignedInUser(director, () => new HttpClient { BaseAddress = api },
            username, password, "work.view_work", "work.edit_work", "files.upload");
        return new { api, username, password, id = order.Id, number = order.ReferenceNumber };
    }
}
