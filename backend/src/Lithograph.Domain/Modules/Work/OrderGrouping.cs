namespace Lithograph.Domain.Modules.Work;

/// <summary>One dashboard candidate. Settlement is a state code, never an amount.</summary>
public readonly record struct ListedWork(
    string RecordType,
    Guid Id,
    bool ProjectChild,
    bool Finished,
    bool Cancelled,
    bool Urgent,
    DateTimeOffset? Deadline,
    DateTimeOffset CreatedAt,
    string? WorkState,
    string Settlement);

/// <summary>
/// Local-day bounds for A-ORD-15. <see cref="TomorrowStart"/> is the first instant of tomorrow.
/// <see cref="DayAfterNextSevenStart"/> is the first instant of the local date eight days ahead.
/// </summary>
public readonly record struct DeadlineWindow(DateTimeOffset Now, DateTimeOffset TomorrowStart, DateTimeOffset DayAfterNextSevenStart);

/// <summary>Deadline and status columns (A-ORD-14, A-ORD-15, A-ORD-16, A-ORD-19).</summary>
public static class OrderGrouping
{
    public const string ByDeadline = "deadline";

    public const string ByStatus = "status";

    public const string Urgent = "urgent";

    public const string PastDeadline = "past_deadline";

    public const string Today = "today";

    public const string NextSevenDays = "next_7_days";

    public const string Later = "later";

    public const string NoDeadline = "no_deadline";

    public const string PaymentPending = "payment_pending";

    public const string Order = "order";

    public const string Project = "project";

    public static readonly string[] DeadlineColumns = [Urgent, PastDeadline, Today, NextSevenDays, Later, NoDeadline];

    public static readonly string[] StatusColumns =
    [
        WorkStates.NeedsClarification,
        WorkStates.Pricing,
        WorkStates.InProduction,
        WorkStates.OnHold,
        DerivedWorkStatus.AwaitingPayment,
    ];

    public static bool IsKnownMode(string? value) => value is ByDeadline or ByStatus;

    public static DeadlineWindow Window(DateTimeOffset now, string timeZoneId)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var today = DateOnly.FromDateTime(local.DateTime);
        return new DeadlineWindow(now, LocalMidnight(today.AddDays(1), zone), LocalMidnight(today.AddDays(8), zone));
    }

    public static string? DeadlineColumn(ListedWork work, DeadlineWindow window)
    {
        if (!IncludeOrder(work))
        {
            return null;
        }

        if (IsPaymentPending(work))
        {
            return NoDeadline;
        }

        if (work.Urgent)
        {
            return Urgent;
        }

        if (work.Deadline is null)
        {
            return NoDeadline;
        }

        if (window.Now > work.Deadline.Value)
        {
            return PastDeadline;
        }

        if (work.Deadline.Value < window.TomorrowStart)
        {
            return Today;
        }

        if (work.Deadline.Value < window.DayAfterNextSevenStart)
        {
            return NextSevenDays;
        }

        return Later;
    }

    public static string? StatusColumn(ListedWork work)
    {
        if (!IncludeOrder(work))
        {
            return null;
        }

        if (IsPaymentPending(work))
        {
            return DerivedWorkStatus.AwaitingPayment;
        }

        return WorkStates.IsActive(work.WorkState) ? work.WorkState : null;
    }

    public static bool IncludeProject(bool cancelled, string settlement) =>
        !cancelled && settlement != SettlementStates.Settled;

    public static bool IsPaymentPending(ListedWork work) =>
        !work.Cancelled
        && work.Finished
        && !work.ProjectChild
        && work.Settlement != SettlementStates.NotApplicable
        && work.Settlement != SettlementStates.Settled;

    public static string? Subsection(ListedWork work) => IsPaymentPending(work) ? PaymentPending : null;

    /// <summary>
    /// Unfinished work whose deadline instant has passed (A-ORD-12, A-ORD-14).
    /// Equality has not passed. Finished work is never production-overdue.
    /// </summary>
    public static bool IsProductionOverdue(bool finished, bool cancelled, DateTimeOffset? deadline, DateTimeOffset now) =>
        !finished && !cancelled && deadline is DateTimeOffset due && now > due;

    public static int Compare(string column, ListedWork left, ListedWork right)
    {
        if (column == Urgent)
        {
            return CompareDeadline(left, right, nullsLast: true);
        }

        if (column is PastDeadline or Today or NextSevenDays or Later)
        {
            return CompareDeadline(left, right, nullsLast: false);
        }

        if (column == NoDeadline)
        {
            var bySection = PendingRank(left).CompareTo(PendingRank(right));
            if (bySection != 0)
            {
                return bySection;
            }
        }

        return CompareCreated(left, right);
    }

    private static bool IncludeOrder(ListedWork work) =>
        OrderListing.CountsAsInProgress(work.ProjectChild, work.Finished, work.Cancelled, work.Settlement);

    private static int PendingRank(ListedWork work) => IsPaymentPending(work) ? 1 : 0;

    private static int CompareDeadline(ListedWork left, ListedWork right, bool nullsLast)
    {
        if (left.Deadline is null || right.Deadline is null)
        {
            if (left.Deadline is null && right.Deadline is null)
            {
                return left.Id.CompareTo(right.Id);
            }

            if (!nullsLast)
            {
                return left.Deadline is null ? -1 : 1;
            }

            return left.Deadline is null ? 1 : -1;
        }

        var byTime = left.Deadline.Value.CompareTo(right.Deadline.Value);
        return byTime != 0 ? byTime : left.Id.CompareTo(right.Id);
    }

    private static int CompareCreated(ListedWork left, ListedWork right)
    {
        var byTime = right.CreatedAt.CompareTo(left.CreatedAt);
        return byTime != 0 ? byTime : right.Id.CompareTo(left.Id);
    }

    public static DateOnly LocalDate(DateTimeOffset instant, string timeZoneId) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Zone(timeZoneId)).DateTime);

    public static DateTimeOffset AtLocal(DateOnly date, TimeOnly time, string timeZoneId) =>
        AtLocal(date, time, Zone(timeZoneId));

    public static TimeOnly LocalTime(DateTimeOffset instant, string timeZoneId) =>
        TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Zone(timeZoneId)).DateTime);

    private static TimeZoneInfo Zone(string timeZoneId) => TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);

    private static DateTimeOffset LocalMidnight(DateOnly date, TimeZoneInfo zone) => AtLocal(date, TimeOnly.MinValue, zone);

    private static DateTimeOffset AtLocal(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var utc = TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(time), zone);
        return new DateTimeOffset(utc, TimeSpan.Zero);
    }
}
