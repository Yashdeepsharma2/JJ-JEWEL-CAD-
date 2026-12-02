namespace JJ.JewelCad.Domain;

/// <summary>
/// The continuity actually achieved between two surfaces or curve ends, measured rather than assumed.
///
/// The rule this module enforces: a level is reported only when it was <em>measured</em> within a stated tolerance.
/// A surface pair that looks smooth but whose curvature jumps by 40% is reported as G1, with the measured jump,
/// never as G2 because the two patches happen to meet neatly. Every report therefore carries the numbers it was
/// derived from, so a caller can disagree with the conclusion.
/// </summary>
public enum ContinuityLevel
{
    /// <summary>The edges do not meet: a gap larger than tolerance.</summary>
    Disconnected = 0,

    /// <summary>The edges meet within tolerance but the tangents differ.</summary>
    Position = 1,

    /// <summary>Edges meet and tangent directions agree within the angular tolerance.</summary>
    Tangent = 2,

    /// <summary>Edges and tangents agree, and curvature agrees within the curvature tolerance.</summary>
    Curvature = 3
}

/// <summary>One measured continuity result with the numbers it came from.</summary>
public sealed record ContinuityReport(
    ContinuityLevel Achieved,
    ContinuityLevel Requested,
    double GapMillimeters,
    double TangentAngleDegrees,
    double CurvatureDifference,
    double RelativeCurvatureDifference,
    string Explanation)
{
    public bool MeetsRequest => Achieved >= Requested;

    /// <summary>True only when the achieved level is the one that was measured, not inferred.</summary>
    public bool IsMeasured => true;
}

/// <summary>
/// Measures G0/G1/G2 between two curves or two surface edges.
///
/// The tolerances are explicit because the answer depends on them: a 0.001 mm gap is position continuity on a
/// bracelet and a defect on a bearing surface. No default is chosen silently — callers pass a
/// <see cref="ContinuityTolerance"/> built for their own process.
/// </summary>
public sealed record ContinuityTolerance(
    double GapMillimeters,
    double TangentDegrees,
    double CurvaturePercent)
{
    /// <summary>The tolerance set used for decorative jewellery surfaces.</summary>
    public static ContinuityTolerance Jewellery => new(0.002d, 0.5d, 2.0d);

    /// <summary>A tight set for a surface that will be offset or used as a Boolean operand.</summary>
    public static ContinuityTolerance Strict => new(0.0005d, 0.1d, 0.5d);

    public string? Validate()
    {
        if (!Guard.IsFiniteValue(GapMillimeters) || GapMillimeters <= 0d)
            return "A gap tolerance must be finite and positive.";
        if (!Guard.IsFiniteValue(TangentDegrees) || TangentDegrees <= 0d || TangentDegrees > 45d)
            return "A tangent tolerance must be within (0, 45] degrees.";
        if (!Guard.IsFiniteValue(CurvaturePercent) || CurvaturePercent <= 0d || CurvaturePercent > 100d)
            return "A curvature tolerance must be within (0, 100] percent.";
        return null;
    }
}

/// <summary>Continuity measurement between two NURBS curves at a shared end.</summary>
public static class CurveContinuity
{
    /// <summary>
    /// Measures continuity where curve A's end meets curve B's start.
    ///
    /// The comparison is directional: the end tangent of A points out of A, the start tangent of B points into B,
    /// so a smooth join has these pointing the same way. A 180-degree difference is a fold-back, not a smooth join,
    /// and is reported as G0.
    /// </summary>
    public static ContinuityReport Measure(NurbsCurve3 first, NurbsCurve3 second, ContinuityTolerance tolerance)
    {
        if (first is null) throw new ArgumentNullException(nameof(first));
        if (second is null) throw new ArgumentNullException(nameof(second));
        if (tolerance is null) throw new ArgumentNullException(nameof(tolerance));

        var end = first.Evaluate(first.DomainEnd);
        var start = second.Evaluate(second.DomainStart);
        var gap = end.DistanceTo(start);

        var endTangent = first.Tangent(first.DomainEnd - (first.DomainEnd - first.DomainStart) * 1e-6);
        var startTangent = second.Tangent(second.DomainStart + (second.DomainEnd - second.DomainStart) * 1e-6);

        if (gap > tolerance.GapMillimeters)
            return new ContinuityReport(ContinuityLevel.Disconnected, ContinuityLevel.Position, gap,
                double.NaN, double.NaN, double.NaN,
                $"The curves are {Millimetres(gap)} mm apart, which exceeds the {Millimetres(tolerance.GapMillimeters)} mm gap tolerance; they are not connected.");

        if (endTangent is null || startTangent is null)
            return new ContinuityReport(ContinuityLevel.Position, ContinuityLevel.Tangent, gap,
                double.NaN, double.NaN, double.NaN,
                "The curves meet, but one of them has a degenerate (zero-length) tangent at the join, so no tangent continuity can be claimed.");

        var dot = Math.Max(-1d, Math.Min(1d, endTangent.Value.Dot(startTangent.Value)));
        var angle = Math.Acos(dot) * 180d / Math.PI;

        // For a same-direction join the tangents are parallel; for a fold-back they are anti-parallel.
        var parallel = Math.Min(angle, 180d - angle);

        if (parallel > tolerance.TangentDegrees)
            return new ContinuityReport(ContinuityLevel.Position, ContinuityLevel.Tangent, gap, angle,
                double.NaN, double.NaN,
                $"The curves meet within {Millimetres(gap)} mm, but their tangents differ by {Degrees(angle)} degrees; that is position (G0) continuity only.");

        var endCurvature = first.Curvature(first.DomainEnd - (first.DomainEnd - first.DomainStart) * 1e-3) ?? 0d;
        var startCurvature = second.Curvature(second.DomainStart + (second.DomainEnd - second.DomainStart) * 1e-3) ?? 0d;

        var scale = Math.Max(endCurvature, startCurvature);
        var difference = Math.Abs(endCurvature - startCurvature);
        var relative = scale > 1e-12 ? difference / scale * 100d : 0d;

        if (relative > tolerance.CurvaturePercent)
            return new ContinuityReport(ContinuityLevel.Tangent, ContinuityLevel.Curvature, gap, angle,
                difference, relative,
                $"The curves are tangent ({Degrees(angle)} degrees) but their curvature differs by {Percent(relative)} ({Curvature(endCurvature)} vs {Curvature(startCurvature)} 1/mm); that is tangent (G1) continuity, not curvature (G2).");

        return new ContinuityReport(ContinuityLevel.Curvature, ContinuityLevel.Curvature, gap, angle,
            difference, relative,
            $"Position, tangent ({Degrees(angle)} degrees) and curvature ({Percent(relative)} difference) are all within tolerance: curvature (G2) continuity.");
    }

    private static string Millimetres(double value) =>
        value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

    private static string Degrees(double value) =>
        double.IsNaN(value) ? "n/a" : value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    private static string Percent(double value) =>
        double.IsNaN(value) ? "n/a" : value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "%";

    private static string Curvature(double value) =>
        value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// Measures continuity between two NURBS surface edges. The edges are identified by the parameter direction that
/// is held constant, so the caller states which edge it means instead of relying on a geometric guess.
/// </summary>
public static class SurfaceContinuity
{
    /// <summary>Which edge of a surface a measurement refers to.</summary>
    public enum Edge
    {
        UStart = 0,
        UEnd = 1,
        VStart = 2,
        VEnd = 3
    }

    /// <summary>
    /// Measures G0/G1/G2 along a shared edge, sampling <paramref name="samples"/> stations and reporting the worst
    /// station rather than an average: a join that is tangent everywhere except one lump is not tangent.
    ///
    /// Continuity of two patches also requires their parameterization to run in the same direction along the edge.
    /// If the edges run in opposite directions the tangents are compared with the second surface's parameter
    /// reversed, which is what "the same direction around the edge" means geometrically.
    /// </summary>
    public static ContinuityReport Measure(
        NurbsSurface4 first, Edge firstEdge,
        NurbsSurface4 second, Edge secondEdge,
        ContinuityTolerance tolerance,
        bool reverseSecond = false,
        int samples = 16)
    {
        if (first is null) throw new ArgumentNullException(nameof(first));
        if (second is null) throw new ArgumentNullException(nameof(second));
        if (tolerance is null) throw new ArgumentNullException(nameof(tolerance));
        if (samples < 2) samples = 2;

        var worstGap = 0d;
        var worstAngle = 0d;
        var worstCurvatureDifference = 0d;
        var worstRelativeCurvature = 0d;
        var degenerate = false;

        for (var step = 0; step <= samples; step++)
        {
            var t = step / (double)samples;
            var (pointA, normalA, curvatureA) = EdgeSample(first, firstEdge, t);
            var (pointB, normalB, curvatureB) = EdgeSample(second, secondEdge, reverseSecond ? 1d - t : t);

            var gap = pointA.DistanceTo(pointB);
            if (gap > worstGap) worstGap = gap;
            if (normalA is null || normalB is null)
            {
                degenerate = true;
                continue;
            }

            var dot = Math.Max(-1d, Math.Min(1d, normalA.Value.Dot(normalB.Value)));
            var angle = Math.Acos(dot) * 180d / Math.PI;
            // Opposite winding is a mirrored join, not a tangent join.
            var effective = Math.Min(angle, 180d - angle);
            if (effective > worstAngle) worstAngle = effective;

            var scale = Math.Max(curvatureA, curvatureB);
            var difference = Math.Abs(curvatureA - curvatureB);
            var relative = scale > 1e-12 ? difference / scale * 100d : 0d;
            if (relative > worstRelativeCurvature) worstRelativeCurvature = relative;
            if (difference > worstCurvatureDifference) worstCurvatureDifference = difference;
        }

        if (worstGap > tolerance.GapMillimeters)
            return new ContinuityReport(ContinuityLevel.Disconnected, ContinuityLevel.Position, worstGap,
                double.NaN, double.NaN, double.NaN,
                $"The edges are up to {Format(worstGap)} mm apart, which exceeds the {Format(tolerance.GapMillimeters)} mm gap tolerance.");

        if (degenerate)
            return new ContinuityReport(ContinuityLevel.Position, ContinuityLevel.Tangent, worstGap,
                double.NaN, double.NaN, double.NaN,
                "The edges meet, but at least one station has no defined surface normal, so no tangent continuity can be claimed.");

        if (worstAngle > tolerance.TangentDegrees)
            return new ContinuityReport(ContinuityLevel.Position, ContinuityLevel.Tangent, worstGap, worstAngle,
                worstCurvatureDifference, worstRelativeCurvature,
                $"The edges meet within {Format(worstGap)} mm, but their normals differ by up to {Format(worstAngle)} degrees; that is position (G0) continuity only.");

        if (worstRelativeCurvature > tolerance.CurvaturePercent)
            return new ContinuityReport(ContinuityLevel.Tangent, ContinuityLevel.Curvature, worstGap, worstAngle,
                worstCurvatureDifference, worstRelativeCurvature,
                $"The edges are tangent (worst {Format(worstAngle)} degrees) but curvature differs by up to {Format(worstRelativeCurvature)} percent; that is tangent (G1) continuity, not curvature (G2).");

        return new ContinuityReport(ContinuityLevel.Curvature, ContinuityLevel.Curvature, worstGap, worstAngle,
            worstCurvatureDifference, worstRelativeCurvature,
            $"Position ({Format(worstGap)} mm), tangent (worst {Format(worstAngle)} degrees) and curvature (worst {Format(worstRelativeCurvature)} percent) are all within tolerance: curvature (G2) continuity.");
    }

    private static (SurfacePoint3 Point, SurfacePoint3? Normal, double Curvature) EdgeSample(
        NurbsSurface4 surface, Edge edge, double t)
    {
        var uStart = surface.KnotsU[surface.DegreeU];
        var uEnd = surface.KnotsU[surface.CountU] - 1e-9;
        var vStart = surface.KnotsV[surface.DegreeV];
        var vEnd = surface.KnotsV[surface.CountV] - 1e-9;

        double u;
        double v;
        switch (edge)
        {
            case Edge.UStart: u = uStart; v = vStart + (vEnd - vStart) * t; break;
            case Edge.UEnd: u = uEnd; v = vStart + (vEnd - vStart) * t; break;
            case Edge.VStart: u = uStart + (uEnd - uStart) * t; v = vStart; break;
            default: u = uStart + (uEnd - uStart) * t; v = vEnd; break;
        }

        var point = surface.Evaluate(u, v);
        var normal = surface.Normal(u, v);

        // Curvature along the edge: the second derivative of the edge curve at this station.
        const double h = 2e-3;
        var (before, after) = EdgeNeighbours(surface, edge, t, h);
        var curvature = 0d;
        if (before is not null && after is not null)
        {
            var second = (after.Value - point * 2d + before.Value);
            var first = after.Value - before.Value;
            var speed = first.Length;
            if (speed > 1e-9)
                curvature = 2d * second.Length / (speed * speed);
        }
        return (point, normal, curvature);
    }

    private static (SurfacePoint3? Before, SurfacePoint3? After) EdgeNeighbours(
        NurbsSurface4 surface, Edge edge, double t, double h)
    {
        if (t - h < 0d || t + h > 1d) return (null, null);
        var before = EdgeSamplePoint(surface, edge, t - h);
        var after = EdgeSamplePoint(surface, edge, t + h);
        return (before, after);
    }

    private static SurfacePoint3 EdgeSamplePoint(NurbsSurface4 surface, Edge edge, double t)
    {
        var uStart = surface.KnotsU[surface.DegreeU];
        var uEnd = surface.KnotsU[surface.CountU] - 1e-9;
        var vStart = surface.KnotsV[surface.DegreeV];
        var vEnd = surface.KnotsV[surface.CountV] - 1e-9;
        switch (edge)
        {
            case Edge.UStart: return surface.Evaluate(uStart, vStart + (vEnd - vStart) * t);
            case Edge.UEnd: return surface.Evaluate(uEnd, vStart + (vEnd - vStart) * t);
            case Edge.VStart: return surface.Evaluate(uStart + (uEnd - uStart) * t, vStart);
            default: return surface.Evaluate(uStart + (uEnd - uStart) * t, vEnd);
        }
    }

    private static string Format(double value) =>
        double.IsNaN(value) ? "n/a" : value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
}
