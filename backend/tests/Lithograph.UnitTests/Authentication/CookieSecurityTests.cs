using Lithograph.Api.Authentication;
using Lithograph.Infrastructure.Rehearsal;
using Microsoft.AspNetCore.Http;

namespace Lithograph.UnitTests.Authentication;

public sealed class CookieSecurityTests
{
    [Theory]
    [InlineData("Development")]
    [InlineData("development")]
    [InlineData("Testing")]
    public void DevelopmentAndTesting_MayUsePlainHttp(string environment)
    {
        Assert.True(CookieSecurity.AllowsInsecureHttp(environment));
        Assert.False(CookieSecurity.SecureSessionCookie(environment, requestIsHttps: false));
    }

    [Theory]
    [InlineData("Rehearsal")]
    [InlineData("Production")]
    public void RehearsalAndProduction_KeepSecureCookies(string environment)
    {
        Assert.False(CookieSecurity.AllowsInsecureHttp(environment));
        Assert.True(CookieSecurity.SecureSessionCookie(environment, requestIsHttps: false));
        Assert.Equal(CookieSecurePolicy.Always, CookieSecurity.AntiforgeryPolicy(environment));
    }

    [Fact]
    public void RehearsalUrls_AreLoopbackHttpsOnly()
    {
        Assert.Equal(5443, RehearsalPairs.Port);
        Assert.All(RehearsalPairs.LoopbackUrls, url =>
        {
            Assert.StartsWith("https://", url, StringComparison.OrdinalIgnoreCase);
            Assert.True(RehearsalPairs.IsAllowedUrl(url));
        });
        Assert.False(RehearsalPairs.IsAllowedUrl("http://127.0.0.1:5443"));
        Assert.False(RehearsalPairs.IsAllowedUrl("https://0.0.0.0:5443"));
        Assert.False(RehearsalPairs.IsAllowedUrl("https://localhost:5443"));
    }
}
