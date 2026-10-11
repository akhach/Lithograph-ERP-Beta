using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Lithograph.Application.Platform;

/// <summary>
/// SHA-256 of the bound command. Property order does not matter. String bytes are kept as given:
/// no trim, case fold, or whitespace collapse happens before the hash.
/// </summary>
public static class RequestFingerprint
{
    public static string Of(IReadOnlyDictionary<string, string?> fields)
    {
        var builder = new StringBuilder();
        foreach (var field in fields.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            builder.Append(field.Key);
            builder.Append('\u001f');
            if (field.Value is null)
            {
                builder.Append('0');
            }
            else
            {
                builder.Append('1');
                builder.Append('\u001f');
                builder.Append(field.Value.Length.ToString(CultureInfo.InvariantCulture));
                builder.Append(':');
                builder.Append(field.Value);
            }

            builder.Append('\n');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()))).ToLowerInvariant();
    }
}
