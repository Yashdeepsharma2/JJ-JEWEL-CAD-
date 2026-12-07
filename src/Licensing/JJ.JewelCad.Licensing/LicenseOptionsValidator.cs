using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Licensing;

public sealed class LicenseOptionsValidator : IValidateOptions<LicenseOptions>
{
    public LicenseOptionsValidator(string environmentName) { _ = environmentName; }

    public ValidateOptionsResult Validate(string? name, LicenseOptions options)
    {
        var key = options.EntitlementVerificationPublicKeySpki;
        if (string.IsNullOrWhiteSpace(key))
        {
            // Missing deployment key means licensing unavailable, not a licensed customer.
            // The login/plan shell may open; the verifier rejects every entitlement without a key.
            return ValidateOptionsResult.Success;
        }

        try
        {
            var bytes = Convert.FromBase64String(key);
            using var verifier = ECDsa.Create();
            verifier.ImportSubjectPublicKeyInfo(bytes, out var read);
            return read == bytes.Length ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail("Licensing public key contains trailing bytes.");
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException or ArgumentException)
        {
            return ValidateOptionsResult.Fail("Licensing verification key must be a valid Base64 ECDSA SubjectPublicKeyInfo value.");
        }
    }
}
