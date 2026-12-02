namespace JJ.JewelCad.Contracts;

/// <summary>Wire stone arrangement payload. Collision feasibility mirrors the domain checks (chord distance, clearance).</summary>
public sealed class RhinoStoneArrangementParameters
{
    public RhinoStoneArrangementParameters(
        RhinoStoneArrangementKind kind,
        RhinoGemstoneParameters? centerStone = null,
        RhinoGemstoneParameters? sideStone = null,
        RhinoGemstoneParameters? haloStone = null,
        int haloCount = 0,
        double spacing = 0.6d,
        double clearance = 0.2d,
        double heightAboveSeat = 0.4d,
        double arcDegrees = 120d,
        int rowCount = 3)
    {
        Kind = kind;
        CenterStone = centerStone;
        SideStone = sideStone;
        HaloStone = haloStone;
        HaloCount = haloCount;
        Spacing = spacing;
        Clearance = clearance;
        HeightAboveSeat = heightAboveSeat;
        ArcDegrees = arcDegrees;
        RowCount = rowCount;
    }

    public RhinoStoneArrangementKind Kind { get; }
    public RhinoGemstoneParameters? CenterStone { get; }
    public RhinoGemstoneParameters? SideStone { get; }
    public RhinoGemstoneParameters? HaloStone { get; }
    public int HaloCount { get; }
    public double Spacing { get; }
    public double Clearance { get; }
    public double HeightAboveSeat { get; }
    public double ArcDegrees { get; }
    public int RowCount { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoStoneArrangementKind), Kind))
            return "Stone arrangement kind is unsupported.";
        var spacing = Spacing;
        var clearance = Clearance;
        var seat = HeightAboveSeat;
        if (!RhinoGemstoneParameters.IsFinite(spacing) || spacing < 0d || spacing > 10d)
            return "Stone spacing must be finite and within [0, 10] mm.";
        if (!RhinoGemstoneParameters.IsFinite(clearance) || clearance < 0d || clearance > 5d)
            return "Stone clearance must be finite and within [0, 5] mm.";
        if (!RhinoGemstoneParameters.IsFinite(seat) || seat <= 0d || seat > 10d)
            return "Height above the seat must be finite and within (0, 10] mm.";
        if (!RhinoGemstoneParameters.IsFinite(ArcDegrees) || ArcDegrees < 20d || ArcDegrees > 360d)
            return "Arrangement arc must be finite and within [20, 360] degrees.";
        if (RowCount is < 2 or > 15)
            return "A row arrangement requires between 2 and 15 stones.";
        if (HaloCount is < 0 or > 60)
            return "Halo stone count must be between 0 and 60.";

        var centerError = CenterStone?.Validate();
        if (centerError is not null) return centerError;
        var sideError = SideStone?.Validate();
        if (sideError is not null) return sideError;
        var haloError = HaloStone?.Validate();
        if (haloError is not null) return haloError;

        var needsCenter = Kind is RhinoStoneArrangementKind.SingleCenter or RhinoStoneArrangementKind.ThreeStone or RhinoStoneArrangementKind.FiveStone
            or RhinoStoneArrangementKind.SevenStone or RhinoStoneArrangementKind.CircularHalo or RhinoStoneArrangementKind.DoubleHalo;
        var needsSide = Kind is RhinoStoneArrangementKind.ThreeStone or RhinoStoneArrangementKind.FiveStone or RhinoStoneArrangementKind.SevenStone
            or RhinoStoneArrangementKind.StraightRow or RhinoStoneArrangementKind.CurvedRow or RhinoStoneArrangementKind.HalfEternity or RhinoStoneArrangementKind.FullEternity;
        var needsHalo = Kind is RhinoStoneArrangementKind.CircularHalo or RhinoStoneArrangementKind.DoubleHalo;
        if (Kind == RhinoStoneArrangementKind.None && (CenterStone is not null || SideStone is not null || HaloStone is not null || HaloCount != 0))
            return "A None arrangement cannot carry stones.";
        if (needsCenter && CenterStone is null) return "This arrangement requires a centre stone.";
        if (!needsCenter && CenterStone is not null) return "Only arrangements with a centre stone may carry one.";
        if (needsSide && SideStone is null) return "This arrangement requires a side stone definition.";
        if (needsHalo && HaloStone is null) return "This arrangement requires a halo stone definition.";
        if (needsHalo && HaloCount < 3) return "A halo requires at least three halo stones.";
        if (!needsHalo && HaloCount != 0) return "Only halo arrangements may set a halo count.";
        if (needsHalo && CenterStone is not null && HaloStone is not null)
        {
            var radius = CenterStone.Diameter / 2d + spacing + HaloStone.Diameter / 2d;
            var pitch = HaloStone.Diameter + spacing;
            if (HaloCount * pitch > 2d * Math.PI * radius + 1e-9d)
                return "The configured halo stone count does not fit the halo circle at the configured spacing.";
        }
        return null;
    }
}
