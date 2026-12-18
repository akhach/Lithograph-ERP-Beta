using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Coordination;

public sealed partial class FinancialOpeningWorkflow
{
    private async Task Post(ICommandContext context, Caller actor, Snapshot snapshot, OpeningRevision revision, Guid? identity, CancellationToken ct)
    {
        var d = snapshot.Draft;
        if (d.Accounts.Length == 0) throw Invalid("Include opening accounts before confirmation.");
        if (d.Employees == null || d.Loans == null)
            throw Invalid("Review employee balances and loans. Supply empty lists if there are none.");
        var accountIds = d.Accounts.Select(_ => Guid.CreateVersion7()).ToArray();
        var lines = d.Purchases.SelectMany(p => p.Allocations).ToArray();
        var orders = d.Sales.Where(s => !s.Project).Select(s => s.OwnerId)
            .Concat(lines.Where(l => l.OrderId.HasValue).Select(l => l.OrderId!.Value)).Distinct().Order().ToArray();
        var parents = await db.WorkOrders.Where(o => orders.Contains(o.Id) && o.ProjectId != null)
            .Select(o => o.ProjectId!.Value).ToListAsync(ct);
        var projects = d.Sales.Where(s => s.Project).Select(s => s.OwnerId).Concat(parents)
            .Concat(lines.Where(l => l.ProjectId.HasValue).Select(l => l.ProjectId!.Value)).Distinct().Order();
        var plan = projects.Select(WorkAdvisoryLocks.Project)
            .Concat(orders.Select(WorkAdvisoryLocks.Order))
            .Concat(snapshot.PurchaseIds.Order().Select(PurchasingAdvisoryLocks.Purchase))
            .Concat(snapshot.PurchaseIds.Order().Select(PurchasingAdvisoryLocks.CostAllocation))
            .Concat(FinanceAdvisoryLocks.Accounts(accountIds))
            .Concat(FinanceAdvisoryLocks.Receivables(d.Sales.Select(s => s.OwnerId).Concat(snapshot.PurchaseIds)))
            .Distinct().ToArray();
        foreach (var item in plan) await context.AcquireAsync(item, ct);
        var held = new HeldContext(context, plan.ToHashSet());
        await posting.AppendAsync(context, revision, ct);
        for (var i = 0; i < d.Accounts.Length; i++) posting.AddAccount(revision, accountIds[i], d.Accounts[i]);
        foreach (var entry in d.Employees) posting.AddEmployee(revision, entry, identity);
        foreach (var loan in d.Loans) posting.AddLoan(revision, loan);
        await posting.FlushAsync(context, ct);

        foreach (var sale in d.Sales)
        {
            var key = Guid.CreateVersion7();
            var price = sale.Project
                ? await work.RecordProjectAgreedPriceAsync(held, actor, sale.OwnerId, Price(sale), key, ct)
                : await work.RecordAgreedPriceAsync(held, actor, sale.OwnerId, Price(sale), key, ct);
            if (price.CustomerCompanyId != (sale.CustomerKind == "company" ? sale.CustomerId : (Guid?)null)
                || price.CustomerContactId != (sale.CustomerKind == "contact" ? sale.CustomerId : (Guid?)null)) throw Conflict();
            await finance.EstablishOrAdjustReceivableAsync(held, actor, price, key,
                new CreditReleaseBinding(sale.Project ? CreditConfirmation.Project : CreditConfirmation.Order,
                    sale.ExpectedVersion, sale.TaxTreatment, sale.Reference, null, null, null), ct);
            var obligation = await db.Obligations.SingleAsync(o => o.OwnerId == sale.OwnerId && o.Kind == FinanceRules.CustomerReceivable, ct);
            foreach (var payment in sale.Payments) posting.AddPayment(revision, obligation, payment, null);
            await posting.FlushAsync(context, ct);
        }
        for (var i = 0; i < d.Purchases.Length; i++)
        {
            var item = d.Purchases[i];
            var purchaseId = snapshot.PurchaseIds[i];
            var key = Guid.CreateVersion7();
            var draft = PurchaseValidation.Normalize(item.Purchase);
            await purchases.CreateHeldAsync(held, actor, draft, key, purchaseId, ct);
            await finance.EstablishSupplierPayableAsync(held, actor, purchaseId, draft.SupplierTotal, key, ct);
            if (item.Allocations.Length > 0)
            {
                // These lines were just inserted by this transaction; nobody else can see them.
                foreach (var line in db.PurchaseLines.Local.Where(l => l.PurchaseId == purchaseId))
                    held.IncludeNewLine(line);
                await allocations.ReplaceAsync(held, actor, AllocationValidation.Normalize(purchaseId, 0, item.Allocations),
                    Guid.CreateVersion7(), ct);
            }
            var obligation = await db.Obligations.SingleAsync(o => o.OwnerId == purchaseId && o.Kind == FinanceRules.SupplierPayable, ct);
            foreach (var payment in item.Payments) posting.AddPayment(revision, obligation, payment, draft.SupplierId);
            await posting.FlushAsync(context, ct);
        }
        foreach (var balance in d.Balances) posting.AddBalance(revision, balance);
        await posting.FlushAsync(context, ct);
    }

    // Reused module operations may only ask for the locks in the plan above. A changed
    // parent or a new lock requirement aborts the whole confirmation, never a late lock.
    private sealed class HeldContext(ICommandContext inner, HashSet<AdvisoryLock> held) : ICommandContext
    {
        public DateTimeOffset UtcNow => inner.UtcNow;
        public void IncludeNewLine(PurchaseLine line) => held.Add(PurchasingAdvisoryLocks.PurchaseLine(line.Id));
        public Task AcquireAsync(AdvisoryLock request, CancellationToken cancellationToken) =>
            held.Contains(request) ? Task.CompletedTask : throw Conflict();
        public Task FlushAsync(string module, CancellationToken cancellationToken) => inner.FlushAsync(module, cancellationToken);
    }
}
