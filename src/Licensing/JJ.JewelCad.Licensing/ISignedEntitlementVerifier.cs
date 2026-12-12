using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Licensing;

public interface ISignedEntitlementVerifier
{
    public LicenseEntitlement VerifyAndParse(string signedPayloadBase64, string signatureBase64, string? expectedRequestNonce = null);
}
