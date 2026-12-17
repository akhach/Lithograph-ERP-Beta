using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Lithograph.Infrastructure;

// Supplied snapshots only. A future authoritative reader must enumerate the complete
// effective selection and establish all certificate, runtime-key and network facts.
internal sealed record OfficeHttpsFacts(
    IReadOnlyList<OfficeEndpoint>? Endpoints, ApprovedBinding? Binding, IReadOnlyList<OfficeCertificate>? Matches)
{
    public override string ToString() => nameof(OfficeHttpsFacts);
}

internal sealed record OfficeEndpoint(string? Origin, string? Address, int Port, string? CertificateSha256)
{
    public override string ToString() => nameof(OfficeEndpoint);
}

internal sealed record ApprovedBinding(string? Address, int Port, bool? Authorized)
{
    public override string ToString() => nameof(ApprovedBinding);
}

internal enum CertificateSource { Unknown, Development, Rehearsal, Office }
internal enum ServerUsage { Unknown, Missing, Invalid, ExplicitServerAuthentication }

// DnsSan is the sole DNS SAN, not an inferred CN. Count all SAN entries, not just DNS.
// ChainPolicySha256 identifies the validated chain and applicable trust/revocation policy,
// not a time-varying check result. A different valid path still requires a new selection.
internal sealed record OfficeCertificate(
    string? Sha256, CertificateSource Source, bool? IsCa, int? AlternativeNameCount, string? DnsSan,
    DateTimeOffset? NotBefore, DateTimeOffset? NotAfter, ServerUsage Usage,
    string? ChainPolicySha256, bool? ChainValid, bool? TrustPolicySatisfied, bool? RevocationPolicySatisfied,
    bool? MatchingPrivateKey, bool? RuntimeCanUseKey, bool? KeyProtected)
{
    public override string ToString() => nameof(OfficeCertificate);
}

// A non-listening description. Equality pins immutable values, never a provider's candidate lists.
internal sealed record OfficeHttps(string Host, int Port, string Address, OfficeCertificate Certificate)
{
    public override string ToString() => nameof(OfficeHttps);

    internal static LifecycleIssue Evaluate(OfficeHttpsFacts? facts, DateTimeOffset now, out OfficeHttps? selection,
        bool local = false)
    {
        selection = null;
        if (facts?.Endpoints is not [OfficeEndpoint endpoint] || !ValidEndpoint(endpoint, facts.Binding, local)
            || !TryOrigin(endpoint.Origin, out var host, out var port, local))
        {
            return LifecycleIssue.HttpsEndpoint;
        }

        if (!IsDigest(endpoint.CertificateSha256) || facts.Matches is not [OfficeCertificate certificate]
            || certificate.Sha256 != endpoint.CertificateSha256 || !IsDigest(certificate.ChainPolicySha256)
            || certificate is not
            {
                Source: CertificateSource.Office, IsCa: false, AlternativeNameCount: 1, DnsSan: { } san,
                Usage: ServerUsage.ExplicitServerAuthentication, ChainValid: true, TrustPolicySatisfied: true,
                RevocationPolicySatisfied: true, MatchingPrivateKey: true, RuntimeCanUseKey: true, KeyProtected: true,
            }
            || !IsDnsName(san, local) || !host.Equals(san, StringComparison.OrdinalIgnoreCase))
        {
            return LifecycleIssue.HttpsCertificate;
        }

        var candidate = new OfficeHttps(host, port, endpoint.Address!, certificate with { DnsSan = host });
        if (!candidate.ValidAt(now))
        {
            return LifecycleIssue.HttpsCertificate;
        }

        selection = candidate;
        return LifecycleIssue.None;
    }

    internal bool ValidAt(DateTimeOffset now) => Certificate.NotBefore <= now && now < Certificate.NotAfter;

    internal static bool ValidEndpoint(OfficeEndpoint endpoint, ApprovedBinding? binding, bool local = false) =>
        TryOrigin(endpoint.Origin, out _, out var port, local) && endpoint.Port == port
        && (local ? endpoint.Origin == OfficeEnvironment.LocalOrigin && endpoint.Address == "127.0.0.1"
            && port == OfficeEnvironment.LocalPort : IsPrivate(endpoint.Address))
        && binding is { Authorized: true }
        && binding.Address == endpoint.Address && binding.Port == port;

    private static bool IsDigest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);

    internal bool Matches(string? authority, string? origin, IPAddress? localAddress, int localPort) =>
        localPort == Port && localAddress?.ToString() == Address
        && TryAuthority(authority, out var host, out var port, Host == OfficeEnvironment.LocalHost) && host == Host && port == Port
        && (origin is null || (TryOrigin(origin, out host, out port, Host == OfficeEnvironment.LocalHost) && host == Host && port == Port));

    private static bool IsPrivate(string? text)
    {
        if (!IPAddress.TryParse(text, out var address) || address.AddressFamily != AddressFamily.InterNetwork
            || address.ToString() != text)
        {
            return false;
        }

        // Conservative supported subset, not authorization for any particular interface.
        return address.GetAddressBytes() is [10, ..] or [172, >= 16 and <= 31, ..] or [192, 168, ..];
    }

    private static bool TryOrigin(string? text, out string host, out int port, bool local) =>
        TryAuthority(text is { Length: <= 267 } && text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            && text.All(char.IsAscii) ? text[8..] : null,
            out host, out port, local);

    // Parse the exact wire grammar rather than normalizing userinfo, escapes, paths,
    // trailing dots or IDNs via Uri. Only omission of the default port is equivalent.
    private static bool TryAuthority(string? authority, out string host, out int port, bool local)
    {
        host = string.Empty;
        port = 443;
        if (authority is not { Length: > 0 and <= 259 })
        {
            return false;
        }

        var colon = authority.IndexOf(':');
        if (colon >= 0)
        {
            var digits = authority.AsSpan(colon + 1);
            if (digits.Length is < 1 or > 5 || digits[0] == '0' || digits.ContainsAnyExceptInRange('0', '9')
                || !int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out port) || port > 65535)
            {
                return false;
            }
        }

        var name = colon < 0 ? authority : authority[..colon];
        if (!IsDnsName(name, local))
        {
            return false;
        }

        host = name.ToLowerInvariant();
        return true;
    }

    private static bool IsDnsName(string name, bool local)
    {
        if (local)
        {
            return name.All(char.IsAscii) && name.Equals(OfficeEnvironment.LocalHost, StringComparison.OrdinalIgnoreCase);
        }

        if (name.Length is < 4 or > 253 || name.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var labels = name.Split('.');
        return labels.Length >= 2 && labels[^1].Length >= 2 && labels[^1].All(char.IsAsciiLetter)
            && labels.All(label => label.Length is >= 1 and <= 63 && label[0] != '-' && label[^1] != '-'
                && !label.StartsWith("xn--", StringComparison.OrdinalIgnoreCase)
                && label.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'));
    }
}
