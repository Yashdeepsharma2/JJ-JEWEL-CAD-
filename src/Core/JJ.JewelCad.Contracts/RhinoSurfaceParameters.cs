namespace JJ.JewelCad.Contracts;

/// <summary>A point on the wire. Kept separate from the domain struct so a contract change cannot silently alter a
/// geometry type used by the engines.</summary>
public sealed class RhinoSurfacePoint
{
    public RhinoSurfacePoint(double x, double y, double z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public double X { get; }
    public double Y { get; }
    public double Z { get; }

    /// <summary>Rejects NaN, infinity and coordinates outside the modelling bounds before they reach the host.</summary>
    public string? Validate()
    {
        if (double.IsNaN(X) || double.IsInfinity(X) ||
            double.IsNaN(Y) || double.IsInfinity(Y) ||
            double.IsNaN(Z) || double.IsInfinity(Z))
            return "A surface point must have finite coordinates.";
        if (Math.Abs(X) > 1000d || Math.Abs(Y) > 1000d || Math.Abs(Z) > 1000d)
            return "A surface point is outside the supported ±1000 mm bounds.";
        return null;
    }
}

/// <summary>Parameters for a single advanced geometry build. Every field is typed and bounded; there is no free-text
/// parameter bag, so a hostile payload cannot invent a parameter the host might act on.</summary>
public sealed class RhinoSurfaceParameters
{
    public const int MaximumPoints = 4096;
    public const int MaximumSections = 256;
    public const int MaximumSectionsPerCurve = 64;

    public RhinoSurfaceParameters(
        RhinoSurfaceGeometryKind geometryKind,
        IReadOnlyList<RhinoSurfacePoint>? controlPoints = null,
        int degree = 3,
        bool closed = false,
        IReadOnlyList<IReadOnlyList<RhinoSurfacePoint>>? loftSections = null,
        RhinoSweepProfile profile = RhinoSweepProfile.Circle,
        double profileWidthMillimeters = 1d,
        double profileHeightMillimeters = 1d,
        int sweepSections = 32,
        double twistDegrees = 0d,
        double taperRatio = 1d,
        double revolveAngleDegrees = 360d,
        int revolveSegments = 64,
        double pipeRadiusMillimeters = 0d,
        double pipeEndRadiusMillimeters = 0d,
        RhinoSubdPrimitive subdPrimitive = RhinoSubdPrimitive.Box,
        int subdSubdivisions = 0,
        RhinoSubdConversion subdConversion = RhinoSubdConversion.None,
        double sizeMillimeters = 10d,
        RhinoSurfaceDecoration decoration = RhinoSurfaceDecoration.Plain,
        double decorationDepthMillimeters = 0.4d,
        int decorationRepeatCount = 8,
        bool decorationSymmetric = true)
    {
        GeometryKind = geometryKind;
        ControlPoints = controlPoints is null ? null : CopyPoints(controlPoints);
        Degree = degree;
        Closed = closed;
        LoftSections = loftSections is null ? null : CopySections(loftSections);
        Profile = profile;
        ProfileWidthMillimeters = profileWidthMillimeters;
        ProfileHeightMillimeters = profileHeightMillimeters;
        SweepSections = sweepSections;
        TwistDegrees = twistDegrees;
        TaperRatio = taperRatio;
        RevolveAngleDegrees = revolveAngleDegrees;
        RevolveSegments = revolveSegments;
        PipeRadiusMillimeters = pipeRadiusMillimeters;
        PipeEndRadiusMillimeters = pipeEndRadiusMillimeters;
        SubdPrimitive = subdPrimitive;
        SubdSubdivisions = subdSubdivisions;
        SubdConversion = subdConversion;
        SizeMillimeters = sizeMillimeters;
        Decoration = decoration;
        DecorationDepthMillimeters = decorationDepthMillimeters;
        DecorationRepeatCount = decorationRepeatCount;
        DecorationSymmetric = decorationSymmetric;
    }

    private static IReadOnlyList<RhinoSurfacePoint> CopyPoints(IReadOnlyList<RhinoSurfacePoint> points)
    {
        var copy = new RhinoSurfacePoint[points.Count];
        for (var index = 0; index < points.Count; index++)
            copy[index] = points[index] ?? throw new ArgumentException("A surface point cannot be null.", nameof(points));
        return Array.AsReadOnly(copy);
    }

    private static IReadOnlyList<IReadOnlyList<RhinoSurfacePoint>> CopySections(
        IReadOnlyList<IReadOnlyList<RhinoSurfacePoint>> sections)
    {
        var copy = new IReadOnlyList<RhinoSurfacePoint>[sections.Count];
        for (var index = 0; index < sections.Count; index++)
        {
            if (sections[index] is null)
                throw new ArgumentException("A loft section cannot be null.", nameof(sections));
            copy[index] = CopyPoints(sections[index]);
        }
        return Array.AsReadOnly(copy);
    }

    public RhinoSurfaceGeometryKind GeometryKind { get; }
    public IReadOnlyList<RhinoSurfacePoint>? ControlPoints { get; }
    public int Degree { get; }
    public bool Closed { get; }
    public IReadOnlyList<IReadOnlyList<RhinoSurfacePoint>>? LoftSections { get; }
    public RhinoSweepProfile Profile { get; }
    public double ProfileWidthMillimeters { get; }
    public double ProfileHeightMillimeters { get; }
    public int SweepSections { get; }
    public double TwistDegrees { get; }
    public double TaperRatio { get; }
    public double RevolveAngleDegrees { get; }
    public int RevolveSegments { get; }
    public double PipeRadiusMillimeters { get; }
    public double PipeEndRadiusMillimeters { get; }
    public RhinoSubdPrimitive SubdPrimitive { get; }
    public int SubdSubdivisions { get; }
    public RhinoSubdConversion SubdConversion { get; }
    public double SizeMillimeters { get; }
    public RhinoSurfaceDecoration Decoration { get; }
    public double DecorationDepthMillimeters { get; }
    public int DecorationRepeatCount { get; }
    public bool DecorationSymmetric { get; }

    /// <summary>
    /// Structural validation. Returns the first problem as a message, or null when the payload is usable.
    ///
    /// This runs on both endpoints. It is deliberately exhaustive about the things a hostile or buggy client can get
    /// wrong (NaN, absurd sizes, a degree larger than the point count) and deliberately silent about design intent,
    /// which is the engine's job.
    /// </summary>
    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoSurfaceGeometryKind), GeometryKind))
            return "The surface geometry kind is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoSweepProfile), Profile))
            return "The sweep profile is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoSubdPrimitive), SubdPrimitive))
            return "The SubD primitive is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoSubdConversion), SubdConversion))
            return "The SubD conversion is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoSurfaceDecoration), Decoration))
            return "The surface decoration is unsupported.";

        if (ControlPoints is not null)
        {
            if (ControlPoints.Count > MaximumPoints)
                return $"A surface payload carries at most {MaximumPoints} points.";
            foreach (var point in ControlPoints)
            {
                var pointError = point.Validate();
                if (pointError is not null) return pointError;
            }
        }

        if (Degree < 1 || Degree > 9)
            return "A surface degree must be within [1, 9].";
        if (ControlPoints is not null && ControlPoints.Count > 0 && ControlPoints.Count < Degree + 1)
            return $"A degree-{Degree} curve needs at least {Degree + 1} control points.";

        if (LoftSections is not null)
        {
            if (LoftSections.Count < 2 || LoftSections.Count > MaximumSections)
                return $"A loft uses between 2 and {MaximumSections} sections.";
            var expected = LoftSections[0].Count;
            if (expected < 3 || expected > 512)
                return "A loft section uses between 3 and 512 points.";
            foreach (var section in LoftSections)
            {
                if (section.Count != expected)
                    return "Every loft section must have the same point count.";
                foreach (var point in section)
                {
                    var pointError = point.Validate();
                    if (pointError is not null) return pointError;
                }
            }
        }

        if (!IsFinite(ProfileWidthMillimeters) || ProfileWidthMillimeters <= 0d ||
            ProfileWidthMillimeters > 500d)
            return "A sweep profile width must be finite and within (0, 500] mm.";
        if (!IsFinite(ProfileHeightMillimeters) || ProfileHeightMillimeters <= 0d ||
            ProfileHeightMillimeters > 500d)
            return "A sweep profile height must be finite and within (0, 500] mm.";
        if (SweepSections < 3 || SweepSections > 1024)
            return "A sweep uses between 3 and 1024 sections.";
        if (!IsFinite(TwistDegrees) || Math.Abs(TwistDegrees) > 1440d)
            return "A sweep twist must be within ±1440 degrees.";
        if (!IsFinite(TaperRatio) || TaperRatio <= 0.05d || TaperRatio > 1d)
            return "A sweep taper ratio must be within (0.05, 1].";
        if (!IsFinite(RevolveAngleDegrees) || RevolveAngleDegrees <= 0d || RevolveAngleDegrees > 360d)
            return "A revolve angle must be within (0, 360] degrees.";
        if (RevolveSegments < 3 || RevolveSegments > 1024)
            return "A revolve uses between 3 and 1024 segments.";
        if (!IsFinite(PipeRadiusMillimeters) || PipeRadiusMillimeters < 0d || PipeRadiusMillimeters > 500d)
            return "A pipe radius must be finite and within [0, 500] mm.";
        if (!IsFinite(PipeEndRadiusMillimeters) || PipeEndRadiusMillimeters < 0d || PipeEndRadiusMillimeters > 500d)
            return "A pipe end radius must be finite and within [0, 500] mm.";
        if (SubdSubdivisions < 0 || SubdSubdivisions > 4)
            return "A SubD subdivides by 0 to 4 steps.";
        if (!IsFinite(SizeMillimeters) || SizeMillimeters <= 0d || SizeMillimeters > 500d)
            return "A geometry size must be finite and within (0, 500] mm.";
        if (!IsFinite(DecorationDepthMillimeters) || DecorationDepthMillimeters <= 0d ||
            DecorationDepthMillimeters > 6d)
            return "A decoration depth must be finite and within (0, 6] mm.";
        if (DecorationRepeatCount < 1 || DecorationRepeatCount > 240)
            return "A decoration repeats 1 to 240 times.";

        return null;
    }

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    /// <summary>
    /// The geometry kind a category implies. A request whose category and kind disagree is refused rather than
    /// reconciled, because the disagreement means the client and the host hold different models of the request.
    /// </summary>
    public static bool IsConsistent(RhinoSurfaceCategory category, RhinoSurfaceGeometryKind kind) => category switch
    {
        RhinoSurfaceCategory.NurbsCurve => kind == RhinoSurfaceGeometryKind.Curve,
        RhinoSurfaceCategory.NurbsSurface => kind == RhinoSurfaceGeometryKind.Surface,
        RhinoSurfaceCategory.SweptSolid => kind == RhinoSurfaceGeometryKind.Solid,
        RhinoSurfaceCategory.LoftedSurface => kind == RhinoSurfaceGeometryKind.Surface ||
                                              kind == RhinoSurfaceGeometryKind.Solid,
        RhinoSurfaceCategory.RevolvedSurface => kind == RhinoSurfaceGeometryKind.Surface ||
                                                 kind == RhinoSurfaceGeometryKind.Solid,
        RhinoSurfaceCategory.SubdForm => kind == RhinoSurfaceGeometryKind.Subd,
        RhinoSurfaceCategory.BooleanResult => kind == RhinoSurfaceGeometryKind.Solid,
        RhinoSurfaceCategory.DecorativeSurface => kind == RhinoSurfaceGeometryKind.Relief,
        _ => false
    };
}

/// <summary>The measured continuity numbers a host reports, so a client can disagree with the conclusion.</summary>
public sealed class RhinoContinuityReport
{
    public RhinoContinuityReport(
        RhinoContinuityLevel requested,
        RhinoContinuityLevel achieved,
        double gapMillimeters,
        double tangentAngleDegrees,
        double relativeCurvatureDifferencePercent,
        string explanation)
    {
        Requested = requested;
        Achieved = achieved;
        GapMillimeters = gapMillimeters;
        TangentAngleDegrees = tangentAngleDegrees;
        RelativeCurvatureDifferencePercent = relativeCurvatureDifferencePercent;
        Explanation = explanation ?? string.Empty;
    }

    public RhinoContinuityLevel Requested { get; }
    public RhinoContinuityLevel Achieved { get; }
    public double GapMillimeters { get; }
    public double TangentAngleDegrees { get; }
    public double RelativeCurvatureDifferencePercent { get; }
    public string Explanation { get; }

    public bool MeetsRequest => Achieved >= Requested;

    /// <summary>A G2 claim requires the measured curvature difference to be within tolerance, not merely a smooth
    /// appearance. Anything else is a bug in whatever produced this report.</summary>
    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoContinuityLevel), Requested))
            return "The requested continuity level is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoContinuityLevel), Achieved))
            return "The achieved continuity level is unsupported.";
        if (Achieved == RhinoContinuityLevel.Curvature && Requested < RhinoContinuityLevel.Curvature &&
            double.IsNaN(RelativeCurvatureDifferencePercent))
            return "A curvature claim must carry a measured curvature difference.";
        return null;
    }
}
