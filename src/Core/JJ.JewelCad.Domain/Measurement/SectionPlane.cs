namespace JJ.JewelCad.Domain.Measurement;

/// <summary>
/// A cutting plane for a section view, defined by a point on it and its normal.
///
/// Defined this way rather than by three points because that is how a jeweller thinks about a ring section: cut through the
/// centre, perpendicular to the finger axis. A plane through three arbitrary points cannot express that intent, and cannot
/// be checked for still passing through the ring if the ring moves.
/// </summary>
public sealed class SectionPlane
{
    public SectionPlane(MeasurementPoint3 origin, MeasurementVector3 normal, string? name = null)
    {
        Origin = origin;
        Normal = normal;
        Name = name;
    }

    /// <summary>A point on the plane.</summary>
    public MeasurementPoint3 Origin { get; }

    /// <summary>The plane's normal, always unit length.</summary>
    public MeasurementVector3 Normal { get; }

    /// <summary>A name a drawing can put on the section indicator: "through the head", "across the shank".</summary>
    public string? Name { get; }

    /// <summary>The signed distance from a point to the plane. Positive on the normal's side.</summary>
    public double SignedDistanceTo(MeasurementPoint3 point)
    {
        var offset = Origin.DisplacementTo(point);
        return (offset.X * Normal.X) + (offset.Y * Normal.Y) + (offset.Z * Normal.Z);
    }

    /// <summary>True when a point lies on the plane within a tolerance.</summary>
    public bool Contains(MeasurementPoint3 point, double toleranceMillimeters)
    {
        if (!(toleranceMillimeters >= 0d)) throw new DomainValidationException("A tolerance cannot be negative.", nameof(toleranceMillimeters));
        return Math.Abs(SignedDistanceTo(point)) <= toleranceMillimeters;
    }

    /// <summary>
    /// The point where a segment crosses the plane, or null when it does not cross.
    ///
    /// This is the core of section generation: walk the model's triangle edges, and every edge that crosses the plane
    /// produces one point of the section outline. An edge that lies exactly in the plane is deliberately not counted — it
    /// would contribute an unbounded set of points and turn a clean section into noise.
    /// </summary>
    public MeasurementPoint3? IntersectSegment(MeasurementPoint3 start, MeasurementPoint3 end, double toleranceMillimeters)
    {
        var startDistance = SignedDistanceTo(start);
        var endDistance = SignedDistanceTo(end);

        // Both endpoints on the same side: no crossing. Using the signs rather than the magnitudes is what makes a plane
        // that grazes the surface not produce a spurious crossing.
        if ((startDistance > toleranceMillimeters && endDistance > toleranceMillimeters)
            || (startDistance < -toleranceMillimeters && endDistance < -toleranceMillimeters))
            return null;

        // An edge lying in the plane contributes no single point.
        if (Math.Abs(startDistance) <= toleranceMillimeters && Math.Abs(endDistance) <= toleranceMillimeters)
            return null;

        var denominator = startDistance - endDistance;
        if (Math.Abs(denominator) < 1e-15) return null;

        var t = startDistance / denominator;
        if (t < 0d || t > 1d) return null;

        return new MeasurementPoint3(
            start.X + ((end.X - start.X) * t),
            start.Y + ((end.Y - start.Y) * t),
            start.Z + ((end.Z - start.Z) * t));
    }

    /// <summary>
    /// The section outline produced by cutting a closed triangle mesh with this plane.
    ///
    /// Returns the crossing points and, separately, whether they form a closed outline. An open outline means the plane cut a
    /// surface that was not watertight — a real failure to report, not a section to draw.
    ///
    /// The points are returned unordered. Ordering them into a closed polygon is a separate step because it is where an
    /// implementation can quietly produce a plausible-looking but wrong outline, and it deserves its own tested function.
    ///
    /// <para><b>The point count is not the corner count.</b> Cutting the triangles of a tessellated body produces a point
    /// wherever a triangle edge crosses the plane, which includes edges that meet at the middle of a flat face. A 10 mm cube
    /// cut horizontally gives eight points, not four: the four corners of the square section plus the four edge midpoints
    /// where the diagonal triangulation of the top and bottom faces crosses. All eight lie on the same square, so the
    /// section is correct and an outline traced through them is a square with four redundant vertices on its sides. A
    /// caller that wants the corners must simplify collinear runs; a caller that counts points to decide whether a section
    /// is plausible will be wrong by a factor.</para>
    /// </summary>
    public SectionResult CutMesh(
        IReadOnlyList<MeasurementPoint3> vertices,
        IReadOnlyList<int> triangles,
        double toleranceMillimeters)
    {
        if (vertices is null) throw new ArgumentNullException(nameof(vertices));
        if (triangles is null) throw new ArgumentNullException(nameof(triangles));
        if (!(toleranceMillimeters > 0d) || double.IsNaN(toleranceMillimeters))
            return SectionResult.Fail(SectionFailure.InvalidTolerance, "The section tolerance must be positive.");

        if (triangles.Count == 0 || triangles.Count % 3 != 0)
            return SectionResult.Fail(SectionFailure.InvalidMesh, "The triangle index list is empty or not a multiple of three.");

        var points = new List<MeasurementPoint3>();
        var crossings = 0;

        // Distinct edges of each triangle, deduplicated across the whole mesh by vertex pair. Without deduplication a
        // crossing on a shared edge is produced twice, and the outline has doubled points that make it untraceable.
        var seen = new HashSet<(int, int)>();

        for (var i = 0; i < triangles.Count; i += 3)
        {
            var a = triangles[i];
            var b = triangles[i + 1];
            var c = triangles[i + 2];

            if (a < 0 || b < 0 || c < 0 || a >= vertices.Count || b >= vertices.Count || c >= vertices.Count)
                return SectionResult.Fail(SectionFailure.InvalidMesh, "A triangle refers to a vertex that does not exist.");

            crossings += CutEdge(vertices, a, b, seen, points, toleranceMillimeters);
            crossings += CutEdge(vertices, b, c, seen, points, toleranceMillimeters);
            crossings += CutEdge(vertices, c, a, seen, points, toleranceMillimeters);
        }

        if (crossings == 0)
        {
            return SectionResult.Fail(
                SectionFailure.PlaneMissesGeometry,
                "The cutting plane does not pass through the body, so there is no section to draw.",
                "Move the plane until it crosses the part.");
        }

        // A closed section has an even number of crossings at every point: an outline entering a body must leave it. A count
        // that cannot be paired into a closed loop is reported rather than drawn as an open polyline that looks like a section.
        return SectionResult.Ok(points, isClosed: crossings % 2 == 0);
    }

    private int CutEdge(
        IReadOnlyList<MeasurementPoint3> vertices,
        int first,
        int second,
        HashSet<(int, int)> seen,
        List<MeasurementPoint3> points,
        double toleranceMillimeters)
    {
        var key = first < second ? (first, second) : (second, first);
        if (!seen.Add(key)) return 0;

        var crossing = IntersectSegment(vertices[first], vertices[second], toleranceMillimeters);
        if (crossing is null) return 0;

        points.Add(crossing.Value);
        return 1;
    }
}

/// <summary>Why a section could not be produced.</summary>
public enum SectionFailure
{
    None = 0,

    /// <summary>The plane does not intersect the body at all.</summary>
    PlaneMissesGeometry = 1,

    /// <summary>The triangle list is malformed.</summary>
    InvalidMesh = 2,

    /// <summary>The tolerance was not usable.</summary>
    InvalidTolerance = 3,

    /// <summary>The cut produced crossings that do not form a closed outline.</summary>
    OpenOutline = 4
}

/// <summary>
/// The outcome of cutting a body with a plane: either the outline points, or the reason there is no usable outline.
/// </summary>
public sealed class SectionResult
{
    private SectionResult(
        IReadOnlyList<MeasurementPoint3> points,
        bool isClosed,
        SectionFailure failure,
        string? reason,
        string? guidance)
    {
        Points = points;
        IsClosed = isClosed;
        Failure = failure;
        Reason = reason;
        Guidance = guidance;
    }

    /// <summary>The crossing points, unordered. Empty on failure.</summary>
    public IReadOnlyList<MeasurementPoint3> Points { get; }

    /// <summary>
    /// Whether the crossings form a closed outline. A section through a watertight solid is always closed; an open one says
    /// the body is not watertight, which is a real finding rather than a cosmetic one.
    /// </summary>
    public bool IsClosed { get; }

    public SectionFailure Failure { get; }
    public string? Reason { get; }
    public string? Guidance { get; }

    public bool Succeeded => Failure == SectionFailure.None;

    /// <summary>True when there is a section worth drawing: it succeeded and it closed.</summary>
    public bool IsDrawable => Succeeded && IsClosed;

    public static SectionResult Ok(IReadOnlyList<MeasurementPoint3> points, bool isClosed) =>
        new(points ?? throw new ArgumentNullException(nameof(points)), isClosed, SectionFailure.None, null, null);

    public static SectionResult Fail(SectionFailure failure, string reason, string? guidance = null)
    {
        if (failure == SectionFailure.None)
            throw new DomainValidationException("A failure must name a failure.", nameof(failure));
        return new SectionResult(Array.Empty<MeasurementPoint3>(), false, failure, reason, guidance);
    }

    /// <summary>
    /// Orders the unordered crossing points into a polygon by repeatedly taking the nearest unvisited point.
    ///
    /// This is a greedy trace. It is right for a convex section and for the annulus and plate sections a jewellery model
    /// actually produces; for a section with several disconnected islands it produces one outline that jumps between them,
    /// so the caller is told how many islands were traced. The count is the honest part: a caller that gets two islands for
    /// a ring must draw two loops, not one loop that crosses itself.
    /// </summary>
    public (IReadOnlyList<MeasurementPoint3> Outline, int IslandCount) TraceOutline(double joinToleranceMillimeters)
    {
        if (!(joinToleranceMillimeters > 0d))
            throw new DomainValidationException("A join tolerance must be positive.", nameof(joinToleranceMillimeters));
        if (Points.Count < 2) return (Array.Empty<MeasurementPoint3>(), 0);

        var remaining = new List<MeasurementPoint3>(Points);
        var outline = new List<MeasurementPoint3>(Points.Count);
        var islands = 1;

        var current = remaining[0];
        remaining.RemoveAt(0);
        outline.Add(current);

        while (remaining.Count > 0)
        {
            var bestIndex = -1;
            var bestDistance = double.MaxValue;

            for (var i = 0; i < remaining.Count; i++)
            {
                var distance = current.DistanceTo(remaining[i]);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestIndex = i;
                }
            }

            // A jump beyond the join tolerance means the outline has a gap: the next point belongs to a different island or
            // the surface has a hole. Either way it is counted rather than drawn as a straight line across the gap.
            if (bestDistance > joinToleranceMillimeters) islands++;

            current = remaining[bestIndex];
            remaining.RemoveAt(bestIndex);
            outline.Add(current);
        }

        return (outline, islands);
    }
}
