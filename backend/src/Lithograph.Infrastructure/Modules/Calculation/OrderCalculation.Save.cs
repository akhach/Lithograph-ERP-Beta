using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Application.Modules.Calculation.Engine;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Calculation;
using Lithograph.Domain.Modules.Work;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Lithograph.Infrastructure.Modules.Calculation;

public sealed partial class OrderCalculation
{
    public async Task<SavedCalculationResponse> SaveAsync(
        Caller actor,
        Guid orderId,
        SaveCalculationCommand command,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        RequireCalculator(actor);
        RequireWork(actor);
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        var scope = CalculationSaveValidation.Scope(actor.UserId, orderId, idempotencyKey, command);
        return await runner.RunIdempotentAsync(
            scope,
            (context, token) => InsertResultAsync(actor, orderId, command, idempotencyKey, context, token),
            (resultId, token) => ReadSavedAsync(actor, orderId, resultId, token),
            cancellationToken);
    }

    public async Task<CalculationHistoryPage> ListResultsAsync(
        Caller actor,
        Guid orderId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var orderTypeId = await RequireOrderTypeAsync(actor, orderId, cancellationToken);
        var paging = PurchasingValidation.CleanPage(null, page, pageSize);
        var rows = db.CalculationResults.AsNoTracking().Where(result => result.OrderId == orderId);
        var total = await rows.CountAsync(cancellationToken);
        var latest = total == 0
            ? 0
            : await rows.MaxAsync(result => result.Sequence, cancellationToken);
        var items = await rows
            .OrderByDescending(result => result.Sequence)
            .ThenByDescending(result => result.Id)
            .Skip((paging.Page - 1) * paging.PageSize)
            .Take(paging.PageSize)
            .ToListAsync(cancellationToken);
        return new CalculationHistoryPage(
            items.Select(result => Summary(result, orderTypeId, latest)).ToArray(),
            paging.Page,
            paging.PageSize,
            total,
            latest);
    }

    public async Task<SavedCalculationResponse> ReadResultAsync(
        Caller actor,
        Guid orderId,
        int sequence,
        CancellationToken cancellationToken = default)
    {
        await RequireOrderTypeAsync(actor, orderId, cancellationToken);
        var result = await db.CalculationResults.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrderId == orderId && item.Sequence == sequence, cancellationToken)
            ?? throw NotFound("calculation");
        return await ProjectStoredAsync(actor, result, cancellationToken);
    }

    private async Task<IdempotencyOutcome> InsertResultAsync(
        Caller actor,
        Guid orderId,
        SaveCalculationCommand command,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        var located = await db.WorkOrders.AsNoTracking()
            .Where(item => item.Id == orderId)
            .Select(item => new { item.ProjectId })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw NotFound("order");
        if (located.ProjectId is Guid projectId)
        {
            await context.AcquireAsync(WorkAdvisoryLocks.Project(projectId), cancellationToken);
        }

        await context.AcquireAsync(WorkAdvisoryLocks.Order(orderId), cancellationToken);
        var order = await db.WorkOrders.AsNoTracking().SingleOrDefaultAsync(item => item.Id == orderId, cancellationToken)
            ?? throw NotFound("order");
        if (order.Version != command.ExpectedOrderVersion)
        {
            throw Stale();
        }

        var request = new RuntimeEvaluationWrite(command.TemplateVersionId, command.Inputs, command.Selections);
        var built = await BuildEvaluationAsync(actor, orderId, null, request, cancellationToken);
        var current = await db.WorkOrders.AsNoTracking()
            .Where(item => item.Id == orderId)
            .Select(item => new { item.Version, item.OrderTypeId })
            .SingleAsync(cancellationToken);
        if (current.Version != command.ExpectedOrderVersion || built.Context.OrderTypeId != current.OrderTypeId)
        {
            throw Stale();
        }

        var latest = await db.CalculationResults
            .Where(result => result.OrderId == orderId)
            .Select(result => (int?)result.Sequence)
            .MaxAsync(cancellationToken) ?? 0;
        if (latest != command.ExpectedSequence)
        {
            throw Stale();
        }

        var typeName = await db.OrderTypes.AsNoTracking()
            .Where(type => type.Id == current.OrderTypeId)
            .Select(type => type.Name)
            .SingleAsync(cancellationToken);
        var resultId = Guid.CreateVersion7();
        var released = await ReleasedIdsAsync(built.Context.Version.Id, built.Elements, cancellationToken);
        db.CalculationResults.Add(new CalculationResult
        {
            Id = resultId,
            OrderId = orderId,
            Sequence = latest + 1,
            OrderTypeId = current.OrderTypeId,
            OrderTypeName = typeName,
            TemplateVersionId = built.Context.Version.Id,
            EngineMajor = built.Context.Version.EngineMajor,
            EngineMinor = built.Context.Version.EngineMinor,
            ActorUserId = actor.UserId,
            CalculatedAt = context.UtcNow,
            IdempotencyKey = idempotencyKey,
        });
        AddInputs(resultId, built);
        AddRates(resultId, actor, context, built.Rates.Values);
        AddOutputs(resultId, built, released);
        try
        {
            await context.FlushAsync(ModuleNames.Calculation, cancellationToken);
            faults.AfterResultFlush();
            await faults.AfterResultHeldAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUnique(exception, "calculation_results_order_sequence_uq"))
        {
            throw Stale();
        }
        catch (DbUpdateException exception) when (IsUnique(exception, "calculation_results_actor_key_uq"))
        {
            throw new RequestException(
                ErrorCodes.IdempotencyKeyReused,
                "This idempotency key was already used for a different request.",
                StatusCodes.Status422UnprocessableEntity);
        }

        return new IdempotencyOutcome(CalculationResultRules.ResourceType, resultId);
    }

    private async Task ApplyAuthorizedRatesAsync(
        Guid orderId,
        Guid orderTypeId,
        List<TemplateElement> elements,
        Dictionary<string, ResolvedRate> resolved,
        CancellationToken cancellationToken)
    {
        var latest = await db.CalculationResults.AsNoTracking()
            .Where(result => result.OrderId == orderId && result.OrderTypeId == orderTypeId)
            .OrderByDescending(result => result.Sequence)
            .ThenByDescending(result => result.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (latest is null)
        {
            return;
        }

        var stored = await db.CalculationResultRates.AsNoTracking()
            .Where(rate => rate.ResultId == latest.Id)
            .ToListAsync(cancellationToken);
        foreach (var row in stored)
        {
            var element = elements.SingleOrDefault(item => item.FieldId == row.FieldId);
            var versionId = row.QuotationVersionId ?? row.InternalRateVersionId ?? row.PurchasePriceVersionId;
            if (element is null
                || element.Role != CalculationRules.RateValue
                || !string.Equals(element.RateSourceKind, row.SourceKind, StringComparison.Ordinal)
                || versionId is not Guid selected)
            {
                continue;
            }

            var selection = new RuntimeRateSelectionWrite(
                row.FieldId,
                row.SourceKind,
                selected,
                row.QuantityUnitConfirmed,
                row.CostBasisConfirmed);
            var visible = new HashSet<string>(StringComparer.Ordinal) { element.FieldId };
            ResolvedRate rate;
            try
            {
                rate = await LoadSelectedRateAsync(row.SourceKind, selection, element, visible, cancellationToken);
            }
            catch (RequestException)
            {
                continue;
            }

            resolved[element.FieldId] = rate with
            {
                AuthorizedByUserId = row.AuthorizedByUserId,
                AuthorizedAt = row.AuthorizedAt,
                ReusedFromResultId = latest.Id,
            };
        }
    }

    private void AddInputs(Guid resultId, BuiltEvaluation built)
    {
        foreach (var element in built.Elements.Where(item => item.Role is CalculationRules.Input or CalculationRules.RateValue))
        {
            if (!built.Provenance.TryGetValue(element.FieldId, out var provenance)
                || provenance is not (CalculationResultRules.Entered or CalculationResultRules.Default or CalculationResultRules.Rate)
                || !built.Inputs.TryGetValue(element.FieldId, out var input))
            {
                continue;
            }

            Guid? rateVersionId = null;
            if (provenance == CalculationResultRules.Rate && built.Rates.TryGetValue(element.FieldId, out var rate))
            {
                rateVersionId = rate.VersionId;
            }

            db.CalculationResultInputs.Add(new CalculationResultInput
            {
                Id = Guid.CreateVersion7(),
                ResultId = resultId,
                FieldId = element.FieldId,
                SortOrder = element.SortOrder,
                ValueKind = element.Kind ?? (input.Boolean is not null ? CalculationRules.Boolean : CalculationRules.Number),
                ValueText = InputText(input),
                Provenance = provenance,
                RateVersionId = rateVersionId,
            });
        }
    }

    private void AddRates(Guid resultId, Caller actor, ICommandContext context, IEnumerable<ResolvedRate> rates)
    {
        foreach (var rate in rates)
        {
            db.CalculationResultRates.Add(new CalculationResultRate
            {
                Id = Guid.CreateVersion7(),
                ResultId = resultId,
                FieldId = rate.FieldId,
                SourceKind = rate.SourceKind,
                QuotationVersionId = rate.SourceKind == CalculationRules.SupplierQuotation ? rate.VersionId : null,
                InternalRateVersionId = rate.SourceKind == CalculationRules.InternalRate ? rate.VersionId : null,
                PurchasePriceVersionId = rate.SourceKind == CalculationRules.PurchasePrice ? rate.VersionId : null,
                VersionSequence = rate.Sequence,
                Amount = rate.Amount,
                Currency = rate.Currency,
                PriceBasis = rate.PriceBasis,
                QuotedBatchQuantity = rate.QuotedBatchQuantity,
                QuantityFrom = rate.QuantityFrom,
                QuantityTo = rate.QuantityTo,
                TaxTreatment = rate.TaxTreatment,
                ValidFrom = rate.ValidFrom,
                ValidTo = rate.ValidTo,
                QuantityUnitConfirmed = rate.QuantityUnitConfirmed,
                CostBasisConfirmed = rate.CostBasisConfirmed,
                SupplierId = rate.SupplierId,
                SupplierName = rate.SupplierName,
                SupplierActive = rate.SupplierActive,
                ItemId = rate.ItemId,
                ItemName = rate.ItemName,
                RateName = rate.RateName,
                AuthorizedByUserId = rate.AuthorizedByUserId ?? actor.UserId,
                AuthorizedAt = rate.AuthorizedAt ?? context.UtcNow,
                ReusedFromResultId = rate.ReusedFromResultId,
            });
        }
    }

    private void AddOutputs(Guid resultId, BuiltEvaluation built, HashSet<string> released)
    {
        foreach (var element in built.Elements.Where(item => CalculationRules.IsValueRole(item.Role)))
        {
            if (!built.Evaluation.States.TryGetValue(element.FieldId, out var state))
            {
                continue;
            }

            built.Provenance.TryGetValue(element.FieldId, out var provenance);
            var output = new CalculationResultOutput
            {
                Id = Guid.CreateVersion7(),
                ResultId = resultId,
                FieldId = element.FieldId,
                Role = element.Role,
                SortOrder = element.SortOrder,
                Provenance = provenance,
                Released = element.Role == CalculationRules.Calculated && released.Contains(element.FieldId),
            };
            switch (state)
            {
                case FieldState.Value value:
                    output.State = CalculationResultRules.ValueState;
                    output.ValueText = ShownValue(value.Content);
                    break;
                case FieldState.Missing missing:
                    output.State = CalculationResultRules.MissingState;
                    output.MissingFieldIds = missing.FieldIds.Count == 0
                        ? null
                        : string.Join('\u001e', missing.FieldIds);
                    break;
                case FieldState.Error error:
                    output.State = CalculationResultRules.ErrorState;
                    output.Code = error.Code;
                    output.Message = error.Message;
                    output.OriginFieldId = error.OriginFieldId;
                    break;
            }

            db.CalculationResultOutputs.Add(output);
        }
    }

    private async Task<SavedCalculationResponse> ReadSavedAsync(
        Caller actor,
        Guid orderId,
        Guid resultId,
        CancellationToken cancellationToken)
    {
        RequireCalculator(actor);
        RequireWork(actor);
        var result = await db.CalculationResults.AsNoTracking().SingleOrDefaultAsync(item => item.Id == resultId, cancellationToken)
            ?? throw NotFound("calculation");
        if (result.OrderId != orderId)
        {
            throw NotFound("calculation");
        }

        return await ProjectStoredAsync(actor, result, cancellationToken);
    }

    private async Task<SavedCalculationResponse> ProjectStoredAsync(
        Caller actor,
        CalculationResult result,
        CancellationToken cancellationToken)
    {
        var orderTypeId = await db.WorkOrders.AsNoTracking()
            .Where(order => order.Id == result.OrderId)
            .Select(order => order.OrderTypeId)
            .SingleAsync(cancellationToken);
        var latest = await db.CalculationResults.AsNoTracking()
            .Where(item => item.OrderId == result.OrderId)
            .MaxAsync(item => item.Sequence, cancellationToken);
        var elements = await db.TemplateElements.AsNoTracking()
            .Where(element => element.VersionId == result.TemplateVersionId)
            .ToListAsync(cancellationToken);
        var outputs = await db.CalculationResultOutputs.AsNoTracking()
            .Where(output => output.ResultId == result.Id)
            .ToListAsync(cancellationToken);
        var rates = await db.CalculationResultRates.AsNoTracking()
            .Where(rate => rate.ResultId == result.Id)
            .ToListAsync(cancellationToken);
        var visible = await VisibleIdsAsync(actor, result.TemplateVersionId, elements, cancellationToken);
        var currentType = result.Sequence == latest && result.OrderTypeId == orderTypeId;
        var director = currentType && await directors.IsActiveDirectorAsync(actor.UserId, cancellationToken);
        var releasedIds = director
            ? await ReleasedIdsAsync(result.TemplateVersionId, elements, cancellationToken)
            : new HashSet<string>(StringComparer.Ordinal);
        var knownRates = elements
            .Where(element => element.Role == CalculationRules.RateValue)
            .Select(element => element.FieldId)
            .ToHashSet(StringComparer.Ordinal);
        var canSeePrices = actor.Permissions.Contains(PermissionCatalog.ViewSupplierPricesCode);
        var fields = new List<RuntimeStateResponse>();
        foreach (var element in elements.Where(item => CalculationRules.IsValueRole(item.Role) && visible.Contains(item.FieldId))
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.FieldId, StringComparer.Ordinal))
        {
            var output = outputs.SingleOrDefault(item => item.FieldId == element.FieldId);
            if (output is null)
            {
                continue;
            }

            var storedRate = rates.SingleOrDefault(item => item.FieldId == element.FieldId);
            var rate = canSeePrices && storedRate is not null ? SnapshotRate(storedRate) : null;
            var projected = ProjectField(element, RestoreState(element, output), visible, knownRates, output.Provenance, rate);
            if (projected.State is "unavailable" or "awaiting_price")
            {
                fields.Add(projected);
                continue;
            }

            fields.Add(projected with
            {
                Released = output.Released,
                AgreedPriceEligible = director && PriceCandidate(element, output, releasedIds),
            });
        }

        return new SavedCalculationResponse(
            result.OrderId,
            result.Id,
            result.Sequence,
            result.Sequence == latest,
            result.OrderTypeId,
            result.OrderTypeName,
            result.OrderTypeId != orderTypeId,
            result.TemplateVersionId,
            result.EngineMajor,
            result.EngineMinor,
            StoredEngine(result.EngineMajor, result.EngineMinor),
            result.CalculatedAt,
            fields.ToArray());
    }

    public async Task<ReleasedSellingPrice> ReadReleasedSellingPriceAsync(
        Caller actor,
        Guid orderId,
        Guid resultId,
        string outputFieldId,
        CancellationToken cancellationToken = default)
    {
        if (!actor.Permissions.Contains(PermissionCatalog.ViewSellingPrice.Code))
        {
            throw Forbidden();
        }

        var result = await db.CalculationResults.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == resultId, cancellationToken)
            ?? throw NotFound("calculation");
        if (result.OrderId != orderId)
        {
            throw RequestException.Validation("calculationResultId", CalculationAcceptance.WrongOrder);
        }

        var orderTypeId = await db.WorkOrders.AsNoTracking()
            .Where(order => order.Id == orderId)
            .Select(order => order.OrderTypeId)
            .SingleAsync(cancellationToken);
        var latest = await db.CalculationResults.AsNoTracking()
            .Where(item => item.OrderId == orderId)
            .MaxAsync(item => item.Sequence, cancellationToken);
        if (result.Sequence != latest || result.OrderTypeId != orderTypeId)
        {
            throw RequestException.Validation("calculationResultId", CalculationAcceptance.EarlierResultNotDecided);
        }

        var element = await db.TemplateElements.AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.VersionId == result.TemplateVersionId && item.FieldId == outputFieldId,
                cancellationToken);
        var output = await db.CalculationResultOutputs.AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.ResultId == result.Id && item.FieldId == outputFieldId,
                cancellationToken);
        if (element is null || output is null)
        {
            throw RequestException.Validation("outputFieldId", CalculationAcceptance.MissingOutput);
        }

        if (element.Role != CalculationRules.Calculated || element.SensitivityClass != CalculationRules.SellingPrice)
        {
            throw RequestException.Validation("outputFieldId", CalculationAcceptance.NotSellingPrice);
        }

        var elements = await db.TemplateElements.AsNoTracking()
            .Where(item => item.VersionId == result.TemplateVersionId)
            .ToListAsync(cancellationToken);
        var released = await ReleasedIdsAsync(result.TemplateVersionId, elements, cancellationToken);
        if (!released.Contains(element.FieldId))
        {
            throw RequestException.Validation("outputFieldId", CalculationAcceptance.NotReleased);
        }

        if (output.State == CalculationResultRules.MissingState)
        {
            throw RequestException.Validation("outputFieldId", CalculationAcceptance.NoValue);
        }

        if (output.State == CalculationResultRules.ErrorState)
        {
            throw RequestException.Validation("outputFieldId", CalculationAcceptance.NotCalculated);
        }

        if (output.State != CalculationResultRules.ValueState || output.ValueText is null || !TryExactStoredDecimal(output.ValueText, out var amount))
        {
            throw RequestException.Validation("amount", CalculationAcceptance.NotWholeAmount);
        }

        if (!string.Equals(element.Unit, AgreedPriceRules.Amd, StringComparison.Ordinal))
        {
            throw RequestException.Validation("currency", CalculationAcceptance.NotAmd);
        }

        if (!AgreedPriceRules.IsWholeAmount(amount))
        {
            throw RequestException.Validation("amount", CalculationAcceptance.NotWholeAmount);
        }

        return new ReleasedSellingPrice(result.Id, element.FieldId, amount);
    }

    private static bool PriceCandidate(TemplateElement element, CalculationResultOutput output, HashSet<string> released) =>
        element.Role == CalculationRules.Calculated
        && element.SensitivityClass == CalculationRules.SellingPrice
        && released.Contains(element.FieldId)
        && output.State == CalculationResultRules.ValueState
        && output.ValueText is not null;

    private async Task<Guid> RequireOrderTypeAsync(Caller actor, Guid orderId, CancellationToken cancellationToken)
    {
        RequireCalculator(actor);
        RequireWork(actor);
        var order = await db.WorkOrders.AsNoTracking()
            .Where(item => item.Id == orderId)
            .Select(item => new { item.OrderTypeId })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw NotFound("order");
        return order.OrderTypeId;
    }

    private async Task<HashSet<string>> ReleasedIdsAsync(
        Guid versionId,
        List<TemplateElement> elements,
        CancellationToken cancellationToken)
    {
        var checks = elements.ToDictionary(element => element.FieldId, element => element.ToCheck(), StringComparer.Ordinal);
        var pinIds = elements.Select(element => element.CatalogVersionId).Where(id => id is not null).Select(id => id!.Value).ToArray();
        var pins = await LoadPinsAsync(pinIds, cancellationToken);
        var releases = await db.ReleaseAuthorizations.AsNoTracking()
            .Where(item => item.VersionId == versionId)
            .ToListAsync(cancellationToken);
        var released = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in elements.Where(item => item.Role == CalculationRules.Calculated))
        {
            var release = releases.SingleOrDefault(item => item.FieldId == element.FieldId);
            if (release is null
                || !string.Equals(
                    release.ConfigurationHash,
                    TemplateIntegrity.Fingerprint(element.FieldId, checks, pins, EngineVersion.Major),
                    StringComparison.Ordinal)
                || !await directors.IsActiveDirectorAsync(release.AuthorizedByUserId, cancellationToken))
            {
                continue;
            }

            released.Add(element.FieldId);
        }

        return released;
    }

    private static CalculationHistoryItemResponse Summary(CalculationResult result, Guid orderTypeId, int latest) =>
        new(
            result.Sequence,
            result.Sequence == latest,
            result.OrderTypeId,
            result.OrderTypeName,
            result.OrderTypeId != orderTypeId,
            result.TemplateVersionId,
            result.EngineMajor,
            result.EngineMinor,
            StoredEngine(result.EngineMajor, result.EngineMinor),
            result.CalculatedAt);

    private static ResolvedRate SnapshotRate(CalculationResultRate rate) =>
        new(
            rate.FieldId,
            rate.SourceKind,
            rate.QuotationVersionId ?? rate.InternalRateVersionId ?? rate.PurchasePriceVersionId ?? Guid.Empty,
            rate.VersionSequence,
            rate.Amount,
            rate.Currency,
            rate.PriceBasis,
            rate.QuotedBatchQuantity,
            rate.QuantityFrom,
            rate.QuantityTo,
            rate.TaxTreatment,
            rate.ValidFrom,
            rate.ValidTo,
            rate.QuantityUnitConfirmed,
            rate.CostBasisConfirmed,
            rate.SupplierId,
            rate.SupplierName,
            rate.SupplierActive,
            rate.ItemId,
            rate.ItemName,
            rate.RateName,
            rate.AuthorizedByUserId,
            rate.AuthorizedAt,
            rate.ReusedFromResultId);

    private static FieldState RestoreState(TemplateElement element, CalculationResultOutput output)
    {
        if (output.State == CalculationResultRules.ValueState)
        {
            if (element.Kind == CalculationRules.Boolean)
            {
                return new FieldState.Value(new EngineValue.Boolean(output.ValueText == "true"));
            }

            if (output.ValueText is not null && TryExactStoredDecimal(output.ValueText, out var amount))
            {
                return new FieldState.Value(new EngineValue.Number(amount, EngineUnit(element.Unit)));
            }

            return new FieldState.Error(EngineCodes.CalculationUnavailable, EngineMessages.Unavailable, null);
        }

        if (output.State == CalculationResultRules.MissingState)
        {
            var ids = string.IsNullOrEmpty(output.MissingFieldIds)
                ? []
                : output.MissingFieldIds.Split('\u001e');
            return new FieldState.Missing(ids);
        }

        return new FieldState.Error(
            output.Code ?? EngineCodes.CalculationUnavailable,
            output.Message ?? EngineMessages.Unavailable,
            output.OriginFieldId);
    }

    /// <summary>
    /// Parses a decimal written by the engine. It accepts every representable <see cref="decimal"/>,
    /// including 29 significant digits, and rejects a text that <see cref="decimal.TryParse(string, out decimal)"/> would round.
    /// Caller input and formula literals keep the 28-digit limit.
    /// </summary>
    private static bool TryExactStoredDecimal(string text, out decimal value)
    {
        value = 0m;
        if (text.Length == 0 || text.Contains('e') || text.Contains('E') || text.Contains(','))
        {
            return false;
        }

        if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed))
        {
            return false;
        }

        if (!string.Equals(parsed.ToString(CultureInfo.InvariantCulture), text, StringComparison.Ordinal))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static string InputText(EngineInput input) =>
        input.Number is decimal number
            ? PurchasingValidation.FormatAmount(number)
            : input.Boolean == true ? "true" : "false";

    private static string StoredEngine(int major, int minor) =>
        major.ToString(CultureInfo.InvariantCulture) + "." + minor.ToString(CultureInfo.InvariantCulture);

    private static bool IsUnique(DbUpdateException exception, string constraint)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres
                && postgres.SqlState == PostgresErrorCodes.UniqueViolation
                && postgres.ConstraintName == constraint)
            {
                return true;
            }
        }

        return false;
    }

    private static RequestException Stale() =>
        new(
            ErrorCodes.ConcurrencyConflict,
            "This record was changed by someone else. Reload and try again.",
            StatusCodes.Status409Conflict);
}
