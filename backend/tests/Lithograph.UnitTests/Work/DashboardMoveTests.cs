using Lithograph.Domain.Modules.Work;

namespace Lithograph.UnitTests.Work;

public sealed class DashboardMoveTests
{
    private static readonly TimeOnly DefaultTime = new(18, 0);
    private static readonly DateTimeOffset Noon = Local(2026, 10, 11, 12, 0);

    [Fact]
    public void Urgent_TurnsUrgencyOn_AndPreservesTheDeadline()
    {
        var deadline = Local(2026, 10, 20, 18, 0);
        var plan = Move(OrderGrouping.ByDeadline, OrderGrouping.Urgent, null, Order(deadline: deadline), Noon);

        var applied = Assert.IsType<DashboardMovePlan.Apply>(plan);
        Assert.Equal(deadline, applied.Deadline);
        Assert.True(applied.Urgent);
        Assert.Equal(WorkStates.InProduction, applied.WorkState);
        Assert.Equal("Updated urgency.", applied.Activity);
    }

    [Fact]
    public void Today_PreservesAFutureTime_AndClearsUrgency()
    {
        var plan = Move(OrderGrouping.ByDeadline, OrderGrouping.Today, null, Order(deadline: Local(2026, 10, 10, 18, 0), urgent: true), Noon);

        var applied = Assert.IsType<DashboardMovePlan.Apply>(plan);
        Assert.Equal(Local(2026, 10, 11, 18, 0), applied.Deadline);
        Assert.False(applied.Urgent);
        Assert.Equal("Updated deadline, urgency.", applied.Activity);
    }

    [Fact]
    public void Today_UsesTheCompanyDefault_WhenTheOrderHasNoDeadline()
    {
        var plan = Move(OrderGrouping.ByDeadline, OrderGrouping.Today, null, Order(), Noon);

        var applied = Assert.IsType<DashboardMovePlan.Apply>(plan);
        Assert.Equal(Local(2026, 10, 11, 18, 0), applied.Deadline);
        Assert.False(applied.Urgent);
    }

    [Fact]
    public void Today_AsksForARemainingTime_WhenThePreservedTimeHasPassed()
    {
        var evening = Local(2026, 10, 11, 19, 0);
        var plan = Move(OrderGrouping.ByDeadline, OrderGrouping.Today, null, Order(), evening);

        var rejected = Assert.IsType<DashboardMovePlan.Rejected>(plan);
        Assert.Equal(DashboardMove.RemainingTimeToday, rejected.Message);
    }

    [Fact]
    public void Today_AcceptsAConfirmedRemainingTime_AndRejectsOneThatWouldLeaveToday()
    {
        var evening = Local(2026, 10, 11, 19, 0);
        var accepted = Move(OrderGrouping.ByDeadline, OrderGrouping.Today, Local(2026, 10, 11, 20, 0), Order(), evening);
        var applied = Assert.IsType<DashboardMovePlan.Apply>(accepted);
        Assert.Equal(Local(2026, 10, 11, 20, 0), applied.Deadline);
        Assert.False(applied.Urgent);

        var yesterday = Move(OrderGrouping.ByDeadline, OrderGrouping.Today, Local(2026, 10, 10, 20, 0), Order(), evening);
        Assert.Equal(DashboardMove.StayInToday, Assert.IsType<DashboardMovePlan.Rejected>(yesterday).Message);

        var afterMidnight = Move(OrderGrouping.ByDeadline, OrderGrouping.Today, Local(2026, 10, 11, 23, 0), Order(), Local(2026, 10, 12, 0, 0));
        Assert.Equal(DashboardMove.StayInToday, Assert.IsType<DashboardMovePlan.Rejected>(afterMidnight).Message);
    }

    [Fact]
    public void Today_DoesNotReplaceATimeThatIsStillLaterToday()
    {
        var plan = Move(OrderGrouping.ByDeadline, OrderGrouping.Today, Local(2026, 10, 11, 16, 0), Order(deadline: Local(2026, 10, 10, 18, 0)), Noon);

        Assert.Equal(DashboardMove.KeepTodayTime, Assert.IsType<DashboardMovePlan.Rejected>(plan).Message);
    }

    [Fact]
    public void NextSevenAndLater_UseTheInclusiveLocalBoundaries()
    {
        Assert.IsType<DashboardMovePlan.Apply>(Move(OrderGrouping.ByDeadline, OrderGrouping.NextSevenDays, Local(2026, 10, 12, 0, 0), Order(), Noon));
        Assert.IsType<DashboardMovePlan.Apply>(Move(OrderGrouping.ByDeadline, OrderGrouping.NextSevenDays, Local(2026, 10, 18, 23, 59), Order(), Noon));
        Assert.Equal(
            DashboardMove.StayInNextSeven,
            Assert.IsType<DashboardMovePlan.Rejected>(Move(OrderGrouping.ByDeadline, OrderGrouping.NextSevenDays, Local(2026, 10, 19, 0, 0), Order(), Noon)).Message);
        Assert.Equal(
            DashboardMove.StayInNextSeven,
            Assert.IsType<DashboardMovePlan.Rejected>(Move(OrderGrouping.ByDeadline, OrderGrouping.NextSevenDays, null, Order(), Noon)).Message);

        var later = Assert.IsType<DashboardMovePlan.Apply>(Move(OrderGrouping.ByDeadline, OrderGrouping.Later, Local(2026, 10, 19, 0, 0), Order(urgent: true), Noon));
        Assert.False(later.Urgent);
        Assert.Equal(
            DashboardMove.StayInLater,
            Assert.IsType<DashboardMovePlan.Rejected>(Move(OrderGrouping.ByDeadline, OrderGrouping.Later, Local(2026, 10, 18, 23, 59), Order(), Noon)).Message);

        var drifted = Move(OrderGrouping.ByDeadline, OrderGrouping.Later, Local(2026, 10, 19, 0, 0), Order(), Local(2026, 10, 12, 0, 0));
        Assert.Equal(DashboardMove.StayInLater, Assert.IsType<DashboardMovePlan.Rejected>(drifted).Message);
    }

    [Fact]
    public void NoDeadline_ClearsTheDeadlineAndUrgency()
    {
        var plan = Move(OrderGrouping.ByDeadline, OrderGrouping.NoDeadline, null, Order(deadline: Local(2026, 10, 20, 18, 0), urgent: true), Noon);

        var applied = Assert.IsType<DashboardMovePlan.Apply>(plan);
        Assert.Null(applied.Deadline);
        Assert.False(applied.Urgent);
        Assert.Equal(WorkStates.InProduction, applied.WorkState);
    }

    [Fact]
    public void PastDeadline_RequiresATimeStrictlyBeforeNow_AndClearsUrgency()
    {
        var missing = Move(OrderGrouping.ByDeadline, OrderGrouping.PastDeadline, null, Order(urgent: true), Noon);
        Assert.Equal(DashboardMove.StayInPast, Assert.IsType<DashboardMovePlan.Rejected>(missing).Message);

        var equal = Move(OrderGrouping.ByDeadline, OrderGrouping.PastDeadline, Noon, Order(urgent: true), Noon);
        Assert.Equal(DashboardMove.StayInPast, Assert.IsType<DashboardMovePlan.Rejected>(equal).Message);

        var applied = Assert.IsType<DashboardMovePlan.Apply>(
            Move(OrderGrouping.ByDeadline, OrderGrouping.PastDeadline, Noon.AddSeconds(-1), Order(urgent: true), Noon));
        Assert.Equal(Noon.AddSeconds(-1), applied.Deadline);
        Assert.False(applied.Urgent);
        Assert.Equal(WorkStates.InProduction, applied.WorkState);
    }

    [Fact]
    public void SameGroup_ChangesNothing_EvenWhenADifferentTimeIsSent()
    {
        var today = Order(deadline: Local(2026, 10, 11, 18, 0));
        Assert.IsType<DashboardMovePlan.Unchanged>(Move(OrderGrouping.ByDeadline, OrderGrouping.Today, Local(2026, 10, 11, 15, 0), today, Noon));
        Assert.IsType<DashboardMovePlan.Unchanged>(Move(OrderGrouping.ByDeadline, OrderGrouping.Urgent, null, Order(urgent: true), Noon));
        Assert.IsType<DashboardMovePlan.Unchanged>(Move(OrderGrouping.ByStatus, WorkStates.InProduction, null, Order(), Noon));
    }

    [Fact]
    public void Status_ChangesOnlyTheWorkState()
    {
        var deadline = Local(2026, 10, 20, 18, 0);
        var plan = Move(OrderGrouping.ByStatus, WorkStates.OnHold, Local(2026, 10, 12, 9, 0), Order(deadline: deadline, urgent: true), Noon);

        var applied = Assert.IsType<DashboardMovePlan.Apply>(plan);
        Assert.Equal(WorkStates.OnHold, applied.WorkState);
        Assert.Equal(deadline, applied.Deadline);
        Assert.True(applied.Urgent);
        Assert.Equal("Updated work state.", applied.Activity);
    }

    [Theory]
    [InlineData(OrderGrouping.ByStatus, DerivedWorkStatus.AwaitingPayment, DashboardMove.AwaitingPayment)]
    [InlineData(OrderGrouping.ByDeadline, OrderGrouping.PaymentPending, DashboardMove.PaymentPending)]
    [InlineData(OrderGrouping.ByDeadline, WorkStates.InProduction, DashboardMove.ChooseTarget)]
    [InlineData(OrderGrouping.ByStatus, OrderGrouping.Today, DashboardMove.ChooseTarget)]
    public void ForbiddenTargets_AreRejected(string mode, string target, string message)
    {
        var rejected = Assert.IsType<DashboardMovePlan.Rejected>(Move(mode, target, Local(2026, 10, 10, 8, 0), Order(), Noon));
        Assert.Equal(message, rejected.Message);
    }

    [Fact]
    public void FinishedAndCancelledOrders_AreRejectedBeforeATargetIsApplied()
    {
        Assert.Equal(
            DashboardMove.FinishedWork,
            Assert.IsType<DashboardMovePlan.Rejected>(Move(OrderGrouping.ByStatus, WorkStates.OnHold, null, Order(finished: true), Noon)).Message);
        Assert.Equal(
            DashboardMove.CancelledWork,
            Assert.IsType<DashboardMovePlan.Rejected>(Move(OrderGrouping.ByDeadline, OrderGrouping.NoDeadline, null, Order(cancelled: true), Noon)).Message);
    }

    private static DashboardMovePlan Move(
        string mode,
        string target,
        DateTimeOffset? chosen,
        DashboardMoveOrder order,
        DateTimeOffset now) =>
        DashboardMove.Plan(mode, target, chosen, order, now, "Asia/Yerevan", DefaultTime);

    private static DashboardMoveOrder Order(
        DateTimeOffset? deadline = null,
        bool urgent = false,
        bool finished = false,
        bool cancelled = false,
        string? workState = null) => new(finished, cancelled, workState ?? (finished ? WorkStates.Pricing : WorkStates.InProduction), deadline, urgent);

    private static DateTimeOffset Local(int year, int month, int day, int hour, int minute) =>
        new(year, month, day, hour, minute, 0, TimeSpan.FromHours(4));
}
