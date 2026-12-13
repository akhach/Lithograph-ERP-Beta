using Lithograph.Infrastructure;

namespace Lithograph.Api.Hosting;

public static class OfficeHost
{
    public static void CheckArguments(string[] args)
    {
        // The command-line provider keeps only the last value for repeated keys.
        for (var i = 0; i < args.Length; i++)
        {
            var parts = args[i].Split('=', 2);
            if (parts[0].TrimStart('-', '/').Trim().Equals(HostDefaults.EnvironmentKey, StringComparison.OrdinalIgnoreCase))
            {
                OfficeEnvironment.RequireNonOperational(parts.Length == 2 ? parts[1] : args.ElementAtOrDefault(i + 1));
            }
        }
    }

    public static void CheckHost(IHostEnvironment environment, IConfigurationRoot configuration)
    {
        var selections = new List<string>();
        foreach (var provider in configuration.Providers)
        {
            if (provider.TryGet(HostDefaults.EnvironmentKey, out var value))
            {
                selections.Add(value ?? string.Empty);
            }
        }

        if (environment.EnvironmentName == OfficeEnvironment.Name
            && !OfficeEnvironment.IsSelected(environment.EnvironmentName, selections))
        {
            throw new InvalidOperationException("Office selection is missing or conflicting. Office startup is disabled.");
        }

        OfficeEnvironment.RequireNonOperational(environment.EnvironmentName);
        selections.ForEach(OfficeEnvironment.RequireNonOperational);
    }
}
