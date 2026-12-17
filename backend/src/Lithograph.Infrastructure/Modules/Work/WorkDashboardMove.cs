using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Work;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Company;
using Lithograph.Domain.Modules.Work;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Work;

public sealed partial class WorkAdministration
{
    public async Task<OrderMoveResponse> MoveOrderAsync(
        Caller actor,
        Guid orderId,
        int version,
        string? mode,
        string? target,
        DateTimeOffset? deadline,
        CancellationToken cancellationToken = default)
    {
        Require(actor, PermissionCatalog.EditWork.Code);
        if (version < 1)
        {
            throw RequestException.Validation("version", "Reload this record before saving.");
        }

        var company = await ReadCompanyClockAsync(cancellationToken);
        var defaultDeadline = DefaultDeadline(company.DefaultDeadlineTime);
        OrderMoveResponse? response = null;
        await SaveAsync(async (context, token) =>
        {
            var order = await pilot.Orders(db.WorkOrders).SingleOrDefaultAsync(candidate => candidate.Id == orderId, token) ?? throw NotFound("order");
            await LockTrackedOrderAsync(context, order, token);
            if (order.Version != version)
            {
                throw Conflict();
            }

            var now = context.UtcNow;
            var plan = DashboardMove.Plan(
                mode,
                target,
                deadline,
                new DashboardMoveOrder(order.WorkFinishedAt is not null, order.CancelledAt is not null, order.WorkState, order.Deadline, order.IsUrgent),
                now,
                company.TimeZone,
                defaultDeadline);
            if (plan is DashboardMovePlan.Rejected rejected)
            {
                throw RequestException.Validation(rejected.Field, rejected.Message);
            }

            if (plan is not DashboardMovePlan.Apply apply)
            {
                response = new OrderMoveResponse(order.Id, order.Version, order.Deadline, order.IsUrgent, order.WorkState, false);
                return;
            }

            order.Deadline = apply.Deadline;
            order.IsUrgent = apply.Urgent;
            order.WorkState = apply.WorkState;
            order.Version += 1;
            order.UpdatedAt = now;
            AddActivity(order.Id, null, actor.UserId, WorkActions.Updated, apply.Activity, now);
            await context.FlushAsync(ModuleNames.Work, token);
            response = new OrderMoveResponse(order.Id, order.Version, order.Deadline, order.IsUrgent, order.WorkState, true);
        }, cancellationToken);

        return response ?? throw NotFound("order");
    }

    private static TimeOnly DefaultDeadline(string value)
    {
        if (TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            || TimeOnly.TryParseExact(value, "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
        {
            return time;
        }

        return CompanyRules.DefaultDeadline;
    }
}
