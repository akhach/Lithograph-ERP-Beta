using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;

namespace Lithograph.UnitTests.Finance;

public sealed class AccountRulesTests
{
    [Fact]
    public void Balance_AddsSignedMovementsToTheOpeningOnce()
    {
        Assert.Equal(0m, AccountBalances.Current(0m));
        Assert.Equal(AccountRules.MaximumOpening, AccountBalances.Current(AccountRules.MaximumOpening));
        Assert.Equal(4_000m, AccountBalances.Current(5_000m, -1_000m));
        Assert.Equal(1_000m, AccountBalances.Current(0m, 1_000m));
        Assert.Equal(9_999_999_999_999_999m, AccountRules.MaximumBalance);
        Assert.Equal(1m, AccountRules.MinimumMovement);
        Assert.Equal(999_999_999_999m, AccountRules.MaximumMovement);
        Assert.Equal("business_date, posting_sequence", AccountRules.MovementOrder);
    }

    [Fact]
    public void AffectedBalance_RejectsALaterLowerBoundAndAnIntermediateUpperBound()
    {
        var belowZero = AccountBalances.FirstAffectedBreach(10_000m, 0m, -5_000m, [-9_000m, 100_000m]);
        Assert.Equal(-4_000m, belowZero);

        var aboveCeiling = AccountBalances.FirstAffectedBreach(
            9_999_999_999_999_000m,
            0m,
            2_000m,
            [-500_000m]);
        Assert.Equal(10_000_000_000_001_000m, aboveCeiling);
        Assert.True(aboveCeiling > AccountRules.MaximumBalance);

        Assert.Null(AccountBalances.FirstAffectedBreach(10_000m, 0m, -1_000m, [-9_000m, 100_000m]));
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("999999999999", true)]
    [InlineData("1", true)]
    [InlineData("-1", false)]
    [InlineData("1.5", false)]
    [InlineData("1.0", false)]
    [InlineData("01", false)]
    [InlineData("1000000000000", false)]
    [InlineData("", false)]
    [InlineData(" ", false)]
    public void OpeningAmount_AcceptsWholeDrumsThroughTheOpeningBound(string text, bool accepted)
    {
        if (!accepted)
        {
            var error = Assert.Throws<Application.Errors.RequestException>(() => AccountValidation.Normalize(Draft(text), new DateOnly(2026, 10, 16)));
            Assert.Equal("openingAmount", error.Errors!.Keys.Single());
            Assert.Contains("not rounded", error.Errors["openingAmount"][0], StringComparison.Ordinal);
            return;
        }

        var draft = AccountValidation.Normalize(Draft(text), new DateOnly(2026, 10, 16));
        Assert.Equal(decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture), draft.OpeningAmount);
        Assert.Equal(text, AccountValidation.FormatWhole(draft.OpeningAmount));
    }

    [Fact]
    public void OpeningDate_UsesTheCompanyTimeZoneAndRejectsAFutureDate()
    {
        var beforeMidnight = new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero);
        var afterMidnight = new DateTimeOffset(2026, 10, 16, 20, 0, 0, TimeSpan.Zero);
        Assert.Equal(new DateOnly(2026, 10, 16), AccountValidation.Today(beforeMidnight, "Asia/Yerevan"));
        Assert.Equal(new DateOnly(2026, 10, 17), AccountValidation.Today(afterMidnight, "Asia/Yerevan"));
        Assert.Equal(new DateOnly(2026, 10, 16), AccountValidation.Today(afterMidnight, "UTC"));
        Assert.Equal(new DateOnly(2026, 10, 16), AccountValidation.Today(beforeMidnight, null));

        var future = Assert.Throws<Application.Errors.RequestException>(() =>
            AccountValidation.Normalize(Draft("0", openingOn: "2026-10-17"), new DateOnly(2026, 10, 16)));
        Assert.Equal(AccountRules.FutureDateMessage, future.Errors!["openingOn"][0]);
        var today = AccountValidation.Normalize(Draft("0", openingOn: "2026-10-16"), new DateOnly(2026, 10, 16));
        Assert.Equal(new DateOnly(2026, 10, 16), today.OpeningOn);
    }

    [Fact]
    public void KindAndCurrency_StayCashOrBankAndAmd()
    {
        Assert.Equal("cash", AccountValidation.Normalize(Draft("0", kind: " cash "), new DateOnly(2026, 10, 16)).Kind);
        Assert.Equal("bank", AccountValidation.Normalize(Draft("0", kind: "bank"), new DateOnly(2026, 10, 16)).Kind);
        var currency = Assert.Throws<Application.Errors.RequestException>(() => AccountValidation.Normalize(Draft("0", currency: "USD"), new DateOnly(2026, 10, 16)));
        Assert.Equal("currency", currency.Errors!.Keys.Single());
        var kind = Assert.Throws<Application.Errors.RequestException>(() => AccountValidation.Normalize(Draft("0", kind: "wallet"), new DateOnly(2026, 10, 16)));
        Assert.Equal("kind", kind.Errors!.Keys.Single());
    }

    [Fact]
    public void Fingerprint_UsesTheNormalizedOpeningAndIgnoresPropertyOrder()
    {
        var today = new DateOnly(2026, 10, 16);
        var first = AccountValidation.Normalize(Draft("10", name: "  Desk cash  "), today);
        var second = AccountValidation.Normalize(new AccountInput("Desk cash", "cash", "AMD", "10", "2026-10-16", null), today);
        Assert.Equal(AccountValidation.Fingerprint(first), AccountValidation.Fingerprint(second));
        var changed = AccountValidation.Normalize(Draft("11"), today);
        Assert.NotEqual(AccountValidation.Fingerprint(first), AccountValidation.Fingerprint(changed));
    }

    [Fact]
    public void Permissions_CoverViewAndManagementAndLeavePostingOutOfTheCatalog()
    {
        var viewer = CallerOf(PermissionCatalog.ViewAccountsCode);
        var manager = CallerOf(PermissionCatalog.ViewAccountsCode, PermissionCatalog.ManageAccountsCode);
        var postingOnly = CallerOf(AccountRules.PostMovementsCode);
        Assert.True(AccountValidation.CanView(viewer));
        Assert.False(AccountValidation.CanManage(viewer));
        Assert.True(AccountValidation.CanManage(manager));
        Assert.False(AccountValidation.CanView(postingOnly));
        Assert.False(AccountValidation.CanNameEmployee(manager));
        Assert.True(AccountValidation.CanNameEmployee(CallerOf(PermissionCatalog.ViewEmployees.Code)));
        Assert.DoesNotContain(PermissionCatalog.All, definition => definition.Code == AccountRules.PostMovementsCode);
        Assert.True(PermissionCatalog.TransferBetweenAccounts.Enforced);
        Assert.Contains(PermissionCatalog.All, definition => definition.Code == PermissionCatalog.TransferBetweenAccountsCode);
        Assert.NotEqual(PermissionCatalog.TransferBetweenAccountsCode, PermissionCatalog.AgreePrice.Code);
        var transfer = CallerOf(PermissionCatalog.ViewAccountsCode, PermissionCatalog.TransferBetweenAccountsCode);
        Assert.True(TransferValidation.CanTransfer(transfer));
        Assert.False(TransferValidation.CanTransfer(viewer));
        Assert.False(TransferValidation.CanTransfer(manager));
        Assert.False(TransferValidation.CanTransfer(CallerOf(PermissionCatalog.TransferBetweenAccountsCode)));
        Assert.False(TransferValidation.CanTransfer(postingOnly));
    }

    [Fact]
    public void AccountLocks_OrderByAdvisoryKeyAndCollapseDuplicateKeys()
    {
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var ordered = FinanceAdvisoryLocks.Accounts(second, first, first, Guid.Empty);
        Assert.Equal(2, ordered.Count);
        Assert.Equal(
            ordered.Select(item => (item.Key1, item.Key2)).OrderBy(item => item.Key1).ThenBy(item => item.Key2).ToArray(),
            ordered.Select(item => (item.Key1, item.Key2)).ToArray());

        var seen = new Dictionary<int, Guid>();
        Guid? left = null;
        Guid? right = null;
        for (var index = 0; index < 300_000 && left is null; index++)
        {
            var id = Guid.NewGuid();
            var key = AdvisoryLockKeys.For(AdvisoryLockKeys.FinanceAccount, id).Key2;
            if (seen.TryGetValue(key, out var earlier))
            {
                left = earlier;
                right = id;
                break;
            }

            seen[key] = id;
        }

        Assert.NotNull(left);
        Assert.NotEqual(left, right);
        Assert.Single(FinanceAdvisoryLocks.Accounts(left!.Value, right!.Value));
    }

    [Fact]
    public void AccountLock_UsesTheFinanceAccountNamespace()
    {
        var id = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var account = FinanceAdvisoryLocks.Account(id);
        var obligation = FinanceAdvisoryLocks.Receivable(id);
        Assert.Equal(ModuleRank.Finance, account.ModuleRank);
        Assert.Equal(FinanceEntityOrder.Account, account.EntityOrder);
        Assert.Equal(AdvisoryLockKeys.FinanceAccount, account.Key1);
        Assert.NotEqual(obligation.Key1, account.Key1);
        Assert.NotEqual(obligation.EntityOrder, account.EntityOrder);
        var receipt = FinanceAdvisoryLocks.Receipt(id);
        Assert.True(account.EntityOrder < receipt.EntityOrder);
        Assert.True(receipt.EntityOrder < obligation.EntityOrder);
        Assert.Equal(AdvisoryLockKeys.FinanceReceipt, receipt.Key1);
    }

    private static AccountInput Draft(string amount, string? kind = "cash", string? currency = "AMD", string? openingOn = "2026-10-16", string? name = "Desk cash") =>
        new(name, kind, currency, amount, openingOn, null);

    private static Caller CallerOf(params string[] permissions) =>
        new(Guid.NewGuid(), "person", permissions.ToHashSet(StringComparer.Ordinal));
}
