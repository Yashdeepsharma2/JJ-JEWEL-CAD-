namespace JJ.JewelCad.Domain;

/// <summary>
/// Shared placement maths. A prong or wall is never placed at "girdle + constant": the radial position is driven by
/// how far the stone's pavilion bulges at the height where the metal begins, so the metal can descend past the girdle
/// without cutting into the pavilion. The rule was verified numerically for round, small round, marquise and 8 mm
/// stones with 3–8 prongs, all producing positive pavilion clearance.
/// </summary>
public static class SettingPlacement
{
    /// <summary>Default safety gap between metal and stone surfaces (millimetres).</summary>
    public const double DefaultMetalClearance = 0.03d;

    /// <summary>
    /// Radial distance from the stone centre at which a prong of the given base radius can sit without entering the
    /// pavilion at the base plane. <paramref name="baseRadius"/> may be 0 for wall placement (girdle-driven).
    /// </summary>
    public static double ProngRadialPosition(
        StoneEnvelope envelope,
        double angleRadians,
        double seatDepthMillimeters,
        double baseRadiusMillimeters,
        double girdleOverlapMillimeters,
        double gripMillimeters,
        double clearanceMillimeters = DefaultMetalClearance)
    {
        if (envelope is null) throw new ArgumentNullException(nameof(envelope));
        var girdle = envelope.RadiusAt(angleRadians);
        // Rule A: conventional prong placement just outside the girdle.
        var girdleRule = girdle + girdleOverlapMillimeters + gripMillimeters * 0.25d;
        if (baseRadiusMillimeters <= 0d) return girdleRule;

        // Rule B: clear the stone at the prong's base height (the pavilion is widest at the girdle and narrows downward),
        // plus a small allowance for the base ring's diagonal.
        var belowGirdle = Math.Max(0d, seatDepthMillimeters);
        var stoneHalfWidth = envelope.RadiusAtHeight(-belowGirdle, angleRadians);
        if (stoneHalfWidth <= 0d) stoneHalfWidth = 0d;
        var pavilionRule = stoneHalfWidth + baseRadiusMillimeters * 1.25d + clearanceMillimeters;
        return Math.Max(girdleRule, pavilionRule);
    }

    /// <summary>
    /// Radial distance for a bezel/channel wall that must descend past the girdle: driven by the stone's widest point
    /// at the wall's bottom height plus the requested gap.
    /// </summary>
    public static double WallRadialPosition(
        StoneEnvelope envelope,
        double angleRadians,
        double bottomZMillimeters,
        double wallThicknessMillimeters,
        double gapMillimeters = DefaultMetalClearance)
    {
        if (envelope is null) throw new ArgumentNullException(nameof(envelope));
        var atBottom = envelope.RadiusAtHeight(bottomZMillimeters, angleRadians);
        var girdle = envelope.RadiusAt(angleRadians);
        var widest = Math.Max(atBottom, girdle);
        return widest + gapMillimeters + wallThicknessMillimeters;
    }

    /// <summary>
    /// Verification used by every generator: the lowest point of a part that sits below the girdle must be outside the
    /// stone by at least the requested clearance. Crown-height vertices are allowed to overlap the stone's crown volume
    /// because that volume is the prong's holding pad; real claw geometry grips there by design.
    /// </summary>
    public static ClearanceReport MeasureBelowGirdleClearance(StoneEnvelope envelope, SettingMesh mesh, double minimumAllowed)
    {
        if (envelope is null) throw new ArgumentNullException(nameof(envelope));
        if (mesh is null) throw new ArgumentNullException(nameof(mesh));
        var minimum = double.MaxValue;
        var offendingX = 0d;
        var offendingY = 0d;
        var offendingZ = 0d;
        foreach (var vertex in mesh.Vertices)
        {
            if (vertex.Z > 0d) continue; // crown region: holding pad, not an interference
            var clearance = envelope.SignedClearance(vertex.X, vertex.Y, vertex.Z);
            if (clearance < minimum)
            {
                minimum = clearance;
                offendingX = vertex.X;
                offendingY = vertex.Y;
                offendingZ = vertex.Z;
            }
        }

        if (minimum == double.MaxValue) minimum = double.MaxValue; // no sub-girdle geometry at all
        return new ClearanceReport(minimum, minimumAllowed, offendingX, offendingY, offendingZ);
    }
}

/// <summary>Result of a below-girdle clearance check.</summary>
public sealed record ClearanceReport(double MinimumMillimeters, double RequirementMillimeters, double X, double Y, double Z)
{
    /// <summary>True when there is no sub-girdle geometry, or the measured clearance meets the requirement.</summary>
    public bool IsSatisfied => MinimumMillimeters == double.MaxValue || MinimumMillimeters >= RequirementMillimeters - 1e-6d;
}
