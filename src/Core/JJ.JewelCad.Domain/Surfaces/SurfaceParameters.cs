namespace JJ.JewelCad.Domain;

/// <summary>
/// The size envelope a surface model lives in. Every builder checks its result against these bounds, because a
/// jewellery piece is measured in millimetres and a surface that leaves this box is a units bug or a runaway
/// control point, not a design.
/// </summary>
public static class AdvancedGeometryBounds
{
    public const double MaximumMillimetres = 500d;
    public const double MinimumFeatureMillimetres = 0.05d;
    public const int MaximumControlPoints = 4096;
    public const int MaximumSections = 256;
    public const int MaximumSubdFaces = 100_000;
    public const int MaximumDecorationPitch = 5000;
}

/// <summary>
/// A NURBS curve definition: the points, the degree, and whether the curve interpolates or approximates them.
/// Immutable and self-validating, so a builder that receives one knows the numbers are usable.
/// </summary>
public sealed record CurveDefinition
{
    private readonly SurfacePoint3[] _points;
    private readonly double[]? _knots;

    public CurveDefinition(
        CurveDefinitionKind kind,
        IReadOnlyList<SurfacePoint3> points,
        int degree,
        bool closed = false,
        IReadOnlyList<double>? knots = null)
    {
        if (!Enum.IsDefined(typeof(CurveDefinitionKind), kind))
            throw new DomainValidationException("The curve definition kind is unsupported.", nameof(kind));
        if (points is null) throw new ArgumentNullException(nameof(points));
        if (!Enum.IsDefined(typeof(CurveDefinitionKind), kind))
            throw new DomainValidationException("The curve definition kind is unsupported.", nameof(kind));

        var minimum = kind == CurveDefinitionKind.Polyline ? 2 : 2;
        if (points.Count < minimum)
            throw new DomainValidationException($"A curve needs at least {minimum} points.", nameof(points));
        if (points.Count > AdvancedGeometryBounds.MaximumControlPoints)
            throw new DomainValidationException(
                $"A curve holds at most {AdvancedGeometryBounds.MaximumControlPoints} points.", nameof(points));

        if (degree < 1 || degree > NurbsBasis.MaximumDegree)
            throw new DomainValidationException(
                $"A curve degree must be within [1, {NurbsBasis.MaximumDegree}].", nameof(degree));

        if (kind == CurveDefinitionKind.Polyline && degree != 1)
            throw new DomainValidationException(
                "A polyline definition is degree 1; use a control-point definition for a smooth curve.", nameof(degree));

        if (points.Count < degree + 1)
            throw new DomainValidationException(
                $"A degree-{degree} curve needs at least {degree + 1} points, but {points.Count} were supplied.",
                nameof(points));

        if (closed && points.Count < 3)
            throw new DomainValidationException("A closed curve needs at least three points.", nameof(points));

        _points = new SurfacePoint3[points.Count];
        for (var index = 0; index < points.Count; index++) _points[index] = points[index];
        _knots = knots is null ? null : CopyKnots(knots);
        Kind = kind;
        Degree = degree;
        IsClosed = closed;
    }

    private static double[] CopyKnots(IReadOnlyList<double> knots)
    {
        var copy = new double[knots.Count];
        for (var index = 0; index < knots.Count; index++) copy[index] = knots[index];
        return copy;
    }

    public CurveDefinitionKind Kind { get; }
    public int Degree { get; }
    public bool IsClosed { get; }
    public IReadOnlyList<SurfacePoint3> Points => Array.AsReadOnly((SurfacePoint3[])_points.Clone());
    public IReadOnlyList<double>? Knots => _knots is null ? null : Array.AsReadOnly((double[])_knots.Clone());

    /// <summary>
    /// The polyline has zero span between its ends when the first and last points coincide, which makes a closed
    /// polyline's last segment a duplicate of nothing. Removing that duplicate is done by <see cref="ClosedRing"/>,
    /// which the sweep engines use, so the closed case is explicit rather than accidental.
    /// </summary>
    public IReadOnlyList<SurfacePoint3> ClosedRing()
    {
        if (!IsClosed) return Points;
        var points = Points;
        if (points[points.Count - 1].DistanceTo(points[0]) <= 1e-9)
        {
            var trimmed = new SurfacePoint3[points.Count - 1];
            for (var index = 0; index < trimmed.Length; index++) trimmed[index] = points[index];
            return Array.AsReadOnly(trimmed);
        }
        return points;
    }

    /// <summary>Total length of the control polygon; a cheap lower bound for the curve length.</summary>
    public double PolygonLength()
    {
        var total = 0d;
        for (var index = 1; index < _points.Length; index++)
            total += _points[index].DistanceTo(_points[index - 1]);
        if (IsClosed && _points.Length > 2) total += _points[0].DistanceTo(_points[_points.Length - 1]);
        return total;
    }

    /// <summary>True when any two consecutive points coincide, which makes an interpolating fit singular.</summary>
    public bool HasCoincidentPoints()
    {
        for (var index = 1; index < _points.Length; index++)
            if (_points[index].DistanceTo(_points[index - 1]) <= 1e-9) return true;
        return false;
    }
}

/// <summary>
/// A control net for a NURBS surface: rows in U, columns in V. The net is validated for degeneracy here rather than
/// in the surface constructor so the failure names the parameter that produced it.
/// </summary>
public sealed record ControlNet
{
    private readonly SurfacePoint3[,] _points;

    public ControlNet(SurfacePoint3[,] points, int degreeU, int degreeV)
    {
        if (points is null) throw new ArgumentNullException(nameof(points));
        CountU = points.GetLength(0);
        CountV = points.GetLength(1);

        if (CountU < 2 || CountV < 2)
            throw new DomainValidationException("A control net needs at least 2 rows and 2 columns.", nameof(points));
        if (CountU > AdvancedGeometryBounds.MaximumControlPoints ||
            CountV > AdvancedGeometryBounds.MaximumControlPoints)
            throw new DomainValidationException(
                $"A control net holds at most {AdvancedGeometryBounds.MaximumControlPoints} rows or columns.",
                nameof(points));
        if (degreeU < 1 || degreeU >= CountU)
            throw new DomainValidationException("A surface degree must be at least 1 and less than its row count.", nameof(degreeU));
        if (degreeV < 1 || degreeV >= CountV)
            throw new DomainValidationException("A surface degree must be at least 1 and less than its column count.", nameof(degreeV));

        _points = new SurfacePoint3[CountU, CountV];
        for (var u = 0; u < CountU; u++)
            for (var v = 0; v < CountV; v++)
                _points[u, v] = points[u, v];

        DegreeU = degreeU;
        DegreeV = degreeV;
    }

    public int CountU { get; }
    public int CountV { get; }
    public int DegreeU { get; }
    public int DegreeV { get; }

    public SurfacePoint3[,] Points
    {
        get
        {
            var copy = new SurfacePoint3[CountU, CountV];
            for (var u = 0; u < CountU; u++)
                for (var v = 0; v < CountV; v++)
                    copy[u, v] = _points[u, v];
            return copy;
        }
    }

    public SurfacePoint3 At(int u, int v) => _points[u, v];

    /// <summary>Builds the evaluated surface this net defines.</summary>
    public NurbsSurface4 ToSurface() => new(Points, DegreeU, DegreeV);
}

/// <summary>
/// A sweep: a profile travelling along a rail. The profile is closed by definition (an open profile swept along a
/// rail produces a surface, not a solid, and the jewellery engines need solids).
/// </summary>
public sealed record SweepConfiguration
{
    public SweepConfiguration(
        SweepProfile profile,
        double profileWidthMillimeters,
        double profileHeightMillimeters,
        SweepFrame frame = SweepFrame.Rail,
        int sections = 32,
        double twistDegrees = 0d,
        double taperRatio = 1d,
        IReadOnlyList<SurfacePoint3>? customProfile = null,
        bool capEnds = true)
    {
        if (!Enum.IsDefined(typeof(SweepProfile), profile))
            throw new DomainValidationException("The sweep profile is unsupported.", nameof(profile));
        if (!Enum.IsDefined(typeof(SweepFrame), frame))
            throw new DomainValidationException("The sweep frame is unsupported.", nameof(frame));

        if (!Guard.IsFiniteValue(profileWidthMillimeters) ||
            profileWidthMillimeters < AdvancedGeometryBounds.MinimumFeatureMillimetres ||
            profileWidthMillimeters > AdvancedGeometryBounds.MaximumMillimetres)
            throw new DomainValidationException(
                $"A sweep profile width must be within [{AdvancedGeometryBounds.MinimumFeatureMillimetres}, " +
                $"{AdvancedGeometryBounds.MaximumMillimetres}] mm.", nameof(profileWidthMillimeters));

        if (!Guard.IsFiniteValue(profileHeightMillimeters) ||
            profileHeightMillimeters < AdvancedGeometryBounds.MinimumFeatureMillimetres ||
            profileHeightMillimeters > AdvancedGeometryBounds.MaximumMillimetres)
            throw new DomainValidationException(
                $"A sweep profile height must be within [{AdvancedGeometryBounds.MinimumFeatureMillimetres}, " +
                $"{AdvancedGeometryBounds.MaximumMillimetres}] mm.", nameof(profileHeightMillimeters));

        if (profile == SweepProfile.Circle && Math.Abs(profileWidthMillimeters - profileHeightMillimeters) > 1e-9)
            throw new DomainValidationException(
                "A circular sweep profile requires equal width and height; use an oval for a different ratio.",
                nameof(profileHeightMillimeters));

        if (profile == SweepProfile.Custom)
        {
            if (customProfile is null || customProfile.Count < 3)
                throw new DomainValidationException(
                    "A custom sweep profile requires at least three points.", nameof(customProfile));
            if (customProfile.Count > 512)
                throw new DomainValidationException("A custom sweep profile holds at most 512 points.", nameof(customProfile));
        }
        else if (customProfile is not null)
        {
            throw new DomainValidationException(
                "A custom profile list is only valid for the Custom profile kind.", nameof(customProfile));
        }

        if (sections < 3 || sections > 1024)
            throw new DomainValidationException("A sweep uses between 3 and 1024 sections.", nameof(sections));
        if (!Guard.IsFiniteValue(twistDegrees) || Math.Abs(twistDegrees) > 1440d)
            throw new DomainValidationException("A sweep twist must be within ±1440 degrees.", nameof(twistDegrees));
        if (!Guard.IsFiniteValue(taperRatio) || taperRatio <= 0.05d || taperRatio > 1d)
            throw new DomainValidationException("A sweep taper ratio must be within (0.05, 1].", nameof(taperRatio));

        Profile = profile;
        ProfileWidthMillimeters = profileWidthMillimeters;
        ProfileHeightMillimeters = profileHeightMillimeters;
        Frame = frame;
        Sections = sections;
        TwistDegrees = twistDegrees;
        TaperRatio = taperRatio;
        CustomProfile = customProfile is null
            ? null
            : Array.AsReadOnly(CopyCustom(customProfile));
        CapEnds = capEnds;
    }

    private static SurfacePoint3[] CopyCustom(IReadOnlyList<SurfacePoint3> points)
    {
        var copy = new SurfacePoint3[points.Count];
        for (var index = 0; index < points.Count; index++) copy[index] = points[index];
        return copy;
    }

    public SweepProfile Profile { get; }
    public double ProfileWidthMillimeters { get; }
    public double ProfileHeightMillimeters { get; }
    public SweepFrame Frame { get; }
    public int Sections { get; }
    public double TwistDegrees { get; }
    public double TaperRatio { get; }
    public IReadOnlyList<SurfacePoint3>? CustomProfile { get; }
    public bool CapEnds { get; }

    /// <summary>The smallest cross-section dimension of the built profile, which bounds the metal thickness.</summary>
    public double MinimumThicknessMillimeters =>
        Math.Min(ProfileWidthMillimeters, ProfileHeightMillimeters) * TaperRatio;
}

/// <summary>
/// A loft: a sequence of closed section curves joined into one surface (or solid, when capped). Sections must be
/// ordered along the loft direction; the builder checks that rather than trusting the caller, because a shuffled
/// section list produces a self-intersecting solid that Rhino accepts.
/// </summary>
public sealed record LoftConfiguration
{
    public LoftConfiguration(
        int sectionCount,
        int sectionPoints,
        bool closedSections = true,
        bool capEnds = true,
        int degree = 3,
        bool ruled = false)
    {
        if (sectionCount < 2 || sectionCount > AdvancedGeometryBounds.MaximumSections)
            throw new DomainValidationException(
                $"A loft uses between 2 and {AdvancedGeometryBounds.MaximumSections} sections.", nameof(sectionCount));
        if (sectionPoints < 3 || sectionPoints > 512)
            throw new DomainValidationException("A loft section uses between 3 and 512 points.", nameof(sectionPoints));
        if (degree < 1 || degree > 5)
            throw new DomainValidationException("A loft degree must be within [1, 5].", nameof(degree));
        if (ruled && degree != 1)
            throw new DomainValidationException("A ruled loft is degree 1 by definition.", nameof(degree));

        SectionCount = sectionCount;
        SectionPoints = sectionPoints;
        ClosedSections = closedSections;
        CapEnds = capEnds;
        Degree = degree;
        Ruled = ruled;
    }

    public int SectionCount { get; }
    public int SectionPoints { get; }
    public bool ClosedSections { get; }
    public bool CapEnds { get; }
    public int Degree { get; }
    public bool Ruled { get; }

    /// <summary>The vertex count of the lofted surface mesh: sections x points, with closed sections wrapping.</summary>
    public int SurfaceVertexCount => SectionCount * SectionPoints;

    /// <summary>Triangle count if the loft is triangulated, with 2 triangles per quad per strip.</summary>
    public int TriangleCount
    {
        get
        {
            var strips = ClosedSections ? SectionCount - 1 : SectionCount - 1;
            var quads = Strips * SectionPoints;
            var caps = CapEnds && ClosedSections ? 2 * SectionPoints : 0;
            return quads * 2 + caps;
        }
    }

    private int Strips => SectionCount - 1;
}

/// <summary>A revolve: a profile curve swept through an angle about an axis. A full 360-degree revolve of a closed
/// profile is a solid of revolution; a partial one has two flat ends.</summary>
public sealed record RevolveConfiguration
{
    public RevolveConfiguration(
        double angleDegrees,
        int segments,
        SurfacePoint3 axisStart,
        SurfacePoint3 axisEnd,
        bool capEnds = true)
    {
        if (!Guard.IsFiniteValue(angleDegrees) || angleDegrees <= 0d || angleDegrees > 360d)
            throw new DomainValidationException("A revolve angle must be within (0, 360] degrees.", nameof(angleDegrees));
        if (segments < 3 || segments > 1024)
            throw new DomainValidationException("A revolve uses between 3 and 1024 segments.", nameof(segments));
        if (axisStart.DistanceTo(axisEnd) <= 1e-9)
            throw new DomainValidationException("A revolve axis must have length.", nameof(axisEnd));

        AngleDegrees = angleDegrees;
        Segments = segments;
        AxisStart = axisStart;
        AxisEnd = axisEnd;
        CapEnds = capEnds;
    }

    public double AngleDegrees { get; }
    public int Segments { get; }
    public SurfacePoint3 AxisStart { get; }
    public SurfacePoint3 AxisEnd { get; }
    public bool CapEnds { get; }

    public bool IsFullTurn => Math.Abs(AngleDegrees - 360d) <= 1e-9;
}

/// <summary>A pipe: a circular sweep along a rail with an optionally varying radius.</summary>
public sealed record PipeConfiguration
{
    public PipeConfiguration(
        double radiusMillimeters,
        double endRadiusMillimeters = 0d,
        int sides = 32,
        bool capEnds = true)
    {
        if (!Guard.IsFiniteValue(radiusMillimeters) ||
            radiusMillimeters < AdvancedGeometryBounds.MinimumFeatureMillimetres ||
            radiusMillimeters > AdvancedGeometryBounds.MaximumMillimetres)
            throw new DomainValidationException(
                $"A pipe radius must be within [{AdvancedGeometryBounds.MinimumFeatureMillimetres}, " +
                $"{AdvancedGeometryBounds.MaximumMillimetres}] mm.", nameof(radiusMillimeters));
        if (!Guard.IsFiniteValue(endRadiusMillimeters) || endRadiusMillimeters < 0d)
            throw new DomainValidationException("A pipe end radius must be finite and non-negative.", nameof(endRadiusMillimeters));
        if (endRadiusMillimeters > 0d && endRadiusMillimeters > AdvancedGeometryBounds.MaximumMillimetres)
            throw new DomainValidationException("A pipe end radius is outside the supported bounds.", nameof(endRadiusMillimeters));
        if (sides < 3 || sides > 256)
            throw new DomainValidationException("A pipe uses between 3 and 256 sides.", nameof(sides));

        RadiusMillimeters = radiusMillimeters;
        EndRadiusMillimeters = endRadiusMillimeters;
        Sides = sides;
        CapEnds = capEnds;
    }

    public double RadiusMillimeters { get; }
    public double EndRadiusMillimeters { get; }
    public int Sides { get; }
    public bool CapEnds { get; }

    /// <summary>True when the radius changes along the rail, which is a genuine cone and not an error.</summary>
    public bool IsVariableRadius => EndRadiusMillimeters > 0d &&
                                    Math.Abs(EndRadiusMillimeters - RadiusMillimeters) > 1e-9;
}

/// <summary>
/// A blend or fillet between two surfaces. The radius is the fillet radius; a variable-radius fillet supplies a
/// start and end radius and is interpolated along the edge.
/// </summary>
public sealed record BlendConfiguration
{
    public BlendConfiguration(
        double radiusMillimeters,
        ContinuityLevel continuity = ContinuityLevel.Tangent,
        double endRadiusMillimeters = 0d,
        int samples = 24,
        ContinuityTolerance? tolerance = null)
    {
        if (!Guard.IsFiniteValue(radiusMillimeters) ||
            radiusMillimeters < AdvancedGeometryBounds.MinimumFeatureMillimetres ||
            radiusMillimeters > AdvancedGeometryBounds.MaximumMillimetres)
            throw new DomainValidationException(
                $"A blend radius must be within [{AdvancedGeometryBounds.MinimumFeatureMillimetres}, " +
                $"{AdvancedGeometryBounds.MaximumMillimetres}] mm.", nameof(radiusMillimeters));
        if (!Enum.IsDefined(typeof(ContinuityLevel), continuity))
            throw new DomainValidationException("The continuity level is unsupported.", nameof(continuity));
        if (!Guard.IsFiniteValue(endRadiusMillimeters) || endRadiusMillimeters < 0d)
            throw new DomainValidationException("A blend end radius must be finite and non-negative.", nameof(endRadiusMillimeters));
        if (samples < 4 || samples > 512)
            throw new DomainValidationException("A blend uses between 4 and 512 samples.", nameof(samples));

        var chosen = tolerance ?? ContinuityTolerance.Jewellery;
        var toleranceError = chosen.Validate();
        if (toleranceError is not null) throw new DomainValidationException(toleranceError, nameof(tolerance));

        RadiusMillimeters = radiusMillimeters;
        EndRadiusMillimeters = endRadiusMillimeters;
        Continuity = continuity;
        Samples = samples;
        Tolerance = chosen;
    }

    public double RadiusMillimeters { get; }
    public double EndRadiusMillimeters { get; }
    public ContinuityLevel Continuity { get; }
    public int Samples { get; }
    public ContinuityTolerance Tolerance { get; }

    public bool IsVariableRadius => EndRadiusMillimeters > 0d &&
                                    Math.Abs(EndRadiusMillimeters - RadiusMillimeters) > 1e-9;

    /// <summary>The radius at a normalized position along the edge.</summary>
    public double RadiusAt(double fraction)
    {
        var clamped = Math.Max(0d, Math.Min(1d, fraction));
        if (!IsVariableRadius) return RadiusMillimeters;
        return RadiusMillimeters + (EndRadiusMillimeters - RadiusMillimeters) * clamped;
    }

    /// <summary>
    /// A fillet cannot be larger than the material available. This is a guard, not a warning: a 3 mm fillet on a
    /// 1 mm-thick band is not a fillet, it is the deletion of the band.
    /// </summary>
    public string? ValidateAgainstThickness(double availableMillimeters)
    {
        if (!Guard.IsFiniteValue(availableMillimeters) || availableMillimeters <= 0d)
            return "The available material thickness must be finite and positive.";
        var largest = Math.Max(RadiusMillimeters, EndRadiusMillimeters);
        if (largest > availableMillimeters * 0.5d + 1e-9)
            return $"A {largest.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} mm fillet " +
                   $"exceeds half of the {availableMillimeters.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} mm " +
                   "material available; it would remove metal rather than round a corner.";
        return null;
    }
}
