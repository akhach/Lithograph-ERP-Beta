using Lithograph.Domain.Modules.Company;

namespace Lithograph.UnitTests.Company;

public sealed class CompanyRulesTests
{
    [Fact]
    public void Defaults_MatchTheStartingBrand()
    {
        Assert.True(CompanyRules.TryNormalize(
            "  Lithograph  ",
            "#000032",
            "ff3700".Insert(0, "#").ToLowerInvariant(),
            " Asia/Yerevan ",
            "18:00:00",
            null,
            1,
            out var fields,
            out var errors));

        Assert.Empty(errors);
        Assert.Equal(CompanyRules.DefaultName, fields.Name);
        Assert.Equal(CompanyRules.DefaultPrimary, fields.PrimaryColor);
        Assert.Equal(CompanyRules.DefaultAccent, fields.AccentColor);
        Assert.Equal(CompanyRules.DefaultTimeZone, fields.TimeZone);
        Assert.Equal(CompanyRules.DefaultDeadline, fields.DefaultDeadline);
        Assert.Equal("18:00", CompanyRules.FormatDeadline(fields.DefaultDeadline));
        Assert.Null(fields.LogoFileId);
    }

    [Theory]
    [InlineData("#FFF")]
    [InlineData("rgb(0,0,0)")]
    [InlineData("#000032FF")]
    [InlineData("#GG0000")]
    [InlineData("000032")]
    public void Colors_RejectAnythingOtherThanSixHexDigits(string color)
    {
        Assert.False(CompanyRules.TryNormalize("Lithograph", color, CompanyRules.DefaultAccent, CompanyRules.DefaultTimeZone, "18:00", null, 1, out _, out var errors));
        Assert.Equal("Enter a color as #RRGGBB.", errors["primaryColor"].Single());
    }

    [Fact]
    public void InvalidNameZoneAndDeadline_AreReportedTogether()
    {
        var name = new string('A', 20) + "\n" + "Press";
        Assert.False(CompanyRules.TryNormalize(name, CompanyRules.DefaultPrimary, CompanyRules.DefaultAccent, "Not/AZone", "24:00", Guid.Empty, 0, out _, out var errors));

        Assert.Equal("The company name cannot include control characters.", errors["name"].Single());
        Assert.Equal("Enter an IANA time zone, such as Asia/Yerevan.", errors["timeZone"].Single());
        Assert.Equal("Enter a time as HH:mm.", errors["defaultDeadline"].Single());
        Assert.Equal("Choose an image.", errors["logoFileId"].Single());
        Assert.Equal("Reload the settings and try again.", errors["version"].Single());
    }

    [Fact]
    public void LongName_IsRejected_AndTwoHundredCharactersAreKept()
    {
        var kept = new string('Ա', 200);
        Assert.True(CompanyRules.TryNormalize(kept, CompanyRules.DefaultPrimary, CompanyRules.DefaultAccent, "UTC", "18:00", null, 1, out var fields, out _));
        Assert.Equal(kept, fields.Name);

        Assert.False(CompanyRules.TryNormalize(kept + "x", CompanyRules.DefaultPrimary, CompanyRules.DefaultAccent, "UTC", "18:00", null, 1, out _, out var errors));
        Assert.Equal("The company name can be at most 200 characters.", errors["name"].Single());
    }

    [Fact]
    public void EmptyName_IsRejected()
    {
        Assert.False(CompanyRules.TryNormalize("   ", CompanyRules.DefaultPrimary, CompanyRules.DefaultAccent, "UTC", "09:30", null, 1, out _, out var errors));
        Assert.Equal("Enter the company name.", errors["name"].Single());
    }

    [Fact]
    public void AsiaYerevan_IsAKnownTimeZone()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(CompanyRules.DefaultTimeZone);
        Assert.Equal(CompanyRules.DefaultTimeZone, zone.Id);
    }
}
