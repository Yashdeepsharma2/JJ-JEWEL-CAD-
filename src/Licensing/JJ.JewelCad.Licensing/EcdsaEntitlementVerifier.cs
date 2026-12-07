using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Domain;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Licensing;

public sealed class EcdsaEntitlementVerifier : ISignedEntitlementVerifier
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = true, MaxDepth = 16 };
    private readonly byte[]? _publicKey;

    public EcdsaEntitlementVerifier(IOptions<LicenseOptions> options)
    {
        var encoded = options.Value.EntitlementVerificationPublicKeySpki;
        _publicKey = string.IsNullOrWhiteSpace(encoded) ? null : Convert.FromBase64String(encoded);
    }

    public LicenseEntitlement VerifyAndParse(string signedPayloadBase64, string signatureBase64)
    {
        if (_publicKey is null) throw new CryptographicException("Licensing is not configured; access remains locked.");
        var payload = Convert.FromBase64String(signedPayloadBase64);
        var signature = Convert.FromBase64String(signatureBase64);
        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(_publicKey, out var bytesRead);
            if (bytesRead != _publicKey.Length || !ecdsa.VerifyData(payload, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
                throw new CryptographicException("Entitlement signature is not valid.");
            var claims = JsonSerializer.Deserialize<EntitlementClaims>(payload, JsonOptions)
                ?? throw new InvalidDataException("Entitlement claims are empty.");
            var now = DateTimeOffset.UtcNow;
            if (claims.KeyId != "jj-license-2026-01" || claims.IssuedAt > now.AddSeconds(30) ||
                claims.VerificationExpiresAt <= now || claims.VerificationExpiresAt > claims.IssuedAt.AddSeconds(61))
                throw new CryptographicException("Entitlement verification lease is invalid or stale.");
            return new LicenseEntitlement(claims.EntitlementId, claims.UserId, claims.PlanId, claims.DeviceId,
                Enum.Parse<EntitlementStatus>(claims.Status, ignoreCase: true), claims.IssuedAt, claims.ExpiresAt, claims.KeyId, claims.VerificationExpiresAt);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(payload);
            CryptographicOperations.ZeroMemory(signature);
        }
    }

    private sealed class EntitlementClaims
    {
        [JsonPropertyName("entitlementId")] public string EntitlementId { get; set; } = string.Empty;
        [JsonPropertyName("userId")] public string UserId { get; set; } = string.Empty;
        [JsonPropertyName("planId")] public string PlanId { get; set; } = string.Empty;
        [JsonPropertyName("deviceId")] public string DeviceId { get; set; } = string.Empty;
        [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
        [JsonPropertyName("issuedAt")] public DateTimeOffset IssuedAt { get; set; }
        [JsonPropertyName("expiresAt")] public DateTimeOffset ExpiresAt { get; set; }
        [JsonPropertyName("verificationExpiresAt")] public DateTimeOffset VerificationExpiresAt { get; set; }
        [JsonPropertyName("keyId")] public string KeyId { get; set; } = string.Empty;
    }
}
