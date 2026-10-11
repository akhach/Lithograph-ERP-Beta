namespace Lithograph.Infrastructure.Persistence;

public sealed class PersistenceOptions
{
    public const string SectionName = "Persistence";

    /// <summary>Maps a test-only entity so the write-boundary test can track a foreign module. Off outside that test.</summary>
    public bool IncludeBoundaryProbe { get; set; }
}
