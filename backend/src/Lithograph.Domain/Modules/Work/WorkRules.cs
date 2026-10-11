using Lithograph.Domain.Modules.Partners;

namespace Lithograph.Domain.Modules.Work;

/// <summary>Stored active production states. Finished and cancelled are separate timestamps, not extra states.</summary>
public static class WorkStates
{
    public const string NeedsClarification = "needs_clarification";

    public const string Pricing = "pricing";

    public const string InProduction = "in_production";

    public const string OnHold = "on_hold";

    public static readonly string[] Active = [NeedsClarification, Pricing, InProduction, OnHold];

    public static bool IsActive(string? value) => value is not null && Active.Contains(value, StringComparer.Ordinal);
}

public static class WorkKinds
{
    public const string Standalone = "standalone";

    public const string Project = "project";
}

public static class TeamRoles
{
    public const string Owner = "owner";

    public const string Assignee = "assignee";

    public const string Participant = "participant";

    public const string Observer = "observer";

    public static readonly string[] All = [Owner, Assignee, Participant, Observer];

    public static bool IsKnown(string? value) => value is not null && All.Contains(value, StringComparer.Ordinal);

    public static bool IsSingular(string role) => role is Owner or Assignee;
}

public static class SettlementStates
{
    public const string Unavailable = "unavailable";

    public const string NotApplicable = "not_applicable";

    public const string NotPriced = "not_priced";

    public const string Outstanding = "outstanding";

    public const string Settled = "settled";
}

public static class DerivedWorkStatus
{
    public const string AwaitingPayment = "awaiting_payment";

    public const string Completed = "completed";

    public const string Finished = "finished";

    public const string Cancelled = "cancelled";

    public const string Open = "open";

    /// <summary>
    /// Standalone orders and projects are completed only when work is finished and settlement is settled.
    /// <see cref="SettlementStates.Unavailable"/> never produces Completed.
    /// A finished project child is Finished; its settlement is not applicable.
    /// </summary>
    public static string For(bool projectChild, bool finished, bool cancelled, string? workState, string settlement)
    {
        if (cancelled)
        {
            return Cancelled;
        }

        if (!finished)
        {
            return workState ?? Open;
        }

        if (projectChild || settlement == SettlementStates.NotApplicable)
        {
            return Finished;
        }

        return settlement == SettlementStates.Settled ? Completed : AwaitingPayment;
    }
}

/// <summary>
/// In progress keeps active work and finished standalone orders that are not settled.
/// A finished project child leaves. Cancelled and completed orders leave.
/// </summary>
public static class OrderListing
{
    public static bool CountsAsInProgress(bool projectChild, bool finished, bool cancelled, string settlement)
    {
        if (cancelled)
        {
            return false;
        }

        if (!finished)
        {
            return true;
        }

        if (projectChild || settlement == SettlementStates.NotApplicable)
        {
            return false;
        }

        return settlement != SettlementStates.Settled;
    }
}

public static class ReferenceNumbers
{
    public const string OrderPrefix = "ORD";

    public const string ProjectPrefix = "PRJ";

    public const int First = 1;

    public static int Year(DateTimeOffset utc, string timeZoneId)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        return TimeZoneInfo.ConvertTime(utc, zone).Year;
    }

    public static string Format(string prefix, int year, int sequence) =>
        $"{prefix}-{year}-{sequence:000000}";
}

public readonly record struct TeamSlot(string Role, Guid EmployeeId);

public readonly record struct FolderSlot(string Label, string FolderPath, string? FileName);

/// <summary>Folder links are ordered text. A filename is a name, not another path.</summary>
public static class FolderRules
{
    public const int MaxCount = 20;

    public const int LabelMax = 80;

    public const int PathMax = 500;

    public const int FileNameMax = 200;

    public static bool TryClean(
        IReadOnlyList<(string? Label, string? FolderPath, string? FileName)> links,
        out FolderSlot[] slots,
        out string error)
    {
        slots = [];
        if (links.Count > MaxCount)
        {
            error = "There can be at most 20 folder links.";
            return false;
        }

        var cleaned = new FolderSlot[links.Count];
        for (var index = 0; index < links.Count; index++)
        {
            var label = links[index].Label?.Trim() ?? string.Empty;
            var path = links[index].FolderPath?.Trim() ?? string.Empty;
            var rawFileName = links[index].FileName;
            var fileName = string.IsNullOrWhiteSpace(rawFileName) ? null : rawFileName.Trim();
            if (!WorkText.IsWithin(label, LabelMax))
            {
                error = "Enter a folder label.";
                return false;
            }

            if (!WorkText.IsWithin(path, PathMax))
            {
                error = "Enter a folder path.";
                return false;
            }

            if (fileName is not null && (!WorkText.IsWithin(fileName, FileNameMax) || fileName.Contains('\\') || fileName.Contains('/')))
            {
                error = "Enter a file name without a folder path.";
                return false;
            }

            cleaned[index] = new FolderSlot(label, path, fileName);
        }

        slots = cleaned;
        error = string.Empty;
        return true;
    }
}

/// <summary>
/// Ordered image references. The Files module still checks type, size, and pixels.
/// <see cref="DefaultMaxCount"/> is a technical default, independent of <see cref="FolderRules.MaxCount"/>.
/// The running limit is <c>Work:MaxImages</c>.
/// </summary>
public static class ImageRules
{
    public const int DefaultMaxCount = 20;

    public const int MaxCount = DefaultMaxCount;

    public static bool TryClean(IReadOnlyList<Guid> fileIds, out Guid[] cleaned, out string error) =>
        TryClean(fileIds, DefaultMaxCount, out cleaned, out error);

    public static bool TryClean(IReadOnlyList<Guid> fileIds, int maxCount, out Guid[] cleaned, out string error)
    {
        cleaned = [];
        if (maxCount < 1)
        {
            error = "The image limit is not configured.";
            return false;
        }

        if (fileIds.Count > maxCount)
        {
            error = $"An order or project can have at most {maxCount} images.";
            return false;
        }

        var seen = new HashSet<Guid>();
        var next = new Guid[fileIds.Count];
        for (var index = 0; index < fileIds.Count; index++)
        {
            var fileId = fileIds[index];
            if (fileId == Guid.Empty)
            {
                error = "Choose an uploaded image.";
                return false;
            }

            if (!seen.Add(fileId))
            {
                error = "Each image can be attached once.";
                return false;
            }

            next[index] = fileId;
        }

        cleaned = next;
        error = string.Empty;
        return true;
    }
}

/// <summary>One submitted checklist row. Sibling order is the position in the submitted list, not a client sort number.</summary>
public readonly record struct ChecklistInput(
    Guid Id,
    Guid? ParentId,
    string? Text,
    bool Completed,
    string? Notes,
    string? FolderPath,
    string? FileName,
    IReadOnlyList<Guid>? EmployeeIds);

public readonly record struct ChecklistSlot(
    Guid Id,
    Guid? ParentId,
    int SortOrder,
    string Text,
    bool Completed,
    string? Notes,
    string? FolderPath,
    string? FileName,
    Guid[] EmployeeIds);

/// <summary>
/// Technical checklist limits. These are not approved business rules.
/// Depth counts the root as level 1.
/// </summary>
public static class ChecklistRules
{
    public const int MaxItems = 100;

    public const int MaxDepth = 8;

    public const int TextMax = 200;

    public const int NotesMax = 2000;

    public const int PathMax = 500;

    public const int FileNameMax = 200;

    public const int MaxAssignees = 20;

    public static bool TryClean(IReadOnlyList<ChecklistInput> items, out ChecklistSlot[] slots, out string error)
    {
        slots = [];
        error = string.Empty;
        if (items.Count > MaxItems)
        {
            error = $"A checklist can have at most {MaxItems} items.";
            return false;
        }

        if (items.Any(item => item.Id == Guid.Empty))
        {
            error = "Choose a checklist item.";
            return false;
        }

        if (items.Select(item => item.Id).Distinct().Count() != items.Count)
        {
            error = "Each checklist item can appear only once.";
            return false;
        }

        var byId = items.ToDictionary(item => item.Id);
        foreach (var item in items)
        {
            if (item.ParentId == item.Id)
            {
                error = "A checklist item cannot be its own parent.";
                return false;
            }

            if (item.ParentId is Guid parent && !byId.ContainsKey(parent))
            {
                error = "Choose a parent in this checklist.";
                return false;
            }
        }

        var visit = new Dictionary<Guid, int>();
        foreach (var item in items)
        {
            if (VisitsCycle(item.Id, byId, visit))
            {
                error = "A checklist item cannot be placed under one of its own sub-items.";
                return false;
            }
        }

        var depth = new Dictionary<Guid, int>();
        if (items.Any(item => Depth(item.Id, byId, depth) > MaxDepth))
        {
            error = $"A checklist item can be nested at most {MaxDepth} levels.";
            return false;
        }

        var cleaned = new ChecklistSlot[items.Count];
        var siblingIndex = new Dictionary<Guid, int>();
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            if (!WorkText.IsWithin(item.Text?.Trim() ?? string.Empty, TextMax))
            {
                error = "Enter the checklist item.";
                return false;
            }

            if (!TryNotes(item.Notes, out var notes, out error))
            {
                return false;
            }

            if (!TryOptionalPath(item.FolderPath, out var folderPath, out error))
            {
                return false;
            }

            if (!TryOptionalFile(item.FileName, out var fileName, out error))
            {
                return false;
            }

            if (!TryEmployees(item.EmployeeIds, out var employees, out error))
            {
                return false;
            }

            var parentKey = item.ParentId ?? Guid.Empty;
            var sort = siblingIndex.GetValueOrDefault(parentKey);
            siblingIndex[parentKey] = sort + 1;
            cleaned[index] = new ChecklistSlot(
                item.Id,
                item.ParentId,
                sort,
                item.Text!.Trim(),
                item.Completed,
                notes,
                folderPath,
                fileName,
                employees);
        }

        slots = cleaned;
        return true;
    }

    private static bool VisitsCycle(Guid id, Dictionary<Guid, ChecklistInput> byId, Dictionary<Guid, int> visit)
    {
        if (visit.TryGetValue(id, out var state))
        {
            return state == 1;
        }

        visit[id] = 1;
        if (byId[id].ParentId is Guid parent && VisitsCycle(parent, byId, visit))
        {
            return true;
        }

        visit[id] = 2;
        return false;
    }

    private static int Depth(Guid id, Dictionary<Guid, ChecklistInput> byId, Dictionary<Guid, int> depth)
    {
        if (depth.TryGetValue(id, out var known))
        {
            return known;
        }

        var value = byId[id].ParentId is Guid parent ? Depth(parent, byId, depth) + 1 : 1;
        depth[id] = value;
        return value;
    }

    private static bool TryNotes(string? value, out string? notes, out string error)
    {
        notes = null;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > NotesMax)
        {
            error = "Notes are too long.";
            return false;
        }

        if (trimmed.Any(character => char.IsControl(character) && character is not '\n' and not '\r'))
        {
            error = "Notes cannot contain those characters.";
            return false;
        }

        notes = trimmed;
        return true;
    }

    private static bool TryOptionalPath(string? value, out string? path, out string error)
    {
        path = null;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var trimmed = value.Trim();
        if (!WorkText.IsWithin(trimmed, PathMax))
        {
            error = "Enter a folder path.";
            return false;
        }

        path = trimmed;
        return true;
    }

    private static bool TryOptionalFile(string? value, out string? fileName, out string error)
    {
        fileName = null;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var trimmed = value.Trim();
        if (!WorkText.IsWithin(trimmed, FileNameMax) || trimmed.Contains('\\') || trimmed.Contains('/'))
        {
            error = "Enter a file name without a folder path.";
            return false;
        }

        fileName = trimmed;
        return true;
    }

    private static bool TryEmployees(IReadOnlyList<Guid>? employeeIds, out Guid[] employees, out string error)
    {
        employees = [];
        error = string.Empty;
        if (employeeIds is null || employeeIds.Count == 0)
        {
            return true;
        }

        if (employeeIds.Count > MaxAssignees)
        {
            error = $"A checklist item can have at most {MaxAssignees} assignments.";
            return false;
        }

        var seen = new HashSet<Guid>();
        var next = new Guid[employeeIds.Count];
        for (var index = 0; index < employeeIds.Count; index++)
        {
            var employeeId = employeeIds[index];
            if (employeeId == Guid.Empty)
            {
                error = "Choose an employee.";
                return false;
            }

            if (!seen.Add(employeeId))
            {
                error = "Each person can be assigned to a checklist item only once.";
                return false;
            }

            next[index] = employeeId;
        }

        employees = next;
        return true;
    }
}

public static class WorkText
{
    public const int TitleMax = 200;

    public const int DescriptionMax = 4000;

    public const int ReasonMax = 500;

    public const int OrderTypeNameMax = 80;

    public const int QuantityMax = 1_000_000;

    public const string ReopenTargetState = WorkStates.InProduction;

    public const string FinishOpenChildren = "Finish the open orders in this project before finishing the project.";

    public const string FinishCancelledChildren = "This project has cancelled orders. Finishing it waits until cancelled-order completion is decided.";

    public const string CancelChildOfFinishedProject = "Reopen the project before cancelling an order. Cancelled orders do not yet decide whether a finished project stays finished.";

    public const string ProjectReopenedForNewOrder = "Returned the project to open work because an unfinished order was added.";

    public const string ProjectReopenedForReopenedOrder = "Returned the project to open work because an order was reopened.";

    public static bool HasControlCharacter(string value) => value.Any(char.IsControl);

    public static bool IsWithin(string value, int max) =>
        value.Length >= 1 && value.Length <= max && !HasControlCharacter(value);

    /// <summary>Descriptions may contain line breaks. Other control characters stay rejected.</summary>
    public static bool IsDescription(string value) =>
        value.Length >= 1
        && value.Length <= DescriptionMax
        && !value.Any(character => char.IsControl(character) && character is not '\n' and not '\r');
}

public static class TeamRules
{
    public static bool TryValidate(IReadOnlyList<TeamSlot> slots, out string error)
    {
        var seen = new HashSet<(string Role, Guid EmployeeId)>();
        var owners = 0;
        var assignees = 0;
        foreach (var slot in slots)
        {
            if (!TeamRoles.IsKnown(slot.Role) || slot.EmployeeId == Guid.Empty)
            {
                error = "Choose a team role.";
                return false;
            }

            if (!seen.Add((slot.Role, slot.EmployeeId)))
            {
                error = "Each person can be assigned to a role only once.";
                return false;
            }

            if (slot.Role == TeamRoles.Owner)
            {
                owners++;
            }

            if (slot.Role == TeamRoles.Assignee)
            {
                assignees++;
            }
        }

        if (owners > 1 || assignees > 1)
        {
            error = "An order or project can have one owner and one assignee.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}

/// <summary>Customer columns are two foreign keys so a party is either a company or a contact.</summary>
public static class CustomerColumns
{
    public static (Guid? CompanyId, Guid? ContactId) Split(string kind, Guid id) =>
        kind == CustomerParty.Company ? (id, null) : (null, id);
}
