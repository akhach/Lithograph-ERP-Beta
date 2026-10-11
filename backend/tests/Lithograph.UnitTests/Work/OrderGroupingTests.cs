using Lithograph.Domain.Modules.Work;

namespace Lithograph.UnitTests.Work;

public sealed class OrderGroupingTests
{
    private static readonly DateTimeOffset Noon = Local(2026, 10, 11, 12, 0);

    [Fact]
    public void Window_UsesTheCompanyTimeZoneThroughLocalDatePlusEight()
    {
        var window = OrderGrouping.Window(Noon, "Asia/Yerevan");

        Assert.Equal(Noon, window.Now);
        Assert.Equal(Local(2026, 10, 12, 0, 0), window.TomorrowStart);
        Assert.Equal(Local(2026, 10, 19, 0, 0), window.DayAfterNextSevenStart);
    }

    [Theory]
    [MemberData(nameof(DeadlineCases))]
    public void DeadlineColumn_PutsEachOrderInOneGroup(string name, DateTimeOffset now, ListedWork work, string? expected)
    {
        var column = OrderGrouping.DeadlineColumn(work, OrderGrouping.Window(now, "Asia/Yerevan"));

        Assert.Equal(expected, column);
        if (expected is not null)
        {
            Assert.Contains(expected, OrderGrouping.DeadlineColumns);
        }

        _ = name;
    }

    public static TheoryData<string, DateTimeOffset, ListedWork, string?> DeadlineCases()
    {
        var data = new TheoryData<string, DateTimeOffset, ListedWork, string?>();
        var noon = Noon;
        var six = Local(2026, 10, 11, 18, 0);
        data.Add("urgent overdue", noon, Order(urgent: true, deadline: Local(2026, 10, 10, 18, 0)), OrderGrouping.Urgent);
        data.Add("urgent today", noon, Order(urgent: true, deadline: six), OrderGrouping.Urgent);
        data.Add("urgent none", noon, Order(urgent: true, deadline: null), OrderGrouping.Urgent);
        data.Add("exact equality", six, Order(deadline: six), OrderGrouping.Today);
        data.Add("one second before 18:00", six.AddSeconds(-1), Order(deadline: six), OrderGrouping.Today);
        data.Add("one second after 18:00", six.AddSeconds(1), Order(deadline: six), OrderGrouping.PastDeadline);
        data.Add("one tick after equality", six.AddTicks(1), Order(deadline: six), OrderGrouping.PastDeadline);
        data.Add("midnight equality", Local(2026, 10, 11, 0, 0), Order(deadline: Local(2026, 10, 11, 0, 0)), OrderGrouping.Today);
        data.Add("one second after midnight", Local(2026, 10, 11, 0, 0).AddSeconds(1), Order(deadline: Local(2026, 10, 11, 0, 0)), OrderGrouping.PastDeadline);
        data.Add("tomorrow midnight", noon, Order(deadline: Local(2026, 10, 12, 0, 0)), OrderGrouping.NextSevenDays);
        data.Add("local date plus 7 end", noon, Order(deadline: Local(2026, 10, 18, 23, 59)), OrderGrouping.NextSevenDays);
        data.Add("local date plus 8 start", noon, Order(deadline: Local(2026, 10, 19, 0, 0)), OrderGrouping.Later);
        data.Add("no deadline", noon, Order(deadline: null), OrderGrouping.NoDeadline);
        data.Add("yesterday", noon, Order(deadline: Local(2026, 10, 10, 18, 0)), OrderGrouping.PastDeadline);
        var finished = Order(urgent: true, deadline: Local(2026, 10, 10, 18, 0), finished: true);
        data.Add("finished unpaid stays out of production", noon, finished, OrderGrouping.NoDeadline);
        data.Add("finished not priced stays out of production", noon, finished with { Settlement = SettlementStates.NotPriced }, OrderGrouping.NoDeadline);
        data.Add("finished outstanding stays out of production", noon, finished with { Settlement = SettlementStates.Outstanding }, OrderGrouping.NoDeadline);
        data.Add("finished settled leaves", noon, finished with { Settlement = SettlementStates.Settled }, null);
        data.Add("finished child leaves", noon, finished with { ProjectChild = true, Settlement = SettlementStates.NotApplicable }, null);
        data.Add("cancelled leaves", noon, Order(deadline: Local(2026, 10, 10, 18, 0), cancelled: true), null);
        return data;
    }

    [Theory]
    [InlineData(SettlementStates.Unavailable)]
    [InlineData(SettlementStates.NotPriced)]
    [InlineData(SettlementStates.Outstanding)]
    public void FinishedUnsettled_IsAwaitingPaymentAndNotCompleted(string settlement)
    {
        var work = Order(finished: true) with { Settlement = settlement };
        var window = OrderGrouping.Window(Noon, "Asia/Yerevan");

        Assert.Equal(OrderGrouping.NoDeadline, OrderGrouping.DeadlineColumn(work, window));
        Assert.Equal(OrderGrouping.PaymentPending, OrderGrouping.Subsection(work));
        Assert.Equal(DerivedWorkStatus.AwaitingPayment, OrderGrouping.StatusColumn(work));
        Assert.NotEqual(
            DerivedWorkStatus.Completed,
            DerivedWorkStatus.For(false, true, false, WorkStates.Pricing, settlement));
    }

    [Theory]
    [InlineData(false, SettlementStates.Unavailable, true)]
    [InlineData(false, SettlementStates.NotPriced, true)]
    [InlineData(false, SettlementStates.Outstanding, true)]
    [InlineData(false, SettlementStates.Settled, false)]
    [InlineData(true, SettlementStates.Unavailable, false)]
    [InlineData(true, SettlementStates.Outstanding, false)]
    public void ProjectEligibility_IgnoresChildProgress(bool cancelled, string settlement, bool included)
    {
        Assert.Equal(included, OrderGrouping.IncludeProject(cancelled, settlement));
    }

    [Fact]
    public void StatusColumn_UsesTheWorkStateUntilPaymentIsPending()
    {
        Assert.Equal(WorkStates.NeedsClarification, OrderGrouping.StatusColumn(Order(workState: WorkStates.NeedsClarification)));
        Assert.Equal(WorkStates.Pricing, OrderGrouping.StatusColumn(Order(workState: WorkStates.Pricing)));
        Assert.Equal(WorkStates.InProduction, OrderGrouping.StatusColumn(Order(workState: WorkStates.InProduction)));
        Assert.Equal(WorkStates.OnHold, OrderGrouping.StatusColumn(Order(workState: WorkStates.OnHold)));
        Assert.Equal(DerivedWorkStatus.AwaitingPayment, OrderGrouping.StatusColumn(Order(finished: true)));
        Assert.Null(OrderGrouping.StatusColumn(Order(finished: true, projectChild: true, settlement: SettlementStates.NotApplicable)));
        Assert.Null(OrderGrouping.Subsection(Order()));
    }

    [Fact]
    public void Compare_OrdersTodayByDeadlineTime_AndKeepsPaymentPendingLast()
    {
        var earlier = Order(deadline: Local(2026, 10, 11, 9, 0), id: Guid.Parse("00000000-0000-0000-0000-000000000002"));
        var laterSame = Order(deadline: Local(2026, 10, 11, 18, 0), id: Guid.Parse("00000000-0000-0000-0000-000000000001"));
        var tieLow = Order(deadline: Local(2026, 10, 11, 9, 0), id: Guid.Parse("00000000-0000-0000-0000-000000000001"));
        Assert.True(OrderGrouping.Compare(OrderGrouping.Today, earlier, laterSame) < 0);
        Assert.True(OrderGrouping.Compare(OrderGrouping.Today, tieLow, earlier) < 0);

        var active = Order(createdAt: Local(2026, 10, 1, 0, 0));
        var pending = Order(finished: true, createdAt: Local(2026, 10, 11, 0, 0));
        Assert.True(OrderGrouping.Compare(OrderGrouping.NoDeadline, active, pending) < 0);

        var withDeadline = Order(urgent: true, deadline: Local(2026, 10, 11, 9, 0));
        var without = Order(urgent: true, deadline: null);
        Assert.True(OrderGrouping.Compare(OrderGrouping.Urgent, withDeadline, without) < 0);
    }

    [Fact]
    public void ProductionOverdue_RequiresTheDeadlineToHavePassed_AndSkipsFinishedWork()
    {
        var noon = Noon;
        var yesterday = Local(2026, 10, 10, 18, 0);
        Assert.True(OrderGrouping.IsProductionOverdue(false, false, yesterday, noon));
        Assert.False(OrderGrouping.IsProductionOverdue(false, false, noon, noon));
        Assert.False(OrderGrouping.IsProductionOverdue(true, false, yesterday, noon));
        Assert.False(OrderGrouping.IsProductionOverdue(false, true, yesterday, noon));
        Assert.False(OrderGrouping.IsProductionOverdue(false, false, null, noon));
    }

    private static ListedWork Order(
        bool urgent = false,
        DateTimeOffset? deadline = null,
        bool finished = false,
        bool cancelled = false,
        bool projectChild = false,
        string? workState = null,
        string? settlement = null,
        Guid? id = null,
        DateTimeOffset? createdAt = null) => new(
        OrderGrouping.Order,
        id ?? Guid.Parse("00000000-0000-0000-0000-000000000010"),
        projectChild,
        finished,
        cancelled,
        urgent,
        deadline,
        createdAt ?? Noon,
        workState ?? WorkStates.InProduction,
        settlement ?? (projectChild ? SettlementStates.NotApplicable : SettlementStates.Unavailable));

    private static DateTimeOffset Local(int year, int month, int day, int hour, int minute)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Yerevan");
        var local = new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }
}
