using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Partners;
using Lithograph.Infrastructure.Modules.Access;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed partial class ReceiptAdministration
{
    public Task<EligibleObligationListResponse> EligibleObligationsAsync(
        Caller actor,
        string? customerKind,
        Guid? customerId,
        Guid? receiptId,
        CancellationToken cancellationToken = default)
    {
        if (!ReceiptValidation.CanSeeCustomer(actor))
        {
            throw Forbidden();
        }

        return runner.ReadSnapshotAsync(
            token => ReadEligibleAsync(actor, customerKind, customerId, receiptId, token),
            cancellationToken);
    }

    public async Task<ReceiptResponse> AllocateAsync(
        Caller actor,
        AllocationCommandInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        RequireAllocate(actor);
        var draft = ReceiptValidation.NormalizeAllocation(input);
        var scope = ReceiptValidation.AllocationScope(actor.UserId, idempotencyKey, draft);
        return await runner.RunIdempotentAsync(
            scope,
            (context, token) => PostAllocationAsync(actor, draft, idempotencyKey, context, token),
            (receiptId, token) => ReadForAllocatorAsync(actor, receiptId, token),
            cancellationToken);
    }

    public async Task<ReceiptResponse> ResolveAllocationAsync(Caller actor, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        RequireAllocate(actor);
        var committed = await runner.ReadCommittedResourceAsync(actor.UserId, AllocationRules.Command, idempotencyKey, cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != ReceiptRules.Resource)
        {
            throw NotMatched();
        }

        return await ReadForAllocatorAsync(actor, resource.ResourceId, cancellationToken);
    }

    private async Task<IdempotencyOutcome> PostAllocationAsync(
        Caller actor,
        AllocationCommandDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        RequireAllocate(actor);
        await context.AcquireAsync(FinanceAdvisoryLocks.Receipt(draft.ReceiptId), cancellationToken);
        var receipt = await db.Receipts.SingleOrDefaultAsync(candidate => candidate.Id == draft.ReceiptId, cancellationToken)
            ?? throw RequestException.Validation("receiptId", ReceiptRules.NotFoundMessage);
        if (await db.ReceiptCorrections.AnyAsync(correction => correction.TargetReceiptId == receipt.Id, cancellationToken))
        {
            throw RequestException.Validation("receiptId", AllocationRules.CurrentMessage);
        }

        var obligations = await LoadObligationsAsync(draft.Lines.Select(line => line.ObligationId).ToArray(), cancellationToken);
        foreach (var ownerLock in FinanceAdvisoryLocks.Receivables(obligations.Select(obligation => obligation.OwnerId)))
        {
            await context.AcquireAsync(ownerLock, cancellationToken);
        }

        receipt = await db.Receipts.SingleOrDefaultAsync(candidate => candidate.Id == draft.ReceiptId, cancellationToken)
            ?? throw RequestException.Validation("receiptId", ReceiptRules.NotFoundMessage);
        if (await db.ReceiptCorrections.AnyAsync(correction => correction.TargetReceiptId == receipt.Id, cancellationToken))
        {
            throw RequestException.Validation("receiptId", AllocationRules.CurrentMessage);
        }

        obligations = await LoadObligationsAsync(draft.Lines.Select(line => line.ObligationId).ToArray(), cancellationToken);
        await ReloadObligationsAsync(obligations, cancellationToken);
        var obligationIds = obligations.Select(obligation => obligation.Id).ToArray();
        var receiptNets = await NetsAsync([receipt.Id], cancellationToken);
        var obligationNets = await NetsAsync(null, obligationIds, cancellationToken);
        var totals = await ObligationTotalsAsync(obligationIds, cancellationToken);
        var receiptNet = receiptNets.GetValueOrDefault(receipt.Id);
        var committed = (await CommitmentsAsync([receipt.Id], cancellationToken)).GetValueOrDefault(receipt.Id);
        if (draft.Action == AllocationRules.Allocate)
        {
            var requested = draft.Lines.Sum(line => line.Amount);
            if (receiptNet + committed + requested > receipt.Amount)
            {
                throw RequestException.Validation("lines", AllocationRules.OverReceiptMessage);
            }

            foreach (var line in draft.Lines)
            {
                var obligation = ObligationFor(obligations, line.ObligationId);
                RejectAllocationTarget(receipt, obligation);
                var remaining = totals.GetValueOrDefault(obligation.Id) - obligationNets.GetValueOrDefault(obligation.Id);
                if (line.Amount > remaining)
                {
                    throw RequestException.Validation("lines", AllocationRules.OverObligationMessage);
                }
            }

            AddRows(receipt.Id, draft.Lines, AllocationRules.Allocate, 1m, actor, idempotencyKey, context.UtcNow);
        }
        else
        {
            var here = await NetsForReceiptAsync(receipt.Id, cancellationToken);
            foreach (var line in draft.Lines)
            {
                if (!here.TryGetValue(line.ObligationId, out var net) || line.Amount > net)
                {
                    throw RequestException.Validation("lines", AllocationRules.OverObligationMessage);
                }
            }

            AddRows(receipt.Id, draft.Lines, AllocationRules.Release, -1m, actor, idempotencyKey, context.UtcNow);
        }

        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        faults.AfterAllocationFlush();
        await faults.AfterAllocationHeldAsync(cancellationToken);
        return new IdempotencyOutcome(ReceiptRules.Resource, receipt.Id);
    }

    private async Task<IReadOnlyList<Obligation>> PrepareInitialTargetsAsync(
        ICommandContext context,
        Guid receiptId,
        CustomerPair customer,
        ReceiptDraft draft,
        CancellationToken cancellationToken)
    {
        await context.AcquireAsync(FinanceAdvisoryLocks.Receipt(receiptId), cancellationToken);
        var first = await LoadObligationsAsync(draft.Allocations.Select(line => line.ObligationId).ToArray(), cancellationToken);
        foreach (var ownerLock in FinanceAdvisoryLocks.Receivables(first.Select(obligation => obligation.OwnerId)))
        {
            await context.AcquireAsync(ownerLock, cancellationToken);
        }

        var obligations = await LoadObligationsAsync(draft.Allocations.Select(line => line.ObligationId).ToArray(), cancellationToken);
        await ReloadObligationsAsync(obligations, cancellationToken);
        var ids = obligations.Select(obligation => obligation.Id).ToArray();
        var nets = await NetsAsync(null, ids, cancellationToken);
        var totals = await ObligationTotalsAsync(ids, cancellationToken);
        foreach (var line in draft.Allocations)
        {
            var obligation = ObligationFor(obligations, line.ObligationId);
            if (obligation.CustomerCompanyId != customer.CompanyId || obligation.CustomerContactId != customer.ContactId)
            {
                throw RequestException.Validation("allocations", AllocationRules.CustomerMessage);
            }

            if (obligation.Kind != FinanceRules.CustomerReceivable || obligation.Currency != AccountRules.Amd)
            {
                throw RequestException.Validation("allocations", AllocationRules.ObligationMessage);
            }

            if (obligation.CancellationTreatment == FinanceRules.CancellationPending)
            {
                throw RequestException.Validation("allocations", AllocationRules.PendingMessage);
            }

            var remaining = totals.GetValueOrDefault(obligation.Id) - nets.GetValueOrDefault(obligation.Id);
            if (line.Amount > remaining)
            {
                throw RequestException.Validation("allocations", AllocationRules.OverObligationMessage);
            }
        }

        return obligations;
    }

    private async Task<HashSet<Guid>> LockCorrectionWorkAsync(
        ICommandContext context,
        Guid receiptId,
        IReadOnlyList<AllocationDraft>? kept,
        CancellationToken cancellationToken)
    {
        var obligationIds = await db.ReceiptAllocations.AsNoTracking()
            .Where(row => row.ReceiptId == receiptId)
            .Select(row => row.ObligationId)
            .Distinct()
            .ToListAsync(cancellationToken);
        if (kept is not null)
        {
            foreach (var line in kept)
            {
                if (!obligationIds.Contains(line.ObligationId))
                {
                    obligationIds.Add(line.ObligationId);
                }
            }
        }

        if (obligationIds.Count == 0)
        {
            return [];
        }

        var owners = await db.Obligations.AsNoTracking()
            .Where(item => obligationIds.Contains(item.Id))
            .Select(item => item.OwnerId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var plan = await finishedWork.OwnersToLockAsync(owners, cancellationToken);
        foreach (var projectId in plan.ProjectIds)
        {
            await context.AcquireAsync(WorkAdvisoryLocks.Project(projectId), cancellationToken);
        }

        foreach (var orderId in plan.OrderIds)
        {
            await context.AcquireAsync(WorkAdvisoryLocks.Order(orderId), cancellationToken);
        }

        return owners.ToHashSet();
    }

    private async Task<AllocationRestatement> RestateAllocationsAsync(
        ICommandContext context,
        CustomerReceipt target,
        ReceiptCorrectionDraft draft,
        CustomerPair? replacementCustomer,
        HashSet<Guid> lockedOwners,
        CancellationToken cancellationToken)
    {
        var nets = NonZero(await NetsForReceiptAsync(target.Id, cancellationToken));
        var named = draft.KeptAllocations?.Select(line => line.ObligationId) ?? [];
        var obligationIds = nets.Keys.Concat(named).Distinct().ToArray();
        if (obligationIds.Length == 0)
        {
            return AllocationRestatement.None;
        }

        var obligations = await LoadObligationsAsync(obligationIds, cancellationToken);
        foreach (var ownerLock in FinanceAdvisoryLocks.Receivables(obligations.Select(obligation => obligation.OwnerId)))
        {
            await context.AcquireAsync(ownerLock, cancellationToken);
        }

        await ReloadObligationsAsync(obligations, cancellationToken);
        if (obligations.Any(obligation => !lockedOwners.Contains(obligation.OwnerId)))
        {
            throw new RequestException(
                ErrorCodes.ConflictRetry,
                "The request conflicted with another change. Try again.",
                StatusCodes.Status409Conflict);
        }

        if (await db.ReceiptCorrections.AnyAsync(correction => correction.TargetReceiptId == target.Id, cancellationToken))
        {
            throw RequestException.Validation("targetReceiptId", CorrectionRules.StaleTargetMessage);
        }

        nets = NonZero(await NetsForReceiptAsync(target.Id, cancellationToken));
        var sameCustomer = replacementCustomer is not null
            && replacementCustomer.CompanyId == target.CustomerCompanyId
            && replacementCustomer.ContactId == target.CustomerContactId;
        var kept = ResolveKept(draft, nets, sameCustomer);
        var rows = new List<AllocationDraft>();
        var releases = new List<AllocationDraft>();
        foreach (var net in nets)
        {
            var keep = kept.GetValueOrDefault(net.Key);
            if (keep > net.Value)
            {
                throw RequestException.Validation("keptAllocations", AllocationRules.OverObligationMessage);
            }

            releases.Add(new AllocationDraft(net.Key, net.Value));
            if (keep > 0 && draft.Action == CorrectionRules.Replace)
            {
                var obligation = ObligationFor(obligations, net.Key);
                if (obligation.CancellationTreatment == FinanceRules.CancellationPending)
                {
                    throw RequestException.Validation("keptAllocations", AllocationRules.PendingMessage);
                }

                rows.Add(new AllocationDraft(net.Key, keep));
            }
        }

        var outstanding = await WouldLeaveFinishedOutstandingAsync(nets, kept, obligations, cancellationToken);
        if (outstanding && !draft.OutstandingConfirmed)
        {
            throw RequestException.Validation("outstandingConfirmed", AllocationRules.OutstandingMessage);
        }

        return new AllocationRestatement(outstanding, releases, rows);
    }

    private async Task<EligibleObligationListResponse> ReadEligibleAsync(
        Caller actor,
        string? customerKind,
        Guid? customerId,
        Guid? receiptId,
        CancellationToken cancellationToken)
    {
        CustomerReceipt? receipt = null;
        if (receiptId is Guid id && id != Guid.Empty)
        {
            receipt = await db.Receipts.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
                ?? throw RequestException.Validation("receiptId", ReceiptRules.NotFoundMessage);
            customerKind = receipt.CustomerCompanyId is not null ? CustomerParty.Company : CustomerParty.Contact;
            customerId = receipt.CustomerCompanyId ?? receipt.CustomerContactId;
        }

        var kind = customerKind?.Trim() ?? string.Empty;
        if (customerId is not Guid partyId || partyId == Guid.Empty || kind is not (CustomerParty.Company or CustomerParty.Contact))
        {
            throw RequestException.Validation("customerId", ReceiptRules.CustomerMessage);
        }

        var query = db.Obligations.AsNoTracking().Where(obligation =>
            obligation.Kind == FinanceRules.CustomerReceivable && obligation.Currency == AccountRules.Amd);
        query = kind == CustomerParty.Company
            ? query.Where(obligation => obligation.CustomerCompanyId == partyId && obligation.CustomerContactId == null)
            : query.Where(obligation => obligation.CustomerContactId == partyId && obligation.CustomerCompanyId == null);
        var obligations = await query.OrderBy(obligation => obligation.CreatedAt).ThenBy(obligation => obligation.Id).ToListAsync(cancellationToken);
        var documents = await ReadDocumentsAsync(actor, obligations, cancellationToken);
        var ids = obligations.Select(obligation => obligation.Id).ToArray();
        var totals = await ObligationTotalsAsync(ids, cancellationToken);
        var nets = await NetsAsync(null, ids, cancellationToken);
        var here = receipt is null
            ? new Dictionary<Guid, decimal>()
            : await NetsForReceiptAsync(receipt.Id, cancellationToken);
        var current = receipt is null || !await db.ReceiptCorrections.AsNoTracking().AnyAsync(
            correction => correction.TargetReceiptId == receipt.Id,
            cancellationToken);
        var items = new List<EligibleObligationItem>();
        foreach (var obligation in obligations)
        {
            var total = totals.GetValueOrDefault(obligation.Id);
            var allocated = nets.GetValueOrDefault(obligation.Id);
            var remaining = total - allocated;
            var allocatedHere = here.GetValueOrDefault(obligation.Id);
            if (remaining <= 0 && allocatedHere <= 0)
            {
                continue;
            }

            var open = obligation.CancellationTreatment != FinanceRules.CancellationPending;
            items.Add(new EligibleObligationItem(
                obligation.Id,
                documents.GetValueOrDefault(obligation.OwnerId),
                AccountValidation.FormatWhole(total),
                AccountValidation.FormatWhole(allocated),
                AccountValidation.FormatWhole(remaining),
                AccountValidation.FormatWhole(allocatedHere),
                obligation.CancellationTreatment,
                current && open && remaining > 0));
        }

        return new EligibleObligationListResponse(items);
    }

    private async Task<Dictionary<Guid, ObligationDocument>> ReadDocumentsAsync(
        Caller actor, List<Obligation> obligations, CancellationToken ct)
    {
        var owners = obligations.Select(o => o.OwnerId).ToArray();
        var documents = new Dictionary<Guid, ObligationDocument>();
        if (actor.Permissions.Contains(PermissionCatalog.ViewWorkCode))
        {
            var work = db.WorkOrders.Where(o => owners.Contains(o.Id) && o.ProjectId == null)
                .Select(o => new { o.Id, Kind = "order", o.ReferenceNumber, o.Title })
                .Concat(db.Projects.Where(p => owners.Contains(p.Id))
                    .Select(p => new { p.Id, Kind = "project", p.ReferenceNumber, p.Title }));
            foreach (var row in await work.ToListAsync(ct))
                documents.Add(row.Id, new(row.Kind, row.ReferenceNumber, row.Title));
        }

        // Only the debt's own reference belongs to customer money, never the opening snapshot.
        if (LocalFinanceAccess.SupportsOpening(environment.EnvironmentName))
        {
            var debts = await db.OpeningFacts
                .Where(f => f.Kind == "customerDebt" && f.PreviousId == null && owners.Contains(f.SourceId))
                .Select(f => new { f.SourceId, f.Reference }).ToListAsync(ct);
            foreach (var debt in debts)
                documents.Add(debt.SourceId, new("customerDebt", debt.Reference, null));
        }
        return documents;
    }

    private async Task<Dictionary<Guid, AllocationFacts>> LoadAllocationFactsAsync(
        IReadOnlyCollection<Guid> receiptIds,
        bool history,
        CancellationToken cancellationToken)
    {
        var result = receiptIds.ToDictionary(id => id, _ => new AllocationFacts(0, 0, 0, null));
        if (receiptIds.Count == 0)
        {
            return result;
        }

        var rows = await db.ReceiptAllocations.AsNoTracking()
            .Where(row => receiptIds.Contains(row.ReceiptId))
            .OrderBy(row => row.PostingSequence)
            .ToListAsync(cancellationToken);
        foreach (var group in rows.GroupBy(row => row.ReceiptId))
        {
            IReadOnlyList<ReceiptAllocationItem>? items = null;
            if (history)
            {
                items = group
                    .Select(row => new ReceiptAllocationItem(row.ObligationId, AccountValidation.FormatWhole(row.Delta), row.Kind))
                    .ToArray();
            }

            var commitment = -group.Where(row => row.Kind == AllocationRules.RefundCommitment).Sum(row => row.Delta);
            result[group.Key] = new AllocationFacts(group.Sum(row => row.Delta), group.Max(row => row.PostingSequence), commitment, items);
        }

        return result;
    }

    private static Dictionary<Guid, decimal> ResolveKept(
        ReceiptCorrectionDraft draft,
        IReadOnlyDictionary<Guid, decimal> nets,
        bool sameCustomer)
    {
        if (!sameCustomer)
        {
            if (draft.KeptAllocations is { Count: > 0 })
            {
                throw RequestException.Validation("keptAllocations", AllocationRules.CustomerChangeMessage);
            }

            return nets.ToDictionary(net => net.Key, _ => 0m);
        }

        if (draft.KeptAllocations is null)
        {
            var covered = nets.Values.Sum();
            if (draft.Amount < covered)
            {
                throw RequestException.Validation("keptAllocations", AllocationRules.NameAllocationsMessage);
            }

            return nets.ToDictionary(net => net.Key, net => net.Value);
        }

        var kept = draft.KeptAllocations.ToDictionary(line => line.ObligationId, line => line.Amount);
        if (kept.Keys.Any(id => !nets.ContainsKey(id)))
        {
            throw RequestException.Validation("keptAllocations", AllocationRules.ObligationMessage);
        }

        if (kept.Values.Sum() > draft.Amount)
        {
            throw RequestException.Validation("keptAllocations", AllocationRules.OverReceiptMessage);
        }

        return kept;
    }

    private async Task<bool> WouldLeaveFinishedOutstandingAsync(
        IReadOnlyDictionary<Guid, decimal> nets,
        IReadOnlyDictionary<Guid, decimal> kept,
        IReadOnlyList<Obligation> obligations,
        CancellationToken cancellationToken)
    {
        var finished = await finishedWork.FinishedOwnersAsync(obligations.Select(obligation => obligation.OwnerId).ToArray(), cancellationToken);
        if (finished.Count == 0)
        {
            return false;
        }

        var ids = obligations.Select(obligation => obligation.Id).ToArray();
        var totals = await ObligationTotalsAsync(ids, cancellationToken);
        var allocated = await NetsAsync(null, ids, cancellationToken);
        foreach (var obligation in obligations)
        {
            if (!finished.Contains(obligation.OwnerId) || !nets.TryGetValue(obligation.Id, out var net))
            {
                continue;
            }

            var before = totals.GetValueOrDefault(obligation.Id) - allocated.GetValueOrDefault(obligation.Id);
            var after = before + (net - kept.GetValueOrDefault(obligation.Id));
            if (after > before && after > 0)
            {
                return true;
            }
        }

        return false;
    }

    private async Task<List<Obligation>> LoadObligationsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var distinct = ids.Distinct().ToArray();
        var obligations = await db.Obligations.Where(obligation => distinct.Contains(obligation.Id)).ToListAsync(cancellationToken);
        if (obligations.Count != distinct.Length)
        {
            throw RequestException.Validation("allocations", AllocationRules.ObligationMessage);
        }

        return obligations;
    }

    private async Task ReloadObligationsAsync(IReadOnlyList<Obligation> obligations, CancellationToken cancellationToken)
    {
        foreach (var obligation in obligations)
        {
            await db.Entry(obligation).ReloadAsync(cancellationToken);
        }
    }

    private static Obligation ObligationFor(IReadOnlyList<Obligation> obligations, Guid id) =>
        obligations.SingleOrDefault(obligation => obligation.Id == id)
        ?? throw RequestException.Validation("allocations", AllocationRules.ObligationMessage);

    private static void RejectAllocationTarget(CustomerReceipt receipt, Obligation obligation)
    {
        if (obligation.Kind != FinanceRules.CustomerReceivable
            || obligation.Currency != AccountRules.Amd
            || obligation.CustomerCompanyId != receipt.CustomerCompanyId
            || obligation.CustomerContactId != receipt.CustomerContactId)
        {
            throw RequestException.Validation("lines", obligation.Kind == FinanceRules.CustomerReceivable
                ? AllocationRules.CustomerMessage
                : AllocationRules.ObligationMessage);
        }

        if (obligation.CancellationTreatment == FinanceRules.CancellationPending)
        {
            throw RequestException.Validation("lines", AllocationRules.PendingMessage);
        }
    }

    private static Dictionary<Guid, decimal> NonZero(Dictionary<Guid, decimal> nets) =>
        nets.Where(pair => pair.Value != 0m).ToDictionary(pair => pair.Key, pair => pair.Value);

    private async Task<Dictionary<Guid, decimal>> NetsForReceiptAsync(Guid receiptId, CancellationToken cancellationToken)
    {
        var rows = await db.ReceiptAllocations
            .Where(row => row.ReceiptId == receiptId)
            .Select(row => new { row.ObligationId, row.Delta })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(row => row.ObligationId).ToDictionary(group => group.Key, group => group.Sum(row => row.Delta));
    }

    private async Task<Dictionary<Guid, decimal>> NetsAsync(Guid[]? receiptIds, Guid[]? obligationIds, CancellationToken cancellationToken)
    {
        var query = db.ReceiptAllocations.AsQueryable();
        if (receiptIds is not null)
        {
            query = query.Where(row => receiptIds.Contains(row.ReceiptId));
        }

        if (obligationIds is not null)
        {
            query = query.Where(row => obligationIds.Contains(row.ObligationId));
        }

        var rows = await query.Select(row => new { row.ReceiptId, row.ObligationId, row.Delta }).ToListAsync(cancellationToken);
        return receiptIds is not null && obligationIds is null
            ? rows.GroupBy(row => row.ReceiptId).ToDictionary(group => group.Key, group => group.Sum(row => row.Delta))
            : rows.GroupBy(row => row.ObligationId).ToDictionary(group => group.Key, group => group.Sum(row => row.Delta));
    }

    private async Task<Dictionary<Guid, decimal>> NetsAsync(Guid[] receiptIds, CancellationToken cancellationToken) =>
        await NetsAsync(receiptIds, null, cancellationToken);

    private async Task<Dictionary<Guid, decimal>> CommitmentsAsync(Guid[] receiptIds, CancellationToken cancellationToken)
    {
        if (receiptIds.Length == 0)
        {
            return [];
        }

        var rows = await db.ReceiptAllocations.AsNoTracking()
            .Where(row => receiptIds.Contains(row.ReceiptId) && row.Kind == AllocationRules.RefundCommitment)
            .Select(row => new { row.ReceiptId, row.Delta })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(row => row.ReceiptId).ToDictionary(group => group.Key, group => -group.Sum(row => row.Delta));
    }

    private async Task<Dictionary<Guid, decimal>> ObligationTotalsAsync(IReadOnlyCollection<Guid> obligationIds, CancellationToken cancellationToken)
    {
        if (obligationIds.Count == 0)
        {
            return [];
        }

        var rows = await db.ObligationAdjustments
            .Where(adjustment => obligationIds.Contains(adjustment.ObligationId))
            .Select(adjustment => new { adjustment.ObligationId, adjustment.Delta })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(row => row.ObligationId).ToDictionary(group => group.Key, group => group.Sum(row => row.Delta));
    }

    private void AddRows(
        Guid receiptId,
        IReadOnlyList<AllocationDraft> lines,
        string kind,
        decimal sign,
        Caller actor,
        Guid idempotencyKey,
        DateTimeOffset recordedAt)
    {
        foreach (var line in lines.OrderBy(candidate => candidate.ObligationId))
        {
            db.ReceiptAllocations.Add(new ReceiptAllocation
            {
                Id = Guid.CreateVersion7(),
                ReceiptId = receiptId,
                ObligationId = line.ObligationId,
                Kind = kind,
                Delta = sign * line.Amount,
                ActorUserId = actor.UserId,
                IdempotencyKey = idempotencyKey,
                RecordedAt = recordedAt,
            });
        }
    }

    private async Task<ReceiptResponse> ReadForAllocatorAsync(Caller actor, Guid receiptId, CancellationToken cancellationToken)
    {
        RequireAllocate(actor);
        return await runner.ReadSnapshotAsync(token => ReadOneAsync(actor, receiptId, token), cancellationToken);
    }

    private async Task<bool> RecordedWithAllocationAsync(Guid receiptId, Guid idempotencyKey, CancellationToken cancellationToken) =>
        await db.ReceiptAllocations.AsNoTracking().AnyAsync(
            row => row.ReceiptId == receiptId && row.IdempotencyKey == idempotencyKey,
            cancellationToken);

    private sealed record AllocationFacts(decimal Allocated, long Version, decimal Commitment, IReadOnlyList<ReceiptAllocationItem>? History);

    private sealed record AllocationRestatement(
        bool FinishedWorkLeftOutstanding,
        IReadOnlyList<AllocationDraft> Releases,
        IReadOnlyList<AllocationDraft> Kept)
    {
        public static AllocationRestatement None { get; } = new(false, [], []);
    }
}
