using Microsoft.AspNetCore.Http;

namespace Lithograph.Api.Authentication;

/// <summary>
/// Production cookies are always Secure, so the browser sends them only over HTTPS.
/// Development and the test host may use plain HTTP.
/// A reverse proxy is not detected. Terminating TLS in front of the app must not
/// turn a production cookie into an insecure cookie.
/// </summary>
public static class CookieSecurity
{
    public static bool SecureSessionCookie(string environmentName, bool requestIsHttps) =>
        AllowsInsecureHttp(environmentName) ? requestIsHttps : true;

    public static CookieSecurePolicy AntiforgeryPolicy(string environmentName) =>
        AllowsInsecureHttp(environmentName) ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;

    public static bool AllowsInsecureHttp(string environmentName) =>
        string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase)
        || string.Equals(environmentName, "Testing", StringComparison.Ordinal);
}
