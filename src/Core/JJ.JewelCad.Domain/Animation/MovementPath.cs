using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Animation;

/// <summary>What happens to a component's orientation as it travels a path.</summary>
public enum PathOrientationMode
{
    /// <summary>The component keeps the orientation it has in the design. Right for sliding a part along a rail.</summary>
    KeepOriginal = 0,

    /// <summary>The component turns to face along the path. Right for a bead travelling a chain.</summary>
    FollowPath = 1,

    /// <summary>The component spins about the path tangent as it travels. Right for a rolling part.</summary>
    SpinAboutTangent = 2
}

/// <summary>One point on a movement path.</summary>
public sealed record PathPoint
{
    private PathPoint(AnimationVector position, double? tangentX, double? tangentY, double? tangentZ)
    {
        Position = position;
        Tangent = tangentX is null || tangentY is null || tangentZ is null
            ? null
            : new AnimationVector(tangentX.Value, tangentY.Value, tangentZ.Value);
    }

    public AnimationVector Position { get; }

    /// <summary>
    /// The path direction at this point, or null to have it computed from the neighbouring points.
    ///
    /// Supplied explicitly when the host has the real curve tangent, which is more accurate than a finite difference across two
    /// sampled points on a tightly curved section.
    /// </summary>
    public AnimationVector? Tangent { get; }

    public static PathPoint Create(AnimationVector position, AnimationVector? tangent = null) =>
        new(
            position ?? throw new ArgumentNullException(nameof(position)),
            tangent?.X, tangent?.Y, tangent?.Z);
}

/// <summary>
/// A movement path: a polyline a component travels along, with direction and speed settings.
///
/// <para><b>Why a polyline rather than a Rhino curve.</b> The domain does not reference RhinoCommon, and a path that has to survive
/// saving and reopening should be data. The host adapter samples a real curve into points and passes them here, so a user still
/// draws a genuine Rhino curve — they just cannot hand the animation a curve object whose lifetime the document controls.</para>
///
/// <para><b>What this is good for.</b> Placing a stone along a setting rail, running a bead along a chain, animating a component
/// into position during an assembly sequence, and a rotating display move.</para>
///
/// <para><b>What it is not.</b> It is not a simulation of a flexible chain. See <see cref="ChainArticulation"/> for the explicit
/// statement of what the chain preview does and does not claim.</para>
/// </summary>
public sealed record MovementPath
{
    public const int MinimumPoints = 2;
    public const int MaximumPoints = 20000;

    /// <summary>Below this the two points are the same point, and the path has no direction anywhere.</summary>
    public const double MinimumSegmentLengthMm = 1e-6;

    private readonly IReadOnlyList<PathPoint> _points;

    private MovementPath(
        string id,
        string name,
        IReadOnlyList<PathPoint> points,
        PathOrientationMode orientation,
        bool closed,
        double? durationSeconds,
        string? notes)
    {
        Id = id;
        Name = name;
        _points = points;
        Orientation = orientation;
        Closed = closed;
        DurationSeconds = durationSeconds;
        Notes = notes;
    }

    public string Id { get; }
    public string Name { get; }
    public IReadOnlyList<PathPoint> Points => _points;

    public PathOrientationMode Orientation { get; }

    /// <summary>Whether the path returns to its start, which makes travel continuous rather than a there-and-back.</summary>
    public bool Closed { get; }

    /// <summary>How long the component takes to travel the path, or null to use the timeline's length.</summary>
    public double? DurationSeconds { get; }

    public string? Notes { get; }

    /// <summary>Total length in millimetres, which is what a constant speed is expressed against.</summary>
    public double LengthMm
    {
        get
        {
            var total = 0d;
            for (var index = 1; index < _points.Count; index++)
                total += (_points[index].Position - _points[index - 1].Position).Length;

            if (Closed && _points.Count > 1)
                total += (_points[0].Position - _points[_points.Count - 1].Position).Length;

            return total;
        }
    }

    /// <summary>
    /// The position at a fraction along the path.
    ///
    /// Distance-weighted, not index-weighted: a path sampled densely around a tight curve would otherwise crawl through the tight
    /// section and race along the straight one, which reads as a stutter.
    /// </summary>
    public AnimationVector PositionAt(double fraction)
    {
        var (segment, local) = Locate(fraction);
        var from = _points[segment].Position;
        var to = _points[(segment + 1) % _points.Count].Position;
        return AnimationVector.Lerp(from, to, local);
    }

    /// <summary>The path direction at a fraction along it, for orienting a component.</summary>
    public AnimationVector DirectionAt(double fraction)
    {
        var (segment, _) = Locate(fraction);

        var from = _points[segment];
        if (from.Tangent is { } supplied) return supplied.Normalised();

        var to = _points[(segment + 1) % _points.Count];
        var delta = to.Position - from.Position;
        return delta.Length < MinimumSegmentLengthMm
            ? new AnimationVector(0d, 0d, 1d)
            : delta.Normalised();
    }

    /// <summary>
    /// Finds the segment containing a fraction and the local fraction within it.
    ///
    /// Walks the cumulative lengths, which for a few thousand points at export time is acceptable and needs no index structure to
    /// stay correct when points are edited.
    /// </summary>
    private (int Segment, double Local) Locate(double fraction)
    {
        var t = fraction < 0d ? 0d : (fraction > 1d ? 1d : fraction);
        var total = LengthMm;

        if (total <= 0d) return (0, 0d);

        var target = t * total;
        var travelled = 0d;
        var segmentCount = Closed ? _points.Count : _points.Count - 1;

        for (var index = 0; index < segmentCount; index++)
        {
            var from = _points[index].Position;
            var to = _points[(index + 1) % _points.Count].Position;
            var length = (to - from).Length;

            if (travelled + length >= target || index == segmentCount - 1)
            {
                var local = length < MinimumSegmentLengthMm ? 0d : (target - travelled) / length;
                return (index, local < 0d ? 0d : (local > 1d ? 1d : local));
            }

            travelled += length;
        }

        return (segmentCount - 1, 1d);
    }

    /// <summary>
    /// Checks the path is usable, returning every problem rather than the first.
    ///
    /// A user who draws a path with a zero-length segment needs to know which one, not merely that something is wrong.
    /// </summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();

        if (_points.Count < MinimumPoints)
            problems.Add($"A path needs at least {MinimumPoints} points; this one has {_points.Count}.");

        if (LengthMm < MinimumSegmentLengthMm)
            problems.Add("The path has no length, so a component travelling it would not move.");

        for (var index = 1; index < _points.Count; index++)
        {
            var length = (_points[index].Position - _points[index - 1].Position).Length;
            if (length < MinimumSegmentLengthMm)
                problems.Add($"Points {index - 1} and {index} are in the same place, so the path has a zero-length segment.");
        }

        if (_points.Count > MaximumPoints)
            problems.Add($"The path has {_points.Count} points, above the {MaximumPoints} limit. Simplify the curve before using it.");

        return Array.AsReadOnly(problems.ToArray());
    }

    public bool IsValid => Validate().Count == 0;

    public static MovementPath Create(
        string id,
        string name,
        IEnumerable<PathPoint> points,
        PathOrientationMode orientation = PathOrientationMode.FollowPath,
        bool closed = false,
        double? durationSeconds = null,
        string? notes = null)
    {
        if (points is null) throw new ArgumentNullException(nameof(points));

        if (!Enum.IsDefined(typeof(PathOrientationMode), orientation))
            throw new DomainValidationException("The path orientation mode is unsupported.", nameof(orientation));

        var clean = points.Where(point => point is not null).ToArray();
        if (clean.Length > MaximumPoints)
            throw new DomainValidationException($"A path holds at most {MaximumPoints} points.", nameof(points));

        if (durationSeconds is { } duration && (!Guard.IsFiniteValue(duration) || duration <= 0d))
            throw new DomainValidationException("A path duration must be greater than zero.", nameof(durationSeconds));

        return new MovementPath(
            ValidationFinding.Require(id, nameof(id), 160),
            ValidationFinding.Require(name, nameof(name), 120),
            Array.AsReadOnly(clean),
            orientation,
            closed,
            durationSeconds,
            ValidationFinding.Optional(notes, 600, nameof(notes)));
    }

    /// <summary>
    /// Samples a polyline from a list of positions, for a host adapter handing over a sampled Rhino curve.
    /// </summary>
    public static MovementPath FromPositions(string id, string name, IEnumerable<AnimationVector> positions, bool closed = false) =>
        Create(id, name, positions.Select(position => PathPoint.Create(position)), closed: closed);
}

/// <summary>Small vector helpers this namespace needs and does not want to duplicate.</summary>
internal static class AnimationVectorExtensions
{
    /// <summary>
    /// The unit vector in the same direction.
    ///
    /// Returns up for a zero vector rather than producing NaN: a path with a degenerate tangent should still animate, and a NaN
    /// transform reaching Rhino is a much worse outcome than a wrong-facing part.
    /// </summary>
    public static AnimationVector Normalised(this AnimationVector vector)
    {
        if (vector is null) throw new ArgumentNullException(nameof(vector));

        var length = vector.Length;
        return length < 1e-9 ? new AnimationVector(0d, 0d, 1d) : vector * (1d / length);
    }
}
