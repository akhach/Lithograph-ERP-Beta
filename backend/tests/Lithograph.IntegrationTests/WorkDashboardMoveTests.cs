using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Work;

namespace Lithograph.IntegrationTests;

public sealed partial class WorkTests
{
    [Fact]
    public async Task DashboardMove_AppliesDeadlineTargets_AndRejectsAChoiceThatWouldChangeGroup()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        fixture.Factory.Clock.SetUtc(Local(2026, 10, 11, 12, 0));
        try
        {
            var urgent = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Keep the evening", deadline: Local(2026, 10, 20, 18, 30), urgent: false));
            var turnedOn = await MoveOkAsync(director, urgent.Id, urgent.Version, OrderGrouping.ByDeadline, OrderGrouping.Urgent);
            Assert.True(turnedOn.Changed);
            Assert.True(turnedOn.IsUrgent);
            Assert.Equal(Local(2026, 10, 20, 18, 30), turnedOn.Deadline);
            Assert.Equal(urgent.WorkState, turnedOn.WorkState);
            var urgentOrder = await GetOrderAsync(director, urgent.Id);
            Assert.Contains(urgentOrder.Activity, entry => entry.Summary == "Updated urgency.");

            var today = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Today from yesterday", deadline: Local(2026, 10, 10, 18, 0), urgent: true));
            var movedToday = await MoveOkAsync(director, today.Id, today.Version, OrderGrouping.ByDeadline, OrderGrouping.Today);
            Assert.Equal(Local(2026, 10, 11, 18, 0), movedToday.Deadline);
            Assert.False(movedToday.IsUrgent);
            Assert.Equal(today.WorkState, movedToday.WorkState);

            var open = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "No deadline yet"));
            fixture.Factory.Clock.SetUtc(Local(2026, 10, 11, 19, 0));
            var needsTime = await MoveErrorAsync(director, open.Id, open.Version, OrderGrouping.ByDeadline, OrderGrouping.Today, null);
            Assert.Equal(DashboardMove.RemainingTimeToday, needsTime.Errors!["deadline"].Single());
            Assert.Null((await GetOrderAsync(director, open.Id)).Deadline);

            var chosen = await MoveOkAsync(director, open.Id, open.Version, OrderGrouping.ByDeadline, OrderGrouping.Today, Local(2026, 10, 11, 20, 0));
            Assert.Equal(Local(2026, 10, 11, 20, 0), chosen.Deadline);
            Assert.False(chosen.IsUrgent);

            fixture.Factory.Clock.SetUtc(Local(2026, 10, 11, 12, 0));
            var ranged = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Range", urgent: true));
            var entered = await MoveOkAsync(director, ranged.Id, ranged.Version, OrderGrouping.ByDeadline, OrderGrouping.NextSevenDays, Local(2026, 10, 12, 0, 0));
            Assert.Equal(Local(2026, 10, 12, 0, 0), entered.Deadline);
            var outside = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Outside"));
            var tooLate = await MoveErrorAsync(director, outside.Id, outside.Version, OrderGrouping.ByDeadline, OrderGrouping.NextSevenDays, Local(2026, 10, 19, 0, 0));
            Assert.Equal(DashboardMove.StayInNextSeven, tooLate.Errors!["deadline"].Single());
            Assert.Null((await GetOrderAsync(director, outside.Id)).Deadline);

            var laterOrder = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Later", urgent: true));
            var later = await MoveOkAsync(director, laterOrder.Id, laterOrder.Version, OrderGrouping.ByDeadline, OrderGrouping.Later, Local(2026, 10, 19, 0, 0));
            Assert.False(later.IsUrgent);
            fixture.Factory.Clock.SetUtc(Local(2026, 10, 12, 0, 0));
            var drifted = await MoveErrorAsync(director, later.Id, later.Version, OrderGrouping.ByDeadline, OrderGrouping.Later, Local(2026, 10, 19, 0, 0));
            Assert.Equal(DashboardMove.StayInLater, drifted.Errors!["deadline"].Single());
            Assert.Equal(Local(2026, 10, 19, 0, 0), (await GetOrderAsync(director, later.Id)).Deadline);

            fixture.Factory.Clock.SetUtc(Local(2026, 10, 11, 12, 0));
            var cleared = await MoveOkAsync(director, later.Id, later.Version + 0, OrderGrouping.ByDeadline, OrderGrouping.NoDeadline);
            var clearedOrder = await GetOrderAsync(director, later.Id);
            Assert.Null(cleared.Deadline);
            Assert.False(cleared.IsUrgent);
            Assert.Equal(clearedOrder.Version, cleared.Version);

            var past = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Past", urgent: true));
            var notPast = await MoveErrorAsync(director, past.Id, past.Version, OrderGrouping.ByDeadline, OrderGrouping.PastDeadline, Local(2026, 10, 11, 12, 0));
            Assert.Equal(DashboardMove.StayInPast, notPast.Errors!["deadline"].Single());
            var becamePast = await MoveOkAsync(director, past.Id, past.Version, OrderGrouping.ByDeadline, OrderGrouping.PastDeadline, Local(2026, 10, 11, 11, 59));
            Assert.False(becamePast.IsUrgent);
            Assert.True((await GetOrderAsync(director, past.Id)).IsUrgent == false);

            var same = await MoveOkAsync(director, becamePast.Id, becamePast.Version, OrderGrouping.ByDeadline, OrderGrouping.PastDeadline, Local(2026, 10, 11, 8, 0));
            Assert.False(same.Changed);
            Assert.Equal(becamePast.Version, same.Version);
            Assert.Equal(1, (await GetOrderAsync(director, past.Id)).Activity.Count(entry => entry.Summary.Contains("deadline", StringComparison.Ordinal)));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task DashboardMove_ChangesOnlyWorkStatus_AndRejectsPaymentTargets()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var deadline = Local(2026, 10, 20, 18, 0);
        var created = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Status only", deadline: deadline, urgent: true, quantity: 4));
        var described = await UpdateOrderAsync(director, created with { Description = "Keep this note" }, created.Title);
        Assert.Equal("Keep this note", described.Description);

        var moved = await MoveOkAsync(director, described.Id, described.Version, OrderGrouping.ByStatus, WorkStates.OnHold, deadline);
        Assert.Equal(WorkStates.OnHold, moved.WorkState);
        Assert.True(moved.IsUrgent);
        Assert.Equal(deadline, moved.Deadline);
        var saved = await GetOrderAsync(director, described.Id);
        Assert.Equal("Keep this note", saved.Description);
        Assert.Equal(created.Title, saved.Title);
        Assert.Equal(4, saved.Quantity);
        Assert.Contains(saved.Activity, entry => entry.Summary == "Updated work state.");
        Assert.DoesNotContain(saved.Activity, entry => entry.Summary.Contains("deadline", StringComparison.Ordinal));

        var awaiting = await MoveErrorAsync(director, saved.Id, saved.Version, OrderGrouping.ByStatus, DerivedWorkStatus.AwaitingPayment);
        Assert.Equal(DashboardMove.AwaitingPayment, awaiting.Errors!["target"].Single());
        var pending = await MoveErrorAsync(director, saved.Id, saved.Version, OrderGrouping.ByDeadline, OrderGrouping.PaymentPending);
        Assert.Equal(DashboardMove.PaymentPending, pending.Errors!["target"].Single());
        Assert.Equal(WorkStates.OnHold, (await GetOrderAsync(director, saved.Id)).WorkState);
    }

    [Fact]
    public async Task DashboardMove_RejectsProjectsFinishedCancelledOrdersAndReaders()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var project = await CreateProjectAsync(director, company.Id, "Catalog", null, null);
        var finished = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Finished"));
        finished = await FinishOrderAsync(director, finished.Id, finished.Version, string.Empty);
        var cancelled = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Cancelled"));
        cancelled = await CancelOrderAsync(director, cancelled.Id, cancelled.Version, "Stopped");
        var open = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Open"));

        Assert.Equal(HttpStatusCode.NotFound, (await MoveRawAsync(director, project.Id, project.Version, OrderGrouping.ByStatus, WorkStates.OnHold)).StatusCode);
        var finishedError = await MoveErrorAsync(director, finished.Id, finished.Version, OrderGrouping.ByStatus, WorkStates.OnHold);
        Assert.Equal(DashboardMove.FinishedWork, finishedError.Errors!["orderId"].Single());
        var cancelledError = await MoveErrorAsync(director, cancelled.Id, cancelled.Version, OrderGrouping.ByDeadline, OrderGrouping.NoDeadline);
        Assert.Equal(DashboardMove.CancelledWork, cancelledError.Errors!["orderId"].Single());

        var viewId = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
        var createId = await PermissionIdAsync(director, PermissionCatalog.CreateWorkCode);
        await CreateUserAsync(director, "move-viewer", [await CreateRoleAsync(director, "Move viewer", [viewId])]);
        await CreateUserAsync(director, "move-maker", [await CreateRoleAsync(director, "Move maker", [createId])]);
        using var viewer = await SignedInAsync("move-viewer");
        using var maker = await SignedInAsync("move-maker");
        using var anonymous = fixture.Factory.CreateClient();
        await AuthClient.AssertErrorAsync(
            await MoveRawAsync(viewer, open.Id, open.Version, OrderGrouping.ByStatus, WorkStates.Pricing),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(
            await MoveRawAsync(maker, open.Id, open.Version, OrderGrouping.ByStatus, WorkStates.Pricing),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(
            await MoveRawAsync(anonymous, open.Id, open.Version, OrderGrouping.ByStatus, WorkStates.Pricing),
            HttpStatusCode.Unauthorized,
            ErrorCodes.Unauthenticated);
        Assert.Equal(WorkStates.NeedsClarification, (await GetOrderAsync(director, open.Id)).WorkState);
    }

    [Fact]
    public async Task DashboardMove_StaleVersionKeepsTheOtherEdit_AndDoesNotDuplicateActivity()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var created = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Original", deadline: Local(2026, 10, 20, 18, 0)));
        var revised = await UpdateOrderAsync(director, created, "Revised");

        var stale = await MoveErrorAsync(director, created.Id, created.Version, OrderGrouping.ByDeadline, OrderGrouping.Urgent, expectedStatus: HttpStatusCode.Conflict, code: ErrorCodes.ConcurrencyConflict);
        Assert.Equal("This record was changed by someone else. Reload and try again.", stale.Message);
        var kept = await GetOrderAsync(director, created.Id);
        Assert.Equal("Revised", kept.Title);
        Assert.False(kept.IsUrgent);
        Assert.Equal(revised.Version, kept.Version);

        var moved = await MoveOkAsync(director, kept.Id, kept.Version, OrderGrouping.ByDeadline, OrderGrouping.Urgent);
        var replay = await MoveRawAsync(director, kept.Id, kept.Version, OrderGrouping.ByDeadline, OrderGrouping.Urgent);
        await AuthClient.AssertErrorAsync(replay, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        var once = await GetOrderAsync(director, created.Id);
        Assert.True(once.IsUrgent);
        Assert.Equal(moved.Version, once.Version);
        Assert.Equal(1, once.Activity.Count(entry => entry.Summary == "Updated urgency."));
        Assert.Equal("Revised", once.Title);
    }

    private static async Task<MoveBody> MoveOkAsync(
        HttpClient client,
        Guid orderId,
        int version,
        string mode,
        string target,
        DateTimeOffset? deadline = null)
    {
        var response = await MoveRawAsync(client, orderId, version, mode, target, deadline);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MoveBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<ErrorBody> MoveErrorAsync(
        HttpClient client,
        Guid orderId,
        int version,
        string mode,
        string target,
        DateTimeOffset? deadline = null,
        HttpStatusCode expectedStatus = HttpStatusCode.BadRequest,
        string code = ErrorCodes.ValidationFailed) =>
        await AuthClient.AssertErrorAsync(await MoveRawAsync(client, orderId, version, mode, target, deadline), expectedStatus, code);

    private static Task<HttpResponseMessage> MoveRawAsync(
        HttpClient client,
        Guid orderId,
        int version,
        string mode,
        string target,
        DateTimeOffset? deadline = null) =>
        AuthClient.SendAsync(client, HttpMethod.Post, $"/api/work/orders/{orderId}/move", new { version, mode, target, deadline });

    private sealed record MoveBody(Guid Id, int Version, DateTimeOffset? Deadline, bool IsUrgent, string WorkState, bool Changed);
}
