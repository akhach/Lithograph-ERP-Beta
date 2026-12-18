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

    private async Task Authorize(Caller actor, CancellationToken ct)
    {
        // Until the remaining sections exist, a real installation could never leave initialization.
        if (environment.EnvironmentName != DatabaseOptionsValidator.TestingEnvironment)
            throw new RequestException(ErrorCodes.NotFound, "Financial opening is unavailable.", 404);
        if (await directors.IsActiveDirectorAsync(actor.UserId, ct))
        {
            var grants = await db.UserRoles.Where(a => a.UserId == actor.UserId)
                .SelectMany(a => a.Role.PermissionAssignments).Select(p => p.Permission.Code).ToListAsync(ct);
            if (Required.All(code => actor.Permissions.Contains(code) && grants.Contains(code))) return;
        }
        throw new RequestException(ErrorCodes.Forbidden, "Financial opening requires an authorized active Director.", 403);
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
        await Authorize(actor, ct);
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
            await Authorize(actor, token);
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
                if (action == "confirm") await Post(context, actor, snapshot, revision, token);
                else await posting.AppendAsync(context, revision, token);
            }
            return new IdempotencyOutcome("opening_revision", revision.Id);
        }, (_, token) => ReadAsync(actor, token), ct);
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
