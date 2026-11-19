using Lithograph.IntegrationTests.Infrastructure;

namespace Lithograph.IntegrationTests;

public sealed class TestDatabaseGuardTests
{
    private const string TestTarget = "Host=localhost;Port=5432;Database=lithograph_beta_test;Username=beta_test";
    private const string DevelopmentTarget = "Host=localhost;Port=5432;Database=lithograph_beta_dev;Username=beta_dev";

    [Fact]
    public void ExactTestDatabase_InTestingEnvironment_IsApproved()
    {
        Assert.Equal(TestTarget, TestDatabaseGuard.Approve("Testing", TestTarget, DevelopmentTarget));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    [InlineData("testing")]
    [InlineData("")]
    public void NonTestingEnvironment_IsRefused(string environment)
    {
        Assert.Throws<UnsafeTestDatabaseException>(() => TestDatabaseGuard.Approve(environment, TestTarget, null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void MissingSeparateTestSetting_IsReportedAsNotConfigured(string? testConnection)
    {
        Assert.Throws<TestDatabaseNotConfiguredException>(() => TestDatabaseGuard.Approve("Testing", testConnection, DevelopmentTarget));
    }

    [Theory]
    [InlineData("lithograph_beta_dev")]
    [InlineData("LITHOGRAPH_BETA_DEV")]
    [InlineData("lithograph_beta_dev_test")]
    [InlineData("lithograph_test")]
    [InlineData("postgres")]
    [InlineData("LITHOGRAPH_BETA_TEST")]
    [InlineData("lithograph_beta_rehearsal")]
    [InlineData("lithograph_beta_rehearsal_restore")]
    [InlineData("LITHOGRAPH_BETA_REHEARSAL")]
    public void AnyDatabaseOtherThanTheExactTestName_IsRefused(string database)
    {
        Assert.Throws<UnsafeTestDatabaseException>(() =>
            TestDatabaseGuard.Approve("Testing", $"Host=localhost;Database={database};Username=beta_test", null));
    }

    [Fact]
    public void TestSettingIdenticalToApplicationSetting_IsRefused()
    {
        Assert.Throws<UnsafeTestDatabaseException>(() => TestDatabaseGuard.Approve("Testing", TestTarget, TestTarget));
    }

    [Fact]
    public void ApplicationSettingPointingAtTheSameDatabase_IsRefused()
    {
        const string sameTargetDifferentUser = "Host=LOCALHOST;Port=5432;Database=lithograph_beta_test;Username=someone_else";

        Assert.Throws<UnsafeTestDatabaseException>(() => TestDatabaseGuard.Approve("Testing", TestTarget, sameTargetDifferentUser));
    }

    [Fact]
    public void UnparseableTestSetting_IsRefused()
    {
        Assert.Throws<UnsafeTestDatabaseException>(() => TestDatabaseGuard.Approve("Testing", "NotAKeyword=1", null));
    }
}
