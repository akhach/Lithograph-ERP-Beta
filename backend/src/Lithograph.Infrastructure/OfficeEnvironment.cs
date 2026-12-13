using Lithograph.Infrastructure.Persistence;
using Lithograph.Infrastructure.Rehearsal;
using Microsoft.Extensions.Hosting;

namespace Lithograph.Infrastructure;

public static class OfficeEnvironment
{
    public const string Name = "Office";
    public const string Unavailable = "Office startup is disabled. Installation pairing and deployment prerequisites are incomplete.";

    public static bool IsSelected(string? effective, IReadOnlyCollection<string> selections) =>
        effective == Name && selections.Count != 0 && selections.All(value => value == Name);

    // Check the inputs individually: host precedence must not hide an Office selection.
    public static void RequireNonOperationalProcess() => CheckProcess(
        Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"),
        Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"));

    internal static void CheckProcess(string? aspNetCore, string? dotNet)
    {
        if (aspNetCore is not null)
        {
            RequireNonOperational(aspNetCore);
        }

        if (dotNet is not null)
        {
            RequireNonOperational(dotNet);
        }
    }

    public static void RequireNonOperational(string? value)
    {
        if (value == Name)
        {
            throw new InvalidOperationException(Unavailable);
        }

        if (!string.Equals(value, Environments.Development, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(value, Environments.Production, StringComparison.OrdinalIgnoreCase)
            && value != DatabaseOptionsValidator.TestingEnvironment
            && !RehearsalPairs.IsNamedEnvironment(value))
        {
            throw new InvalidOperationException("Invalid host environment. Office startup is disabled.");
        }
    }
}
