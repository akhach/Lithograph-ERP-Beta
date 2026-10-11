namespace Lithograph.Domain.Modules.Work;

/// <summary>One dashboard move (A-ORD-20, A-ORD-21). The result is applied only by the work command.</summary>
public readonly record struct DashboardMoveOrder(
    bool Finished,
    bool Cancelled,
    string? WorkState,
    DateTimeOffset? Deadline,
    bool Urgent);

public abstract record DashboardMovePlan
{
    public sealed record Unchanged : DashboardMovePlan;

    public sealed record Apply(DateTimeOffset? Deadline, bool Urgent, string WorkState, string Activity) : DashboardMovePlan;

    public sealed record Rejected(string Field, string Message) : DashboardMovePlan;

    public static readonly Unchanged NoChange = new();
}

public static class DashboardMove
{
    public const string RemainingTimeToday =
        "Choose a remaining time today. That deadline time has already passed.";

    public const string StayInToday =
        "Choose a time later today. This deadline would not stay in Today.";

    public const string KeepTodayTime =
        "That deadline time is still later today, so it stays unchanged.";

    public const string StayInNextSeven =
        "Choose a date from tomorrow through seven days ahead. This deadline would not stay in Next 7 days.";

    public const string StayInLater =
        "Choose a date at least eight days ahead. This deadline would not stay in Later.";

    public const string StayInPast =
        "Choose a date and time that has already passed. This deadline would not stay in Past deadline.";

    public const string AwaitingPayment = "Awaiting payment is not a move target.";

    public const string PaymentPending = "Work finished · Payment pending is not a move target.";

    public const string ChooseTarget = "Choose a deadline group or a work status.";

    public const string FinishedWork = "Finished work cannot be moved from the dashboard.";

    public const string CancelledWork = "Cancelled work cannot be moved from the dashboard.";

    public const string ChooseStatus = "Choose Needs clarification, Pricing, In production, or On hold.";

    public static DashboardMovePlan Plan(
        string? mode,
        string? target,
        DateTimeOffset? chosenDeadline,
        DashboardMoveOrder order,
        DateTimeOffset now,
        string timeZoneId,
        TimeOnly defaultDeadline)
    {
        if (order.Cancelled)
        {
            return Reject("orderId", CancelledWork);
        }

        if (order.Finished)
        {
            return Reject("orderId", FinishedWork);
        }

        if (target == DerivedWorkStatus.AwaitingPayment)
        {
            return Reject("target", AwaitingPayment);
        }

        if (target == OrderGrouping.PaymentPending)
        {
            return Reject("target", PaymentPending);
        }

        if (mode == OrderGrouping.ByDeadline && IsDeadlineTarget(target))
        {
            return Deadline(target!, chosenDeadline, order, now, timeZoneId, defaultDeadline);
        }

        if (mode == OrderGrouping.ByStatus && IsStatusTarget(target))
        {
            return Status(target!, order);
        }

        return Reject("target", ChooseTarget);
    }

    private static DashboardMovePlan Deadline(
        string target,
        DateTimeOffset? chosenDeadline,
        DashboardMoveOrder order,
        DateTimeOffset now,
        string timeZoneId,
        TimeOnly defaultDeadline)
    {
        if (Column(order, now, timeZoneId) == target)
        {
            return DashboardMovePlan.NoChange;
        }

        DateTimeOffset? deadline;
        var urgent = false;
        if (target == OrderGrouping.Urgent)
        {
            deadline = order.Deadline;
            urgent = true;
        }
        else if (target == OrderGrouping.NoDeadline)
        {
            deadline = null;
        }
        else if (target == OrderGrouping.Today)
        {
            var today = TryToday(chosenDeadline, order, now, timeZoneId, defaultDeadline);
            if (today.Error is not null)
            {
                return today.Error;
            }

            deadline = today.Instant;
        }
        else
        {
            var ranged = TryRanged(target, chosenDeadline, now, timeZoneId);
            if (ranged.Error is not null)
            {
                return ranged.Error;
            }

            deadline = ranged.Instant;
        }

        var next = order with { Deadline = deadline, Urgent = urgent };
        if (Column(next, now, timeZoneId) != target)
        {
            return Reject("deadline", RangeMessage(target));
        }

        return Changed(order, next);
    }

    private static DashboardMovePlan Status(string target, DashboardMoveOrder order)
    {
        if (OrderGrouping.StatusColumn(Listed(order)) == target)
        {
            return DashboardMovePlan.NoChange;
        }

        var next = order with { WorkState = target };
        if (OrderGrouping.StatusColumn(Listed(next)) != target)
        {
            return Reject("target", ChooseStatus);
        }

        return Changed(order, next);
    }

    private static (DateTimeOffset? Instant, DashboardMovePlan? Error) TryToday(
        DateTimeOffset? chosen,
        DashboardMoveOrder order,
        DateTimeOffset now,
        string timeZoneId,
        TimeOnly defaultDeadline)
    {
        DateOnly today;
        DateTimeOffset canonical;
        try
        {
            today = OrderGrouping.LocalDate(now, timeZoneId);
            var time = order.Deadline is DateTimeOffset current
                ? OrderGrouping.LocalTime(current, timeZoneId)
                : defaultDeadline;
            canonical = OrderGrouping.AtLocal(today, time, timeZoneId);
        }
        catch (ArgumentException)
        {
            return (null, Reject("deadline", StayInToday));
        }

        if (chosen is null)
        {
            return now > canonical
                ? (null, Reject("deadline", RemainingTimeToday))
                : (canonical, null);
        }

        var instant = chosen.Value.ToUniversalTime();
        if (!IsOnLocalDate(instant, today, timeZoneId) || now > instant)
        {
            return (null, Reject("deadline", StayInToday));
        }

        if (now > canonical)
        {
            return (instant, null);
        }

        return instant == canonical
            ? (canonical, null)
            : (null, Reject("deadline", KeepTodayTime));
    }

    private static (DateTimeOffset? Instant, DashboardMovePlan? Error) TryRanged(
        string target,
        DateTimeOffset? chosen,
        DateTimeOffset now,
        string timeZoneId)
    {
        if (chosen is null)
        {
            return (null, Reject("deadline", RangeMessage(target)));
        }

        var instant = chosen.Value.ToUniversalTime();
        var message = RangeMessage(target);
        try
        {
            if (target == OrderGrouping.PastDeadline)
            {
                return now > instant ? (instant, null) : (null, Reject("deadline", message));
            }

            var today = OrderGrouping.LocalDate(now, timeZoneId);
            var date = OrderGrouping.LocalDate(instant, timeZoneId);
            var first = today.AddDays(1);
            var lastNextSeven = today.AddDays(7);
            var firstLater = today.AddDays(8);
            var inside = target == OrderGrouping.NextSevenDays
                ? date >= first && date <= lastNextSeven
                : date >= firstLater;
            return inside ? (instant, null) : (null, Reject("deadline", message));
        }
        catch (ArgumentException)
        {
            return (null, Reject("deadline", message));
        }
    }

    private static DashboardMovePlan Changed(DashboardMoveOrder current, DashboardMoveOrder next)
    {
        if (current.Deadline == next.Deadline && current.Urgent == next.Urgent && current.WorkState == next.WorkState)
        {
            return DashboardMovePlan.NoChange;
        }

        var changes = new List<string>();
        if (current.WorkState != next.WorkState)
        {
            changes.Add("work state");
        }

        if (current.Deadline != next.Deadline)
        {
            changes.Add("deadline");
        }

        if (current.Urgent != next.Urgent)
        {
            changes.Add("urgency");
        }

        return new DashboardMovePlan.Apply(
            next.Deadline,
            next.Urgent,
            next.WorkState ?? current.WorkState ?? WorkStates.NeedsClarification,
            "Updated " + string.Join(", ", changes) + ".");
    }

    private static string? Column(DashboardMoveOrder order, DateTimeOffset now, string timeZoneId) =>
        OrderGrouping.DeadlineColumn(Listed(order), OrderGrouping.Window(now, timeZoneId));

    private static ListedWork Listed(DashboardMoveOrder order) => new(
        OrderGrouping.Order,
        Guid.Empty,
        false,
        order.Finished,
        order.Cancelled,
        order.Urgent,
        order.Deadline,
        default,
        order.WorkState,
        SettlementStates.Unavailable);

    private static bool IsOnLocalDate(DateTimeOffset instant, DateOnly date, string timeZoneId)
    {
        try
        {
            return OrderGrouping.LocalDate(instant, timeZoneId) == date;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool IsDeadlineTarget(string? target) => target is
        OrderGrouping.Urgent
        or OrderGrouping.PastDeadline
        or OrderGrouping.Today
        or OrderGrouping.NextSevenDays
        or OrderGrouping.Later
        or OrderGrouping.NoDeadline;

    private static bool IsStatusTarget(string? target) => WorkStates.IsActive(target);

    private static string RangeMessage(string target) => target switch
    {
        OrderGrouping.Today => StayInToday,
        OrderGrouping.NextSevenDays => StayInNextSeven,
        OrderGrouping.Later => StayInLater,
        _ => StayInPast,
    };

    private static DashboardMovePlan Reject(string field, string message) => new DashboardMovePlan.Rejected(field, message);
}
