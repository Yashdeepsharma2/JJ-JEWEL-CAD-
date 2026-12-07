namespace JJ.JewelCad.Contracts;

/// <summary>Plain-value ring inputs in an explicitly declared unit; no RhinoCommon object crosses IPC.</summary>
public sealed class RhinoRingBandParameters
{
    private readonly RhinoProfileVertex[] _customVertices;

    public RhinoRingBandParameters(
        double innerDiameter,
        double bandWidth,
        double radialThickness,
        RhinoLengthUnit unit,
        RhinoJewelleryProfileKind profileKind,
        string profileId,
        string displayName,
        int parameterVersion,
        double taperRatio = 0d,
        RhinoProfileVertex[]? customVertices = null)
    {
        InnerDiameter = innerDiameter;
        BandWidth = bandWidth;
        RadialThickness = radialThickness;
        Unit = unit;
        ProfileKind = profileKind;
        ProfileId = profileId;
        DisplayName = displayName;
        ParameterVersion = parameterVersion;
        TaperRatio = taperRatio;
        _customVertices = customVertices is null ? Array.Empty<RhinoProfileVertex>() : (RhinoProfileVertex[])customVertices.Clone();
    }

    public double InnerDiameter { get; }
    public double BandWidth { get; }
    public double RadialThickness { get; }
    public RhinoLengthUnit Unit { get; }
    public RhinoJewelleryProfileKind ProfileKind { get; }
    public string ProfileId { get; }
    public string DisplayName { get; }
    public int ParameterVersion { get; }
    public double TaperRatio { get; }
    public RhinoProfileVertex[] CustomVertices => (RhinoProfileVertex[])_customVertices.Clone();

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoLengthUnit), Unit) || !Enum.IsDefined(typeof(RhinoJewelleryProfileKind), ProfileKind))
            return "Ring unit or profile kind is unsupported.";
        if (ParameterVersion is < 1 or > 1000 || !IsBounded(ProfileId, 80) || !IsBounded(DisplayName, 160))
            return "Ring parameter metadata is invalid.";

        var millimetersPerUnit = Unit switch
        {
            RhinoLengthUnit.Millimeters => 1d,
            RhinoLengthUnit.Centimeters => 10d,
            RhinoLengthUnit.Meters => 1000d,
            RhinoLengthUnit.Inches => 25.4d,
            RhinoLengthUnit.Feet => 304.8d,
            _ => 0d
        };
        if (!IsFinitePositive(InnerDiameter) || !IsFinitePositive(BandWidth) || !IsFinitePositive(RadialThickness))
            return "Ring dimensions must be finite and positive.";
        if (InnerDiameter * millimetersPerUnit > 1000d || BandWidth * millimetersPerUnit > 200d ||
            RadialThickness * millimetersPerUnit > 100d)
            return "Ring dimensions exceed the supported safety limits.";
        if (!IsFinite(TaperRatio) || TaperRatio is < 0d or >= 0.9d)
            return "Ring taper ratio must be finite and less than 0.9.";
        if (ProfileKind == RhinoJewelleryProfileKind.Tapered && TaperRatio <= 0d)
            return "A tapered profile requires a positive taper ratio.";
        if (ProfileKind != RhinoJewelleryProfileKind.Tapered && TaperRatio != 0d)
            return "Only a tapered profile may set a taper ratio.";
        if ((ProfileKind is RhinoJewelleryProfileKind.Round or RhinoJewelleryProfileKind.Square) &&
            Math.Abs(BandWidth - RadialThickness) * millimetersPerUnit > 0.01d)
            return "Round and square cross-sections require equal band width and radial thickness.";

        if (ProfileKind == RhinoJewelleryProfileKind.CustomClosed)
        {
            if (_customVertices.Length is < 3 or > 256 || _customVertices.Any(vertex => vertex is null))
                return "A custom closed profile requires three to 256 finite vertices.";
            if (_customVertices.Any(vertex => !IsFinite(vertex.RadialFraction) || vertex.RadialFraction is < 0d or > 1d ||
                                              !IsFinite(vertex.AxialFraction) || vertex.AxialFraction is < -0.5d or > 0.5d))
                return "Custom profile vertices are outside their normalized bounds.";
            if (HasDegenerateEdges(_customVertices) || Math.Abs(TwiceArea(_customVertices)) <= 1e-10d)
                return "Custom profile must enclose a non-zero area without zero-length edges.";
            if (HasSelfIntersection(_customVertices))
                return "Custom profile must not self-intersect.";
        }
        else if (_customVertices.Length != 0)
        {
            return "Only a custom closed profile may provide explicit vertices.";
        }
        return null;
    }

    private static bool HasDegenerateEdges(IReadOnlyList<RhinoProfileVertex> vertices)
    {
        for (var index = 0; index < vertices.Count; index++)
        {
            var first = vertices[index];
            var second = vertices[(index + 1) % vertices.Count];
            var radial = first.RadialFraction - second.RadialFraction;
            var axial = first.AxialFraction - second.AxialFraction;
            if (radial * radial + axial * axial <= 1e-20d) return true;
        }
        return false;
    }

    private static double TwiceArea(IReadOnlyList<RhinoProfileVertex> vertices)
    {
        var area = 0d;
        for (var index = 0; index < vertices.Count; index++)
        {
            var first = vertices[index];
            var second = vertices[(index + 1) % vertices.Count];
            area += first.RadialFraction * second.AxialFraction - second.RadialFraction * first.AxialFraction;
        }
        return area;
    }

    private static bool HasSelfIntersection(IReadOnlyList<RhinoProfileVertex> vertices)
    {
        for (var first = 0; first < vertices.Count; first++)
        {
            var firstNext = (first + 1) % vertices.Count;
            for (var second = first + 1; second < vertices.Count; second++)
            {
                var secondNext = (second + 1) % vertices.Count;
                if (firstNext == second || secondNext == first) continue;
                if (SegmentsIntersect(vertices[first], vertices[firstNext], vertices[second], vertices[secondNext])) return true;
            }
        }
        return false;
    }

    private static bool SegmentsIntersect(RhinoProfileVertex a, RhinoProfileVertex b, RhinoProfileVertex c, RhinoProfileVertex d)
    {
        var first = Orientation(a, b, c);
        var second = Orientation(a, b, d);
        var third = Orientation(c, d, a);
        var fourth = Orientation(c, d, b);
        if (first * second < 0d && third * fourth < 0d) return true;
        return Math.Abs(first) <= 1e-12d && OnSegment(a, b, c) ||
               Math.Abs(second) <= 1e-12d && OnSegment(a, b, d) ||
               Math.Abs(third) <= 1e-12d && OnSegment(c, d, a) ||
               Math.Abs(fourth) <= 1e-12d && OnSegment(c, d, b);
    }

    private static double Orientation(RhinoProfileVertex a, RhinoProfileVertex b, RhinoProfileVertex c) =>
        (b.RadialFraction - a.RadialFraction) * (c.AxialFraction - a.AxialFraction) -
        (b.AxialFraction - a.AxialFraction) * (c.RadialFraction - a.RadialFraction);

    private static bool OnSegment(RhinoProfileVertex a, RhinoProfileVertex b, RhinoProfileVertex point) =>
        point.RadialFraction >= Math.Min(a.RadialFraction, b.RadialFraction) - 1e-12d &&
        point.RadialFraction <= Math.Max(a.RadialFraction, b.RadialFraction) + 1e-12d &&
        point.AxialFraction >= Math.Min(a.AxialFraction, b.AxialFraction) - 1e-12d &&
        point.AxialFraction <= Math.Max(a.AxialFraction, b.AxialFraction) + 1e-12d;

    private static bool IsFinitePositive(double value) => IsFinite(value) && value > 0d;
    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    private static bool IsBounded(string? value, int maximumLength) =>
        !(value is null || string.IsNullOrWhiteSpace(value)) && value.Length <= maximumLength && !value.Any(char.IsControl);
}
