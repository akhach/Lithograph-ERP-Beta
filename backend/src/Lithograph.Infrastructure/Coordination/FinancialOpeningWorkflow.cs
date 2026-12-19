using System.Text.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Infrastructure.Modules.Access;
using Lithograph.Infrastructure.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Lithograph.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace Lithograph.Infrastructure.Coordination;

public sealed partial class FinancialOpeningWorkflow(
    LithographDbContext db, ICommandRunner runner, IDirectorMembership directors, LockHelper locks,
    IWorkAdministration work, IPurchaseRecords purchases, ICostAllocations allocations,
    IFinanceAdministration finance, OpeningPosting posting, IHostEnvironment environment) : IFinancialOpening
{
    private static readonly string[] Required =
    [
        PermissionCatalog.ViewAccountsCode, PermissionCatalog.ManageAccountsCode, PermissionCatalog.ViewWorkCode,
        PermissionCatalog.AgreePrice.Code, PermissionCatalog.ViewSellingPrice.Code, PermissionCatalog.ViewCustomerMoneyCode,
        PermissionCatalog.RecordCustomerReceiptsCode, PermissionCatalog.AllocateCustomerReceiptsCode,
        PermissionCatalog.RecordPurchasesCode, PermissionCatalog.ViewActualCostCode, PermissionCatalog.AllocatePurchaseCostsCode,
        PermissionCatalog.RecordSupplierPaymentsCode, PermissionCatalog.RecordSupplierAdvancesCode,
        PermissionCatalog.ApplySupplierAdvancesCode,
    ];

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "Financial opening requires an authorized active Director.", 403);

    // The response includes every draft, including lines removed from a later revision.
    // Authorize the entire history, not just the replacement or the current tip.
    private async Task<Guid?> Authorize(Caller actor, CancellationToken ct, OpeningDraft? proposed = null,
        ICommandContext? context = null, bool confirming = false)
    {
        if (!LocalFinanceAccess.SupportsOpening(environment.EnvironmentName))
            throw new RequestException(ErrorCodes.NotFound, "Financial opening is unavailable.", 404);
        if (!await directors.IsActiveDirectorAsync(actor.UserId, ct)) throw Forbidden();
        var drafts = (await db.OpeningRevisions.Where(r => r.Action == "draft").Select(r => r.Draft).ToListAsync(ct))
            .Select(json => JsonSerializer.Deserialize<Snapshot>(json)!.Draft).ToList();
        if (proposed != null) drafts.Add(proposed);
        var employees = drafts.SelectMany(d => d.Employees ?? []).OfType<OpeningEmployee>().ToArray();
        var required = Required.ToHashSet();
        if (drafts.Any(d => d.Loans?.Length > 0)) required.UnionWith([LoanAccess.View, LoanAccess.Record]);
        foreach (var kind in employees.Select(e => e.Kind).Distinct())
        {
            required.UnionWith(kind switch
            {
                "expenseAdvance" => [PermissionCatalog.ViewEmployeeMoneyCode, PermissionCatalog.RecordExpenseAdvancesCode],
                "reimbursement" => [PermissionCatalog.ViewEmployeeMoneyCode, PermissionCatalog.ConfirmPersonalContributionsCode],
                "salaryAdvance" => [SalaryAccess.View, SalaryAccess.RecordAdvance],
                "salaryArrears" => [SalaryAccess.View, SalaryAccess.Prepare, SalaryAccess.Approve],
                _ => Array.Empty<string>(),
            });
        }
        var subjects = employees.Where(e => e.Kind is "salaryAdvance" or "salaryArrears" or "reimbursement")
            .Select(e => e.EmployeeId).Distinct().ToArray();
        // Sealing is irreversible even if no lines require M8–M10. Include the bound
        // employee in the ordered lock plan and recheck the binding after waiting.
        var requireBinding = confirming && environment.EnvironmentName == OfficeEnvironment.Local;
        Task<Guid?> Identity() => requireBinding
            ? LocalFinanceAccess.BoundEmployeeAsync(db, actor.UserId, ct)
            : db.Employees.AsNoTracking().Where(e => e.IsActive && e.UserId == actor.UserId)
                .Select(e => (Guid?)e.Id).SingleOrDefaultAsync(ct);
        Guid? identity = null;
        if (requireBinding || subjects.Length > 0)
        {
            identity = await Identity() ?? throw Forbidden();
            if (subjects.Contains(identity.Value)) throw Forbidden();
        }
        if (context != null)
        {
            var ids = employees.Select(e => e.EmployeeId).Where(id => id != Guid.Empty);
            if (identity.HasValue) ids = ids.Append(identity.Value);
            foreach (var item in ids.Select(PeopleAdvisoryLocks.Employee).Distinct().OrderBy(l => l.Key2))
                await context.AcquireAsync(item, ct);
            if (identity.HasValue && await Identity() != identity) throw Forbidden();
        }
        var grants = await LocalFinanceAccess.CurrentAsync(db, environment.EnvironmentName, actor.UserId, ct);
        if (!required.IsSubsetOf(actor.Permissions) || !required.IsSubsetOf(grants)) throw Forbidden();
        return identity;
    }

    public Task<OpeningReview> SaveAsync(Caller actor, SaveOpening request, CancellationToken ct) =>
        Write(actor, "draft", request.IdempotencyKey, request.ExpectedRevision, request, ct);

    public Task<OpeningReview> ConfirmAsync(Caller actor, ConfirmOpening request, CancellationToken ct) =>
        Write(actor, "confirm", request.IdempotencyKey, request.ExpectedRevision, request, ct);

    public Task<OpeningReview> CorrectAsync(Caller actor, CorrectOpening request, CancellationToken ct) =>
        Write(actor, "correct", request.IdempotencyKey, request.ExpectedRevision, request, ct);

    // Purchase identities are generated once with the reviewed draft, not supplied by the caller.
    private sealed record Snapshot(OpeningDraft Draft, Guid[] PurchaseIds);

    private async Task<OpeningReview> Write(Caller actor, string action, Guid key, int expected, object request, CancellationToken ct)
    {
        var proposed = (request as SaveOpening)?.Draft;
        var confirming = action == "confirm";
        await Authorize(actor, ct, proposed, confirming: confirming);
        if (key == Guid.Empty) throw Invalid("Supply an idempotency key.");
        if (request is ConfirmOpening { Confirm: false } or CorrectOpening { Confirm: false })
            throw Invalid("Explicit confirmation is required.");
        var correction = request as CorrectOpening;
        var reason = correction?.Reason?.Trim();
        if (correction != null && !Meaningful(reason, 500)) throw Invalid("Explain the correction.");
        var scope = new IdempotencyScope(actor.UserId, $"finance.opening.{action}", key,
            RequestFingerprint.Of(new Dictionary<string, string?> { ["request"] = JsonSerializer.Serialize(request) }),
            IdempotencyRecord.Financial);
        return await runner.RunIdempotentAsync(scope, async (context, token) =>
        {
            await context.AcquireAsync(AccessAdvisoryLocks.Director, token);
            var identity = await Authorize(actor, token, proposed, context, confirming);
            var previous = await db.OpeningRevisions.AsNoTracking().OrderByDescending(r => r.Revision).FirstOrDefaultAsync(token);
            if ((previous?.Revision ?? 0) != expected || (previous == null && action != "draft")
                || (previous != null && (previous.Action != "draft") != (correction != null)))
                throw Conflict();
            if (previous == null)
            {
                await locks.AdmitFinanceAsync(true, token);
                if (await db.Accounts.AnyAsync(token) || await db.Obligations.AnyAsync(token)
                    || await db.Purchases.AnyAsync(token) || await db.SalaryPeriods.AnyAsync(token))
                    throw new RequestException(ErrorCodes.ConcurrencyConflict, "Opening must precede financial activity.", 409);
            }
            Snapshot snapshot;
            if (request is SaveOpening save)
            {
                if (save.Draft?.Purchases == null) throw Invalid("Supply an opening draft.");
                snapshot = new(save.Draft, save.Draft.Purchases.Select(_ => Guid.CreateVersion7()).ToArray());
            }
            else snapshot = JsonSerializer.Deserialize<Snapshot>(previous!.Draft)!;

            var revision = new OpeningRevision
            {
                Id = Guid.CreateVersion7(), Revision = expected + 1, PreviousId = previous?.Id, Action = action,
                StartingOn = snapshot.Draft.StartingOn, Draft = JsonSerializer.Serialize(snapshot),
                ActorUserId = actor.UserId, IdempotencyKey = key, RecordedAt = context.UtcNow, Reason = reason,
            };
            if (correction != null)
                await posting.CorrectAsync(context, revision, correction, token);
            else
            {
                await Validate(snapshot, context.UtcNow, token);
                if (action == "confirm") await Post(context, actor, snapshot, revision, identity, token);
                else await posting.AppendAsync(context, revision, token);
            }
            return new IdempotencyOutcome("opening_revision", revision.Id);
        }, (_, token) => ReadReviewAsync(actor, confirming, token), ct);
    }

    internal static RequestException Invalid(string message) => RequestException.Validation("opening", message);
    internal static RequestException Conflict() =>
        new(ErrorCodes.ConcurrencyConflict, "The opening or its settlement changed. Review it again.", 409);

    private static bool Meaningful(string? text, int limit) =>
        text != null && text.Trim().Length >= 3 && text.Length <= limit && !text.Any(char.IsControl)
        && text.Count(char.IsLetterOrDigit) >= 2;

    private async Task Validate(Snapshot snapshot, DateTimeOffset now, CancellationToken ct)
    {
        var d = snapshot.Draft;
        var today = AccountValidation.Today(now, await db.CompanyProfiles.Select(p => p.TimeZone).SingleOrDefaultAsync(ct));
        if (d.StartingOn == default || d.StartingOn > today || d.Accounts == null || d.Sales == null || d.Balances == null)
            throw Invalid("Supply the starting date (no later than today) and all sections.");
        var references = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Reference(string text, DateOnly? date = null)
        {
            if (!Meaningful(text, 150) || !references.Add(text.Trim().Normalize()))
                throw Invalid("Use a distinct, meaningful historical reference for every document, account and payment.");
            if (date is DateOnly day && (day == default || day >= d.StartingOn))
                throw Invalid("Historical dates must precede the starting date.");
        }
        void Payments(PriorPayment[] payments, decimal limit)
        {
            if (payments == null) throw Invalid("Supply historical payments or an empty list.");
            foreach (var payment in payments)
            {
                if (payment == null || !Positive(payment.Amount)) throw Invalid("Enter a positive whole AMD payment.");
                Reference(payment.Reference, payment.BusinessOn);
            }
            if (payments.Sum(p => p.Amount) > limit) throw Invalid("Payments exceed the total. Enter unapplied advances separately.");
        }
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var account in d.Accounts)
        {
            if (account == null || !AccountRules.IsOpeningAmount(account.Amount)) throw Invalid(AccountRules.OpeningAmountMessage);
            Reference(account.Reference);
            if (!names.Add(OpeningPosting.Account(account, d.StartingOn).Name)) throw Invalid("Duplicate account name.");
        }
        var owners = new HashSet<Guid>();
        foreach (var sale in d.Sales)
        {
            if (sale == null || sale.OwnerId == Guid.Empty || !owners.Add(sale.OwnerId)) throw Invalid("Choose distinct work owners.");
            Reference(sale.Reference, sale.BusinessOn);
            Price(sale);
            Payments(sale.Payments, sale.Price);
            await Party(sale.CustomerKind, sale.CustomerId, false, ct);
            var matches = sale.Project
                ? await db.Projects.AnyAsync(p => p.Id == sale.OwnerId && p.Version == sale.ExpectedVersion && p.CancelledAt == null
                    && (p.CustomerCompanyId ?? p.CustomerContactId) == sale.CustomerId, ct)
                : await db.WorkOrders.AnyAsync(o => o.Id == sale.OwnerId && o.Version == sale.ExpectedVersion && o.ProjectId == null
                    && o.CancelledAt == null && (o.CustomerCompanyId ?? o.CustomerContactId) == sale.CustomerId, ct);
            if (!matches) throw Conflict();
        }
        for (var i = 0; i < d.Purchases.Length; i++)
        {
            var p = d.Purchases[i];
            if (p?.Purchase?.Lines == null || p.Purchase.Lines.Any(l => l == null) || p.Purchase.Payment != null
                || p.Allocations == null || p.Allocations.Any(l => l == null || l.AllocationId != null || l.PurchaseLineId != null))
                throw Invalid("Provide purchase lines and new purchase-level allocations, without Paid now.");
            var purchase = PurchaseValidation.Normalize(p.Purchase);
            Reference(p.Reference, purchase.PurchasedOn);
            await Party("company", purchase.SupplierId, true, ct);
            Payments(p.Payments, purchase.SupplierTotal);
            var allocation = AllocationValidation.Normalize(snapshot.PurchaseIds[i], 0, p.Allocations);
            if (allocation.Lines.Sum(l => l.Amount) > purchase.ActualCost) throw Invalid("Allocations exceed actual cost.");
        }
        foreach (var b in d.Balances)
        {
            if (b == null || b.Kind is not ("customerDebt" or "supplierDebt" or "customerAdvance" or "supplierAdvance")
                || !Positive(b.Amount)) throw Invalid("Choose a debt or advance and a positive whole AMD amount.");
            Reference(b.Reference, b.BusinessOn);
            await Party(b.PartyKind, b.PartyId, b.Kind is "supplierDebt" or "supplierAdvance", ct);
        }
        var months = new HashSet<(Guid, DateOnly)>();
        foreach (var entry in d.Employees ?? [])
        {
            if (entry == null || !Positive(entry.Amount) || entry.EmployeeId == Guid.Empty ||
                entry.Kind is not ("expenseAdvance" or "reimbursement" or "salaryAdvance" or "salaryArrears"))
                throw Invalid("Supply an employee, balance category and positive whole AMD amount.");
            Reference(entry.Reference, entry.BusinessOn);
            if (entry.Kind == "salaryArrears")
            {
                var month = OpeningPosting.SalaryMonth(entry);
                if (month > entry.BusinessOn || !months.Add((entry.EmployeeId, month)))
                    throw Invalid("Use one unpaid salary amount per employee and original month, no later than its evidence date.");
            }
            else if (entry.Month != null) throw Invalid("Only salary arrears take a salary month.");
        }
        var people = (d.Employees ?? []).Select(e => e.EmployeeId).Distinct().ToArray();
        if (people.Length != 0 && await db.Employees.CountAsync(e => people.Contains(e.Id) && e.IsActive, ct) != people.Length)
            throw Invalid("Select active employees.");
        foreach (var loan in d.Loans ?? [])
        {
            if (loan == null || !Positive(loan.Principal) || !Meaningful(loan.Lender, 200))
                throw Invalid("Supply the lender and positive whole AMD principal.");
            Reference(loan.Reference, loan.BusinessOn);
        }
    }

    private static bool Positive(decimal value) => value > 0 && AccountRules.IsOpeningAmount(value);

    private async Task Party(string kind, Guid id, bool supplier, CancellationToken ct)
    {
        var valid = kind switch
        {
            "company" => await db.PartnerCompanies.AnyAsync(c => c.Id == id && (supplier ? c.IsSupplier && c.IsActive : c.IsClient), ct),
            "contact" when !supplier => await db.Contacts.AnyAsync(c => c.Id == id && c.IsClient, ct),
            _ => false,
        };
        if (!valid) throw Invalid("Select the relevant customer or active supplier.");
    }

    private static AgreedPriceCommand Price(OpeningSale sale) =>
        AgreedPriceValidation.Normalize(0, sale.ExpectedVersion, sale.Price, "AMD", sale.TaxTreatment, sale.Reference);
}
