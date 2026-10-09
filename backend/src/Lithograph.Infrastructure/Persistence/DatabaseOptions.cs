namespace Lithograph.Infrastructure.Persistence;

public sealed class DatabaseOptions
{
    public const string ConnectionStringKey = "ConnectionStrings:Lithograph";

    public string? ConnectionString { get; set; }
}
