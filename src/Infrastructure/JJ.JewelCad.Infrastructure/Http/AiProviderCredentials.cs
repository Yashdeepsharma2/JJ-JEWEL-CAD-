using System.Security.Cryptography;
using System.Text;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Infrastructure.Configuration;

namespace JJ.JewelCad.Infrastructure.Http;

public static partial class AiProviderWireProtocol
{
    private static readonly HashSet<string> ReservedHeaders = new(StringComparer.OrdinalIgnoreCase) {
        "Authorization", "Proxy-Authorization", "Host", "Cookie", "Set-Cookie", "Content-Length", "Content-Type", "Transfer-Encoding",
        "Connection", "Upgrade", "Trailer", "TE", "Expect", "anthropic-version", "x-goog-api-key", "X-Correlation-ID", "X-Original-URL", "X-Rewrite-URL", "X-HTTP-Method-Override", "X-Method-Override"
    };

    public static void ValidateSecretReferences(AiProviderEndpointOptions provider)
    {
        static bool Opaque(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 256 &&
            value == value.Trim() && !value.Any(char.IsControl) && !value.Any(char.IsWhiteSpace) &&
            !value.StartsWith("sk-", StringComparison.OrdinalIgnoreCase) && !value.Contains("key=", StringComparison.OrdinalIgnoreCase) &&
            !value.Contains("://", StringComparison.Ordinal);
        if (!string.IsNullOrEmpty(provider.SecretReference) && !Opaque(provider.SecretReference))
            throw new ArgumentException("Credential configuration requires an opaque OS secret reference, not a credential or URL.");
        if (provider.HeaderSecretReferences is null || provider.HeaderSecretReferences.Count > 8 || provider.HeaderSecretReferences.Values.Any(value => !Opaque(value)))
            throw new ArgumentException("Custom credentials require bounded opaque OS secret references.");
    }
    private static void ValidateHeaderReferences(AiProviderEndpointOptions provider)
    {
        ValidateSecretReferences(provider);
        if (provider.HeaderSecretReferences is null || provider.HeaderSecretReferences.Count > 8)
            throw new ArgumentException("At most eight secure custom headers may be configured.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in provider.HeaderSecretReferences)
        {
            if (provider.WireProtocol != OpenAiChat || !seen.Add(item.Key) || item.Key.Length is < 1 or > 80 ||
                item.Key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-') || ReservedHeaders.Contains(item.Key) || item.Key.StartsWith("X-Forwarded", StringComparison.OrdinalIgnoreCase) ||
                !item.Key.StartsWith("X-", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(item.Value) || item.Value.Length > 256 || item.Value.Any(char.IsControl) || item.Value.StartsWith("sk-", StringComparison.Ordinal))
                throw new ArgumentException("Only unique X- custom header names with opaque OS-secret references are allowed for generic chat; protocol/routing headers cannot be overridden.");
        }
    }

    public static async Task<HttpRequestMessage> CreateWithSecretsAsync(AiProviderEndpointOptions provider, ISecretStore secrets,
        string system, object userContent, CancellationToken token)
    {
        _ = ValidateEndpoint(provider); // URL/header policies precede any credential access.
        var key = provider.AuthenticationRequired ? await ReadSecret(provider.SecretReference).ConfigureAwait(false) : string.Empty;
        var request = Create(provider, key, system, userContent);
        key = string.Empty;
        try
        {
            foreach (var pair in provider.HeaderSecretReferences)
            {
                var value = await ReadSecret(pair.Value).ConfigureAwait(false);
                request.Headers.Add(pair.Key, value);
            }
            return request;
        }
        catch { request.Dispose(); throw; }

        async Task<string> ReadSecret(string reference)
        {
            var bytes = await secrets.ReadAsync(reference, token).ConfigureAwait(false)
                ?? throw new InvalidOperationException("A required provider credential/header is not in secure storage.");
            try
            {
                if (bytes.Length is < 1 or > 4096) throw new InvalidOperationException("A provider credential/header has invalid size.");
                var value = new UTF8Encoding(false, true).GetString(bytes);
                if (string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl)) throw new InvalidOperationException("A provider credential/header has invalid characters.");
                return value;
            }
            catch (DecoderFallbackException) { throw new InvalidOperationException("A provider credential/header is not valid UTF-8."); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
    }
}
