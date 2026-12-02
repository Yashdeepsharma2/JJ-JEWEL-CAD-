using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Licensing;

public sealed class LicenseOptionsValidator : IValidateOptions<LicenseOptions>
{
    private readonly string _environmentName;
    public LicenseOptionsValidator(string environmentName) => _environmentName = environmentName;

    public ValidateOptionsResult Validate(string? name, LicenseOptions options)
    {
        var key = options.EntitlementVerificationPublicKeySpki;
        if (string.IsNullOrWhiteSpace(key))
        {
            return string.Equals(_environmentName, "Development", StringComparison.OrdinalIgnoreCase) || string.Equals(_environmentName, "Test", StringComparison.OrdinalIgnoreCase)
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail("Licensing:EntitlementVerificationPublicKeySpki is required outside Development/Test.");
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
