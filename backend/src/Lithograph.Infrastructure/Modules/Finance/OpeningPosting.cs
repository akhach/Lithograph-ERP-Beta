using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed class OpeningPosting(LithographDbContext db, IFinishedWorkLookup finished)
{
    internal static AccountDraft Account(OpeningAccount account, DateOnly date) =>
        AccountValidation.Normalize(new AccountInput(account.Name, account.Kind, "AMD",
            AccountValidation.FormatWhole(account.Amount), date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), null), date);

    internal Task FlushAsync(ICommandContext context, CancellationToken ct) => context.FlushAsync(ModuleNames.Finance, ct);

    internal Task AppendAsync(ICommandContext context, OpeningRevision revision, CancellationToken ct)
    {
        db.OpeningRevisions.Add(revision);
        return FlushAsync(context, ct);
    }

    internal void AddAccount(OpeningRevision revision, Guid accountId, OpeningAccount input)
    {
        var root = Fact(revision, "account", input.Reference, revision.StartingOn, input.Amount, accountId);
        db.Accounts.Add(AccountAdministration.NewAccount(accountId, Account(input, revision.StartingOn),
            revision.ActorUserId, root.Id, revision.RecordedAt));
    }

    internal void AddPayment(OpeningRevision revision, Obligation obligation, PriorPayment payment, Guid? supplier)
    {
        var root = Fact(revision, supplier == null ? "customerPayment" : "supplierPayment",
            payment.Reference, payment.BusinessOn, payment.Amount, Guid.CreateVersion7(), obligation.Id, supplier);
        if (supplier != null) return;
        Receipt(revision, root, obligation.CustomerCompanyId, obligation.CustomerContactId);
        Allocate(revision, root, payment.Amount);
    }

    internal void AddBalance(OpeningRevision revision, OpeningBalance item)
    {
        var supplier = item.Kind is "supplierAdvance" or "supplierDebt";
        var debt = item.Kind is "customerDebt" or "supplierDebt";
        var root = Fact(revision, item.Kind, item.Reference, item.BusinessOn, item.Amount, Guid.CreateVersion7(),
            debt ? Guid.CreateVersion7() : null, supplier ? item.PartyId : null);
        Guid? company = !supplier && item.PartyKind == "company" ? item.PartyId : null;
        Guid? contact = item.PartyKind == "contact" ? item.PartyId : null;
        if (debt)
        {
            db.Obligations.Add(new Obligation
            {
                Id = root.ObligationId!.Value, OwnerId = root.SourceId,
                Kind = supplier ? FinanceRules.SupplierPayable : FinanceRules.CustomerReceivable,
                Currency = "AMD", CustomerCompanyId = company, CustomerContactId = contact, CreatedAt = revision.RecordedAt,
            });
            Adjust(revision, root, item.Amount);
        }
        else if (supplier)
        {
            db.SupplierAdvances.Add(new SupplierAdvance
            {
                Id = root.SourceId, SupplierId = item.PartyId, Amount = root.Amount, BusinessOn = root.BusinessOn,
                ActorUserId = revision.ActorUserId, IdempotencyKey = root.Id, RecordedAt = revision.RecordedAt,
            });
            db.SupplierAdvanceEpochs.Add(new SupplierAdvanceEpoch { AdvanceId = root.SourceId });
        }
        else Receipt(revision, root, company, contact);
    }

    internal static DateOnly SalaryMonth(OpeningEmployee entry) =>
        DateOnly.TryParseExact(entry.Month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month)
            ? month : throw RequestException.Validation("month", "Enter the original salary month (YYYY-MM).");

    internal void AddEmployee(OpeningRevision revision, OpeningEmployee item, Guid? identity)
    {
        var id = Guid.CreateVersion7();
        var root = Fact(revision, item.Kind, item.Reference, item.BusinessOn, item.Amount, id);
        switch (item.Kind)
        {
            case "expenseAdvance":
                db.ExpenseAdvances.Add(new ExpenseAdvance
                {
                    Id = id, EmployeeId = item.EmployeeId, Amount = item.Amount, BusinessOn = item.BusinessOn,
                    ActorUserId = revision.ActorUserId, IdempotencyKey = root.Id, RecordedAt = revision.RecordedAt,
                });
                break;
            case "reimbursement":
                db.ApprovedReimbursements.Add(new ApprovedReimbursement
                {
                    Id = id, EmployeeId = item.EmployeeId, Amount = item.Amount,
                    ActorUserId = revision.ActorUserId, RecordedAt = revision.RecordedAt,
                });
                break;
            case "salaryAdvance":
                db.SalaryAdvances.Add(new SalaryAdvance
                {
                    Id = id, EmployeeId = item.EmployeeId, RecorderEmployeeId = identity!.Value,
                });
                break;
            case "salaryArrears":
                // Version 1 was reviewed in the opening draft. The sealed period is a
                // carried remainder, not a reconstructed set of earnings and deductions.
                db.SalaryPeriods.Add(new SalaryPeriod
                {
                    Id = id, EmployeeId = item.EmployeeId, Month = SalaryMonth(item),
                    Version = 2, OpeningArrears = true, Net = item.Amount,
                });
                db.SalaryObligations.Add(new SalaryObligation
                {
                    PeriodId = id, ReviewedVersion = 1, Amount = item.Amount, ActorUserId = revision.ActorUserId,
                    ApproverEmployeeId = identity!.Value, ApprovedAt = revision.RecordedAt, IdempotencyKey = root.Id,
                });
                break;
            default: throw new InvalidOperationException("Unknown employee balance.");
        }
    }

    internal void AddLoan(OpeningRevision revision, OpeningLoan loan) =>
        Fact(revision, "loanPrincipal", loan.Reference, loan.BusinessOn, loan.Principal, Guid.CreateVersion7(), lender: loan.Lender.Trim());

    private OpeningFact Fact(OpeningRevision revision, string kind, string reference, DateOnly date,
        decimal amount, Guid sourceId, Guid? obligationId = null, Guid? supplierId = null, Guid? previous = null, string? lender = null)
    {
        var fact = new OpeningFact
        {
            Id = lender != null && previous == null ? sourceId : Guid.CreateVersion7(),
            RevisionId = revision.Id, Kind = kind, Reference = reference.Trim(), Lender = lender,
            SourceId = sourceId, BusinessOn = date, Amount = amount, ObligationId = obligationId,
            SupplierId = supplierId, PreviousId = previous,
        };
        db.OpeningFacts.Add(fact);
        return fact;
    }

    private void Receipt(OpeningRevision revision, OpeningFact root, Guid? company, Guid? contact) =>
        db.Receipts.Add(new CustomerReceipt
        {
            Id = root.SourceId, CustomerCompanyId = company, CustomerContactId = contact, Amount = root.Amount,
            Currency = "AMD", BusinessOn = root.BusinessOn, Declaration = "Historical opening",
            ActorUserId = revision.ActorUserId, IdempotencyKey = root.Id, RecordedAt = revision.RecordedAt,
        });

    private void Allocate(OpeningRevision revision, OpeningFact fact, decimal delta) =>
        db.ReceiptAllocations.Add(new ReceiptAllocation
        {
            Id = Guid.CreateVersion7(), ReceiptId = fact.SourceId, ObligationId = fact.ObligationId!.Value,
            Delta = delta, Kind = fact.PreviousId == null ? AllocationRules.Allocate : AllocationRules.Correction,
            ActorUserId = revision.ActorUserId, IdempotencyKey = fact.Id, RecordedAt = revision.RecordedAt,
        });

    private void Adjust(OpeningRevision revision, OpeningFact fact, decimal delta) =>
        db.ObligationAdjustments.Add(new ObligationAdjustment
        {
            Id = Guid.CreateVersion7(), ObligationId = fact.ObligationId!.Value, Delta = delta,
            Reason = revision.Reason ?? "Independent opening debt", ActorUserId = revision.ActorUserId,
            AdjustedAt = revision.RecordedAt, IdempotencyKey = fact.Id,
        });

    internal async Task<decimal> AvailableAsync(OpeningFact fact, CancellationToken ct)
    {
        var id = fact.SourceId;
        if (fact.Kind == "supplierAdvance")
        {
            var applied = await db.SupplierAdvanceApplications.Where(a => a.AdvanceId == id).SumAsync(a => a.Amount, ct);
            var released = await db.SupplierAdvanceReleases.Where(a => a.AdvanceId == id).SumAsync(a => a.Amount, ct);
            return fact.Amount - applied + released - await SupplierRefundBalance.EffectiveAsync(db, id, ct);
        }
        return fact.Amount - await db.ReceiptAllocations.Where(a => a.ReceiptId == id && a.Kind != AllocationRules.RefundCommitment)
            .SumAsync(a => a.Delta, ct);
    }

    internal async Task<(decimal Total, decimal Remaining)> DueAsync(Guid obligationId, bool supplier, CancellationToken ct)
    {
        var total = await db.ObligationAdjustments.Where(a => a.ObligationId == obligationId).SumAsync(a => a.Delta, ct);
        var applied = supplier ? await SupplierPayableBalance.AppliedAsync(db, obligationId, ct)
            : await db.ReceiptAllocations.Where(a => a.ObligationId == obligationId).SumAsync(a => a.Delta, ct);
        return (total, total - applied);
    }

    internal Task<decimal> RemainingAsync(OpeningFact fact, CancellationToken ct) =>
        db.Database.SqlQuery<decimal>($"""
            SELECT finance.opening_remaining({fact.Kind}, {fact.SourceId}) AS "Value"
            """).SingleAsync(ct);

    internal async Task CorrectAsync(ICommandContext context, OpeningRevision revision, CorrectOpening request, CancellationToken ct)
    {
        var prior = await db.OpeningFacts.AsNoTracking().SingleOrDefaultAsync(f => f.Id == request.FactId
            && !db.OpeningFacts.Any(n => n.PreviousId == f.Id), ct);
        if (prior == null) throw new RequestException(ErrorCodes.ConcurrencyConflict, "Review the current opening fact.", 409);
        var id = prior.SourceId;
        var delta = request.Amount - prior.Amount;
        if (!AccountRules.IsOpeningAmount(request.Amount) || delta == 0)
            throw RequestException.Validation("amount", "Enter a changed whole AMD amount, or zero to void the amount.");
        var obligation = prior.ObligationId is Guid oid
            ? await db.Obligations.AsNoTracking().SingleAsync(o => o.Id == oid, ct) : null;
        if (prior.Kind == "customerPayment")
        {
            var plan = await finished.OwnersToLockAsync([obligation!.OwnerId], ct);
            foreach (var project in plan.ProjectIds) await context.AcquireAsync(WorkAdvisoryLocks.Project(project), ct);
            foreach (var order in plan.OrderIds) await context.AcquireAsync(WorkAdvisoryLocks.Order(order), ct);
        }
        if (prior.Kind == "account") await context.AcquireAsync(FinanceAdvisoryLocks.Account(id), ct);
        if (prior.Kind == "expenseAdvance") await context.AcquireAsync(FinanceAdvisoryLocks.ExpenseAdvance(id), ct);
        if (prior.Kind == "reimbursement") await context.AcquireAsync(FinanceAdvisoryLocks.Reimbursement(id), ct);
        if (prior.Kind == "loanPrincipal") await context.AcquireAsync(FinanceAdvisoryLocks.Loan(id), ct);
        if (prior.Kind == "supplierAdvance") await context.AcquireAsync(FinanceAdvisoryLocks.Advance(id), ct);
        if (prior.Kind is "customerPayment" or "customerAdvance") await context.AcquireAsync(FinanceAdvisoryLocks.Receipt(id), ct);
        if (obligation != null)
        {
            await context.AcquireAsync(FinanceAdvisoryLocks.Receivable(obligation.OwnerId), ct);
            obligation = await db.Obligations.AsNoTracking().SingleAsync(o => o.Id == prior.ObligationId, ct);
        }
        static RequestException Unsafe() =>
            RequestException.Validation("amount", "The correction conflicts with subsequent activity or a balance limit.");
        if (prior.Kind is "customerPayment" or "supplierPayment")
        {
            // Under the owner lock, the old tip is still included. Check only the change
            // against opening capacity, independently of the live settlement checks below.
            var remaining = await db.Database.SqlQuery<decimal?>($"""
                SELECT finance.opening_payment_remaining({obligation!.Id}) AS "Value"
                """).SingleAsync(ct);
            if (remaining == null || delta > remaining)
                throw RequestException.Validation("amount", "Historical payments exceed the original document total.");
        }
        switch (prior.Kind)
        {
            case "expenseAdvance":
            case "reimbursement":
            case "salaryAdvance":
            case "salaryArrears":
            case "loanPrincipal":
                // Both salary consumers and opening commands hold the subject employee lock.
                if (await RemainingAsync(prior, ct) + delta < 0) throw Unsafe();
                break;
            case "account":
                var history = await FinanceLedger.LoadAsync(db, [id], ct);
                if (EffectiveHistory.FirstBreach(request.Amount, FinanceLedger.Entries(history, id)) != null) throw Unsafe();
                break;
            case "customerAdvance":
            case "supplierAdvance":
                if (await AvailableAsync(prior, ct) + delta < 0) throw Unsafe();
                break;
            case "customerDebt":
            case "supplierDebt":
                if ((await DueAsync(obligation!.Id, prior.Kind == "supplierDebt", ct)).Remaining + delta < 0) throw Unsafe();
                break;
            case "supplierPayment":
                if ((await DueAsync(obligation!.Id, true, ct)).Remaining < delta) throw Unsafe();
                break;
            case "customerPayment":
                if (obligation!.CancellationTreatment != FinanceRules.CancellationNone
                    || (await DueAsync(obligation.Id, false, ct)).Remaining < delta
                    || await db.ReceiptAllocations.AnyAsync(a => a.ReceiptId == id &&
                        (a.ObligationId != obligation.Id || a.Kind != AllocationRules.Allocate && a.Kind != AllocationRules.Correction), ct)
                    || delta < 0 && (await finished.FinishedOwnersAsync([obligation.OwnerId], ct)).Count > 0) throw Unsafe();
                break;
            default: throw Unsafe();
        }
        await AppendAsync(context, revision, ct);
        var next = Fact(revision, prior.Kind, prior.Reference, prior.BusinessOn, request.Amount, id,
            prior.ObligationId, prior.SupplierId, prior.Id, prior.Lender);
        if (prior.Kind is "customerDebt" or "supplierDebt") Adjust(revision, next, delta);
        if (prior.Kind == "customerPayment") Allocate(revision, next, delta);
        await FlushAsync(context, ct);
    }
}
