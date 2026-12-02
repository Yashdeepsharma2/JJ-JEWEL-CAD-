namespace JJ.JewelCad.Domain;

/// <summary>Reusable cross-section profile that is independent of RhinoCommon geometry types.</summary>
public sealed class JewelleryProfileDefinition
{
    private readonly ProfileVertex[] _vertices;

    public JewelleryProfileDefinition(
        string profileId,
        JewelleryProfileKind kind,
        double taperRatio = 0d,
        IEnumerable<ProfileVertex>? customVertices = null)
    {
        ProfileId = Guard.Required(profileId, nameof(profileId), 80);
        if (!Enum.IsDefined(typeof(JewelleryProfileKind), kind))
            throw new DomainValidationException("Jewellery profile kind is unsupported.", nameof(kind));
        Kind = kind;
        if (double.IsNaN(taperRatio) || double.IsInfinity(taperRatio) || taperRatio is < 0d or >= 0.9d)
            throw new DomainValidationException("Profile taper ratio must be finite and between zero and 0.9.", nameof(taperRatio));
        TaperRatio = taperRatio;

        var vertices = customVertices?.ToArray() ?? Array.Empty<ProfileVertex>();
        if (vertices.Length > 3 && vertices[0].Equals(vertices[vertices.Length - 1]))
            Array.Resize(ref vertices, vertices.Length - 1);
        if (vertices.Length > 256)
            throw new DomainValidationException("A custom profile cannot contain more than 256 vertices.", nameof(customVertices));
        if (Kind == JewelleryProfileKind.CustomClosed && vertices.Length < 3)
            throw new DomainValidationException("A custom closed profile requires at least three distinct vertices.", nameof(customVertices));
        if (Kind == JewelleryProfileKind.Tapered && taperRatio <= 0d)
            throw new DomainValidationException("A tapered profile requires a positive taper ratio.", nameof(taperRatio));
        if (Kind != JewelleryProfileKind.CustomClosed && vertices.Length != 0)
            throw new DomainValidationException("Only custom profiles may provide explicit vertices.", nameof(customVertices));
        if (Kind != JewelleryProfileKind.Tapered && taperRatio != 0d)
            throw new DomainValidationException("Only a tapered profile may set a taper ratio.", nameof(taperRatio));

        _vertices = vertices;
    }

    public string ProfileId { get; }
    public JewelleryProfileKind Kind { get; }
    public double TaperRatio { get; }
    public IReadOnlyList<ProfileVertex> CustomVertices => Array.AsReadOnly((ProfileVertex[])_vertices.Clone());

    public GeometryValidationResult Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        if (Kind == JewelleryProfileKind.Tapered && TaperRatio <= 0d)
            issues.Add(new GeometryValidationIssue("profile.taper.required", "A tapered profile requires a positive taper ratio.", GeometryValidationSeverity.Error, nameof(TaperRatio)));

        if (Kind != JewelleryProfileKind.CustomClosed) return new GeometryValidationResult(issues);
        if (_vertices.Length < 3)
        {
            issues.Add(new GeometryValidationIssue("profile.vertices.insufficient", "A closed profile needs at least three vertices.", GeometryValidationSeverity.Error));
            return new GeometryValidationResult(issues);
        }

        for (var index = 0; index < _vertices.Length; index++)
        {
            var current = _vertices[index];
            var next = _vertices[(index + 1) % _vertices.Length];
            if (DistanceSquared(current, next) <= 1e-20d)
                issues.Add(new GeometryValidationIssue("profile.edge.degenerate", "Custom profile contains a zero-length edge.", GeometryValidationSeverity.Error));
        }

        var twiceArea = 0d;
        for (var index = 0; index < _vertices.Length; index++)
        {
            var first = _vertices[index];
            var second = _vertices[(index + 1) % _vertices.Length];
            twiceArea += first.RadialFraction * second.AxialFraction - second.RadialFraction * first.AxialFraction;
        }
        if (Math.Abs(twiceArea) <= 1e-10d)
            issues.Add(new GeometryValidationIssue("profile.area.zero", "Custom profile vertices must enclose non-zero area.", GeometryValidationSeverity.Error));
        if (HasSelfIntersection(_vertices))
            issues.Add(new GeometryValidationIssue("profile.self_intersection", "Custom profile must not self-intersect.", GeometryValidationSeverity.Error));
        return new GeometryValidationResult(issues);
    }

    private static bool HasSelfIntersection(IReadOnlyList<ProfileVertex> vertices)
    {
        var count = vertices.Count;
        for (var first = 0; first < count; first++)
        {
            var firstNext = (first + 1) % count;
            for (var second = first + 1; second < count; second++)
            {
                var secondNext = (second + 1) % count;
                if (first == second || firstNext == second || secondNext == first) continue;
                if (SegmentsIntersect(vertices[first], vertices[firstNext], vertices[second], vertices[secondNext])) return true;
            }
        }
        return false;
    }

    private static bool SegmentsIntersect(ProfileVertex a, ProfileVertex b, ProfileVertex c, ProfileVertex d)
    {
        var o1 = Orientation(a, b, c);
        var o2 = Orientation(a, b, d);
        var o3 = Orientation(c, d, a);
        var o4 = Orientation(c, d, b);
        if (o1 * o2 < 0d && o3 * o4 < 0d) return true;
        return Math.Abs(o1) <= 1e-12d && OnSegment(a, b, c) ||
               Math.Abs(o2) <= 1e-12d && OnSegment(a, b, d) ||
               Math.Abs(o3) <= 1e-12d && OnSegment(c, d, a) ||
               Math.Abs(o4) <= 1e-12d && OnSegment(c, d, b);
    }

    private static double Orientation(ProfileVertex a, ProfileVertex b, ProfileVertex c) =>
        (b.RadialFraction - a.RadialFraction) * (c.AxialFraction - a.AxialFraction) -
        (b.AxialFraction - a.AxialFraction) * (c.RadialFraction - a.RadialFraction);

    private static bool OnSegment(ProfileVertex a, ProfileVertex b, ProfileVertex point) =>
        point.RadialFraction >= Math.Min(a.RadialFraction, b.RadialFraction) - 1e-12d &&
        point.RadialFraction <= Math.Max(a.RadialFraction, b.RadialFraction) + 1e-12d &&
        point.AxialFraction >= Math.Min(a.AxialFraction, b.AxialFraction) - 1e-12d &&
        point.AxialFraction <= Math.Max(a.AxialFraction, b.AxialFraction) + 1e-12d;

    private static double DistanceSquared(ProfileVertex a, ProfileVertex b)
    {
        var radial = a.RadialFraction - b.RadialFraction;
        var axial = a.AxialFraction - b.AxialFraction;
        return radial * radial + axial * axial;
    }
}
