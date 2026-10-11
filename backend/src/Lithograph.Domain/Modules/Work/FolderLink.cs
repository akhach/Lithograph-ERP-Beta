namespace Lithograph.Domain.Modules.Work;

/// <summary>
/// An ordered folder link owned by one order or one project. The path and filename are stored text.
/// Nothing in the application executes them (A-FLD-01).
/// </summary>
public sealed class FolderLink
{
    public Guid Id { get; set; }

    public Guid? OrderId { get; set; }

    public Guid? ProjectId { get; set; }

    public string Label { get; set; } = string.Empty;

    public string FolderPath { get; set; } = string.Empty;

    public string? FileName { get; set; }

    public int SortOrder { get; set; }
}
