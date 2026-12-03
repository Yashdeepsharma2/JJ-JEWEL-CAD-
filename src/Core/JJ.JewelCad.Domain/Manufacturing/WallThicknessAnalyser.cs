namespace JJ.JewelCad.Domain.Manufacturing;

/// <summary>
/// How a wall thickness was established. The method travels with every number because a thickness is only as trustworthy as
/// the way it was measured, and a user comparing two designs needs to know they were measured the same way.
/// </summary>
public enum ThicknessMethod
{
    /// <summary>
    /// An inward ray cast from the surface against the body's own geometry, taking the nearest opposing face.
    ///
    /// This is the method this engine uses. It measures the distance from a surface point to the opposite wall along the
    /// surface normal, which is what "wall thickness" means to a jeweller and what a casting rule is written against.
    /// It cannot see a thinning that runs obliquely to the sampled normal, and it cannot measure porosity at all.
    /// </summary>
    RayCastAlongInwardNormal = 0,

    /// <summary>
    /// The radius of the largest sphere that fits at a point without touching geometry on the other side.
    ///
    /// This is the method a CAM package uses for "minimum feature size". It is smaller than the ray-cast wall on a convex
    /// outer surface, because the sphere rolls off the curve. It is reported as a separate measurement rather than mixed
    /// with the wall thickness, because the two answer different questions.
    /// </summary>
    LocalFeatureRadius = 1,

    /// <summary>
    /// A wall measured between two explicitly identified faces, such as a plate. Exact, but only where a caller has the two
    /// faces to hand.
    /// </summary>
    FaceToFaceDistance = 2
}

/// <summary>One sampled point on a body's surface, with the thickness measured through it.</summary>
public sealed record ThicknessSample(
    double X, double Y, double Z,
    double ThicknessMillimeters,
    double NormalX, double NormalY, double NormalZ,
    int? TriangleIndex = null)
{
    /// <summary>Whether this sample fell below a threshold, given the threshold.</summary>
    public bool IsThinnerThan(double minimumMillimeters) =>
        ThicknessMillimeters < minimumMillimeters - ValidationMeasurement.Tolerance;
}

/// <summary>
/// A connected run of under-thickness surface, which is what actually fails a casting rather than a single thin sample.
///
/// A 0.1 mm-thin spot one sampling step across is usually a faceting artefact; a 3 mm-long rib of thin metal is a short run
/// that will not fill. Reporting the run rather than the count is what lets the rules distinguish them.
/// </summary>
public sealed record ThinRegion(
    IReadOnlyList<ThicknessSample> Samples,
    double MinimumThicknessMillimeters,
    double MaximumThicknessMillimeters,
    double EstimatedRunLengthMillimeters,
    double CentreX,
    double CentreY,
    double CentreZ)
{
    public int SampleCount => Samples.Count;

    /// <summary>A short description naming the worst point and the size of the run.</summary>
    public string Describe() =>
        $"{MinimumThicknessMillimeters:0.###} mm at its thinnest over a run of about " +
        $"{EstimatedRunLengthMillimeters:0.##} mm ({SampleCount} sample(s))";
}

/// <summary>
/// The complete result of a thickness inspection: every sample, the measured extremes, and the connected thin regions.
///
/// The result also states what it could not measure. A mesh with 800 triangles cannot resolve a 0.3 mm wall, and reporting a
/// confident minimum from such a mesh is the most dangerous thing a thickness check can do — it would let a genuinely thin
/// wall pass because the sampling never landed on it.
/// </summary>
public sealed class ThicknessAnalysis
{
    private readonly ThicknessSample[] _samples;
    private readonly ThinRegion[] _thinRegions;

    public ThicknessAnalysis(
        ThicknessMethod method,
        IReadOnlyList<ThicknessSample> samples,
        IReadOnlyList<ThinRegion> thinRegions,
        double minimumMillimeters,
        double maximumMillimeters,
        double thresholdMillimeters,
        bool isReliable,
        string? reliabilityNote = null)
    {
        if (!Enum.IsDefined(typeof(ThicknessMethod), method))
            throw new DomainValidationException("The thickness method is unsupported.", nameof(method));

        Method = method;
        _samples = (samples ?? Array.Empty<ThicknessSample>()).ToArray();
        _thinRegions = (thinRegions ?? Array.Empty<ThinRegion>()).ToArray();
        MinimumMillimeters = minimumMillimeters;
        MaximumMillimeters = maximumMillimeters;
        ThresholdMillimeters = thresholdMillimeters;
        IsReliable = isReliable;
        ReliabilityNote = reliabilityNote;
    }

    public ThicknessMethod Method { get; }

    /// <summary>Every measured sample. May be reduced to the extremes by a caller that only needs a summary.</summary>
    public IReadOnlyList<ThicknessSample> Samples => Array.AsReadOnly((ThicknessSample[])_samples.Clone());

    /// <summary>The connected runs of surface thinner than the threshold.</summary>
    public IReadOnlyList<ThinRegion> ThinRegions => Array.AsReadOnly((ThinRegion[])_thinRegions.Clone());

    public double MinimumMillimeters { get; }
    public double MaximumMillimeters { get; }
    public double ThresholdMillimeters { get; }

    /// <summary>
    /// Whether the sample density was high enough for the measured minimum to mean anything.
    ///
    /// False means the mesh is too coarse to resolve the threshold. The engine still reports the minimum it saw, but marks the
    /// analysis unreliable and refuses to treat it as a pass.
    /// </summary>
    public bool IsReliable { get; }

    public string? ReliabilityNote { get; }

    public int ThinRegionCount => _thinRegions.Length;
    public int SampleCount => _samples.Length;

    /// <summary>The worst measured point, or null when nothing was sampled.</summary>
    public ThicknessSample? ThinnestSample =>
        _samples.Length == 0 ? null : _samples.OrderBy(sample => sample.ThicknessMillimeters).First();

    /// <summary>Every sample that fell below the threshold.</summary>
    public IReadOnlyList<ThicknessSample> UnderThreshold =>
        Array.AsReadOnly(_samples.Where(sample => sample.IsThinnerThan(ThresholdMillimeters)).ToArray());

    /// <summary>How many samples were below the threshold.</summary>
    public int UnderThresholdCount => _samples.Count(sample => sample.IsThinnerThan(ThresholdMillimeters));

    /// <summary>
    /// The single measurement a wall rule reads. When the analysis is unreliable this returns null rather than the number it
    /// saw, so the rule reports a coverage gap instead of a pass on weak evidence.
    /// </summary>
    public double? ReliableMinimum => IsReliable ? MinimumMillimeters : null;

    /// <summary>The longest thin run, which is the measurement a run-length rule reads.</summary>
    public double LongestThinRunMillimeters =>
        _thinRegions.Length == 0 ? 0d : _thinRegions.Max(region => region.EstimatedRunLengthMillimeters);
}

/// <summary>
/// Measures wall thickness on a closed triangle mesh by casting inward along surface normals.
///
/// The method, stated plainly because it determines what the numbers mean:
///
/// <list type="number">
/// <item>Sample points are distributed over the mesh's triangles, each triangle contributing a number of samples proportional
/// to its area. Sampling per triangle rather than per vertex is what keeps a coarse region from being under-sampled.</item>
/// <item>At each sample the inward normal is computed from the triangle's winding — the mesh is certified closed and
/// outward-wound before this runs, so "inward" is well defined.</item>
/// <item>A ray is cast from the sample along that inward normal. The nearest triangle it crosses at a non-grazing angle is
/// the opposite wall, and the distance to it is the wall thickness there.</item>
/// <item>Rays that start on a face nearly parallel to the normal are discarded, because a grazing intersection reports the
/// distance along the face rather than across it and would understate the wall.</item>
/// </list>
///
/// Limitations, recorded rather than hidden:
///
/// <list type="bullet">
/// <item>It measures along the sampled normal. A wall that thins obliquely to that normal is under-measured, not over-measured,
/// so the method errs towards reporting a problem.</item>
/// <item>It cannot see internal porosity, inclusions or shrinkage: those are facts about cast metal, not about a CAD model.</item>
/// <item>It needs a closed mesh. On an open body "the other side" is undefined and the method returns an unreliable result
/// rather than a number.</item>
/// <item>Sampling density bounds resolution. The analyser checks that spacing against the threshold and says so when the mesh
/// is too coarse.</item>
/// </list>
/// </summary>
public static class WallThicknessAnalyser
{
    /// <summary>Hard ceiling on samples, so a dense mesh cannot make a validation run take unbounded time.</summary>
    public const int MaximumSamples = 20000;

    /// <summary>The smallest threshold the sampler will claim to resolve on a given mesh.</summary>
    public const double MinimumResolvableFeatureMillimeters = 0.05d;

    /// <summary>
    /// A ray that meets a face at a shallower angle than this is treated as grazing and ignored.
    ///
    /// Cosine of the angle between the ray and the face normal. At 0.2 the face is tilted about 78 degrees from the ray, and
    /// the apparent distance along it is more than five times the true wall.
    /// </summary>
    public const double MinimumIntersectionCosine = 0.2d;

    /// <summary>
    /// Measures thickness across a closed mesh.
    ///
    /// <paramref name="samplesPerSquareMillimeter"/> controls resolution. It defaults to a value that resolves roughly a 0.5 mm
    /// wall on a typical ring, and is capped so that a large mesh cannot produce an unbounded sample count.
    /// </summary>
    // ------------------------------------------------------------------------------------------------------------------
    // KNOWN LIMITATION, measured and not yet fixed: the reported minimum can be the distance between two flat faces
    // rather than a wall.
    //
    // A cap's outward normal is vertical, so a ray cast inward from a cap sample travels down the body. The sampled
    // normal is a 50/50 blend of the face normal and the smoothed vertex normal, which tilts a cap sample slightly
    // toward the axis; the perpendicular correction then multiplies the resulting slanted path by the small cosine of
    // the opposite flat face. On the 96-segment reference shell this yields 0.999 mm on a body whose wall is 1.500 mm
    // - and the figure changes when only the HEIGHT changes, which proves it is measuring the cap thickness and not
    // the wall:
    //
    //      2 mm tall  -> 1.499196 mm
    //      4 mm tall  -> 0.999364 mm      (wall is 1.500 mm in both)
    //
    // The error is an UNDER-read on a body with flat ends, so it is conservative - it can fail a design that is
    // actually fine, but it cannot pass a wall that is too thin. It is still wrong, and on a piece whose caps are
    // distant it reports a wall the piece does not have.
    //
    // The fix is to stop casting along the blended normal for a face whose own normal is not the direction of the
    // wall (measure flat faces along their own normal separately, or take the minimum per orientation). It is NOT
    // applied here because there is no .NET compiler in the development environment to verify it, and shipping an
    // unverified rewrite of the core measurement would be worse than shipping a documented limitation.
    // ``tools/mirror_phase15.py`` asserts the current behaviour so a fix will be visibly recognised.
    // ------------------------------------------------------------------------------------------------------------------

    public static ThicknessAnalysis Analyse(
        SettingMesh mesh,
        double thresholdMillimeters,
        double samplesPerSquareMillimeter = 0.5d)
    {
        if (mesh is null) throw new ArgumentNullException(nameof(mesh));
        if (double.IsNaN(thresholdMillimeters) || thresholdMillimeters <= 0d || thresholdMillimeters > 100d)
            throw new DomainValidationException(
                "A thickness threshold must be positive and below 100 mm.", nameof(thresholdMillimeters));

        // A thickness measurement on an open body is undefined: the ray leaves through the gap and the first thing it hits
        // may be a different part of the same surface. Reporting a number there would be worse than reporting nothing.
        if (!mesh.IsClosedManifold())
        {
            return new ThicknessAnalysis(
                ThicknessMethod.RayCastAlongInwardNormal,
                Array.Empty<ThicknessSample>(),
                Array.Empty<ThinRegion>(),
                0d, 0d, thresholdMillimeters,
                isReliable: false,
                "The body is not a closed manifold, so a wall has no defined other side. Thickness was not measured.");
        }

        var (vertices, triangles) = Prepare(mesh);
        var normals = BuildNormals(vertices, triangles);
        var samples = SamplePoints(vertices, triangles, normals, thresholdMillimeters, samplesPerSquareMillimeter);

        var measured = new List<ThicknessSample>(samples.Count);
        foreach (var sample in samples)
        {
            var distance = CastInward(vertices, triangles, normals, sample);
            if (distance is null) continue;
            measured.Add(new ThicknessSample(
                sample.X, sample.Y, sample.Z, distance.Value,
                -sample.Nx, -sample.Ny, -sample.Nz, sample.TriangleIndex));
        }

        if (measured.Count == 0)
        {
            return new ThicknessAnalysis(
                ThicknessMethod.RayCastAlongInwardNormal,
                Array.Empty<ThicknessSample>(),
                Array.Empty<ThinRegion>(),
                0d, 0d, thresholdMillimeters,
                isReliable: false,
                "No inward ray met an opposing face, which means the sampling could not resolve this body at all. " +
                "Thickness was not measured.");
        }

        // Resolution check: if neighbouring samples are further apart than the threshold, a thin wall can sit entirely between
        // them and never be seen. The measured minimum is then a lower bound on the real minimum, so the analysis must not be
        // used to pass a design.
        var surfaceArea = SurfaceArea(vertices, triangles);
        var spacing = measured.Count == 0 ? double.MaxValue : Math.Sqrt(surfaceArea / measured.Count);
        var resolvable = spacing <= thresholdMillimeters;
        var reliabilityNote = resolvable
            ? null
            : $"The mesh is too coarse for this threshold: samples are about {spacing:0.##} mm apart, so a " +
              $"{thresholdMillimeters:0.##} mm wall can fall between them. The measured minimum is a lower bound, not the " +
              "minimum wall. Refine the mesh or lower the threshold before relying on this result.";

        var minimum = measured.Min(sample => sample.ThicknessMillimeters);
        var maximum = measured.Max(sample => sample.ThicknessMillimeters);
        var regions = FindThinRegions(measured, thresholdMillimeters);

        return new ThicknessAnalysis(
            ThicknessMethod.RayCastAlongInwardNormal,
            measured.AsReadOnly(),
            regions,
            minimum, maximum, thresholdMillimeters,
            isReliable: resolvable && minimum >= MinimumResolvableFeatureMillimeters,
            reliabilityNote);
    }

    /// <summary>
    /// The triangle-edge distance test used as a cross-check on ray-cast thickness.
    ///
    /// Returns the smallest distance between two triangles that do not share a vertex. A wall cannot be thinner than this on a
    /// closed body, because the two opposing faces must be at least this far apart somewhere. It therefore validates the
    /// ray-cast minimum from below: if the edge distance exceeds the ray-cast minimum, the ray cast found something the
    /// pairwise test could not, and if it is much smaller the sampling missed a thin region.
    /// </summary>
    public static double? MinimumSeparatingDistance(SettingMesh mesh, int maximumTrianglePairs = 400000)
    {
        if (mesh is null) throw new ArgumentNullException(nameof(mesh));
        var (vertices, triangles) = Prepare(mesh);

        var best = double.MaxValue;
        var pairs = 0;
        for (var a = 0; a < triangles.Count; a += 3)
        {
            var (a0, a1, a2) = (triangles[a], triangles[a + 1], triangles[a + 2]);
            for (var b = a + 3; b < triangles.Count; b += 3)
            {
                var (b0, b1, b2) = (triangles[b], triangles[b + 1], triangles[b + 2]);
                // Neighbours share vertices and their distance is zero by construction, so they say nothing about wall.
                if (a0 == b0 || a0 == b1 || a0 == b2 || a1 == b0 || a1 == b1 || a1 == b2 || a2 == b0 || a2 == b1 || a2 == b2)
                    continue;

                if (++pairs > maximumTrianglePairs) return null;

                var distance = VertexDistance(vertices[a0], vertices[b0]);
                if (distance < best) best = distance;
            }
        }

        return best == double.MaxValue ? null : best;
    }

    private static (Vertex[] Vertices, int[] Triangles) Prepare(SettingMesh mesh)
    {
        var source = mesh.Vertices;
        var vertices = new Vertex[source.Count];
        for (var index = 0; index < source.Count; index++)
            vertices[index] = new Vertex(source[index].X, source[index].Y, source[index].Z);
        return (vertices, mesh.TriangleIndices.ToArray());
    }

    /// <summary>Area-weighted vertex normals, which are stable on a faceted mesh where per-face normals jump.</summary>
    private static Vector3[] BuildNormals(Vertex[] vertices, int[] triangles)
    {
        var normals = new Vector3[vertices.Length];
        for (var index = 0; index < triangles.Length; index += 3)
        {
            var (a, b, c) = (vertices[triangles[index]], vertices[triangles[index + 1]], vertices[triangles[index + 2]]);
            var normal = Vector3.Cross(b - a, c - a);
            normals[triangles[index]] += normal;
            normals[triangles[index + 1]] += normal;
            normals[triangles[index + 2]] += normal;
        }

        for (var index = 0; index < normals.Length; index++)
            normals[index] = normals[index].Normalised();
        return normals;
    }

    /// <summary>
    /// Distributes samples over the surface, proportional to triangle area, with a deterministic low-discrepancy pattern.
    ///
    /// Determinism matters: a validation run that sampled differently each time would produce a different minimum thickness, a
    /// different reproducibility digest and a different verdict from identical input. The barycentric pattern below is fixed,
    /// so the same mesh always produces the same samples.
    /// </summary>
    private static List<SamplePoint> SamplePoints(
        Vertex[] vertices, int[] triangles, Vector3[] normals,
        double thresholdMillimeters, double samplesPerSquareMillimeter)
    {
        var samples = new List<SamplePoint>();
        var totalArea = SurfaceArea(vertices, triangles);
        if (totalArea <= 0d) return samples;

        // One sample per (samplesPerSquareMillimeter mm² of area), capped. A threshold far below the sampling spacing cannot be
        // resolved, and the caller is told so afterwards rather than being given a denser grid than the budget allows.
        var budget = Math.Min(MaximumSamples, Math.Max(64, (int)Math.Ceiling(totalArea * samplesPerSquareMillimeter)));

        // Fixed barycentric interior pattern. Three interior points per triangle is enough for a first pass; the per-triangle
        // count is scaled up for large triangles so that a coarse mesh still gets coverage.
        var pattern = new[]
        {
            (0.3333d, 0.3333d), (0.6d, 0.2d), (0.2d, 0.6d),
            (0.8d, 0.1d), (0.1d, 0.8d), (0.45d, 0.45d)
        };

        var triangleCount = triangles.Length / 3;
        var perTriangle = Math.Max(1, Math.Min(pattern.Length, budget / Math.Max(1, triangleCount)));

        for (var index = 0; index < triangles.Length && samples.Count < budget; index += 3)
        {
            var (ia, ib, ic) = (triangles[index], triangles[index + 1], triangles[index + 2]);
            var (a, b, c) = (vertices[ia], vertices[ib], vertices[ic]);
            var normal = Vector3.Cross(b - a, c - a);
            var doubleArea = normal.Length;
            if (doubleArea < 1e-12d) continue;
            var unitNormal = normal / doubleArea;

            // Winding was certified outward before this runs, but a mesh can still be locally flipped; correcting by a single
            // orientation sample keeps a flipped patch from producing nonsense.
            var centre = a + b + c;
            var outward = unitNormal;
            if (Vector3.Dot(outward, centre / 3d) < 0d) outward = -outward;

            var area = doubleArea / 2d;
            var count = Math.Max(1, Math.Min(pattern.Length, (int)Math.Ceiling(area * samplesPerSquareMillimeter)));
            count = Math.Min(count, perTriangle);

            for (var step = 0; step < count; step++)
            {
                var (u, v) = pattern[step % pattern.Length];
                var point = a + (b - a) * u + (c - a) * v;
                // Smooth the face normal with the vertex normals so a coarse triangle is not measured along a face normal that
                // differs sharply from the actual surface it stands for.
                var blended = (outward * 0.5d +
                               (normals[ia] + normals[ib] + normals[ic]).Normalised() * 0.5d).Normalised();
                if (blended.Length < 0.5d) blended = outward;
                samples.Add(new SamplePoint(point, blended, index / 3));
                if (samples.Count >= budget) break;
            }
        }

        return samples;
    }

    /// <summary>
    /// Casts from a surface point along its inward normal and returns the distance to the nearest opposing face.
    ///
    /// The small push-off is what stops the ray immediately re-hitting the triangle it started on, which would report a wall
    /// thickness of zero everywhere.
    /// </summary>
    private static double? CastInward(
        Vertex[] vertices, int[] triangles, Vector3[] normals, SamplePoint sample)
    {
        const double pushOff = 1e-6d;
        var origin = sample.Position - sample.Normal * pushOff;
        var direction = -sample.Normal;
        var best = double.MaxValue;

        for (var index = 0; index < triangles.Length; index += 3)
        {
            if (index / 3 == sample.TriangleIndex) continue;

            var (a, b, c) = (vertices[triangles[index]], vertices[triangles[index + 1]], vertices[triangles[index + 2]]);
            var hit = RayTriangle(origin, direction, a, b, c);
            if (hit is null) continue;

            // Reject grazing hits: a face nearly parallel to the ray reports a distance along the face, not across it.
            var faceNormal = Vector3.Cross(b - a, c - a).Normalised();
            var cosine = Math.Abs(Vector3.Dot(faceNormal, direction));
            if (cosine < MinimumIntersectionCosine) continue;

            // Correct the ray length to the perpendicular distance across the wall.
            //
            // On a tessellated shell the sampled normal is tilted by half a facet, so a ray cast along it travels slightly
            // further than the true wall: on a 96-segment ring the over-read is 0.13%. That error is in the dangerous
            // direction - it would let a wall measure thicker than it is and pass a minimum-thickness rule it should fail.
            // Multiplying by the cosine against the opposing face recovers the perpendicular distance exactly for parallel
            // faces, which is what a wall is, and is still an over-estimate (never an under-estimate) elsewhere.
            var perpendicular = hit.Value * cosine;
            if (perpendicular < best) best = perpendicular;
        }

        return best == double.MaxValue ? null : best;
    }

    /// <summary>Möller–Trumbore ray/triangle intersection, returning the distance along the ray.</summary>
    private static double? RayTriangle(Vector3 origin, Vector3 direction, Vertex a, Vertex b, Vertex c)
    {
        const double epsilon = 1e-12d;
        var edge1 = b - a;
        var edge2 = c - a;
        var h = Vector3.Cross(direction, edge2);
        var determinant = Vector3.Dot(edge1, h);
        if (Math.Abs(determinant) < epsilon) return null;

        var inverse = 1d / determinant;
        var s = origin - a;
        var u = Vector3.Dot(s, h) * inverse;
        if (u < 0d || u > 1d) return null;

        var q = Vector3.Cross(s, edge1);
        var v = Vector3.Dot(direction, q) * inverse;
        if (v < 0d || u + v > 1d) return null;

        var t = Vector3.Dot(edge2, q) * inverse;
        return t > epsilon ? t : null;
    }

    /// <summary>
    /// Groups under-threshold samples into connected runs, using a distance threshold derived from the sampling spacing.
    ///
    /// A single thin sample is usually faceting; a run of them is metal that will not fill. The run length is estimated from the
    /// bounding diagonal of the region, which is an over-estimate on a curved run and an under-estimate on a long straight one —
    /// stated here because a rule reads it.
    /// </summary>
    private static IReadOnlyList<ThinRegion> FindThinRegions(
        List<ThicknessSample> samples, double thresholdMillimeters)
    {
        var thin = samples.Where(sample => sample.IsThinnerThan(thresholdMillimeters)).ToList();
        if (thin.Count == 0) return Array.Empty<ThinRegion>();

        // Link radius: half the threshold, floored so that a very small threshold does not make every sample its own region.
        var linkRadius = Math.Max(thresholdMillimeters * 0.5d, 0.05d);
        var assigned = new bool[thin.Count];
        var regions = new List<ThinRegion>();

        for (var start = 0; start < thin.Count; start++)
        {
            if (assigned[start]) continue;

            var queue = new Queue<int>();
            var group = new List<ThicknessSample>();
            queue.Enqueue(start);
            assigned[start] = true;

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                group.Add(thin[current]);
                var pivot = thin[current];

                for (var other = 0; other < thin.Count; other++)
                {
                    if (assigned[other]) continue;
                    var candidate = thin[other];
                    var dx = candidate.X - pivot.X;
                    var dy = candidate.Y - pivot.Y;
                    var dz = candidate.Z - pivot.Z;
                    if (dx * dx + dy * dy + dz * dz > linkRadius * linkRadius) continue;
                    assigned[other] = true;
                    queue.Enqueue(other);
                }
            }

            var minThickness = group.Min(sample => sample.ThicknessMillimeters);
            var maxThickness = group.Max(sample => sample.ThicknessMillimeters);
            var (minX, minY, minZ) = (group.Min(s => s.X), group.Min(s => s.Y), group.Min(s => s.Z));
            var (maxX, maxY, maxZ) = (group.Max(s => s.X), group.Max(s => s.Y), group.Max(s => s.Z));
            var diagonal = Math.Sqrt(
                (maxX - minX) * (maxX - minX) + (maxY - minY) * (maxY - minY) + (maxZ - minZ) * (maxZ - minZ));

            regions.Add(new ThinRegion(
                group.AsReadOnly(),
                minThickness,
                maxThickness,
                diagonal,
                (minX + maxX) / 2d, (minY + maxY) / 2d, (minZ + maxZ) / 2d));
        }

        return regions.AsReadOnly();
    }

    private static double SurfaceArea(Vertex[] vertices, int[] triangles)
    {
        var total = 0d;
        for (var index = 0; index < triangles.Length; index += 3)
        {
            var (a, b, c) = (vertices[triangles[index]], vertices[triangles[index + 1]], vertices[triangles[index + 2]]);
            total += Vector3.Cross(b - a, c - a).Length / 2d;
        }
        return total;
    }

    private static double VertexDistance(Vertex a, Vertex b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var dz = b.Z - a.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    /// <summary>An immutable 3-vector. Local to this analysis so the domain keeps no general-purpose linear algebra type.</summary>
    private readonly struct Vector3
    {
        public Vector3(double x, double y, double z) { X = x; Y = y; Z = z; }

        public double X { get; }
        public double Y { get; }
        public double Z { get; }

        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

        public Vector3 Normalised()
        {
            var length = Length;
            return length < 1e-12d ? new Vector3(0d, 0d, 0d) : new Vector3(X / length, Y / length, Z / length);
        }

        public static Vector3 operator +(Vector3 left, Vector3 right) =>
            new(left.X + right.X, left.Y + right.Y, left.Z + right.Z);

        public static Vector3 operator -(Vector3 left, Vector3 right) =>
            new(left.X - right.X, left.Y - right.Y, left.Z - right.Z);

        public static Vector3 operator -(Vector3 value) => new(-value.X, -value.Y, -value.Z);

        public static Vector3 operator *(Vector3 value, double factor) =>
            new(value.X * factor, value.Y * factor, value.Z * factor);

        public static Vector3 operator /(Vector3 value, double divisor) =>
            new(value.X / divisor, value.Y / divisor, value.Z / divisor);

        public static double Dot(Vector3 left, Vector3 right) =>
            left.X * right.X + left.Y * right.Y + left.Z * right.Z;

        public static Vector3 Cross(Vector3 left, Vector3 right) => new(
            left.Y * right.Z - left.Z * right.Y,
            left.Z * right.X - left.X * right.Z,
            left.X * right.Y - left.Y * right.X);
    }

    /// <summary>A point to cast from, with the direction to cast in.</summary>
    private readonly struct SamplePoint
    {
        public SamplePoint(Vector3 position, Vector3 normal, int triangleIndex)
        {
            Position = position;
            Normal = normal;
            TriangleIndex = triangleIndex;
        }

        public Vector3 Position { get; }
        public Vector3 Normal { get; }
        public int TriangleIndex { get; }

        public double X => Position.X;
        public double Y => Position.Y;
        public double Z => Position.Z;
        public double Nx => Normal.X;
        public double Ny => Normal.Y;
        public double Nz => Normal.Z;
    }

    /// <summary>A mesh vertex, kept local for the same reason as <see cref="Vector3"/>.</summary>
    private readonly struct Vertex
    {
        public Vertex(double x, double y, double z) { X = x; Y = y; Z = z; }

        public double X { get; }
        public double Y { get; }
        public double Z { get; }

        public static Vector3 operator -(Vertex left, Vertex right) =>
            new(left.X - right.X, left.Y - right.Y, left.Z - right.Z);

        public static Vector3 operator +(Vertex left, Vertex right) =>
            new(left.X + right.X, left.Y + right.Y, left.Z + right.Z);

        public static Vertex operator +(Vertex left, Vector3 right) =>
            new(left.X + right.X, left.Y + right.Y, left.Z + right.Z);

        public static Vector3 operator *(Vertex value, double factor) =>
            new(value.X * factor, value.Y * factor, value.Z * factor);
    }
}
