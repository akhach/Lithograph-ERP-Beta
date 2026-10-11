using System.Globalization;
using Lithograph.Domain.Modules.Work;

namespace Lithograph.UnitTests.Work;

public sealed class WorkRulesTests
{
    [Theory]
    [InlineData("2026-12-31T19:59:00Z", "Asia/Yerevan", 2026)]
    [InlineData("2026-12-31T20:00:00Z", "Asia/Yerevan", 2027)]
    [InlineData("2026-12-31T21:00:00Z", "Asia/Yerevan", 2027)]
    [InlineData("2026-12-31T21:00:00Z", "UTC", 2026)]
    public void ReferenceYear_FollowsTheConfiguredTimeZone(string instant, string timeZone, int year)
    {
        Assert.Equal(year, ReferenceNumbers.Year(DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture), timeZone));
    }

    [Fact]
    public void ReferenceFormat_StartsAtOneAndPadsSixDigits()
    {
        Assert.Equal("ORD-2026-000001", ReferenceNumbers.Format(ReferenceNumbers.OrderPrefix, 2026, ReferenceNumbers.First));
        Assert.Equal("PRJ-2027-000001", ReferenceNumbers.Format(ReferenceNumbers.ProjectPrefix, 2027, ReferenceNumbers.First));
    }

    [Fact]
    public void Description_AllowsLineBreaksAndRejectsOtherControlCharacters()
    {
        Assert.True(WorkText.IsDescription("Հայերեն\nEnglish paragraph."));
        Assert.True(WorkText.IsDescription("Line one\r\nLine two"));
        Assert.False(WorkText.IsDescription("Hidden\u0000text"));
        Assert.False(WorkText.IsDescription(new string('a', WorkText.DescriptionMax + 1)));
    }

    [Fact]
    public void FolderLinks_KeepPathAndFilenameSeparate()
    {
        Assert.True(FolderRules.TryClean(
            [("Artwork", @"\\SERVER\Orders\2026-0148", "reception-cut.cdr"), ("Proofs", @"D:\Jobs\Proofs", "  ")],
            out var slots,
            out var error));
        Assert.Equal(string.Empty, error);
        Assert.Equal(@"\\SERVER\Orders\2026-0148", slots[0].FolderPath);
        Assert.Equal("reception-cut.cdr", slots[0].FileName);
        Assert.Null(slots[1].FileName);
        Assert.False(slots[0].FolderPath.EndsWith(slots[0].FileName!, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("notes/file.cdr")]
    [InlineData(@"notes\file.cdr")]
    public void FolderLinks_RejectAFilenameThatIsAPath(string fileName)
    {
        Assert.False(FolderRules.TryClean([("Artwork", @"D:\Jobs", fileName)], out _, out var error));
        Assert.Equal("Enter a file name without a folder path.", error);
    }

    [Fact]
    public void FolderLinks_RejectTooManyAndControlCharacters()
    {
        var tooMany = Enumerable.Range(0, FolderRules.MaxCount + 1)
            .Select(index => ((string?)($"Link {index}"), (string?)@"D:\Jobs", (string?)null))
            .ToArray();
        Assert.False(FolderRules.TryClean(tooMany, out _, out var countError));
        Assert.Contains("20", countError, StringComparison.Ordinal);
        Assert.False(FolderRules.TryClean([("Artwork", "D:\\Jobs\ncalc", null)], out _, out var controlError));
        Assert.Equal("Enter a folder path.", controlError);
    }

    [Fact]
    public void ReopenTarget_IsInProduction()
    {
        Assert.Equal(WorkStates.InProduction, WorkText.ReopenTargetState);
    }

    [Theory]
    [InlineData(false, false, true, "pricing", SettlementStates.Unavailable, DerivedWorkStatus.Cancelled)]
    [InlineData(false, false, false, "pricing", SettlementStates.Unavailable, "pricing")]
    [InlineData(false, false, false, null, SettlementStates.Unavailable, DerivedWorkStatus.Open)]
    [InlineData(true, true, false, "pricing", SettlementStates.NotApplicable, DerivedWorkStatus.Finished)]
    [InlineData(false, true, false, "pricing", SettlementStates.Unavailable, DerivedWorkStatus.AwaitingPayment)]
    [InlineData(false, true, false, "pricing", SettlementStates.Outstanding, DerivedWorkStatus.AwaitingPayment)]
    [InlineData(false, true, false, "pricing", SettlementStates.NotApplicable, DerivedWorkStatus.Finished)]
    [InlineData(false, true, false, "pricing", SettlementStates.Settled, DerivedWorkStatus.Completed)]
    public void DerivedStatus_UnavailableNeverCompletes(bool child, bool finished, bool cancelled, string? workState, string settlement, string expected)
    {
        Assert.Equal(expected, DerivedWorkStatus.For(child, finished, cancelled, workState, settlement));
    }

    [Theory]
    [InlineData(false, false, false, SettlementStates.Unavailable, true)]
    [InlineData(true, false, false, SettlementStates.NotApplicable, true)]
    [InlineData(false, true, false, SettlementStates.Unavailable, true)]
    [InlineData(false, true, false, SettlementStates.Outstanding, true)]
    [InlineData(false, true, false, SettlementStates.Settled, false)]
    [InlineData(true, true, false, SettlementStates.NotApplicable, false)]
    [InlineData(false, true, true, SettlementStates.Unavailable, false)]
    public void InProgress_KeepsUnpaidFinishedStandaloneOrders(bool child, bool finished, bool cancelled, string settlement, bool expected)
    {
        Assert.Equal(expected, OrderListing.CountsAsInProgress(child, finished, cancelled, settlement));
    }

    [Fact]
    public void TeamRules_AllowOneOwnerAndOneAssignee_AndRejectDuplicates()
    {
        var owner = Guid.NewGuid();
        var assignee = Guid.NewGuid();
        Assert.True(TeamRules.TryValidate(
            [new TeamSlot(TeamRoles.Owner, owner), new TeamSlot(TeamRoles.Assignee, assignee), new TeamSlot(TeamRoles.Participant, owner)],
            out _));

        Assert.False(TeamRules.TryValidate(
            [new TeamSlot(TeamRoles.Owner, owner), new TeamSlot(TeamRoles.Owner, assignee)],
            out var owners));
        Assert.Equal("An order or project can have one owner and one assignee.", owners);

        Assert.False(TeamRules.TryValidate(
            [new TeamSlot(TeamRoles.Participant, owner), new TeamSlot(TeamRoles.Participant, owner)],
            out var duplicate));
        Assert.Equal("Each person can be assigned to a role only once.", duplicate);

        Assert.False(TeamRules.TryValidate([new TeamSlot("lead", owner)], out var role));
        Assert.Equal("Choose a team role.", role);
    }

    [Fact]
    public void ImageLimit_UsesTheSuppliedCap_NotTheFolderLinkCap()
    {
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
        Assert.False(ImageRules.TryClean(ids, 2, out _, out var error));
        Assert.Equal("An order or project can have at most 2 images.", error);
        Assert.Equal(20, ImageRules.DefaultMaxCount);
        Assert.True(ImageRules.TryClean(ids, out var cleaned, out var none));
        Assert.Equal(string.Empty, none);
        Assert.Equal(ids, cleaned);
    }

    [Fact]
    public void ChecklistRules_AssignSiblingOrder_AndKeepCompletionIndependent()
    {
        var parent = Guid.NewGuid();
        var child = Guid.NewGuid();
        var sibling = Guid.NewGuid();
        var employee = Guid.NewGuid();
        Assert.True(ChecklistRules.TryClean(
            [
                Item(parent, null, "Prepare", false, "Note\nline", @"\\SERVER\Jobs", "cover.cdr", [employee]),
                Item(sibling, null, "Pack", true),
                Item(child, parent, "Proof", false),
            ],
            out var slots,
            out var error));
        Assert.Equal(string.Empty, error);
        Assert.Equal([0, 1], slots.Where(slot => slot.ParentId is null).Select(slot => slot.SortOrder).ToArray());
        Assert.Equal(0, slots.Single(slot => slot.Id == child).SortOrder);
        Assert.False(slots.Single(slot => slot.Id == parent).Completed);
        Assert.True(slots.Single(slot => slot.Id == sibling).Completed);
        Assert.Equal("Note\nline", slots[0].Notes);
        Assert.Equal([employee], slots[0].EmployeeIds);
    }

    [Theory]
    [InlineData("self")]
    [InlineData("cycle")]
    [InlineData("missing-parent")]
    [InlineData("duplicate-person")]
    [InlineData("file-slash")]
    [InlineData("depth")]
    [InlineData("count")]
    public void ChecklistRules_RejectInvalidTrees(string kind)
    {
        var root = Guid.NewGuid();
        var other = Guid.NewGuid();
        var person = Guid.NewGuid();
        var items = kind switch
        {
            "self" => new[] { Item(root, root, "Loop") },
            "cycle" => new[] { Item(root, other, "A"), Item(other, root, "B") },
            "missing-parent" => new[] { Item(root, Guid.NewGuid(), "Orphan") },
            "duplicate-person" => new[] { Item(root, null, "Once", employees: [person, person]) },
            "file-slash" => new[] { Item(root, null, "File", fileName: @"art\cover.cdr") },
            "depth" => DepthChain(ChecklistRules.MaxDepth + 1),
            "count" => Enumerable.Range(0, ChecklistRules.MaxItems + 1).Select(_ => Item(Guid.NewGuid(), null, "Row")).ToArray(),
            _ => throw new InvalidOperationException(kind),
        };

        Assert.False(ChecklistRules.TryClean(items, out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    private static ChecklistInput Item(
        Guid id,
        Guid? parent,
        string text,
        bool completed = false,
        string? notes = null,
        string? path = null,
        string? fileName = null,
        Guid[]? employees = null) =>
        new(id, parent, text, completed, notes, path, fileName, employees);

    private static ChecklistInput[] DepthChain(int levels)
    {
        var items = new ChecklistInput[levels];
        Guid? parent = null;
        for (var index = 0; index < levels; index++)
        {
            var id = Guid.NewGuid();
            items[index] = Item(id, parent, $"Level {index + 1}");
            parent = id;
        }

        return items;
    }
}
