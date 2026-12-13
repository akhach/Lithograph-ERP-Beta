using Microsoft.Extensions.Configuration;

namespace Lithograph.IntegrationTests.Infrastructure;

/// <summary>
/// The test connection is configured separately from the application's development connection:
/// its own user-secrets store or the <c>ConnectionStrings__LithographTest</c> environment variable.
/// </summary>
public static class TestSettings
{
    public const string TestUserSecretsId = "lithograph-beta-integration-tests";
    public const string ApiUserSecretsId = "lithograph-beta-api";
    public const string TestConnectionKey = "ConnectionStrings:LithographTest";
    public const string ApplicationConnectionKey = "ConnectionStrings:Lithograph";

    public static string TestingProcess => TestDatabaseGuard.RequireTestingProcess(
        Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"),
        Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"));

    public static string? TestConnectionString =>
        new ConfigurationBuilder()
            .AddUserSecrets(TestUserSecretsId)
            .AddEnvironmentVariables()
            .Build()[TestConnectionKey];

    /// <summary>Read only so the guard can refuse a test target equal to the development database.</summary>
    public static string? ApplicationConnectionString =>
        new ConfigurationBuilder()
            .AddUserSecrets(ApiUserSecretsId)
            .AddEnvironmentVariables()
            .Build()[ApplicationConnectionKey];
}
