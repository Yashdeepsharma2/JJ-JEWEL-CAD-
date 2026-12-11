namespace JJ.JewelCad.Domain;

/// <summary>
/// A mesh-level Boolean and repair engine.
///
/// This is not a replacement for Rhino's Brep Booleans: the host performs those on NURBS solids, and only the host
/// can. What this provides is the part the host cannot: a <em>pre-flight and post-flight</em> that decides whether
/// an operation is even attempted, and a repair report that states precisely what was fixed and what was not.
///
/// The rule it enforces, and the reason it exists: never hand Rhino a Boolean whose operands are open, inside-out, or
/// non-manifold, because Rhino will happily produce a result that is none of those things and the user finds out at
/// casting. And never report a repair as successful because the function returned: a repair is successful only when
/// the re-validated result is measurably better.
/// </summary>
public static class SolidRepairEngine
{
    /// <summary>What a validation pass found, with the counts a caller can act on.</summary>
    public sealed record InspectionReport(
        int VertexCount,
        int TriangleCount,
        bool IsClosed,
        bool IsOutwardWound,
        double SignedVolume,
        int OpenEdges,
        int NonManifoldEdges,
        int DegenerateTriangles,
        int DuplicateVertices,
        int DisconnectedComponents,
        IReadOnlyList<GeometryValidationIssue> Issues)
    {
        public bool IsManufacturableSolid =>
            IsClosed && IsOutwardWound && Guard.IsFiniteValue(SignedVolume) && SignedVolume > 0d && OpenEdges == 0 && NonManifoldEdges == 0 &&
            DegenerateTriangles == 0 && DisconnectedComponents == 1;

        /// <summary>
        /// A single sentence a UI can show. Deliberately does not say "valid": a closed, single-body, outward-wound
        /// mesh is still not a manufacturing approval, and the wording must not imply that it is.
        /// </summary>
        public string Summary
        {
            get
            {
                if (IsManufacturableSolid)
                    return $"Closed, outward-wound single body ({TriangleCount} triangles, " +
                           $"{Volume(SignedVolume)} mm3). This is a geometric check, not a manufacturing approval.";
                var problems = new List<string>(4);
                if (!IsClosed) problems.Add($"{OpenEdges} open edge(s)");
                if (!IsOutwardWound) problems.Add("wound inside out");
                if (Math.Abs(SignedVolume) <= 1e-9) problems.Add("no measurable volume");
                if (NonManifoldEdges > 0) problems.Add($"{NonManifoldEdges} non-manifold edge(s)");
                if (DegenerateTriangles > 0) problems.Add($"{DegenerateTriangles} degenerate triangle(s)");
                if (DisconnectedComponents > 1) problems.Add($"{DisconnectedComponents} disconnected bodies");
                return "Not a usable solid: " + string.Join(", ", problems) + ".";
            }
        }

        private static string Volume(double value) =>
            value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Full inspection. Every count is measured, not inferred from a flag.</summary>
    public static InspectionReport Inspect(SettingMesh mesh)
    {
        if (mesh is null) throw new ArgumentNullException(nameof(mesh));

        var issues = new List<GeometryValidationIssue>();
        var vertices = mesh.Vertices;
        var indices = mesh.TriangleIndices;

        // Directed edge counts: each directed edge must occur exactly once in a closed, consistently wound mesh.
        var directed = new Dictionary<(int, int), int>();
        var degenerate = 0;
        for (var index = 0; index < indices.Count; index += 3)
        {
            var a = indices[index];
            var b = indices[index + 1];
            var c = indices[index + 2];
            var va = vertices[a]; var vb = vertices[b]; var vc = vertices[c];
            var ux = vb.X - va.X; var uy = vb.Y - va.Y; var uz = vb.Z - va.Z;
            var vx = vc.X - va.X; var vy = vc.Y - va.Y; var vz = vc.Z - va.Z;
            var crossX = uy * vz - uz * vy; var crossY = uz * vx - ux * vz; var crossZ = ux * vy - uy * vx;
            if (a == b || b == c || c == a || crossX * crossX + crossY * crossY + crossZ * crossZ < 1e-24d)
            {
                degenerate++;
                continue;
            }
            Increment(directed, (a, b));
            Increment(directed, (b, c));
            Increment(directed, (c, a));
        }

        var openEdges = 0;
        var nonManifold = 0;
        var undirected = new Dictionary<(int, int), int>();
        foreach (var pair in directed)
        {
            var key = pair.Key.Item1 < pair.Key.Item2 ? pair.Key : (pair.Key.Item2, pair.Key.Item1);
            Increment(undirected, key);
            if (pair.Value > 1) nonManifold++;
            if (!directed.ContainsKey((pair.Key.Item2, pair.Key.Item1))) openEdges++;
        }
        foreach (var pair in undirected)
            if (pair.Value > 2) nonManifold++;

        var duplicates = 0;
        if (vertices.Count <= 20_000)
        {
            var seen = new HashSet<(double, double, double)>();
            foreach (var vertex in vertices)
                if (!seen.Add((vertex.X, vertex.Y, vertex.Z))) duplicates++;
        }

        var components = CountComponents(indices, vertices.Count);
        var volume = mesh.SignedVolumeCubicMillimeters();
        var closed = openEdges == 0 && nonManifold == 0 && degenerate == 0;

        if (!closed)
            issues.Add(new GeometryValidationIssue(
                "surface.mesh.open",
                $"{openEdges} edge(s) are used only once, so the mesh is not closed.",
                GeometryValidationSeverity.Error));
        if (nonManifold > 0)
            issues.Add(new GeometryValidationIssue(
                "surface.mesh.non_manifold",
                $"{nonManifold} edge(s) are shared by more than two triangles.",
                GeometryValidationSeverity.Error));
        if (degenerate > 0)
            issues.Add(new GeometryValidationIssue(
                "surface.mesh.degenerate",
                $"{degenerate} triangle(s) repeat an index or have near-zero area.",
                GeometryValidationSeverity.Error));
        if (volume <= 0d && closed)
            issues.Add(new GeometryValidationIssue(
                "surface.mesh.inverted",
                "The mesh is closed but wound inside out, so its volume is negative.",
                GeometryValidationSeverity.Error));
        if (components > 1)
            issues.Add(new GeometryValidationIssue(
                "surface.mesh.disconnected",
                $"The mesh contains {components} disconnected bodies.",
                GeometryValidationSeverity.Warning));

        return new InspectionReport(vertices.Count, indices.Count / 3, closed, volume > 0d, volume,
            openEdges, nonManifold, degenerate, duplicates, components, issues.AsReadOnly());
    }

    private static void Increment(Dictionary<(int, int), int> map, (int, int) key)
    {
        map.TryGetValue(key, out var existing);
        map[key] = existing + 1;
    }

    private static int CountComponents(IReadOnlyList<int> indices, int vertexCount)
    {
        if (vertexCount == 0 || indices.Count == 0) return 0;
        var parent = new int[vertexCount];
        for (var index = 0; index < parent.Length; index++) parent[index] = index;

        int Find(int value)
        {
            while (parent[value] != value)
            {
                parent[value] = parent[parent[value]];
                value = parent[value];
            }
            return value;
        }

        for (var index = 0; index < indices.Count; index += 3)
        {
            var a = Find(indices[index]);
            var b = Find(indices[index + 1]);
            var c = Find(indices[index + 2]);
            if (a != b) parent[a] = b;
            if (Find(b) != c) parent[Find(b)] = c;
        }

        var roots = new HashSet<int>();
        var used = new bool[vertexCount];
        for (var index = 0; index < indices.Count; index++) used[indices[index]] = true;
        for (var index = 0; index < vertexCount; index++)
            if (used[index]) roots.Add(Find(index));
        return roots.Count;
    }

    /// <summary>The outcome of a repair attempt, including what actually changed.</summary>
    public sealed record RepairReport(
        RepairOutcome Outcome,
        InspectionReport Before,
        InspectionReport After,
        SettingMesh? RepairedMesh,
        IReadOnlyList<GeometryValidationIssue> Issues,
        string Explanation)
    {
        /// <summary>True only when the result was re-validated and is measurably better than the input.</summary>
        public bool IsVerified =>
            Outcome == RepairOutcome.Repaired && After.IsManufacturableSolid;
    }

    /// <summary>
    /// Repairs the defects that can be repaired without inventing geometry: duplicate vertices are welded, and an
    /// inside-out mesh is reversed. Holes are <em>not</em> filled, and the report says so.
    ///
    /// Filling a hole requires deciding what surface belonged there. Guessing produces a solid that is closed but
    /// wrong, which is worse than an open mesh that is honestly open — the user cannot see the difference, but the
    /// casting house can.
    /// </summary>
    public static RepairReport Repair(SettingMesh mesh, double weldToleranceMillimeters = 0.001d)
    {
        if (mesh is null) throw new ArgumentNullException(nameof(mesh));
        if (!Guard.IsFiniteValue(weldToleranceMillimeters) || weldToleranceMillimeters <= 0d || weldToleranceMillimeters > 0.1d)
            throw new DomainValidationException("A weld tolerance must be explicit, finite and within (0, 0.1] mm; larger changes require a separately reviewed modelling operation.",
                nameof(weldToleranceMillimeters));

        var before = Inspect(mesh);
        var issues = new List<GeometryValidationIssue>();
        var notes = new List<string>(3);

        if (before.OpenEdges > 0)
        {
            issues.Add(new GeometryValidationIssue(
                "surface.repair.hole_not_filled",
                $"The mesh has {before.OpenEdges} open edge(s). Hole filling is deliberately not automatic: the " +
                "surface that belongs in the gap is unknown, and a guessed patch would be a closed but incorrect solid.",
                GeometryValidationSeverity.Error));
            return new RepairReport(RepairOutcome.Refused, before, before, null, issues.AsReadOnly(),
                "Refused to fill holes automatically. Supply a patch surface, or rebuild the part from its parameters.");
        }

        var current = mesh;

        if (before.DuplicateVertices > 0)
        {
            current = Weld(current, weldToleranceMillimeters);
            notes.Add($"welded {before.DuplicateVertices} duplicate vertex/vertices within " +
                      $"{weldToleranceMillimeters.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)} mm");
        }

        var intermediate = Inspect(current);
        if (!intermediate.IsOutwardWound && intermediate.IsClosed)
        {
            current = Reverse(current);
            notes.Add("reversed the winding, which was inside out");
        }

        var after = Inspect(current);
        if (after.IsManufacturableSolid)
        {
            var changed = notes.Count > 0;
            return new RepairReport(changed ? RepairOutcome.Repaired : RepairOutcome.Unchanged,
                before, after, changed ? current : null, issues.AsReadOnly(),
                changed
                    ? "Repaired and re-validated: " + string.Join("; ", notes) + ". " + after.Summary
                    : "The input was already a closed, outward-wound single body; nothing was changed.");
        }

        issues.Add(new GeometryValidationIssue(
            "surface.repair.failed",
            "The repair did not produce a usable solid. The original geometry is preserved." ,
            GeometryValidationSeverity.Error));
        return new RepairReport(RepairOutcome.Failed, before, after, null, issues.AsReadOnly(),
            "Repair failed; the original is unchanged. " + after.Summary);
    }

    /// <summary>Merges vertices within tolerance and re-indexes triangles. Keeps the first vertex of each cluster.</summary>
    internal static SettingMesh Weld(SettingMesh mesh, double tolerance)
    {
        var vertices = mesh.Vertices;
        var indices = mesh.TriangleIndices;
        var remap = new int[vertices.Count];
        var kept = new List<SettingMesh.Vertex>(vertices.Count);
        var buckets = new Dictionary<(long, long, long), int>();
        var scale = 1d / tolerance;

        for (var index = 0; index < vertices.Count; index++)
        {
            var vertex = vertices[index];
            var key = ((long)Math.Round(vertex.X * scale), (long)Math.Round(vertex.Y * scale),
                (long)Math.Round(vertex.Z * scale));
            if (buckets.TryGetValue(key, out var existing))
            {
                remap[index] = existing;
                continue;
            }
            buckets[key] = kept.Count;
            remap[index] = kept.Count;
            kept.Add(vertex);
        }

        if (kept.Count == vertices.Count) return mesh;

        var triangles = new List<int>(indices.Count);
        for (var index = 0; index < indices.Count; index += 3)
        {
            var a = remap[indices[index]];
            var b = remap[indices[index + 1]];
            var c = remap[indices[index + 2]];
            // A triangle that collapses on welding has no area and would poison every later check.
            if (a == b || b == c || c == a) continue;
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }

        if (triangles.Count < 12) return mesh;
        return new SettingMesh(kept, triangles);
    }

    /// <summary>Reverses every triangle, flipping the mesh's orientation and nothing else.</summary>
    internal static SettingMesh Reverse(SettingMesh mesh)
    {
        var source = mesh.TriangleIndices;
        var reversed = new int[source.Count];
        for (var index = 0; index < source.Count; index += 3)
        {
            reversed[index] = source[index];
            reversed[index + 1] = source[index + 2];
            reversed[index + 2] = source[index + 1];
        }
        return new SettingMesh(mesh.Vertices, reversed);
    }
}

/// <summary>
/// Pre-flight for a Boolean, and a description of what the host must do.
///
/// The Boolean itself runs in Rhino on Breps. This type exists because the most common Boolean failure is not an
/// engine problem: it is that one operand was open or inside out, and the engine produced nonsense instead of
/// refusing. Checking here means a user gets "the decorative motif is not a closed solid" instead of an
/// unfathomable result.
/// </summary>
public sealed record BooleanPlan(
    BooleanOperationKind Operation,
    bool PreflightPassed,
    IReadOnlyList<GeometryValidationIssue> Issues,
    string Explanation)
{
    /// <summary>A Boolean may proceed only when every operand is a closed, outward-wound solid.</summary>
    public static BooleanPlan Prepare(BooleanOperationKind operation, params SettingMesh[] operands)
    {
        if (!Enum.IsDefined(typeof(BooleanOperationKind), operation))
            throw new DomainValidationException("The Boolean operation is unsupported.", nameof(operation));
        if (operands is null) throw new ArgumentNullException(nameof(operands));
        if (operands.Length < 2)
            throw new DomainValidationException("A Boolean requires at least two operands.", nameof(operands));

        var issues = new List<GeometryValidationIssue>();
        var labels = new List<string>(operands.Length);
        for (var index = 0; index < operands.Length; index++)
        {
            if (operands[index] is null)
                throw new DomainValidationException($"Boolean operand {index} is null.", nameof(operands));

            var report = SolidRepairEngine.Inspect(operands[index]);
            labels.Add($"{report.TriangleCount} triangles, {report.SignedVolume.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} mm3");
            if (!report.IsManufacturableSolid)
            {
                foreach (var issue in report.Issues)
                    issues.Add(new GeometryValidationIssue(
                        "surface.boolean.operand_invalid",
                        $"Operand {index} is not a usable solid: {issue.Message}",
                        GeometryValidationSeverity.Error, issue.ParameterName));
            }
        }

        var passed = issues.Count == 0;
        var explanation = passed
            ? $"All {operands.Length} operands are closed, outward-wound single bodies ({string.Join("; ", labels)}). " +
              $"The {operation} may be performed by the host inside a single undo record."
            : $"The {operation} was not attempted: {issues.Count} operand defect(s) must be fixed first. " +
              "Nothing was modified.";
        return new BooleanPlan(operation, passed, issues.AsReadOnly(), explanation);
    }
}
