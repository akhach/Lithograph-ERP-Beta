using System.Text.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Modules.Access;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Coordination;

public sealed partial class FinancialOpeningWorkflow
{
    public Task<OpeningReview> ReadAsync(Caller actor, CancellationToken ct) =>
        ReadReviewAsync(actor, false, ct);

    private Task<OpeningReview> ReadReviewAsync(Caller actor, bool confirming, CancellationToken ct) =>
        runner.ReadSnapshotAsync(async token =>
        {
            await Authorize(actor, token, confirming: confirming);
            var revisions = await db.OpeningRevisions.AsNoTracking().OrderBy(r => r.Revision).ToListAsync(token);
            var latest = revisions.LastOrDefault() ?? throw new RequestException(ErrorCodes.NotFound, "No opening draft.", 404);
            var snapshot = JsonSerializer.Deserialize<Snapshot>(latest.Draft)!;
            var d = snapshot.Draft;
            var facts = await db.OpeningFacts.AsNoTracking().OrderBy(f => f.Id).ToListAsync(token);
            var history = revisions.Select(r => new OpeningAudit(r.Id, r.Revision, r.PreviousId, r.Action, r.ActorUserId,
                r.RecordedAt, r.Reason, JsonSerializer.Deserialize<Snapshot>(r.Draft)!.Draft,
                facts.Where(f => f.RevisionId == r.Id).Select(f => Position(f, null)).ToArray())).ToArray();
            var superseded = facts.Select(f => f.PreviousId).ToHashSet();
            var positions = new List<OpeningPosition>();
            foreach (var f in facts.Where(f => !superseded.Contains(f.Id)))
            {
                decimal? remaining = f.Kind switch
                {
                    "customerDebt" or "supplierDebt" => (await posting.DueAsync(f.ObligationId!.Value, f.Kind == "supplierDebt", token)).Remaining,
                    "customerAdvance" or "supplierAdvance" or "customerPayment" => await posting.AvailableAsync(f, token),
                    "expenseAdvance" or "reimbursement" or "salaryAdvance" or "salaryArrears" or "loanPrincipal" =>
                        await posting.RemainingAsync(f, token),
                    _ => null,
                };
                positions.Add(Position(f, remaining));
            }
            var documents = new List<OpeningDocument>();
            if (latest.Action != "draft")
            {
                foreach (var sale in d.Sales) await Document(sale.Reference, sale.OwnerId, false);
                for (var i = 0; i < d.Purchases.Length; i++) await Document(d.Purchases[i].Reference, snapshot.PurchaseIds[i], true);
            }
            async Task Document(string reference, Guid owner, bool supplier)
            {
                var kind = supplier ? FinanceRules.SupplierPayable : FinanceRules.CustomerReceivable;
                var id = await db.Obligations.Where(o => o.Kind == kind && o.OwnerId == owner).Select(o => o.Id).SingleAsync(token);
                var due = await posting.DueAsync(id, supplier, token);
                documents.Add(new OpeningDocument(reference, owner, id, due.Total, due.Remaining));
            }
            var stage = latest.Action == "draft" ? "draft" :
                d.Employees != null && d.Loans != null ? "completed" : "m1-m5-confirmed";
            return new OpeningReview(latest.Revision, stage,
                d, Totals(snapshot, positions), documents.ToArray(), positions.ToArray(), history)
            {
                LocalConfirmationAllowed = environment.EnvironmentName == OfficeEnvironment.Local && stage == "draft"
                    ? await LocalFinanceAccess.BoundEmployeeAsync(db, actor.UserId, token) != null : null,
            };
        }, ct);

    private static OpeningPosition Position(OpeningFact f, decimal? remaining) =>
        new(f.Id, f.SourceId, f.ObligationId, f.Kind, f.Reference, f.Amount, remaining, f.PreviousId);

    // Starting totals are not today's balances. Subsequent settlements affect only the live remainders.
    private static OpeningTotals Totals(Snapshot snapshot, List<OpeningPosition> positions)
    {
        var d = snapshot.Draft;
        var revised = positions.ToDictionary(p => p.Reference, p => p.Amount);
        decimal Amount(string reference, decimal amount) => revised.GetValueOrDefault(reference.Trim(), amount);
        decimal Accounts(string kind) => d.Accounts.Where(a => a.Kind.Trim() == kind).Sum(a => Amount(a.Reference, a.Amount));
        decimal Balance(string kind) => d.Balances.Where(b => b.Kind == kind).Sum(b => Amount(b.Reference, b.Amount));
        decimal Employee(string kind) => (d.Employees ?? []).Where(e => e.Kind == kind).Sum(e => Amount(e.Reference, e.Amount));
        var prices = d.Sales.Sum(s => s.Price);
        var customerPaid = d.Sales.SelectMany(s => s.Payments).Sum(p => Amount(p.Reference, p.Amount));
        var purchases = d.Purchases.Select(p => PurchaseValidation.Normalize(p.Purchase)).ToArray();
        var supplierTotal = purchases.Sum(p => p.SupplierTotal);
        var supplierPaid = d.Purchases.SelectMany(p => p.Payments).Sum(p => Amount(p.Reference, p.Amount));
        var allocated = d.Purchases.Select((p, i) => AllocationValidation.Normalize(snapshot.PurchaseIds[i], 0, p.Allocations))
            .SelectMany(a => a.Lines).Sum(l => l.Amount);
        return new OpeningTotals(Accounts("cash"), Accounts("bank"), prices, customerPaid,
            prices - customerPaid + Balance("customerDebt"), Balance("customerAdvance"),
            supplierTotal, purchases.Sum(p => p.ActualCost), allocated, supplierPaid,
            supplierTotal - supplierPaid + Balance("supplierDebt"), Balance("supplierAdvance"),
            Employee("expenseAdvance"), Employee("reimbursement"), Employee("salaryAdvance"), Employee("salaryArrears"),
            (d.Loans ?? []).Sum(l => Amount(l.Reference, l.Principal)));
    }
}
