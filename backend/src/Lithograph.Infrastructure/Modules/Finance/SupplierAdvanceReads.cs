using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Domain.Modules.Finance;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed partial class SupplierAdvanceAdministration
{
    private sealed record PayableTarget
    {
        public Guid Id { get; init; }
        public Guid SupplierId { get; init; }
        public DateOnly PurchasedOn { get; init; }
        public decimal? ActualCost { get; init; }
    }

    private IQueryable<PayableTarget> PayableTargets() =>
        db.Purchases.AsNoTracking().Select(p => new { p.Id, p.SupplierId, p.PurchasedOn, ActualCost = (decimal?)p.ActualCost })
            .Concat(db.OpeningFacts.Where(f => f.Kind == "supplierDebt" && f.PreviousId == null)
                .Select(f => new { Id = f.SourceId, SupplierId = f.SupplierId!.Value, PurchasedOn = f.BusinessOn, ActualCost = (decimal?)null }))
            .Select(p => new PayableTarget { Id = p.Id, SupplierId = p.SupplierId, PurchasedOn = p.PurchasedOn, ActualCost = p.ActualCost });

    public async Task<SupplierAdvanceSupplierPage> ListSuppliersAsync(
        Caller actor,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        Require(actor, SupplierAdvanceValidation.CanRecord, SupplierAdvanceRules.PermissionMessage);
        var list = PurchasingValidation.CleanPage(search, page, pageSize);
        var filtered = db.PartnerCompanies.AsNoTracking().Where(company => company.IsSupplier && company.IsActive);
        if (list.Pattern is not null)
        {
            var pattern = list.Pattern;
            filtered = filtered.Where(company => EF.Functions.ILike(company.Name, pattern, "\\"));
        }

        var total = await filtered.CountAsync(cancellationToken);
        var rows = await filtered
            .OrderBy(company => company.Name)
            .ThenBy(company => company.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .Select(company => new SupplierAdvanceSupplierOption(company.Id, company.Name))
            .ToListAsync(cancellationToken);
        return new SupplierAdvanceSupplierPage(rows, list.Page, list.PageSize, total);
    }

    public async Task<SupplierAdvanceSelectionPage> ListAsync(
        Caller actor,
        Guid? supplierId,
        Guid? purchaseId,
        bool availableOnly,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var reader = await RequireReaderAsync(actor, cancellationToken);
        var list = PurchasingValidation.CleanPage(search, page, pageSize);
        return await runner.ReadSnapshotAsync(
            token => ListSnapshotAsync(reader, supplierId, purchaseId, availableOnly, list.Pattern, list.Page, list.PageSize, token),
            cancellationToken);
    }

    public async Task<SupplierAdvanceDetail> ReadAsync(
        Caller actor,
        Guid advanceId,
        int applicationPage,
        int applicationPageSize,
        CancellationToken cancellationToken = default)
    {
        var reader = await RequireReaderAsync(actor, cancellationToken);
        if (advanceId == Guid.Empty)
        {
            throw NotFound(SupplierAdvanceRules.NotFoundMessage);
        }

        var list = PurchasingValidation.CleanPage(null, applicationPage, applicationPageSize);
        return await runner.ReadSnapshotAsync(
            token => ReadSnapshotAsync(reader, advanceId, list.Page, list.PageSize, token),
            cancellationToken);
    }

    private async Task<SupplierAdvanceSelectionPage> ListSnapshotAsync(
        Caller reader,
        Guid? supplierId,
        Guid? purchaseId,
        bool availableOnly,
        string? pattern,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var showAccount = AccountValidation.CanView(reader);
        var scopedSupplier = supplierId;
        string? purchaseApplied = null;
        string? purchaseRemaining = null;
        string? purchaseActualCost = null;
        if (purchaseId is Guid requestedPurchase)
        {
            var purchase = await PayableTargets()
                .SingleOrDefaultAsync(row => row.Id == requestedPurchase, cancellationToken)
                ?? throw RequestException.Validation("purchaseId", "Choose a posted purchase.");
            if (scopedSupplier is Guid requestedSupplier && requestedSupplier != purchase.SupplierId)
            {
                throw RequestException.Validation("supplierId", SupplierAdvanceApplicationRules.UnrelatedMessage);
            }

            scopedSupplier = purchase.SupplierId;
            var obligationId = await db.Obligations.AsNoTracking()
                .Where(row => row.Kind == FinanceRules.SupplierPayable && row.OwnerId == purchase.Id)
                .Select(row => (Guid?)row.Id)
                .SingleOrDefaultAsync(cancellationToken);
            var payable = 0m;
            var applied = 0m;
            if (obligationId is Guid id)
            {
                payable = await db.ObligationAdjustments.AsNoTracking()
                    .Where(row => row.ObligationId == id)
                    .SumAsync(row => (decimal?)row.Delta, cancellationToken) ?? 0m;
                applied = await SupplierPayableBalance.AppliedAsync(db, id, cancellationToken);
            }

            purchaseApplied = AccountValidation.FormatWhole(applied);
            purchaseRemaining = AccountValidation.FormatWhole(payable - applied);
            purchaseActualCost = purchase.ActualCost is decimal cost ? AccountValidation.FormatWhole(cost) : null;
        }

        if (availableOnly && scopedSupplier is null)
        {
            throw RequestException.Validation("supplierId", SupplierAdvanceRules.SupplierMessage);
        }

        var query =
            from advance in db.SupplierAdvances.AsNoTracking()
            join company in db.PartnerCompanies.AsNoTracking() on advance.SupplierId equals company.Id
            select new
            {
                advance.Id,
                advance.SupplierId,
                SupplierName = company.Name,
                SupplierActive = company.IsActive && company.IsSupplier,
                advance.AccountId,
                advance.Amount,
                advance.BusinessOn,
            };
        if (scopedSupplier is Guid supplier)
        {
            query = query.Where(row => row.SupplierId == supplier);
        }

        if (pattern is not null)
        {
            query = query.Where(row => EF.Functions.ILike(row.SupplierName, pattern, "\\"));
        }

        var ordered = query
            .OrderBy(row => row.SupplierName)
            .ThenByDescending(row => row.BusinessOn)
            .ThenBy(row => row.Id);
        List<AdvanceRow> chosen;
        Dictionary<Guid, AdvanceMath> figures;
        int total;
        if (availableOnly)
        {
            var candidates = (await ordered.ToListAsync(cancellationToken))
                .Select(row => new AdvanceRow(row.Id, row.SupplierId, row.SupplierName, row.SupplierActive, row.AccountId, row.Amount, row.BusinessOn))
                .ToList();
            figures = await MathAsync(candidates, cancellationToken);
            var open = candidates.Where(row => figures[row.Id].Available > 0m).ToList();
            total = open.Count;
            chosen = open.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        }
        else
        {
            total = await ordered.CountAsync(cancellationToken);
            chosen = (await ordered.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken))
                .Select(row => new AdvanceRow(row.Id, row.SupplierId, row.SupplierName, row.SupplierActive, row.AccountId, row.Amount, row.BusinessOn))
                .ToList();
            figures = await MathAsync(chosen, cancellationToken);
        }

        var names = showAccount
            ? await AccountNamesAsync(chosen.Select(row => figures[row.Id].AccountId).OfType<Guid>(), cancellationToken)
            : new Dictionary<Guid, string>();
        var items = chosen.Select(row =>
        {
            var math = figures[row.Id];
            return new SupplierAdvanceListItem(
                row.Id,
                row.SupplierId,
                row.SupplierName,
                row.SupplierActive,
                AccountValidation.FormatWhole(math.Effective),
                math.BusinessOn.ToString("yyyy-MM-dd"),
                AccountValidation.FormatWhole(math.Available),
                AccountValidation.FormatWhole(math.Applied),
                showAccount ? math.AccountId : null,
                showAccount && math.AccountId is Guid accountId ? names[accountId] : null);
        }).ToArray();
        return new SupplierAdvanceSelectionPage(
            items,
            page,
            pageSize,
            total,
            purchaseApplied,
            purchaseRemaining,
            purchaseActualCost);
    }

    private async Task<SupplierAdvanceDetail> ReadSnapshotAsync(
        Caller reader,
        Guid advanceId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var advance = await db.SupplierAdvances.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == advanceId, cancellationToken);
        if (advance is null)
        {
            throw NotFound(SupplierAdvanceRules.NotFoundMessage);
        }

        var company = await db.PartnerCompanies.AsNoTracking()
            .SingleAsync(row => row.Id == advance.SupplierId, cancellationToken);
        var source = new AdvanceRow(
            advance.Id,
            advance.SupplierId,
            company.Name,
            company.IsActive && company.IsSupplier,
            advance.AccountId,
            advance.Amount,
            advance.BusinessOn);
        var figures = await MathAsync([source], cancellationToken);
        var math = figures[advance.Id];
        var showAccount = AccountValidation.CanView(reader);
        var names = showAccount
            ? await AccountNamesAsync(math.AccountId is Guid id ? [id] : [], cancellationToken)
            : new Dictionary<Guid, string>();
        var applications = db.SupplierAdvanceApplications.AsNoTracking()
            .Where(application => application.AdvanceId == advance.Id);
        var applicationTotal = await applications.CountAsync(cancellationToken);
        var applicationRows = await (
                from application in applications
                join purchase in PayableTargets() on application.PurchaseId equals purchase.Id
                orderby application.RecordedAt, application.Id
                select new
                {
                    application.Id,
                    application.PurchaseId,
                    purchase.PurchasedOn,
                    application.Amount,
                })
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        var applicationIds = applicationRows.Select(row => row.Id).ToArray();
        var releaseRows = applicationIds.Length == 0
            ? []
            : await db.SupplierAdvanceReleases.AsNoTracking()
                .Where(release => applicationIds.Contains(release.ApplicationId))
                .Select(release => new { release.ApplicationId, release.Amount })
                .ToListAsync(cancellationToken);
        var releasedByApplication = releaseRows
            .GroupBy(release => release.ApplicationId)
            .ToDictionary(group => group.Key, group => group.Sum(release => release.Amount));
        var applicationLines = applicationRows.Select(row =>
        {
            var released = releasedByApplication.GetValueOrDefault(row.Id);
            return new SupplierAdvanceApplicationLine(
                row.Id,
                row.PurchaseId,
                row.PurchasedOn.ToString("yyyy-MM-dd"),
                AccountValidation.FormatWhole(row.Amount),
                AccountValidation.FormatWhole(released),
                AccountValidation.FormatWhole(row.Amount - released));
        }).ToArray();
        var corrections = await CorrectionChains.SupplierAdvancesTouchingAsync(db, [advance.Id], [], cancellationToken);
        var ledger = corrections.Select(MapCorrection).ToArray();
        var chain = SupplierPaymentEffect.Chain(advance.Id, ledger);
        var historyAccounts = showAccount
            ? chain.Where(correction => correction.ReplacementAccountId is not null).Select(correction => correction.ReplacementAccountId!.Value)
            : [];
        var historyNames = showAccount
            ? await AccountNamesAsync(historyAccounts.Concat(names.Keys), cancellationToken)
            : names;
        var history = chain.Select(correction => new SupplierAdvanceHistoryLine(
            correction.Id,
            correction.Action,
            correction.Reason,
            showAccount ? correction.ReplacementAccountId : null,
            showAccount && correction.ReplacementAccountId is Guid accountId ? historyNames[accountId] : null,
            correction.ReplacementAmount is decimal amount ? AccountValidation.FormatWhole(amount) : null,
            correction.ReplacementBusinessOn?.ToString("yyyy-MM-dd"),
            correction.Id == math.TipCorrectionId)).ToArray();
        return new SupplierAdvanceDetail(
            advance.Id,
            advance.SupplierId,
            company.Name,
            company.IsActive && company.IsSupplier,
            AccountValidation.FormatWhole(math.Effective),
            math.BusinessOn.ToString("yyyy-MM-dd"),
            AccountValidation.FormatWhole(math.Available),
            AccountValidation.FormatWhole(math.Applied),
            math.Voided,
            math.Voided || math.AccountId is null ? null : math.TipCorrectionId is null ? advance.Id : null,
            math.Voided ? null : math.TipCorrectionId,
            showAccount ? math.AccountId : null,
            showAccount && math.AccountId is Guid funding ? historyNames[funding] : null,
            applicationLines,
            page,
            pageSize,
            applicationTotal,
            history,
            await RefundLinesAsync(advance.Id, showAccount, cancellationToken));
    }

    private async Task<Caller> RequireReaderAsync(Caller actor, CancellationToken cancellationToken)
    {
        if (SupplierAdvanceValidation.CanApply(actor)
            || SupplierAdvanceValidation.CanRecord(actor)
            || SupplierRefundValidation.CanRecord(actor))
        {
            return actor;
        }

        if (SupplierAdvanceValidation.CanCorrect(actor) && await directors.IsActiveDirectorAsync(actor.UserId, cancellationToken))
        {
            return actor;
        }

        throw Forbidden(SupplierAdvanceApplicationRules.PermissionMessage);
    }

    private async Task<Dictionary<Guid, AdvanceMath>> MathAsync(
        IReadOnlyList<AdvanceRow> advances,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, AdvanceMath>();
        if (advances.Count == 0)
        {
            return result;
        }

        var ids = advances.Select(advance => advance.Id).ToArray();
        var corrections = await CorrectionChains.SupplierAdvancesTouchingAsync(db, ids, [], cancellationToken);
        var ledger = corrections.Select(MapCorrection).ToArray();
        var applicationRows = await db.SupplierAdvanceApplications.AsNoTracking()
            .Where(application => ids.Contains(application.AdvanceId))
            .Select(application => new { application.AdvanceId, application.Amount })
            .ToListAsync(cancellationToken);
        var releaseRows = await db.SupplierAdvanceReleases.AsNoTracking()
            .Where(release => ids.Contains(release.AdvanceId))
            .Select(release => new { release.AdvanceId, release.Amount })
            .ToListAsync(cancellationToken);
        var appliedByAdvance = applicationRows
            .GroupBy(row => row.AdvanceId)
            .ToDictionary(group => group.Key, group => group.Sum(row => row.Amount));
        var releasedByAdvance = releaseRows
            .GroupBy(row => row.AdvanceId)
            .ToDictionary(group => group.Key, group => group.Sum(row => row.Amount));
        var refundedByAdvance = await SupplierRefundBalance.EffectiveByAdvanceAsync(db, ids, cancellationToken);
        foreach (var advance in advances)
        {
            var applied = appliedByAdvance.GetValueOrDefault(advance.Id) - releasedByAdvance.GetValueOrDefault(advance.Id);
            if (advance.AccountId is null)
            {
                result[advance.Id] = new AdvanceMath(advance.Amount, applied,
                    advance.Amount - applied - refundedByAdvance.GetValueOrDefault(advance.Id), false, null, advance.BusinessOn, null);
                continue;
            }
            var tip = SupplierPaymentEffect.Resolve(
                new LedgerPayment(advance.Id, advance.AccountId.Value, advance.Amount, advance.BusinessOn),
                ledger);
            var effective = tip.Voided ? 0m : tip.Amount;
            result[advance.Id] = new AdvanceMath(
                effective,
                applied,
                effective - applied - refundedByAdvance.GetValueOrDefault(advance.Id),
                tip.Voided,
                tip.AccountId,
                tip.BusinessOn,
                tip.CorrectionId);
        }

        return result;
    }

    private async Task<IReadOnlyList<SupplierRefundLine>> RefundLinesAsync(
        Guid advanceId,
        bool showAccount,
        CancellationToken cancellationToken)
    {
        var refunds = await db.SupplierRefunds.AsNoTracking()
            .Where(refund => refund.AdvanceId == advanceId)
            .OrderBy(refund => refund.BusinessOn)
            .ThenBy(refund => refund.Id)
            .ToListAsync(cancellationToken);
        if (refunds.Count == 0)
        {
            return [];
        }

        var corrections = await CorrectionChains.SupplierRefundsTouchingAsync(
            db,
            refunds.Select(refund => refund.Id).ToArray(),
            [],
            cancellationToken);
        var ledger = corrections.Select(SupplierRefundBalance.Map).ToArray();
        var names = showAccount
            ? await AccountNamesAsync(
                refunds.Select(refund => refund.AccountId).Concat(
                    corrections.Where(correction => correction.ReplacementAccountId is not null)
                        .Select(correction => correction.ReplacementAccountId!.Value)),
                cancellationToken)
            : new Dictionary<Guid, string>();
        return refunds.Select(refund =>
        {
            var tip = SupplierPaymentEffect.Resolve(
                new LedgerPayment(refund.Id, refund.AccountId, refund.Amount, refund.BusinessOn),
                ledger);
            var accountId = tip.Voided ? refund.AccountId : tip.AccountId;
            return new SupplierRefundLine(
                refund.Id,
                AccountValidation.FormatWhole(refund.Amount),
                AccountValidation.FormatWhole(tip.Voided ? 0m : tip.Amount),
                (tip.Voided ? refund.BusinessOn : tip.BusinessOn).ToString("yyyy-MM-dd"),
                tip.Voided,
                tip.Voided || tip.CorrectionId is not null ? null : refund.Id,
                tip.Voided ? null : tip.CorrectionId,
                showAccount ? accountId : null,
                showAccount ? names[accountId] : null);
        }).ToArray();
    }

    private async Task<Dictionary<Guid, string>> AccountNamesAsync(
        IEnumerable<Guid> accountIds,
        CancellationToken cancellationToken)
    {
        var ids = accountIds.Distinct().ToArray();
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, string>();
        }

        return await db.Accounts.AsNoTracking()
            .Where(account => ids.Contains(account.Id))
            .ToDictionaryAsync(account => account.Id, account => account.Name, cancellationToken);
    }

    private sealed record AdvanceRow(
        Guid Id,
        Guid SupplierId,
        string SupplierName,
        bool SupplierActive,
        Guid? AccountId,
        decimal Amount,
        DateOnly BusinessOn);

    private sealed record AdvanceMath(
        decimal Effective,
        decimal Applied,
        decimal Available,
        bool Voided,
        Guid? AccountId,
        DateOnly BusinessOn,
        Guid? TipCorrectionId);
}
