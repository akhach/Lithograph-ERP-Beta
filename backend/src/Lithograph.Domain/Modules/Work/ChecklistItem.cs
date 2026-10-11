namespace Lithograph.Domain.Modules.Work;

/// <summary>
/// One manual checklist row on an order. Completion is stored on the row itself.
/// Nested rows do not complete their parent, and a parent does not complete its children.
/// </summary>
public sealed class ChecklistItem
{
    public Guid Id { get; set; }

    public Guid OrderId { get; set; }

    public Guid? ParentId { get; set; }

    public int SortOrder { get; set; }

    public string Text { get; set; } = string.Empty;

    public bool Completed { get; set; }

    public string? Notes { get; set; }

    public string? FolderPath { get; set; }

    public string? FileName { get; set; }
}

/// <summary>
/// An employee named on a checklist row. The assignment grants no permission.
/// </summary>
public sealed class ChecklistAssignment
{
    public Guid Id { get; set; }

    public Guid ChecklistItemId { get; set; }

    public Guid EmployeeId { get; set; }
}
