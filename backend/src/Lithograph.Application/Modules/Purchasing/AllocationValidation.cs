using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Domain.Modules.Purchasing;

namespace Lithograph.Application.Modules.Purchasing;

public static class AllocationValidation
{
    public static AllocationDraft Normalize(Guid purchaseId, int expectedSequence, IReadOnlyList<AllocationLineInput>? lines)
    {
        if (purchaseId == Guid.Empty)
        {
            throw RequestException.Validation("purchaseId", "Choose a purchase.");
        }

        if (expectedSequence < 0)
        {
            throw RequestException.Validation("expectedSequence", "Reload the allocations and try again.");
        }

        if (lines is null)
        {
            throw RequestException.Validation("lines", "Enter the allocations.");
        }

        if (lines.Count > PurchaseRules.MaximumAllocations)
        {
            throw RequestException.Validation("lines", $"A purchase can have at most {PurchaseRules.MaximumAllocations} allocations.");
        }

        var drafts = new List<AllocationLineDraft>(lines.Count);
        var seen = new HashSet<Guid>();
        for (var index = 0; index < lines.Count; index++)
        {
            drafts.Add(NormalizeLine(index, lines[index], seen));
        }

        return new AllocationDraft(purchaseId, expectedSequence, drafts);
    }

    public static string Fingerprint(AllocationDraft draft)
    {
        var fields = new Dictionary<string, string?>
        {
            ["purchaseId"] = draft.PurchaseId.ToString("D"),
            ["expectedSequence"] = draft.ExpectedSequence.ToString(CultureInfo.InvariantCulture),
            ["lineCount"] = draft.Lines.Count.ToString(CultureInfo.InvariantCulture),
        };
        for (var index = 0; index < draft.Lines.Count; index++)
        {
            var line = draft.Lines[index];
            fields[$"line.{index}.allocationId"] = line.AllocationId?.ToString("D");
            fields[$"line.{index}.targetKind"] = line.TargetKind;
            fields[$"line.{index}.orderId"] = line.OrderId?.ToString("D");
            fields[$"line.{index}.projectId"] = line.ProjectId?.ToString("D");
            fields[$"line.{index}.purchaseLineId"] = line.PurchaseLineId?.ToString("D");
            fields[$"line.{index}.amount"] = PurchaseValidation.FormatWhole(line.Amount);
        }

        return RequestFingerprint.Of(fields);
    }

    public static IdempotencyScope Scope(Guid actorUserId, Guid idempotencyKey, AllocationDraft draft) =>
        new(actorUserId, PurchaseRules.AllocateCommand, idempotencyKey, Fingerprint(draft), IdempotencyRecord.Financial);

    private static AllocationLineDraft NormalizeLine(int index, AllocationLineInput line, HashSet<Guid> seen)
    {
        var allocationId = line.AllocationId is Guid id && id != Guid.Empty ? id : (Guid?)null;
        if (allocationId is Guid existing && !seen.Add(existing))
        {
            throw RequestException.Validation($"lines[{index}].allocationId", "Each allocation is listed once.");
        }

        var kind = line.TargetKind?.Trim() ?? string.Empty;
        var orderId = line.OrderId is Guid order && order != Guid.Empty ? order : (Guid?)null;
        var projectId = line.ProjectId is Guid project && project != Guid.Empty ? project : (Guid?)null;
        if (kind == AllocationTargets.Order)
        {
            if (orderId is null || projectId is not null)
            {
                throw RequestException.Validation($"lines[{index}].orderId", "An allocation has one target.");
            }
        }
        else if (kind == AllocationTargets.Project)
        {
            if (projectId is null || orderId is not null)
            {
                throw RequestException.Validation($"lines[{index}].projectId", "An allocation has one target.");
            }
        }
        else if (kind == AllocationTargets.Overhead)
        {
            if (orderId is not null || projectId is not null)
            {
                throw RequestException.Validation($"lines[{index}].targetKind", "An allocation has one target.");
            }
        }
        else
        {
            throw RequestException.Validation($"lines[{index}].targetKind", "Choose an order, a project, or company overhead.");
        }

        var amount = PurchaseValidation.RequirePositiveWhole(line.Amount, $"lines[{index}].amount");
        var purchaseLineId = line.PurchaseLineId is Guid purchaseLine && purchaseLine != Guid.Empty ? purchaseLine : (Guid?)null;
        return new AllocationLineDraft(index, allocationId, kind, orderId, projectId, purchaseLineId, amount);
    }
}
