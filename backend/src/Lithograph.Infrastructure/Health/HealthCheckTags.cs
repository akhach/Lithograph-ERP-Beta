namespace Lithograph.Infrastructure.Health;

public static class HealthCheckTags
{
    /// <summary>Checks that must pass before the application can serve requests.</summary>
    public const string Readiness = "ready";
}
