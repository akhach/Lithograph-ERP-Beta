namespace Lithograph.Domain.Modules.Work;

/// <summary>
/// One ordered image on an order or a project. The row stores the sequence only.
/// File bytes and lifecycle stay in the Files module (A-FIL-01…05).
/// </summary>
public sealed class ImageAttachment
{
    public Guid Id { get; set; }

    public Guid? OrderId { get; set; }

    public Guid? ProjectId { get; set; }

    public Guid FileId { get; set; }

    public int SortOrder { get; set; }
}

/// <summary>Owner types stored on a file when an order or project image is attached.</summary>
public static class WorkImageOwners
{
    public const string Order = "order";

    public const string Project = "project";
}
