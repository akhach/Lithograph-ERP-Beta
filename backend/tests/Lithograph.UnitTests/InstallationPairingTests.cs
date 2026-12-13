using Lithograph.Infrastructure;

namespace Lithograph.UnitTests;

public sealed class InstallationPairingTests
{
    internal const string A = "11111111-1111-4111-8111-11111111111a";
    internal const string B = "11111111-1111-4111-8111-11111111111b";
    private const string C = "11111111-1111-4111-8111-11111111111c";

    [Fact]
    public void IdentityHasValueEqualityWithoutPrintingTheIdentifier()
    {
        var first = InstallationIdentity.Parse(A);
        var second = InstallationIdentity.Parse(A);
        Assert.NotNull(first);
        Assert.NotSame(first, second);
        Assert.Equal(first, second);
        Assert.NotEqual(first, InstallationIdentity.Parse(B));
        Assert.DoesNotContain(A, first.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData(" " + A)]
    [InlineData(A + "\n")]
    [InlineData(A + "\0")]
    [InlineData("{" + A + "}")]
    [InlineData("1111111111114111811111111111111a")]
    [InlineData("11111111-1111-4111-8111-11111111111A")]
    [InlineData("lithograph_beta_office")]
    [InlineData("1")]
    public void InvalidTextCannotMatchEvenWhenAllThreeAgree(string? text)
    {
        Assert.Null(InstallationIdentity.Parse(text));
        var invalid = IdentityRead.FromValues(text);
        Assert.False(InstallationPairing.Compare(invalid, invalid, invalid).Matches);
    }

    [Theory]
    [InlineData(A, A, A, true)]
    [InlineData(B, B, B, true)]
    [InlineData(A, A, B, false)]
    [InlineData(A, B, A, false)]
    [InlineData(A, B, B, false)]
    [InlineData(B, A, A, false)]
    [InlineData(A, B, C, false)]
    public void AllThreeMustMatchProtectedConfiguration(string expected, string database, string artwork, bool matches)
    {
        var result = InstallationPairing.Compare(
            IdentityRead.FromValues(expected), IdentityRead.FromValues(database), IdentityRead.FromValues(artwork));
        Assert.Equal(matches, result.Matches);
        Assert.Equal(matches ? PairingIssue.None : PairingIssue.Mismatch, result.Issue);
        Assert.DoesNotContain(expected, result.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void EverySourceMustSupplyExactlyOneValidIdentity()
    {
        Assert.False(default(PairingResult).Matches);
        Assert.False(InstallationPairing.Compare(default, default, default).Matches);
        var valid = IdentityRead.FromValues(A);
        (IdentityRead Read, PairingIssue Issue)[] rejected =
        [
            (default, PairingIssue.Missing),
            (IdentityRead.FromValues(), PairingIssue.Missing),
            (IdentityRead.Unavailable, PairingIssue.Unavailable),
            (IdentityRead.Failed, PairingIssue.ReadFailed),
            (IdentityRead.FromValues("invalid"), PairingIssue.Invalid),
            (IdentityRead.FromValues(A, B), PairingIssue.Ambiguous),
            (IdentityRead.FromValues(A, A), PairingIssue.Ambiguous),
            (IdentityRead.FromValues(null, A), PairingIssue.Ambiguous),
        ];
        foreach (var (read, issue) in rejected)
        {
            Assert.Null(read.Identity);
            Assert.Equal(new PairingResult(PairingStage.ConfigurationIdentity, issue), InstallationPairing.Compare(read, valid, valid));
            Assert.Equal(new PairingResult(PairingStage.DatabaseIdentity, issue), InstallationPairing.Compare(valid, read, valid));
            Assert.Equal(new PairingResult(PairingStage.ArtworkIdentity, issue), InstallationPairing.Compare(valid, valid, read));
        }
    }
}
