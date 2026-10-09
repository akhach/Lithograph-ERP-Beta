using Lithograph.IntegrationTests.Infrastructure;

namespace Lithograph.IntegrationTests;

public sealed class StartupConfigurationTests
{
    private const string PasswordSentinel = "Sentinel-Value-Not-A-Real-Password";

    [Fact]
    public async Task MissingConnectionSetting_PreventsStartup_AndNamesTheKey()
    {
        await using var factory = new LithographApiFactory(connectionString: null);

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("ConnectionStrings:Lithograph", AllMessages(exception), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DevelopmentDatabaseInTestingEnvironment_PreventsStartup_WithoutEchoingThePassword()
    {
        await using var factory = new LithographApiFactory(
            $"Host=127.0.0.1;Port=1;Database=lithograph_beta_dev;Username=app;Password={PasswordSentinel}");

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        var messages = AllMessages(exception);

        Assert.Contains("lithograph_beta_test", messages, StringComparison.Ordinal);
        Assert.DoesNotContain(PasswordSentinel, messages, StringComparison.Ordinal);
    }

    private static string AllMessages(Exception exception)
    {
        var messages = new List<string>();
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            messages.Add(current.Message);
            if (current is AggregateException aggregate)
            {
                messages.AddRange(aggregate.InnerExceptions.Select(AllMessages));
            }
        }

        return string.Join(Environment.NewLine, messages);
    }
}
