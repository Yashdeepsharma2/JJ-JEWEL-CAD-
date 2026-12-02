namespace JJ.JewelCad.Domain;

/// <summary>
/// Validated stone arrangement for one ring. Collision and clearance checks are chord-distance
/// checks in millimetres against the configured clearance; they are guarantees about layout fit,
/// never about structural security of a setting.
/// </summary>
public sealed class StoneArrangementParameters
{
    public StoneArrangementParameters(
        StoneArrangementKind kind,
        GemstoneParameters? centerStone = null,
        GemstoneParameters? sideStone = null,
        GemstoneParameters? haloStone = null,
        int haloCount = 0,
        Length? spacing = null,
        Length? clearance = null,
        Length? heightAboveSeat = null,
        double arcDegrees = 120d,
        int rowCount = 3)
    {
        if (!Enum.IsDefined(typeof(StoneArrangementKind), kind))
            throw new DomainValidationException("Stone arrangement kind is unsupported.", nameof(kind));
        Kind = kind;
        CenterStone = centerStone;
        SideStone = sideStone;
        HaloStone = haloStone;
        var gap = spacing ?? Length.From(0.6d, LengthUnit.Millimeters);
        var clr = clearance ?? Length.From(0.2d, LengthUnit.Millimeters);
        var seat = heightAboveSeat ?? Length.From(0.4d, LengthUnit.Millimeters);
        if (!gap.IsFinite || gap.Millimeters < 0d || gap.Millimeters > 10d)
            throw new DomainValidationException("Stone spacing must be finite and within [0, 10] mm.", nameof(spacing));
        if (!clr.IsFinite || clr.Millimeters < 0d || clr.Millimeters > 5d)
            throw new DomainValidationException("Stone clearance must be finite and within [0, 5] mm.", nameof(clearance));
        if (!seat.IsFinite || seat.Millimeters <= 0d || seat.Millimeters > 10d)
            throw new DomainValidationException("Height above the seat must be finite and within (0, 10] mm.", nameof(heightAboveSeat));
        Spacing = gap;
        Clearance = clr;
        HeightAboveSeat = seat;
        if (double.IsNaN(arcDegrees) || double.IsInfinity(arcDegrees) || arcDegrees is < 20d or > 360d)
            throw new DomainValidationException("Arrangement arc must be finite and within [20, 360] degrees.", nameof(arcDegrees));
        ArcDegrees = arcDegrees;
        if (rowCount is < 2 or > 15)
            throw new DomainValidationException("A straight or curved row requires between 2 and 15 stones.", nameof(rowCount));
        RowCount = rowCount;
        if (haloCount is < 0 or > 60)
            throw new DomainValidationException("Halo stone count must be between 0 and 60.", nameof(haloCount));
        HaloCount = haloCount;

        var needsCenter = kind is StoneArrangementKind.SingleCenter or StoneArrangementKind.ThreeStone or StoneArrangementKind.FiveStone
            or StoneArrangementKind.SevenStone or StoneArrangementKind.CircularHalo or StoneArrangementKind.DoubleHalo;
        var needsSide = kind is StoneArrangementKind.ThreeStone or StoneArrangementKind.FiveStone or StoneArrangementKind.SevenStone
            or StoneArrangementKind.StraightRow or StoneArrangementKind.CurvedRow;
        var needsHalo = kind is StoneArrangementKind.CircularHalo or StoneArrangementKind.DoubleHalo;
        var needsEternity = kind is StoneArrangementKind.HalfEternity or StoneArrangementKind.FullEternity;
        if (kind == StoneArrangementKind.None && (centerStone is not null || sideStone is not null || haloStone is not null || haloCount != 0))
            throw new DomainValidationException("A None arrangement cannot carry stones.", nameof(kind));
        if (needsCenter && centerStone is null)
            throw new DomainValidationException("This arrangement requires a centre stone.", nameof(centerStone));
        if (!needsCenter && centerStone is not null && kind is not (StoneArrangementKind.SingleCenter))
            throw new DomainValidationException("Only arrangements with a centre stone may provide one.", nameof(centerStone));
        if (needsSide && sideStone is null)
            throw new DomainValidationException("This arrangement requires a side stone definition.", nameof(sideStone));
        if (needsHalo && haloStone is null)
            throw new DomainValidationException("This arrangement requires a halo stone definition.", nameof(haloStone));
        if (needsHalo && haloCount < 3)
            throw new DomainValidationException("A halo requires at least three halo stones.", nameof(haloCount));
        if (!needsHalo && haloCount != 0)
            throw new DomainValidationException("Only halo arrangements may set a halo count.", nameof(haloCount));
        if (needsEternity && sideStone is null)
            throw new DomainValidationException("An eternity arrangement requires a side (band) stone definition.", nameof(sideStone));
        if (kind == StoneArrangementKind.DoubleHalo && sideStone is not null)
            throw new DomainValidationException("A double halo uses the centre and halo specs; a separate side stone is not accepted.", nameof(sideStone));
    }

    public StoneArrangementKind Kind { get; }
    public GemstoneParameters? CenterStone { get; }
    public GemstoneParameters? SideStone { get; }
    public GemstoneParameters? HaloStone { get; }
    public int HaloCount { get; }
    public Length Spacing { get; }
    public Length Clearance { get; }
    public Length HeightAboveSeat { get; }
    public double ArcDegrees { get; }
    public int RowCount { get; }

    /// <summary>Branch used by deterministic tests and the readout: number of stones in the non-eternity arrangements.</summary>
    public int ExpectedStoneCount => Kind switch
    {
        StoneArrangementKind.None => 0,
        StoneArrangementKind.SingleCenter => 1,
        StoneArrangementKind.ThreeStone => 3,
        StoneArrangementKind.FiveStone => 5,
        StoneArrangementKind.SevenStone => 7,
        StoneArrangementKind.CircularHalo => 1 + HaloCount,
        StoneArrangementKind.DoubleHalo => 1 + (2 * HaloCount),
        StoneArrangementKind.StraightRow => RowCount,
        StoneArrangementKind.CurvedRow => RowCount,
        StoneArrangementKind.HalfEternity => -1, // geometry-derived
        StoneArrangementKind.FullEternity => -1, // geometry-derived
        _ => 0
    };

    public GeometryValidationResult Validate(ModellingPrecision precision, double innerRadiusMillimeters, double thicknessMillimeters)
    {
        if (precision is null) throw new ArgumentNullException(nameof(precision));
        var issues = new List<GeometryValidationIssue>();
        if (CenterStone is not null) issues.AddRange(CenterStone.Validate(precision).Issues);
        if (SideStone is not null) issues.AddRange(SideStone.Validate(precision).Issues);
        if (HaloStone is not null) issues.AddRange(HaloStone.Validate(precision).Issues);

        var seatRadius = StoneLayout.SeatRadiusMillimeters(innerRadiusMillimeters, thicknessMillimeters);
        switch (Kind)
        {
            case StoneArrangementKind.None:
                return new GeometryValidationResult(issues);
            case StoneArrangementKind.SingleCenter:
                break;
            case StoneArrangementKind.ThreeStone:
            case StoneArrangementKind.FiveStone:
            case StoneArrangementKind.SevenStone:
                ValidateLinearRow(precision, seatRadius, issues);
                break;
            case StoneArrangementKind.CircularHalo:
                ValidateHalo(precision, CentreHaloRadius(), issuePrefix: "halo", issues);
                break;
            case StoneArrangementKind.DoubleHalo:
                ValidateHalo(precision, CentreHaloRadius(), issuePrefix: "halo.inner", issues);
                ValidateHalo(precision, CentreHaloRadius() + HaloStone!.Diameter.Millimeters + Spacing.Millimeters, issuePrefix: "halo.outer", issues);
                break;
            case StoneArrangementKind.StraightRow:
            case StoneArrangementKind.CurvedRow:
                ValidateArcRow(precision, seatRadius, issues);
                break;
            case StoneArrangementKind.HalfEternity:
                ValidateEternity(precision, seatRadius, issues);
                break;
            case StoneArrangementKind.FullEternity:
                ValidateEternity(precision, seatRadius, issues);
                break;
        }
        return new GeometryValidationResult(issues);
    }

    private void ValidateLinearRow(ModellingPrecision precision, double seatRadius, ICollection<GeometryValidationIssue> issues)
    {
        var centre = CenterStone!;
        var side = SideStone!;
        var pitch = centre.Diameter.Millimeters / 2d + side.Diameter.Millimeters / 2d + Spacing.Millimeters;
        var sideCount = Kind == StoneArrangementKind.ThreeStone ? 1 : Kind == StoneArrangementKind.FiveStone ? 2 : 3;
        var outer = sideCount * pitch + side.Diameter.Millimeters / 2d;
        if (outer * 2d > Math.PI * seatRadius)
            issues.Add(new GeometryValidationIssue("ring.stones.row_overflow", "The side stones exceed the usable band arc at the active ring size.", GeometryValidationSeverity.Error, nameof(SideStone)));
        // Side stones sit inline with the centre stone on the radial top of the band.
        var requiredChord = side.Diameter.Millimeters + Spacing.Millimeters + Clearance.Millimeters;
        if (requiredChord > pitch + precision.Tolerance.Millimeters)
            issues.Add(new GeometryValidationIssue("ring.stones.collision", "Side stones collide with the centre stone at the configured spacing and clearance.", GeometryValidationSeverity.Error, nameof(Spacing)));
    }

    private double CentreHaloRadius() =>
        CenterStone is null || HaloStone is null ? 0d :
        StoneLayout.HaloRadiusMillimeters(CenterStone.Diameter.Millimeters, HaloStone.Diameter.Millimeters, Spacing.Millimeters);

    private void ValidateHalo(ModellingPrecision precision, double haloRadius, string issuePrefix, ICollection<GeometryValidationIssue> issues)
    {
        var halo = HaloStone!;
        var centre = CenterStone!;
        var pitch = halo.Diameter.Millimeters + Spacing.Millimeters;
        var circumference = 2d * Math.PI * haloRadius;
        if (HaloCount * pitch > circumference + precision.Tolerance.Millimeters)
            issues.Add(new GeometryValidationIssue("ring.stones." + issuePrefix + ".overfull", "The configured halo stone count does not fit the halo circle at the configured spacing.", GeometryValidationSeverity.Error, nameof(HaloCount)));
        var maxCount = StoneLayout.MaxHaloCount(centre.Diameter.Millimeters, halo.Diameter.Millimeters, Spacing.Millimeters);
        if (HaloCount > maxCount)
            issues.Add(new GeometryValidationIssue("ring.stones." + issuePrefix + ".collision", "The configured halo count exceeds what fits without overlapping stones.", GeometryValidationSeverity.Error, nameof(HaloCount)));
        var girdleGap = haloRadius - centre.Diameter.Millimeters / 2d - halo.Diameter.Millimeters / 2d;
        if (girdleGap + precision.Tolerance.Millimeters < Clearance.Millimeters)
            issues.Add(new GeometryValidationIssue("ring.stones." + issuePrefix + ".clearance", "Halo stones sit closer to the centre stone than the configured clearance.", GeometryValidationSeverity.Error, nameof(Spacing)));
    }

    private void ValidateArcRow(ModellingPrecision precision, double seatRadius, ICollection<GeometryValidationIssue> issues)
    {
        var stone = SideStone!;
        var arcRadians = ArcDegrees * Math.PI / 180d;
        var arcLength = arcRadians * seatRadius;
        var required = RowCount * stone.Diameter.Millimeters + (RowCount - 1) * Spacing.Millimeters;
        if (required > arcLength + precision.Tolerance.Millimeters)
            issues.Add(new GeometryValidationIssue("ring.stones.row_overflow", "The configured row does not fit the requested arc at the active ring size.", GeometryValidationSeverity.Error, nameof(RowCount)));
        var pitchAngle = arcRadians / Math.Max(1, RowCount - 1);
        var chord = 2d * seatRadius * Math.Sin(pitchAngle / 2d);
        if (chord + precision.Tolerance.Millimeters < stone.Diameter.Millimeters + Clearance.Millimeters)
            issues.Add(new GeometryValidationIssue("ring.stones.collision", "Arc-row stones collide at the configured arc and clearance.", GeometryValidationSeverity.Error, nameof(ArcDegrees)));
    }

    private void ValidateEternity(ModellingPrecision precision, double seatRadius, ICollection<GeometryValidationIssue> issues)
    {
        var stone = SideStone!;
        var arcRadians = Kind == StoneArrangementKind.HalfEternity ? ArcDegrees * Math.PI / 180d : Math.PI * 2d;
        var count = StoneLayout.ComputeEternityCount(stone.Diameter.Millimeters, Spacing.Millimeters, seatRadius, arcRadians);
        if (count < 3)
            issues.Add(new GeometryValidationIssue("ring.stones.eternity.too_few", "Fewer than three stones fit the requested eternity arc at the active ring size.", GeometryValidationSeverity.Error, nameof(SideStone)));
        var placements = Kind == StoneArrangementKind.HalfEternity
            ? StoneLayout.ComputeHalfEternityPlacements(stone.Diameter.Millimeters, Spacing.Millimeters, ArcDegrees, seatRadius, HeightAboveSeat.Millimeters)
            : StoneLayout.ComputeFullEternityPlacements(stone.Diameter.Millimeters, Spacing.Millimeters, seatRadius, HeightAboveSeat.Millimeters);
        for (var first = 0; first < placements.Count; first++)
        for (var second = first + 1; second < placements.Count; second++)
        {
            var required = placements[first].GirdleRadius + placements[second].GirdleRadius + Clearance.Millimeters;
            if (placements[first].DistanceTo(placements[second]) + precision.Tolerance.Millimeters < required)
            {
                issues.Add(new GeometryValidationIssue("ring.stones.collision", "Eternity stones collide at the configured spacing and clearance.", GeometryValidationSeverity.Error, nameof(Spacing)));
                return;
            }
        }
    }
}
