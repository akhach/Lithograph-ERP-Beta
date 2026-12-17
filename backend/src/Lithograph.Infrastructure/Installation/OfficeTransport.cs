using System.Formats.Asn1;
using System.Net.NetworkInformation;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using static Lithograph.Infrastructure.Installation.OfficePlan;

namespace Lithograph.Infrastructure.Installation;

// Narrow Windows provider: one explicitly pinned machine leaf, RSA CNG machine key,
// exact interface and Windows chain policy. Unsupported providers fail closed.
[SupportedOSPlatform("windows")]
internal static class OfficeTransport
{
    internal static OfficeHttpsFacts Read(OfficePlan plan, Action<X509Certificate2>? retain = null)
    {
        if (!plan.Local)
        {
            var adapter = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().UnicastAddresses
                    .Any(a => a.Address.ToString() == plan.Binding.Address)).Single();
            Require(Guid.Parse(adapter.Id) == plan.InterfaceId);
        }
        using var store = new X509Store(StoreName.My, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        var certificates = store.Certificates;
        try
        {
            var leaf = certificates.Cast<X509Certificate2>().Single(c => Hash(c.RawData) == plan.Endpoint.CertificateSha256);
            Require(!leaf.Extensions.OfType<X509BasicConstraintsExtension>().Single().CertificateAuthority);
            Require(!leaf.Extensions.Cast<X509Extension>().Any(e => e.Oid?.Value == "1.3.6.1.4.1.311.84.1.1"));
            const string server = "1.3.6.1.5.5.7.3.1";
            Require(leaf.Extensions.OfType<X509EnhancedKeyUsageExtension>().Single().EnhancedKeyUsages
                .Cast<Oid>().Any(o => o.Value == server));
            var names = new AsnReader(leaf.Extensions.Cast<X509Extension>().Single(e => e.Oid?.Value == "2.5.29.17").RawData,
                AsnEncodingRules.DER);
            var sequence = names.ReadSequence();
            var dns = sequence.ReadCharacterString(UniversalTagNumber.IA5String, new Asn1Tag(TagClass.ContextSpecific, 2));
            sequence.ThrowIfNotEmpty();
            names.ThrowIfNotEmpty();

            using var chain = new X509Chain(useMachineContext: true);
            chain.ChainPolicy.ApplicationPolicy.Add(new Oid(server));
            chain.ChainPolicy.RevocationMode = X509RevocationMode.Online;
            chain.ChainPolicy.RevocationFlag = X509RevocationFlag.ExcludeRoot;
            chain.ChainPolicy.UrlRetrievalTimeout = TimeSpan.FromSeconds(4);
            Require(chain.Build(leaf) && chain.ChainElements.Count > 1
                && Hash(chain.ChainElements[^1].Certificate.RawData) == plan.TrustAnchorSha256);
            using var policy = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            policy.AppendData("WindowsMachine:ServerAuth:Online:ExcludeRoot"u8);
            foreach (var element in chain.ChainElements)
            {
                policy.AppendData(element.Certificate.RawData);
            }

            ValidateKey(leaf);
            retain?.Invoke(leaf);
            var evidence = new OfficeCertificate(plan.Endpoint.CertificateSha256, CertificateSource.Office, false, 1, dns,
                leaf.NotBefore.ToUniversalTime(), leaf.NotAfter.ToUniversalTime(), ServerUsage.ExplicitServerAuthentication,
                Convert.ToHexStringLower(policy.GetHashAndReset()), true, true, true, true, true, true);
            return new([plan.Endpoint], plan.Binding, [evidence]);
        }
        finally
        {
            foreach (var certificate in certificates)
            {
                certificate.Dispose();
            }
        }
    }

    private static void ValidateKey(X509Certificate2 leaf)
    {
        using var rsa = (RSACng)leaf.GetRSAPrivateKey()!;
        using var key = rsa.Key;
        Require(key.IsMachineKey && !key.IsEphemeral && key.ExportPolicy == CngExportPolicies.None);
        // NCryptGetProperty: OWNER_SECURITY_INFORMATION | DACL_SECURITY_INFORMATION.
        var descriptor = new RawSecurityDescriptor(key.GetProperty("Security Descr", (CngPropertyOptions)5).GetValue()!, 0);
        Require(descriptor.Owner?.Value is "S-1-5-18" or "S-1-5-32-544" && descriptor.DiscretionaryAcl is not null);
        using var current = WindowsIdentity.GetCurrent();
        foreach (CommonAce ace in descriptor.DiscretionaryAcl!)
        {
            Require(ace.AceType == AceType.AccessAllowed && (ace.SecurityIdentifier.Value is "S-1-5-18" or "S-1-5-32-544"
                || (ace.SecurityIdentifier == current.User && (ace.AccessMask & ~unchecked((int)0x80120089)) == 0)));
        }

        using var publicKey = leaf.GetRSAPublicKey()!;
        var challenge = RandomNumberGenerator.GetBytes(32);
        var signature = rsa.SignData(challenge, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        Require(publicKey.VerifyData(challenge, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss));
    }
}
