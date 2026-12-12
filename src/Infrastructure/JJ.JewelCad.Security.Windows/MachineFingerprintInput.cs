using System.Security.Cryptography;
using System.Text;

namespace JJ.JewelCad.Security.Windows;

/// <summary>One-way normalization only, not hardware attestation. Preserves the v3 hash format for valid existing bindings.</summary>
public static class MachineFingerprintInput
{
    public static string? Hash(string kind, string? raw)
    {
        if (kind is not ("windows" or "system" or "board")) throw new ArgumentOutOfRangeException(nameof(kind));
        var normalized = raw?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length < 4 || normalized.Length > 256 || normalized.Any(char.IsControl)) return null;
        var compact = normalized.Replace("-", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal);
        if (compact.Length == 0 || compact.All(c => c == '0') || compact.All(c => c == 'F') ||
            normalized.Contains("TO BE FILLED", StringComparison.Ordinal) || normalized.Contains("DEFAULT", StringComparison.Ordinal) ||
            normalized is "UNKNOWN" or "NONE" or "NOT SPECIFIED" or "SYSTEM SERIAL NUMBER" or "NOT APPLICABLE") return null;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("JJ-JEWEL:v3:" + kind + ":" + normalized)));
    }
}
