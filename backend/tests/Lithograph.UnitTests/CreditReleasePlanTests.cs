using Lithograph.Domain.Modules.Finance;

namespace Lithograph.UnitTests;

public sealed class CreditReleasePlanTests
{
    private static readonly Guid Older = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private static readonly Guid Newer = Guid.Parse("00000000-0000-4000-8000-000000000002");

    private static readonly Guid Newest = Guid.Parse("00000000-0000-4000-8000-000000000003");

    [Fact]
    public void Releases_TheNewestPositivePosting_First_AndSplitsTheLastOne()
    {
        var releases = CreditReleasePlan.Releases(70_000m,
        [
            new EffectiveAllocation(Older, 30_000m, 1),
            new EffectiveAllocation(Newer, 50_000m, 4),
            new EffectiveAllocation(Newest, 40_000m, 9),
        ]);

        Assert.Equal([Newest, Newer], releases.Select(release => release.ReceiptId));
        Assert.Equal(40_000m, releases[0].Amount);
        Assert.Equal(30_000m, releases[1].Amount);
        Assert.Equal(9, releases[0].NewestPostingSequence);
        Assert.Equal(4, releases[1].NewestPostingSequence);
    }

    [Fact]
    public void Releases_UsesTheNewestPositiveSequence_NotALaterRelease()
    {
        var releases = CreditReleasePlan.Releases(10_000m,
        [
            new EffectiveAllocation(Older, 20_000m, 1),
            new EffectiveAllocation(Newer, 90_000m, 2),
        ]);

        var release = Assert.Single(releases);
        Assert.Equal(Newer, release.ReceiptId);
        Assert.Equal(10_000m, release.Amount);
    }

    [Fact]
    public void Releases_RejectsAnExcessTheAllocationsDoNotCover()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            CreditReleasePlan.Releases(50_000m, [new EffectiveAllocation(Older, 20_000m, 1)]));
        Assert.Equal("The allocations do not cover this price reduction.", error.Message);
    }
}
