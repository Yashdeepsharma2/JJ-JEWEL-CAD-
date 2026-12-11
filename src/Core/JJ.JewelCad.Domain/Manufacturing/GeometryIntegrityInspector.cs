namespace JJ.JewelCad.Domain.Manufacturing;

/// <summary>
/// What a mesh's topology is actually like, counted rather than judged.
///
/// These are the defects that make a model unmanufacturable regardless of any rule: an open shell has no inside, a
/// non-manifold edge has more than two faces and no orientation, a degenerate triangle has no area and produces a zero normal
/// that breaks every downstream offset and boolean.
/// </summary>
public sealed record GeometryIntegrity(
    int OpenEdgeCount,
    int NonManifoldEdgeCount,
    int DegenerateTriangleCount,
    int SelfIntersectionCount,
    int DuplicateFaceCount,
    int TriangleCount,
    int VertexCount,
    double VolumeCubicMillimeters,
    bool IsClosedManifold,
    bool IsOutwardWound,
    double BoundingBoxX,
    double BoundingBoxY,
    double BoundingBoxZ)
{
    /// <summary>True when nothing found would stop the body being manufactured as a solid.</summary>
    public bool IsSound =>
        OpenEdgeCount == 0 && NonManifoldEdgeCount == 0 && DegenerateTriangleCount == 0 &&
        SelfIntersectionCount == 0 && DuplicateFaceCount == 0 && TriangleCount > 0 && VertexCount >= 4 &&
        Guard.IsFiniteValue(VolumeCubicMillimeters) && VolumeCubicMillimeters > 0d &&
        Guard.IsFiniteValue(MinimumDimension) && Guard.IsFiniteValue(MaximumDimension) && MinimumDimension > 0d &&
        IsClosedManifold && IsOutwardWound;

    public double MinimumDimension => Math.Min(BoundingBoxX, Math.Min(BoundingBoxY, BoundingBoxZ));
    public double MaximumDimension => Math.Max(BoundingBoxX, Math.Max(BoundingBoxY, BoundingBoxZ));

    /// <summary>Every defect, in the order a report should present them: those that stop manufacture first.</summary>
    public IReadOnlyList<string> Defects()
    {
        var defects = new List<string>();
        if (SelfIntersectionCount < 0) defects.Add("self-intersections were not fully checked");
        if (DuplicateFaceCount > 0) defects.Add($"{DuplicateFaceCount} duplicate face candidate(s)");
        if (!Guard.IsFiniteValue(VolumeCubicMillimeters) || VolumeCubicMillimeters <= 0d) defects.Add("no finite positive signed volume");
        if (!IsClosedManifold) defects.Add("the body is not a closed manifold");
        if (OpenEdgeCount > 0) defects.Add($"{OpenEdgeCount} open edge(s)");
        if (NonManifoldEdgeCount > 0) defects.Add($"{NonManifoldEdgeCount} non-manifold edge(s)");
        if (DegenerateTriangleCount > 0) defects.Add($"{DegenerateTriangleCount} degenerate triangle(s)");
        if (SelfIntersectionCount > 0) defects.Add($"{SelfIntersectionCount} self-intersection(s)");
        if (!IsOutwardWound) defects.Add("the surface is wound inward, so its volume is negative");
        return defects.AsReadOnly();
    }
}

/// <summary>
/// Inspects a triangle mesh for the defects that matter before any manufacturing rule is applied.
///
/// All of this is topology on a triangle soup, so it needs no CAD kernel and can run anywhere. The corresponding Rhino-side
/// inspection uses RhinoCommon's own checks (Brep.IsValid, Brep.IsSolid, Brep.GetNakedEdges) against the live document, and the
/// two are cross-checked rather than assumed to agree — a mesh that certifies closed while Rhino reports naked edges is a
/// discrepancy worth surfacing, not a detail to average away.
/// </summary>
public static class GeometryIntegrityInspector
{
    /// <summary>The largest mesh this will inspect. Beyond it the counts take too long to be a UI operation.</summary>
    public const int MaximumTriangles = 400_000;

    /// <summary>Two faces are duplicates when their centroids and normals agree to this distance.</summary>
    public const double DuplicateTolerance = 1e-6d;

    public static GeometryIntegrity Inspect(SettingMesh mesh)
    {
        if (mesh is null) throw new ArgumentNullException(nameof(mesh));

        var vertices = mesh.Vertices;
        var triangles = mesh.TriangleIndices;
        var triangleCount = triangles.Count / 3;
        if (triangleCount > MaximumTriangles)
            throw new DomainValidationException(
                $"A mesh of {triangleCount} triangles exceeds the {MaximumTriangles} the inspector handles.", nameof(mesh));

        // Edge use counts. An edge used once is an open boundary; used more than twice is non-manifold. The edge key is the
        // ordered pair so an edge traversed in opposite directions by two faces - the correct case on a closed manifold -
        // counts twice on the same key.
        var edgeUse = new Dictionary<(int, int), int>();
        var degenerate = 0;
        for (var index = 0; index < triangles.Count; index += 3)
        {
            var (a, b, c) = (triangles[index], triangles[index + 1], triangles[index + 2]);
            if (a == b || b == c || a == c)
            {
                degenerate++;
                continue;
            }

            var area = TriangleDoubleArea(vertices, a, b, c);
            if (area < 1e-12d)
            {
                degenerate++;
                continue;
            }

            Increment(edgeUse, a, b);
            Increment(edgeUse, b, c);
            Increment(edgeUse, c, a);
        }

        var openEdges = 0;
        var nonManifoldEdges = 0;
        foreach (var pair in edgeUse)
        {
            if (pair.Value == 1) openEdges++;
            else if (pair.Value > 2) nonManifoldEdges++;
        }

        var selfIntersections = CountSelfIntersections(vertices, triangles);
        var duplicates = CountDuplicateFaces(vertices, triangles, triangleCount);
        var bounds = mesh.Bounds();

        return new GeometryIntegrity(
            openEdges,
            nonManifoldEdges,
            degenerate,
            selfIntersections,
            duplicates,
            triangleCount,
            vertices.Count,
            mesh.SignedVolumeCubicMillimeters(),
            mesh.IsClosedManifold(),
            mesh.IsOutwardWound(),
            bounds.MaxX - bounds.MinX,
            bounds.MaxY - bounds.MinY,
            bounds.MaxZ - bounds.MinZ);
    }

    /// <summary>
    /// Counts triangles that properly cross another triangle.
    ///
    /// Sharing a vertex or an edge is normal on a mesh and is not an intersection, so those pairs are excluded. The test is
    /// segment-against-triangle over all three edges of each face, which detects the crossing case; it does not detect two
    /// coplanar faces overlapping without crossing, which is reported separately as duplicate or overlapping geometry.
    ///
    /// The pair budget bounds the cost: this is O(n²) and is capped so that a large mesh reports "not checked" through the
    /// count being -1 rather than hanging the UI.
    /// </summary>
    public static int CountSelfIntersections(SettingMesh mesh, int maximumPairs = 2_000_000)
    {
        if (mesh is null) throw new ArgumentNullException(nameof(mesh));
        return CountSelfIntersections(mesh.Vertices, mesh.TriangleIndices, maximumPairs);
    }

    private static int CountSelfIntersections(
        IReadOnlyList<SettingMesh.Vertex> vertices, IReadOnlyList<int> triangles, int maximumPairs = 2_000_000)
    {
        if (maximumPairs < 1 || maximumPairs > 2_000_000)
            throw new DomainValidationException("Self-intersection pair budget must be within [1, 2000000].");
        var count = 0;
        var pairs = 0;
        for (var a = 0; a < triangles.Count; a += 3)
        {
            for (var b = a + 3; b < triangles.Count; b += 3)
            {
                if (++pairs > maximumPairs) return -1;

                // Adjacent faces share vertices and touch along an edge or point; that is not a self-intersection.
                if (SharesVertex(triangles, a, b)) continue;

                if (!TrianglesIntersect(vertices, triangles, a, b)) continue;
                count++;
            }
        }
        return count;
    }

    /// <summary>Counts faces occupying the same place with the same orientation.</summary>
    private static int CountDuplicateFaces(
        IReadOnlyList<SettingMesh.Vertex> vertices, IReadOnlyList<int> triangles, int triangleCount)
    {
        var seen = new HashSet<(long, long, long, long, long, long)>();
        var duplicates = 0;
        for (var index = 0; index < triangles.Count; index += 3)
        {
            var (a, b, c) = (triangles[index], triangles[index + 1], triangles[index + 2]);
            var centroid = Centroid(vertices, a, b, c);
            var normal = FaceNormal(vertices, a, b, c);
            var key = (
                Quantise(centroid.X), Quantise(centroid.Y), Quantise(centroid.Z),
                Quantise(normal.X), Quantise(normal.Y), Quantise(normal.Z));
            if (!seen.Add(key)) duplicates++;
        }
        return duplicates;
    }

    private static long Quantise(double value) => (long)Math.Round(value / DuplicateTolerance);

    private static bool SharesVertex(IReadOnlyList<int> triangles, int a, int b)
    {
        for (var i = 0; i < 3; i++)
        for (var j = 0; j < 3; j++)
            if (triangles[a + i] == triangles[b + j]) return true;
        return false;
    }

    /// <summary>
    /// Whether two non-adjacent faces properly cross, by testing each triangle's edges against the other.
    ///
    /// A triple of edge tests in each direction is the standard formulation; a single direction misses the case where one
    /// triangle's edges pass through the other's interior without its own edges being crossed.
    /// </summary>
    private static bool TrianglesIntersect(
        IReadOnlyList<SettingMesh.Vertex> vertices, IReadOnlyList<int> triangles, int a, int b)
    {
        for (var i = 0; i < 3; i++)
        {
            var startIndex = triangles[a + i];
            var endIndex = triangles[a + (i + 1) % 3];
            if (SegmentCrossesTriangle(vertices, startIndex, endIndex, triangles[b], triangles[b + 1], triangles[b + 2]))
                return true;
        }

        for (var i = 0; i < 3; i++)
        {
            var startIndex = triangles[b + i];
            var endIndex = triangles[b + (i + 1) % 3];
            if (SegmentCrossesTriangle(vertices, startIndex, endIndex, triangles[a], triangles[a + 1], triangles[a + 2]))
                return true;
        }

        return false;
    }

    private static bool SegmentCrossesTriangle(
        IReadOnlyList<SettingMesh.Vertex> vertices, int startIndex, int endIndex, int t0, int t1, int t2)
    {
        var origin = vertices[startIndex];
        var target = vertices[endIndex];
        var direction = (
            X: target.X - origin.X,
            Y: target.Y - origin.Y,
            Z: target.Z - origin.Z);

        var a = vertices[t0];
        var b = vertices[t1];
        var c = vertices[t2];

        var edge1 = (X: b.X - a.X, Y: b.Y - a.Y, Z: b.Z - a.Z);
        var edge2 = (X: c.X - a.X, Y: c.Y - a.Y, Z: c.Z - a.Z);

        var h = (
            X: direction.Y * edge2.Z - direction.Z * edge2.Y,
            Y: direction.Z * edge2.X - direction.X * edge2.Z,
            Z: direction.X * edge2.Y - direction.Y * edge2.X);

        var determinant = edge1.X * h.X + edge1.Y * h.Y + edge1.Z * h.Z;
        if (Math.Abs(determinant) < 1e-14d) return false; // Parallel or coplanar: reported as duplicate/overlap instead.

        var inverse = 1d / determinant;
        var s = (X: origin.X - a.X, Y: origin.Y - a.Y, Z: origin.Z - a.Z);
        var u = (s.X * h.X + s.Y * h.Y + s.Z * h.Z) * inverse;
        // Strictly interior: touching a vertex or edge is adjacency, not a crossing.
        if (u <= 1e-9d || u >= 1d - 1e-9d) return false;

        var q = (
            X: s.Y * edge1.Z - s.Z * edge1.Y,
            Y: s.Z * edge1.X - s.X * edge1.Z,
            Z: s.X * edge1.Y - s.Y * edge1.X);

        var v = (direction.X * q.X + direction.Y * q.Y + direction.Z * q.Z) * inverse;
        if (v <= 1e-9d || u + v >= 1d - 1e-9d) return false;

        var t = (edge2.X * q.X + edge2.Y * q.Y + edge2.Z * q.Z) * inverse;
        return t > 1e-9d && t < 1d - 1e-9d;
    }

    private static (double X, double Y, double Z) Centroid(
        IReadOnlyList<SettingMesh.Vertex> vertices, int a, int b, int c) =>
        ((vertices[a].X + vertices[b].X + vertices[c].X) / 3d,
         (vertices[a].Y + vertices[b].Y + vertices[c].Y) / 3d,
         (vertices[a].Z + vertices[b].Z + vertices[c].Z) / 3d);

    private static (double X, double Y, double Z) FaceNormal(
        IReadOnlyList<SettingMesh.Vertex> vertices, int a, int b, int c)
    {
        var ux = vertices[b].X - vertices[a].X;
        var uy = vertices[b].Y - vertices[a].Y;
        var uz = vertices[b].Z - vertices[a].Z;
        var vx = vertices[c].X - vertices[a].X;
        var vy = vertices[c].Y - vertices[a].Y;
        var vz = vertices[c].Z - vertices[a].Z;
        var nx = uy * vz - uz * vy;
        var ny = uz * vx - ux * vz;
        var nz = ux * vy - uy * vx;
        var length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
        return length < 1e-12d ? (0d, 0d, 0d) : (nx / length, ny / length, nz / length);
    }

    private static double TriangleDoubleArea(
        IReadOnlyList<SettingMesh.Vertex> vertices, int a, int b, int c)
    {
        var normal = FaceNormal(vertices, a, b, c);
        _ = normal;
        var ux = vertices[b].X - vertices[a].X;
        var uy = vertices[b].Y - vertices[a].Y;
        var uz = vertices[b].Z - vertices[a].Z;
        var vx = vertices[c].X - vertices[a].X;
        var vy = vertices[c].Y - vertices[a].Y;
        var vz = vertices[c].Z - vertices[a].Z;
        var nx = uy * vz - uz * vy;
        var ny = uz * vx - ux * vz;
        var nz = ux * vy - uy * vx;
        return Math.Sqrt(nx * nx + ny * ny + nz * nz);
    }

    private static void Increment(Dictionary<(int, int), int> counts, int a, int b)
    {
        // Undirected edge: (3,7) and (7,3) are the same edge seen from two faces.
        var key = a < b ? (a, b) : (b, a);
        counts[key] = counts.TryGetValue(key, out var current) ? current + 1 : 1;
    }

    /// <summary>
    /// Turns an integrity result into the findings the report carries, and into the measurements the rules read.
    ///
    /// Defects become <see cref="ValidationSeverity.Error"/> findings in <see cref="ValidationCategory.GeometryIntegrity"/>;
    /// the inspection also records the counts as measurements so a profile's geometry rules can read them. Both are produced so
    /// that a report using a profile without geometry rules still shows the defect.
    /// </summary>
    public static IReadOnlyList<ValidationFinding> ToFindings(GeometryIntegrity integrity, string? componentId = null)
    {
        if (integrity is null) throw new ArgumentNullException(nameof(integrity));

        var findings = new List<ValidationFinding>();
        var target = new ValidationTarget(null, componentId);

        if (!integrity.IsClosedManifold)
        {
            findings.Add(new ValidationFinding(
                "geometry.closed_manifold", 1, ValidationSeverity.Error, ValidationCategory.GeometryIntegrity,
                "Body is not a closed manifold",
                "The body has open or non-manifold topology, so it has no defined inside and cannot be manufactured as a " +
                "solid. Nothing else in this report can be relied on until this is repaired.",
                "Close the shell, or rebuild the body as a solid. In Rhino, join the surfaces and check for naked edges " +
                "before continuing.", target: target, ruleSource: "JJ-JEWEL-CAD inspection"));
        }

        if (integrity.OpenEdgeCount > 0)
        {
            findings.Add(new ValidationFinding(
                "geometry.open_edges", 1, ValidationSeverity.Error, ValidationCategory.GeometryIntegrity,
                "Open edges found",
                $"{integrity.OpenEdgeCount} edge(s) are used by only one face, so the surface is not closed.",
                "Locate the gaps and join or patch the surfaces. An open body will not cast or machine as a solid.",
                new ValidationMeasurement("Open edges", integrity.OpenEdgeCount, null, 0d, "count"),
                target: target, ruleSource: "JJ-JEWEL-CAD inspection"));
        }

        if (integrity.NonManifoldEdgeCount > 0)
        {
            findings.Add(new ValidationFinding(
                "geometry.non_manifold_edges", 1, ValidationSeverity.Error, ValidationCategory.GeometryIntegrity,
                "Non-manifold edges found",
                $"{integrity.NonManifoldEdgeCount} edge(s) are shared by more than two faces, so the surface has no " +
                "consistent orientation there.",
                "Split the body at the non-manifold edge, or rebuild the junction. A non-manifold edge is where booleans " +
                "and offsets produce unpredictable results.",
                new ValidationMeasurement("Non-manifold edges", integrity.NonManifoldEdgeCount, null, 0d, "count"),
                target: target, ruleSource: "JJ-JEWEL-CAD inspection"));
        }

        if (integrity.DegenerateTriangleCount > 0)
        {
            findings.Add(new ValidationFinding(
                "geometry.degenerate_triangles", 1, ValidationSeverity.Warning, ValidationCategory.GeometryIntegrity,
                "Degenerate faces found",
                $"{integrity.DegenerateTriangleCount} face(s) have zero area, which produces undefined normals.",
                "Remove the degenerate faces. They do not change the shape but break offsets, shelling and meshing.",
                new ValidationMeasurement("Degenerate faces", integrity.DegenerateTriangleCount, null, 0d, "count"),
                target: target, ruleSource: "JJ-JEWEL-CAD inspection"));
        }

        if (integrity.SelfIntersectionCount > 0)
        {
            findings.Add(new ValidationFinding(
                "geometry.self_intersections", 1, ValidationSeverity.Error, ValidationCategory.GeometryIntegrity,
                "Self-intersections found",
                $"{integrity.SelfIntersectionCount} pair(s) of faces cross through each other.",
                "Split the intersecting region and rebuild it, or adjust the geometry so the surfaces no longer pass " +
                "through one another. Self-intersecting geometry cannot be offset or booleaned reliably.",
                new ValidationMeasurement("Self-intersecting face pairs", integrity.SelfIntersectionCount, null, 0d, "count"),
                target: target, ruleSource: "JJ-JEWEL-CAD inspection"));
        }

        if (integrity.SelfIntersectionCount < 0)
        {
            // The pair budget was exhausted. Saying "checked" would be a lie; saying "failed" would be wrong.
            findings.Add(new ValidationFinding(
                "geometry.self_intersections.not_checked", 1, ValidationSeverity.Information,
                ValidationCategory.AnalysisCoverage,
                "Self-intersection check did not complete",
                "The mesh has too many faces for a full pairwise intersection check within the time budget, so " +
                "self-intersections were not evaluated. This is a coverage gap, not a pass.",
                "Check the body for self-intersection in Rhino, or validate a smaller selection.",
                target: target, ruleSource: "JJ-JEWEL-CAD inspection"));
        }

        if (integrity.DuplicateFaceCount > 0)
        {
            findings.Add(new ValidationFinding(
                "geometry.duplicate_faces", 1, ValidationSeverity.Warning, ValidationCategory.GeometryIntegrity,
                "Duplicate faces found",
                $"{integrity.DuplicateFaceCount} face(s) occupy the same position with the same orientation as another face.",
                "Delete the duplicates. They double-count volume and cause z-fighting in the viewport.",
                new ValidationMeasurement("Duplicate faces", integrity.DuplicateFaceCount, null, 0d, "count"),
                target: target, ruleSource: "JJ-JEWEL-CAD inspection"));
        }

        if (!integrity.IsOutwardWound && integrity.TriangleCount > 0)
        {
            findings.Add(new ValidationFinding(
                "geometry.inward_wound", 1, ValidationSeverity.Error, ValidationCategory.GeometryIntegrity,
                "Surface is wound inward",
                "The body's signed volume is negative, which means its faces point into the material. A boolean or an " +
                "offset against this body would subtract where it should add.",
                "Reverse the surface normals. In Rhino, use Dir to check and flip the direction.",
                target: target, ruleSource: "JJ-JEWEL-CAD inspection"));
        }

        return findings.AsReadOnly();
    }

    /// <summary>Records an integrity result on a subject as measurements and evidence.</summary>
    public static InspectionSubject Apply(InspectionSubject subject, GeometryIntegrity integrity)
    {
        if (subject is null) throw new ArgumentNullException(nameof(subject));
        if (integrity is null) throw new ArgumentNullException(nameof(integrity));

        subject.Measure("geometry.openEdgeCount", integrity.OpenEdgeCount)
               .Measure("geometry.nonManifoldEdgeCount", integrity.NonManifoldEdgeCount)
               .Measure("geometry.degenerateTriangleCount", integrity.DegenerateTriangleCount)
               .Measure("geometry.duplicateFaceCount", integrity.DuplicateFaceCount)
               .Measure("geometry.triangleCount", integrity.TriangleCount)
               .Measure("geometry.volumeCubicMillimeters", integrity.VolumeCubicMillimeters)
               .Measure("geometry.minimumDimensionMillimeters", integrity.MinimumDimension)
               .Measure("geometry.maximumDimensionMillimeters", integrity.MaximumDimension);

        if (integrity.SelfIntersectionCount >= 0)
            subject.Measure("geometry.selfIntersectionCount", integrity.SelfIntersectionCount);
        else
            subject.Label("geometry.selfIntersection", "not checked: pair budget exhausted");

        foreach (var finding in ToFindings(integrity, subject.ComponentId))
        {
            if (finding.IsError) subject.MarkInvalid(finding);
            else subject.AddEvidence(finding);
        }

        return subject;
    }
}
