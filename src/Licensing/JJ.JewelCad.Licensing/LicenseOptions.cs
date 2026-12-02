namespace JJ.JewelCad.Licensing;

public sealed class LicenseOptions
{
    public const string SectionName = "Licensing";
    public string? EntitlementVerificationPublicKeySpki { get; set; }
}
