using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Work;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Work;

public sealed partial class WorkAdministration
{
    public Task<RecordedAgreedPrice> RecordAgreedPriceAsync(
        ICommandContext context,
        Caller actor,
        Guid orderId,
        AgreedPriceCommand command,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default) =>
        RecordPriceAsync(context, actor, orderId, command, idempotencyKey, null, cancellationToken);

    public Task<RecordedAgreedPrice> RecordCalculatedAgreedPriceAsync(
        ICommandContext context,
        Caller actor,
        Guid orderId,
        AgreedPriceCommand command,
        Guid idempotencyKey,
        Func<CancellationToken, Task<CalculatedPriceAmount>> calculationPrice,
        CancellationToken cancellationToken = default) =>
        RecordPriceAsync(context, actor, orderId, command, idempotencyKey, calculationPrice, cancellationToken);

    private async Task<RecordedAgreedPrice> RecordPriceAsync(
        ICommandContext context,
        Caller actor,
        Guid orderId,
        AgreedPriceCommand command,
        Guid idempotencyKey,
        Func<CancellationToken, Task<CalculatedPriceAmount>>? calculationPrice,
        CancellationToken cancellationToken)
    {
        var order = await db.WorkOrders.SingleOrDefaultAsync(candidate => candidate.Id == orderId, cancellationToken)
            ?? throw NotFound("order");
        if (order.Kind != WorkKinds.Standalone)
        {
            throw RequestException.Validation("orderId", "A project order does not have its own agreed price.");
        }

        await LockTrackedOrderAsync(context, order, cancellationToken);
        if (order.Version != command.ExpectedOrderVersion || order.Id != orderId)
        {
            throw Conflict();
        }

        if (order.CancelledAt is not null)
        {
            throw RequestException.Validation("orderId", "A cancelled order cannot be priced.");
        }

        var current = await db.AgreedPriceVersions
            .Where(version => version.OrderId == order.Id)
            .OrderByDescending(version => version.Sequence)
            .FirstOrDefaultAsync(cancellationToken);
        var sequence = current?.Sequence ?? 0;
        if (sequence != command.ExpectedSequence)
        {
            throw Conflict();
        }

        var amount = command.Amount;
        var currency = command.Currency;
        var sourceKind = AgreedPriceRules.Manual;
        Guid? resultId = null;
        string? outputFieldId = null;
        if (calculationPrice is not null)
        {
            var price = await calculationPrice(cancellationToken);
            amount = price.Amount;
            currency = AgreedPriceRules.Amd;
            sourceKind = AgreedPriceRules.Calculation;
            resultId = price.ResultId;
            outputFieldId = price.OutputFieldId;
            if (!AgreedPriceRules.IsWholeAmount(amount))
            {
                throw RequestException.Validation("amount", "Enter a whole AMD amount from 1 to 999,999,999,999.");
            }
        }

        if (current is not null && current.Amount == amount && current.TaxTreatment == command.TaxTreatment)
        {
            throw RequestException.Validation("amount", "This price is already approved.");
        }

        var next = new AgreedPriceVersion
        {
            Id = Guid.CreateVersion7(),
            OrderId = order.Id,
            Sequence = sequence + 1,
            Amount = amount,
            Currency = currency,
            TaxTreatment = command.TaxTreatment,
            SourceKind = sourceKind,
            CalculationResultId = resultId,
            OutputFieldId = outputFieldId,
            Reason = command.Reason,
            ActorUserId = actor.UserId,
            AgreedAt = context.UtcNow,
            IdempotencyKey = idempotencyKey,
        };
        db.AgreedPriceVersions.Add(next);
        var summary = sourceKind == AgreedPriceRules.Calculation
            ? sequence == 0 ? "Accepted the saved calculation as the agreed price." : "Changed the agreed price."
            : sequence == 0 ? "Approved the agreed price." : "Changed the agreed price.";
        AddActivity(order.Id, null, actor.UserId, WorkActions.PriceApproved, summary, context.UtcNow);
        await context.FlushAsync(ModuleNames.Work, cancellationToken);
        return new RecordedAgreedPrice(
            next.Id,
            order.Id,
            next.Sequence,
            next.Amount,
            current?.Amount,
            command.Reason,
            order.CustomerCompanyId,
            order.CustomerContactId);
    }

    public async Task<RecordedAgreedPrice> RecordProjectAgreedPriceAsync(
        ICommandContext context,
        Caller actor,
        Guid projectId,
        AgreedPriceCommand command,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        var project = await db.Projects.SingleOrDefaultAsync(candidate => candidate.Id == projectId, cancellationToken)
            ?? throw NotFound("project");
        await LockTrackedProjectAsync(context, project, cancellationToken);
        if (project.Version != command.ExpectedOrderVersion || project.Id != projectId)
        {
            throw Conflict();
        }

        if (project.CancelledAt is not null)
        {
            throw RequestException.Validation("projectId", "A cancelled project cannot be priced.");
        }

        var current = await db.AgreedPriceVersions
            .Where(version => version.ProjectId == project.Id)
            .OrderByDescending(version => version.Sequence)
            .FirstOrDefaultAsync(cancellationToken);
        var sequence = current?.Sequence ?? 0;
        if (sequence != command.ExpectedSequence)
        {
            throw Conflict();
        }

        if (current is not null && current.Amount == command.Amount && current.TaxTreatment == command.TaxTreatment)
        {
            throw RequestException.Validation("amount", "This price is already approved.");
        }

        var next = new AgreedPriceVersion
        {
            Id = Guid.CreateVersion7(),
            ProjectId = project.Id,
            Sequence = sequence + 1,
            Amount = command.Amount,
            Currency = command.Currency,
            TaxTreatment = command.TaxTreatment,
            SourceKind = AgreedPriceRules.Manual,
            Reason = command.Reason,
            ActorUserId = actor.UserId,
            AgreedAt = context.UtcNow,
            IdempotencyKey = idempotencyKey,
        };
        db.AgreedPriceVersions.Add(next);
        var summary = sequence == 0 ? "Approved the agreed price." : "Changed the agreed price.";
        AddActivity(null, project.Id, actor.UserId, WorkActions.PriceApproved, summary, context.UtcNow);
        await context.FlushAsync(ModuleNames.Work, cancellationToken);
        return new RecordedAgreedPrice(
            next.Id,
            project.Id,
            next.Sequence,
            next.Amount,
            current?.Amount,
            command.Reason,
            project.CustomerCompanyId,
            project.CustomerContactId);
    }

    public async Task<AgreedPriceResponse?> ReadProjectPriceAsync(Caller actor, Guid projectId, CancellationToken cancellationToken = default)
    {
        if (!FieldProjection.CanSee(actor.Permissions, PermissionCatalog.ViewSellingPrice.SensitivityClass!))
        {
            return null;
        }

        var history = await db.AgreedPriceVersions.AsNoTracking()
            .Where(version => version.ProjectId == projectId)
            .OrderBy(version => version.Sequence)
            .Select(version => new AgreedPriceVersionResponse(
                version.Id,
                version.Sequence,
                version.Amount,
                version.Currency,
                version.TaxTreatment,
                version.Reason,
                version.AgreedAt,
                version.SourceKind,
                version.CalculationResultId,
                version.OutputFieldId))
            .ToArrayAsync(cancellationToken);
        if (history.Length == 0)
        {
            return null;
        }

        var current = history[^1];
        return new AgreedPriceResponse(current.Sequence, current.Amount, current.Currency, current.TaxTreatment, false, history);
    }

    public async Task<PriceVersionLocation> ReadPriceVersionAsync(Guid versionId, CancellationToken cancellationToken = default)
    {
        var version = await db.AgreedPriceVersions.AsNoTracking()
            .Where(candidate => candidate.Id == versionId)
            .Select(candidate => new { candidate.OrderId, candidate.ProjectId, candidate.Sequence })
            .SingleOrDefaultAsync(cancellationToken);
        if (version is null)
        {
            throw NotFound("price");
        }

        return new PriceVersionLocation(version.OrderId, version.ProjectId, version.Sequence);
    }

    public async Task ApplyProjectCancellationAsync(
        ICommandContext context,
        Caller actor,
        Guid projectId,
        ReasonWrite request,
        CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.CancelWork.Code);
        var reason = WorkFields.CleanReason(request.Reason);
        var project = await db.Projects.SingleOrDefaultAsync(candidate => candidate.Id == projectId, cancellationToken)
            ?? throw NotFound("project");
        await LockTrackedProjectAsync(context, project, cancellationToken);
        if (project.Version != request.Version)
        {
            throw Conflict();
        }

        if (project.CancelledAt is not null)
        {
            throw RequestException.Validation("projectId", "This work is already cancelled.");
        }

        project.CancelledAt = context.UtcNow;
        project.CancellationReason = reason;
        project.Version += 1;
        project.UpdatedAt = context.UtcNow;
        AddActivity(null, project.Id, actor.UserId, WorkActions.Cancelled, $"Cancelled the work. {reason}", context.UtcNow);
        await context.FlushAsync(ModuleNames.Work, cancellationToken);
    }

    private async Task LockTrackedProjectAsync(ICommandContext context, Project project, CancellationToken cancellationToken)
    {
        await context.AcquireAsync(WorkAdvisoryLocks.Project(project.Id), cancellationToken);
        await db.Entry(project).ReloadAsync(cancellationToken);
        await priceFaults.AfterOrderLockedAsync(cancellationToken);
    }

    public async Task<string> ApplyOrderCancellationAsync(
        ICommandContext context,
        Caller actor,
        Guid orderId,
        ReasonWrite request,
        CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.CancelWork.Code);
        var reason = WorkFields.CleanReason(request.Reason);
        var order = await db.WorkOrders.SingleOrDefaultAsync(candidate => candidate.Id == orderId, cancellationToken)
            ?? throw NotFound("order");
        await LockTrackedOrderAsync(context, order, cancellationToken);
        if (order.Version != request.Version)
        {
            throw Conflict();
        }

        if (order.CancelledAt is not null)
        {
            throw RequestException.Validation("orderId", "This work is already cancelled.");
        }

        if (order.ProjectId is Guid projectId)
        {
            await RejectChildCancelWhenProjectIsFinishedAsync(projectId, cancellationToken);
        }

        order.CancelledAt = context.UtcNow;
        order.CancellationReason = reason;
        order.Version += 1;
        order.UpdatedAt = context.UtcNow;
        AddActivity(order.Id, null, actor.UserId, WorkActions.Cancelled, $"Cancelled the work. {reason}", context.UtcNow);
        await context.FlushAsync(ModuleNames.Work, cancellationToken);
        return order.Kind;
    }

    private async Task LockTrackedOrderAsync(ICommandContext context, WorkOrder order, CancellationToken cancellationToken)
    {
        if (order.ProjectId is Guid projectId)
        {
            await context.AcquireAsync(WorkAdvisoryLocks.Project(projectId), cancellationToken);
        }

        await context.AcquireAsync(WorkAdvisoryLocks.Order(order.Id), cancellationToken);
        await db.Entry(order).ReloadAsync(cancellationToken);
        pilot.RejectIf(order.Kind != WorkKinds.Standalone || order.ProjectId is not null);
        await priceFaults.AfterOrderLockedAsync(cancellationToken);
    }
}
