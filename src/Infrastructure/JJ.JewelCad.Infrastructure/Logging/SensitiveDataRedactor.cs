using System.Text.RegularExpressions;

namespace JJ.JewelCad.Infrastructure.Logging;

public sealed class SensitiveDataRedactor
{
    private static readonly Regex SensitiveField = new(
        """(?i)(?<prefix>['"]?(?:authorization|apikey|api[_-]?key|access[_-]?token|refresh[_-]?token|token|password|passwd|secret(?:[_-]?key)?|client[_-]?secret|service[_-]?role|private[_-]?key|signing[_-]?key|prompt|email|filename|document[_-]?name)['"]?\s*[:=]\s*)(?<value>"[^"\r\n]*"|'[^'\r\n]*'|Bearer\s+[^,\r\n;}&]+|[^,\r\n;}&]+)""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex SecretToken = new(@"(?i)\b(?:sbp_[A-Za-z0-9_-]{16,}|sk-[A-Za-z0-9_-]{16,})\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public string Redact(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var redacted = SensitiveField.Replace(value, match =>
        {
            var secretValue = match.Groups["value"].Value;
            var quote = secretValue.Length >= 2 &&
                ((secretValue[0] == '"' && secretValue[^1] == '"') || (secretValue[0] == '\'' && secretValue[^1] == '\''))
                ? secretValue[..1]
                : string.Empty;
            return match.Groups["prefix"].Value + quote + "[REDACTED]" + quote;
        });
        return SecretToken.Replace(redacted, "[REDACTED_KEY]");
    }

    public bool IsSensitiveKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;
        var compact = new string(key.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        return compact.Contains("authorization", StringComparison.Ordinal) ||
               compact.Contains("apikey", StringComparison.Ordinal) ||
               compact.Contains("token", StringComparison.Ordinal) ||
               compact.Contains("password", StringComparison.Ordinal) ||
               compact.Contains("passwd", StringComparison.Ordinal) ||
               compact.Contains("secret", StringComparison.Ordinal) ||
               compact.Contains("servicerole", StringComparison.Ordinal) ||
               compact.Contains("privatekey", StringComparison.Ordinal) ||
               compact.Contains("signingkey", StringComparison.Ordinal) ||
               compact.Contains("prompt", StringComparison.Ordinal) ||
               compact.Contains("email", StringComparison.Ordinal) ||
               compact.Contains("filename", StringComparison.Ordinal) ||
               compact.Contains("documentname", StringComparison.Ordinal) ||
               compact.Contains("geometry", StringComparison.Ordinal) ||
               compact is "x" or "y" or "z" or "radius";
    }
}
