using Lithograph.IntegrationTests.Infrastructure;

namespace Lithograph.IntegrationTests;

public sealed class TestDatabaseGuardTests
{
    private const string TestTarget = "Host=localhost;Port=5432;Database=lithograph_beta_test;Username=beta_test";
    private const string DevelopmentTarget = "Host=localhost;Port=5432;Database=lithograph_beta_dev;Username=beta_dev";

    [Theory]
    [InlineData(null, null)]
    [InlineData(null, "Testing")]
    [InlineData("Testing", "Office")]
    [InlineData("Office", "Testing")]
    [InlineData("Testing", "Development")]
    [InlineData("testing", null)]
    [InlineData(null, "Testing ")]
    public void MissingOrConflictingFixtureHost_IsRefused(string? aspNetCore, string? dotNet) =>
        Assert.Throws<UnsafeTestDatabaseException>(() => TestDatabaseGuard.RequireTestingProcess(aspNetCore, dotNet));

    [Fact]
    public void ExactTestDatabase_InTestingEnvironment_IsApproved()
    {
        Assert.Equal("Testing", TestDatabaseGuard.RequireTestingProcess("Testing", "Testing"));
        Assert.Equal("Testing", TestDatabaseGuard.RequireTestingProcess("Testing", null));
        Assert.Equal(TestTarget, TestDatabaseGuard.Approve("Testing", TestTarget, DevelopmentTarget));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    [InlineData("Office")]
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
    [InlineData("lithograph_beta_office")]
    [InlineData("LITHOGRAPH_BETA_TEST")]
    [InlineData("lithograph_beta_rehearsal")]
    [InlineData("lithograph_beta_rehearsal_restore")]
    [InlineData("LITHOGRAPH_BETA_REHEARSAL")]
    public void AnyDatabaseOtherThanTheExactTestName_IsRefused(string database)
    {
        Assert.Throws<UnsafeTestDatabaseException>(() =>
            TestDatabaseGuard.Approve("Testing", $"Host=localhost;Database={database};Username=beta_test", null));
    }

    [Theory]
    [InlineData("Username=lithograph_beta_office_app")]
    [InlineData("Options=-c role=lithograph_beta_office_app")]
    public void ExactTestDatabaseWithOfficeLogin_IsRefused(string overrideSetting)
    {
        var error = Assert.Throws<UnsafeTestDatabaseException>(() => TestDatabaseGuard.Approve(
            "Testing", $"{TestTarget};{overrideSetting};Password=synthetic-sentinel", DevelopmentTarget));
        Assert.DoesNotContain("synthetic-sentinel", error.Message, StringComparison.Ordinal);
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
