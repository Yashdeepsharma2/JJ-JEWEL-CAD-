using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Licensing;

public interface ISignedEntitlementVerifier
{
    LicenseEntitlement VerifyAndParse(string signedPayloadBase64, string signatureBase64);
}
