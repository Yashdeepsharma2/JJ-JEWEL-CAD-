namespace JJ.JewelCad.Domain;
public enum SphericalPairStatus { Separated, BoundaryContactWithinTolerance, OverlappingInteriors }
public sealed record SphericalClearanceResult(SphericalPairStatus Status,Length SolidSeparation,string Limitation);
/// <summary>Analytic BALL/SOLID distance, not general Brep distance or nested-shell surface clearance.</summary>
public static class SphericalSolidClearance
{
    public static SphericalClearanceResult Evaluate(Length centreDistance,Length firstRadius,Length secondRadius,Length tolerance)
    {
        if(!centreDistance.IsFinite||centreDistance.Millimeters<0||!firstRadius.IsFinite||firstRadius.Millimeters<=0||!secondRadius.IsFinite||secondRadius.Millimeters<=0||!tolerance.IsFinite||tolerance.Millimeters<=0)
            throw new DomainValidationException("Nonnegative centre distance, positive radii and explicit finite tolerance required.");
        var radii=Length.Add(firstRadius,secondRadius);var gap=Length.Subtract(centreDistance,radii).Millimeters;
        var status=gap>tolerance.Millimeters?SphericalPairStatus.Separated:gap < -tolerance.Millimeters?SphericalPairStatus.OverlappingInteriors:SphericalPairStatus.BoundaryContactWithinTolerance;
        return new(status,Length.From(Math.Max(0,gap),LengthUnit.Millimeters),
            "Minimum solid-to-solid separation for spherical balls only. Overlap includes containment; zero separation is not a penetration-depth estimate. Contact classification uses caller tolerance, not exact coincidence or a manufacturing clearance rule.");
    }
}
