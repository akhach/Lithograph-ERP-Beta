using Lithograph.Infrastructure;

namespace Lithograph.Api.Hosting;

public static class OfficeHost
{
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
