using Lithograph.Infrastructure.Persistence;
using Lithograph.Infrastructure.Rehearsal;
using Microsoft.Extensions.Hosting;

namespace Lithograph.Infrastructure;

public static class OfficeEnvironment
{
    public const string Name = "Office";
    public const string Local = "LocalOperation";
    public const string LocalHost = "lithograph.localhost";
    public const string LocalOrigin = "https://" + LocalHost;
    public const int LocalPort = 443;
    public const string Unavailable = "Office startup is disabled. Installation pairing and deployment prerequisites are incomplete.";

    public static bool IsSelected(string? effective, IReadOnlyCollection<string> selections) =>
        effective == Name && selections.Count != 0 && selections.All(value => value == Name);

    internal static bool MatchesProfile(string? effective, IReadOnlyCollection<string>? selections, bool local) =>
        selections is not null && (local
            ? effective == Local && selections.Count == 2 && selections.All(value => value == Local)
            : IsSelected(effective, selections));

    // Check the inputs individually: host precedence must not hide an Office selection.
    public static void RequireNonOperationalProcess() => CheckProcess(
        Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"),
        Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"));

    // Inspect every selection before host precedence or the EF Development default can mask one.
    public static void CheckArguments(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            var parts = args[i].Split('=', 2);
            var key = parts[0].TrimStart('-', '/').Trim();
            if (key.Equals(HostDefaults.EnvironmentKey, StringComparison.OrdinalIgnoreCase)
                || key.Equals("ASPNETCORE_ENVIRONMENT", StringComparison.OrdinalIgnoreCase)
                || key.Equals("DOTNET_ENVIRONMENT", StringComparison.OrdinalIgnoreCase))
            {
                RequireNonOperational(parts.Length == 2 ? parts[1] : args.ElementAtOrDefault(i + 1));
            }
        }
    }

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
