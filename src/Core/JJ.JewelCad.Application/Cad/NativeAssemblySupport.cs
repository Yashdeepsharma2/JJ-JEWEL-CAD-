using JJ.JewelCad.Domain;
namespace JJ.JewelCad.Application.Cad;

/// <summary>Explicit straight closed metal support in world millimetres. No endpoints or radius are inferred.</summary>
public sealed record NativeAssemblySupport(double BaseXmm, double BaseYmm, double BaseZmm,
    double TopXmm, double TopYmm, double TopZmm, double RadiusMm)
{
    public void Validate()
    {
        var coordinates = new[] { BaseXmm, BaseYmm, BaseZmm, TopXmm, TopYmm, TopZmm };
        if (coordinates.Any(v => double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > 100) ||
            double.IsNaN(RadiusMm) || double.IsInfinity(RadiusMm) || RadiusMm < 0.2 || RadiusMm > 3)
            throw new DomainValidationException("Support coordinates must be finite within ±100 mm and radius in [0.2, 3] mm.");
        var dx = TopXmm - BaseXmm; var dy = TopYmm - BaseYmm; var dz = TopZmm - BaseZmm;
        var length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (length < 0.3 || length > 50) throw new DomainValidationException("Explicit support length must be within [0.3, 50] mm.");
    }
}
