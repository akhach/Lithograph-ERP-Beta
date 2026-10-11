using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Partners;
using Lithograph.Domain.Modules.Work;

namespace Lithograph.Application.Modules.Work;

public sealed record CleanProject(
    string CustomerKind,
    Guid CustomerId,
    Guid? RepresentativeContactId,
    string Title,
    string? Description,
    DateTimeOffset? Deadline,
    bool IsUrgent,
    TeamSlot[]? Team,
    Guid[]? Images,
    FolderSlot[]? Folders);

public sealed record CleanOrder(
    string Kind,
    Guid? ProjectId,
    string? CustomerKind,
    Guid? CustomerId,
    Guid? RepresentativeContactId,
    Guid OrderTypeId,
    string Title,
    string? Description,
    int Quantity,
    string WorkState,
    DateTimeOffset? Deadline,
    bool IsUrgent,
    TeamSlot[]? Team,
    FolderSlot[]? Folders,
    Guid[]? Images,
    ChecklistSlot[]? Checklist);

public static class WorkFields
{
    public static CleanProject CleanProjectWrite(ProjectWrite request, bool creating, int maxImages = ImageRules.DefaultMaxCount)
    {
        var title = RequireTitle(request.Title);
        var description = OptionalDescription(request.Description);
        var team = CleanTeam(request.Team);
        var images = CleanImages(request.Images, maxImages);
        var folders = CleanFolders(request.Folders);
        if (!creating)
        {
            return new CleanProject(string.Empty, Guid.Empty, request.RepresentativeContactId, title, description, Instant(request.Deadline), request.IsUrgent, team, images, folders);
        }

        var (kind, id) = RequireCustomer(request.CustomerKind, request.CustomerId);
        return new CleanProject(kind, id, request.RepresentativeContactId, title, description, Instant(request.Deadline), request.IsUrgent, team, images, folders);
    }

    public static CleanOrder CleanOrderWrite(OrderWrite request, bool creating, int maxImages = ImageRules.DefaultMaxCount)
    {
        var title = RequireTitle(request.Title);
        var description = OptionalDescription(request.Description);
        var team = CleanTeam(request.Team);
        var folders = CleanFolders(request.Folders);
        var images = CleanImages(request.Images, maxImages);
        var checklist = CleanChecklist(request.Checklist);
        if (request.Quantity is null or < 1 or > WorkText.QuantityMax)
        {
            throw RequestException.Validation("quantity", "Enter a quantity from 1 to 1000000.");
        }

        if (!WorkStates.IsActive(request.WorkState))
        {
            throw RequestException.Validation("workState", "Choose Needs clarification, Pricing, In production, or On hold.");
        }

        if (request.OrderTypeId is null || request.OrderTypeId == Guid.Empty)
        {
            throw RequestException.Validation("orderTypeId", "Choose an order type.");
        }

        if (!creating)
        {
            return new CleanOrder(
                string.Empty,
                null,
                null,
                null,
                request.RepresentativeContactId,
                request.OrderTypeId.Value,
                title,
                description,
                request.Quantity.Value,
                request.WorkState!,
                Instant(request.Deadline),
                request.IsUrgent,
                team,
                folders,
                images,
                checklist);
        }

        if (request.Kind == WorkKinds.Project)
        {
            if (request.ProjectId is null || request.ProjectId == Guid.Empty)
            {
                throw RequestException.Validation("projectId", "Choose a project.");
            }

            if (request.CustomerId is not null)
            {
                throw RequestException.Validation("customerId", "A project order takes its client from the project.");
            }

            return new CleanOrder(
                WorkKinds.Project,
                request.ProjectId,
                null,
                null,
                request.RepresentativeContactId,
                request.OrderTypeId.Value,
                title,
                description,
                request.Quantity.Value,
                request.WorkState!,
                Instant(request.Deadline),
                request.IsUrgent,
                team,
                folders,
                images,
                checklist);
        }

        if (request.Kind != WorkKinds.Standalone)
        {
            throw RequestException.Validation("kind", "Choose standalone or project.");
        }

        if (request.ProjectId is not null)
        {
            throw RequestException.Validation("projectId", "A standalone order does not belong to a project.");
        }

        var (kind, id) = RequireCustomer(request.CustomerKind, request.CustomerId);
        return new CleanOrder(
            WorkKinds.Standalone,
            null,
            kind,
            id,
            request.RepresentativeContactId,
            request.OrderTypeId.Value,
            title,
            description,
            request.Quantity.Value,
            request.WorkState!,
            Instant(request.Deadline),
            request.IsUrgent,
            team,
            folders,
            images,
            checklist);
    }

    private static DateTimeOffset? Instant(DateTimeOffset? value) => value?.ToUniversalTime();

    public static string CleanReason(string? reason)
    {
        var trimmed = reason?.Trim() ?? string.Empty;
        if (!WorkText.IsWithin(trimmed, WorkText.ReasonMax))
        {
            throw RequestException.Validation("reason", "Enter a reason.");
        }

        return trimmed;
    }

    public static string CleanOrderTypeName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (!WorkText.IsWithin(trimmed, WorkText.OrderTypeNameMax))
        {
            throw RequestException.Validation("name", "Enter the order type name.");
        }

        return trimmed;
    }

    private static string RequireTitle(string? title)
    {
        var trimmed = title?.Trim() ?? string.Empty;
        if (!WorkText.IsWithin(trimmed, WorkText.TitleMax))
        {
            throw RequestException.Validation("title", "Enter a title.");
        }

        return trimmed;
    }

    private static string? OptionalDescription(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (!WorkText.IsDescription(trimmed))
        {
            throw RequestException.Validation("description", "Enter a shorter description.");
        }

        return trimmed;
    }

    private static string? Optional(string? value, int max, string field, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (!WorkText.IsWithin(trimmed, max))
        {
            throw RequestException.Validation(field, message);
        }

        return trimmed;
    }

    private static Guid[]? CleanImages(ImageWrite[]? images, int maxImages)
    {
        if (images is null)
        {
            return null;
        }

        if (!ImageRules.TryClean(images.Select(image => image.FileId).ToArray(), maxImages, out var cleaned, out var error))
        {
            throw RequestException.Validation("images", error);
        }

        return cleaned;
    }

    private static ChecklistSlot[]? CleanChecklist(ChecklistItemWrite[]? checklist)
    {
        if (checklist is null)
        {
            return null;
        }

        var inputs = checklist.Select(item => new ChecklistInput(
            item.Id,
            item.ParentId,
            item.Text,
            item.Completed,
            item.Notes,
            item.FolderPath,
            item.FileName,
            item.EmployeeIds)).ToArray();
        if (!ChecklistRules.TryClean(inputs, out var slots, out var error))
        {
            throw RequestException.Validation("checklist", error);
        }

        return slots;
    }

    private static FolderSlot[]? CleanFolders(FolderLinkWrite[]? folders)
    {
        if (folders is null)
        {
            return null;
        }

        if (!FolderRules.TryClean(folders.Select(folder => (folder.Label, folder.FolderPath, folder.FileName)).ToArray(), out var slots, out var error))
        {
            throw RequestException.Validation("folders", error);
        }

        return slots;
    }

    private static TeamSlot[]? CleanTeam(TeamMemberWrite[]? team)
    {
        if (team is null)
        {
            return null;
        }

        var slots = team.Select(member => new TeamSlot(member.Role ?? string.Empty, member.EmployeeId)).ToArray();
        if (!TeamRules.TryValidate(slots, out var error))
        {
            throw RequestException.Validation("team", error);
        }

        return slots;
    }

    private static (string Kind, Guid Id) RequireCustomer(string? kind, Guid? id)
    {
        if (id is null || id == Guid.Empty || kind is not (CustomerParty.Company or CustomerParty.Contact))
        {
            throw RequestException.Validation("customerId", "Choose an active client.");
        }

        return (kind, id.Value);
    }
}
