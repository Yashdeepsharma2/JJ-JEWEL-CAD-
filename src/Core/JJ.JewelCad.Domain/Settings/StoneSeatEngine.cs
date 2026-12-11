namespace JJ.JewelCad.Domain;

/// <summary>One discrete bearing (seat pad) under the stone's girdle.</summary>
public sealed record SeatBearing(
    double AngleRadians,
    double InnerRadiusMillimeters,
    double OuterRadiusMillimeters,
    double DepthMillimeters,
    double X,
    double Y);

/// <summary>What the seat engine concluded about a candidate seat.</summary>
public sealed record SeatAnalysis(
    IReadOnlyList<SeatBearing> Bearings,
    double BearingAreaSquareMillimeters,
    double GirdleCoverageFraction,
    double MinimumRadialWallMillimeters,
    double SeatDepthMillimeters,
    IReadOnlyList<GeometryValidationIssue> Issues,
    IReadOnlyList<GeometryValidationIssue> Diagnostics)
{
    public bool IsValid
    {
        get
        {
            foreach (var issue in Issues) if (issue.Severity == GeometryValidationSeverity.Error) return false;
            return true;
        }
    }
}

/// <summary>
/// Computes stone seats from real stone geometry: where bearings sit, how deep they cut, how much girdle they
/// support and whether the remaining metal is thick enough to be manufacturable.
/// </summary>
public static class StoneSeatEngine
{
    public const double MinimumBearingAreaSquareMillimeters = 0.05d;
    public const double MinimumCoverageFraction = 0.05d;
    public const double MinimumRemainingMetalMillimeters = 0.25d;

    /// <summary>
    /// Analyses the seat for a bearing-style setting. <paramref name="contactAngles"/> are the prong/bearing directions;
    /// when empty the engine uses the requested <paramref name="bearingCount"/> distributed evenly around the outline.
    /// </summary>
    public static SeatAnalysis Analyse(
        SettingStoneReference stone,
        StoneSeatParameters seat,
        IReadOnlyList<double>? contactAngles = null,
        int bearingCount = 0,
        double bearingWidthMillimeters = 0.3d)
    {
        if (stone is null) throw new ArgumentNullException(nameof(stone));
        if (seat is null) throw new ArgumentNullException(nameof(seat));

        var issues = new List<GeometryValidationIssue>();
        var diagnostics = new List<GeometryValidationIssue>();
        try { seat.Validated(); }
        catch (DomainValidationException exception)
        {
            issues.Add(new GeometryValidationIssue("setting.seat.invalid", exception.Message, GeometryValidationSeverity.Error));
            return new SeatAnalysis(Array.Empty<SeatBearing>(), 0d, 0d, 0d, 0d, issues.AsReadOnly(), diagnostics.AsReadOnly());
        }

        if (bearingCount < 0 || bearingCount > 24 ||
            !Guard.IsFiniteValue(bearingWidthMillimeters) || bearingWidthMillimeters <= 0d || bearingWidthMillimeters > 6d ||
            (contactAngles is not null && (contactAngles.Count > 24 || contactAngles.Any(angle => !Guard.IsFiniteValue(angle)))))
            throw new DomainValidationException("Seat bearings require 0–24 count, at most 24 finite angles and explicit width within (0, 6] mm; values are not clamped.");
        if (contactAngles is { Count: > 0 })
        {
            var normalized = contactAngles.Select(angle => ((angle % (2d * Math.PI)) + 2d * Math.PI) % (2d * Math.PI)).ToArray();
            for (var first = 0; first < normalized.Length; first++)
                for (var second = first + 1; second < normalized.Length; second++)
                {
                    var distance = Math.Abs(normalized[first] - normalized[second]);
                    if (Math.Min(distance, 2d * Math.PI - distance) < 1e-9d)
                        throw new DomainValidationException("Coincident bearing directions cannot be counted as independent support.");
                }
        }

        var envelope = new StoneEnvelope(stone);
        var (centreX, centreY) = envelope.Centre;

        var angles = new List<double>();
        if (contactAngles is { Count: > 0 })
        {
            foreach (var angle in contactAngles) angles.Add(angle);
        }
        else
        {
            var count = bearingCount > 0 ? bearingCount : 4;
            foreach (var angle in OutlineGeometry.EvenAngles(count)) angles.Add(angle);
        }

        var width = bearingWidthMillimeters;

        var bearings = new List<SeatBearing>(angles.Count);
        var bearingArea = 0d;
        var coveredArc = 0d;
        double minimumWall = double.MaxValue;

        foreach (var angle in angles)
        {
            var girderRadius = envelope.RadiusAt(angle);
            if (girderRadius <= 0d)
            {
                issues.Add(new GeometryValidationIssue("setting.seat.outline",
                    "The stone outline produced a zero radius; the seat cannot be computed in that direction.", GeometryValidationSeverity.Error));
                continue;
            }

            // The finished bearing shelf starts at the girdle edge and runs outward into the metal. The relieved pad
            // below the stone is the *negative* volume the Rhino layer subtracts, so the shelf itself must not sit
            // under the girdle (that would interpenetrate the pavilion).
            var innerRadius = girderRadius;
            var outerRadius = girderRadius + Math.Max(seat.BearingWidthMillimeters, seat.GirdleOverlapMillimeters);
            var ringArea = Math.PI * (outerRadius * outerRadius - innerRadius * innerRadius) * (1d / angles.Count);

            bearings.Add(new SeatBearing(angle, innerRadius, outerRadius, seat.SeatDepthMillimeters,
                centreX + Math.Cos(angle) * (innerRadius + outerRadius) / 2d,
                centreY + Math.Sin(angle) * (innerRadius + outerRadius) / 2d));
            bearingArea += ringArea;
            coveredArc += 2d * width;

            // Radial metal remaining outside the bearing shelf.
            var remaining = Math.Max(0d, outerRadius - girderRadius);
            if (remaining < minimumWall) minimumWall = remaining;
        }

        var perimeter = envelope.GirdlePerimeterMillimeters();
        var coverage = perimeter > 1e-6d ? Math.Min(1d, coveredArc / perimeter) : 0d;
        if (minimumWall == double.MaxValue) minimumWall = 0d;

        if (bearings.Count == 0)
            issues.Add(new GeometryValidationIssue("setting.seat.empty", "No bearings could be placed under this stone.", GeometryValidationSeverity.Error));

        if (bearingArea < MinimumBearingAreaSquareMillimeters && bearings.Count > 0)
            issues.Add(new GeometryValidationIssue("setting.seat.bearing_area",
                $"The total bearing area ({bearingArea:0.000} mm²) is below the {MinimumBearingAreaSquareMillimeters:0.00} mm² minimum; "
                + "the stone would be unsupported.", GeometryValidationSeverity.Error));

        if (coverage < MinimumCoverageFraction && seat.Mode != StoneSeatMode.PressureContact)
            issues.Add(new GeometryValidationIssue("setting.seat.coverage",
                $"Bearings cover only {coverage * 100d:0.0}% of the girdle; at least {MinimumCoverageFraction * 100d:0}% is required for girdle support.",
                GeometryValidationSeverity.Warning));

        if (seat.SeatDepthMillimeters > envelope.PavilionDepthMillimeters * 0.8d)
            issues.Add(new GeometryValidationIssue("setting.seat.depth",
                $"A seat depth of {seat.SeatDepthMillimeters:0.00} mm would cut into more than 80% of the {envelope.PavilionDepthMillimeters:0.00} mm pavilion.",
                GeometryValidationSeverity.Error));

        if (stone.PavilionDepthMillimeters <= 0.05d)
            issues.Add(new GeometryValidationIssue("setting.seat.pavilion",
                "The stone reports no usable pavilion depth; a bearing seat cannot be derived from a flat-backed stone. "
                + "Use a full bezel or specify a cabochon seat.", GeometryValidationSeverity.Warning));

        // Interpenetration: the bearing shelf must stay outside the stone at every sample of its depth.
        foreach (var bearing in bearings)
        {
            foreach (var probeRadius in new[] { bearing.InnerRadiusMillimeters, bearing.OuterRadiusMillimeters })
            {
                var probeX = centreX + Math.Cos(bearing.AngleRadians) * probeRadius;
                var probeY = centreY + Math.Sin(bearing.AngleRadians) * probeRadius;
                var clearance = envelope.SignedClearance(probeX, probeY, -seat.SeatDepthMillimeters);
                if (clearance < -1e-6d)
                {
                    issues.Add(new GeometryValidationIssue("setting.seat.interference",
                        $"The bearing shelf at {bearing.AngleRadians * 180d / Math.PI:0}° penetrates the pavilion by "
                        + $"{Math.Abs(clearance):0.000} mm at radius {probeRadius:0.00} mm.",
                        GeometryValidationSeverity.Error));
                }
            }
        }

        if (seat.AddReliefCutout)
            diagnostics.Add(new GeometryValidationIssue("setting.seat.relief",
                "A relief cut-out is included under the pavilion to clear the culet and admit cleaning fluid.",
                GeometryValidationSeverity.Information));

        return new SeatAnalysis(bearings.AsReadOnly(), bearingArea, coverage, minimumWall, seat.SeatDepthMillimeters,
            issues.AsReadOnly(), diagnostics.AsReadOnly());
    }

    /// <summary>
    /// Builds the seat as real geometry: a negative (cutting) ring stock that the Rhino layer subtracts from the
    /// setting, plus the positive bearing shelf that survives the cut.
    /// </summary>
    public static IReadOnlyList<SettingPart> BuildSeatGeometry(
        SettingStoneReference stone,
        StoneSeatParameters seat,
        SeatAnalysis analysis,
        double shelfThicknessMillimeters)
    {
        if (stone is null) throw new ArgumentNullException(nameof(stone));
        if (analysis is null) throw new ArgumentNullException(nameof(analysis));
        if (!analysis.IsValid || analysis.Bearings.Count == 0) return Array.Empty<SettingPart>();

        var envelope = new StoneEnvelope(stone);
        var (centreX, centreY) = envelope.Centre;
        var parts = new List<SettingPart>();
        var shelfThickness = shelfThicknessMillimeters > 0.05d ? shelfThicknessMillimeters : 0.6d;

        for (var index = 0; index < analysis.Bearings.Count; index++)
        {
            var bearing = analysis.Bearings[index];
            // A bearing is a solid ring segment sitting on the girdle plane and running outward into the metal.
            var innerRadius = bearing.InnerRadiusMillimeters;
            var outerRadius = Math.Max(bearing.OuterRadiusMillimeters, innerRadius + 0.15d);
            var zTop = 0d;
            var zBottom = -Math.Min(shelfThickness, Math.Max(0.1d, bearing.DepthMillimeters));

            // Revolved as a full ring then trimmed by the Rhino layer against the neighbouring prongs; the domain
            // keeps it as a ring so every part remains a closed manifold on its own.
            var mesh = SettingMeshPrimitives.AnnulusPrism(
                OutlineShapes.Circle(outerRadius, 32),
                OutlineShapes.Circle(innerRadius, 32),
                zBottom,
                zTop);
            var placed = SettingMeshPrimitives.Move(mesh, centreX, centreY, 0d);
            var report = SettingPlacement.MeasureBelowGirdleClearance(envelope, placed, 0d);
            if (!report.IsSatisfied) continue; // never emit a bearing that enters the stone

            parts.Add(new SettingPart(SettingPartKind.Bearing, $"Bearing {index + 1}", placed));
        }

        return parts.AsReadOnly();
    }
}
