namespace JJ.JewelCad.Domain;

/// <summary>One resolved stone placement in ring-local millimetre coordinates (origin at the band centre, +Z along the ring axis, head at +X azimuth).</summary>
public sealed class StonePlacement
{
    public StonePlacement(double angleRadians, double x, double y, double z, double girdleRadius)
    {
        AngleRadians = angleRadians;
        X = x;
        Y = y;
        Z = z;
        GirdleRadius = girdleRadius;
    }

    public double AngleRadians { get; }
    public double X { get; }
    public double Y { get; }
    public double Z { get; }
    public double GirdleRadius { get; }

    public double DistanceTo(StonePlacement other) =>
        Math.Sqrt((X - other.X) * (X - other.X) + (Y - other.Y) * (Y - other.Y) + (Z - other.Z) * (Z - other.Z));
}

/// <summary>
/// Deterministic stone position calculator shared by domain validation and (later) Rhino geometry generation.
/// The arc helper uses chord distance between adjacent stones; the halo helper uses the circumscribed
/// circle radius around the centre stone. All trigonometry runs in millimetres.
/// </summary>
public static class StoneLayout
{
    /// <summary>Radius of the band's outer seat circle (where row/eternity stones are anchored).</summary>
    public static double SeatRadiusMillimeters(double innerRadiusMillimeters, double thicknessMillimeters) =>
        innerRadiusMillimeters + thicknessMillimeters;

    /// <summary>Arc angle (radians) occupied by one stone of the given diameter at the seat radius.</summary>
    public static double StoneArcRadians(double diameterMillimeters, double seatRadiusMillimeters) =>
        seatRadiusMillimeters <= 0d ? 0d : diameterMillimeters / seatRadiusMillimeters;

    /// <summary>Stones centred on azimuth 0, spread symmetrically over the requested arc (radians).</summary>
    public static IReadOnlyList<StonePlacement> ComputeRowPlacements(double stoneDiameterMillimeters, int count, double arcDegrees, double seatRadiusMillimeters, double zMillimeters)
    {
        var placements = new List<StonePlacement>();
        if (count < 1 || arcDegrees <= 0d || seatRadiusMillimeters <= 0d) return placements.AsReadOnly();
        var halfArc = arcDegrees * Math.PI / 360d;
        for (var index = 0; index < count; index++)
        {
            var fraction = count == 1 ? 0d : (index / (double)(count - 1)) * 2d - 1d;
            var angle = fraction * halfArc;
            placements.Add(new StonePlacement(
                angle,
                seatRadiusMillimeters * Math.Cos(angle),
                seatRadiusMillimeters * Math.Sin(angle),
                zMillimeters,
                stoneDiameterMillimeters / 2d));
        }
        return placements.AsReadOnly();
    }

    /// <summary>Full 360° arc of stones at the seat radius, evenly spaced without doubling the seam.</summary>
    public static IReadOnlyList<StonePlacement> ComputeFullEternityPlacements(double stoneDiameterMillimeters, double spacingMillimeters, double seatRadiusMillimeters, double zMillimeters)
    {
        var placements = new List<StonePlacement>();
        var count = ComputeEternityCount(stoneDiameterMillimeters, spacingMillimeters, seatRadiusMillimeters, Math.PI * 2d);
        if (count < 1 || seatRadiusMillimeters <= 0d) return placements.AsReadOnly();
        for (var index = 0; index < count; index++)
        {
            var angle = 2d * Math.PI * index / count;
            placements.Add(new StonePlacement(
                angle,
                seatRadiusMillimeters * Math.Cos(angle),
                seatRadiusMillimeters * Math.Sin(angle),
                zMillimeters,
                stoneDiameterMillimeters / 2d));
        }
        return placements.AsReadOnly();
    }

    /// <summary>Half-eternity arc centred on azimuth 0 over the requested arc.</summary>
    public static IReadOnlyList<StonePlacement> ComputeHalfEternityPlacements(double stoneDiameterMillimeters, double spacingMillimeters, double arcDegrees, double seatRadiusMillimeters, double zMillimeters)
    {
        var arcRadians = arcDegrees * Math.PI / 180d;
        var count = ComputeEternityCount(stoneDiameterMillimeters, spacingMillimeters, seatRadiusMillimeters, arcRadians);
        return ComputeRowPlacements(stoneDiameterMillimeters, count, arcDegrees, seatRadiusMillimeters, zMillimeters);
    }

    /// <summary>Maximum whole stones that fit an arc at the given spacing.</summary>
    public static int ComputeEternityCount(double stoneDiameterMillimeters, double spacingMillimeters, double seatRadiusMillimeters, double arcRadians)
    {
        if (stoneDiameterMillimeters <= 0d || spacingMillimeters < 0d || seatRadiusMillimeters <= 0d || arcRadians <= 0d)
            return 0;
        var pitch = stoneDiameterMillimeters + spacingMillimeters;
        var arcLength = arcRadians * seatRadiusMillimeters;
        return Math.Max(0, (int)Math.Floor((arcLength + spacingMillimeters) / pitch));
    }

    /// <summary>Halo ring of stones around a centre stone of radius <paramref name="centreRadiusMillimeters"/>.</summary>
    public static IReadOnlyList<StonePlacement> ComputeHaloPlacements(double haloStoneDiameterMillimeters, int haloCount, double spacingMillimeters, double centreRadiusMillimeters, double heightMillimeters)
    {
        var placements = new List<StonePlacement>();
        if (haloCount < 3 || haloStoneDiameterMillimeters <= 0d) return placements.AsReadOnly();
        var haloRadius = centreRadiusMillimeters + spacingMillimeters + haloStoneDiameterMillimeters / 2d;
        for (var index = 0; index < haloCount; index++)
        {
            var angle = 2d * Math.PI * index / haloCount;
            placements.Add(new StonePlacement(
                angle,
                haloRadius * Math.Cos(angle),
                haloRadius * Math.Sin(angle),
                heightMillimeters,
                haloStoneDiameterMillimeters / 2d));
        }
        return placements.AsReadOnly();
    }

    /// <summary>Circumscribed halo radius used by the halo count feasibility check.</summary>
    public static double HaloRadiusMillimeters(double centreDiameterMillimeters, double haloStoneDiameterMillimeters, double spacingMillimeters) =>
        centreDiameterMillimeters / 2d + spacingMillimeters + haloStoneDiameterMillimeters / 2d;

    /// <summary>Largest halo count whose stones fit the halo circle without overlap.</summary>
    public static int MaxHaloCount(double centreDiameterMillimeters, double haloStoneDiameterMillimeters, double spacingMillimeters)
    {
        var radius = HaloRadiusMillimeters(centreDiameterMillimeters, haloStoneDiameterMillimeters, spacingMillimeters);
        if (radius <= 0d) return 0;
        var requiredArcPerStone = 2d * Math.Asin(Math.Min(1d, (haloStoneDiameterMillimeters + spacingMillimeters) / (2d * radius)));
        return requiredArcPerStone <= 0d ? 0 : (int)Math.Floor(2d * Math.PI / requiredArcPerStone);
    }
}
