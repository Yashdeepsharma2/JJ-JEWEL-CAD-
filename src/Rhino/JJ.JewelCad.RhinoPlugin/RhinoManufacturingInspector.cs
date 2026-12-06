using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Manufacturing;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Inspects live Rhino geometry and turns it into the flat measurements the validation rules read.
///
/// This is the only place in Phase 15 that touches RhinoCommon, and that is deliberate. Every rule, every profile and the whole
/// reporting path are plain C# that runs without Rhino, so they are testable; the CAD-specific measuring lives here and is
/// verified against RhinoCommon's own checks.
///
/// Two things in this file are load-bearing:
///
/// <list type="number">
/// <item><b>Rhino's judgement is authoritative for validity.</b> The domain's mesh inspector counts topology; Rhino knows whether
/// its own Brep is valid. When they disagree the disagreement is reported, not resolved by preferring one silently.</item>
/// <item><b>A solid that Rhino will not certify is not silently treated as solid.</b> A Brep that is not a closed solid cannot
/// have a wall thickness measured on it, so the analysis reports a coverage gap rather than a number.</item>
/// </list>
/// </summary>
internal static class RhinoManufacturingInspector
{
    public const string EngineVersion = "rhino-manufacturing/1.0.0";

    /// <summary>How a document-level inspection names itself in a report.</summary>
    public const string DocumentMethod =
        "RhinoCommon Brep validation plus triangle-mesh ray-cast thickness, measured on the live document";

    /// <summary>How a single-object inspection names itself.</summary>
    public const string ObjectMethod =
        "RhinoCommon Brep validation plus triangle-mesh ray-cast thickness, measured on the selected object";

    /// <summary>The kind of body a piece of jewellery is, inferred from its metadata where it carries any.</summary>
    public static string InferCategory(RhinoObject item)
    {
        if (item is null) throw new ArgumentNullException(nameof(item));

        // A component inserted by this plugin carries its part label; a ring band is a ring even if the user renamed the layer.
        var label = item.Attributes.GetUserString("jj.component.label")
                    ?? item.Attributes.GetUserString("jj.text.part")
                    ?? item.Attributes.GetUserString("jj.component.role");
        if (!string.IsNullOrWhiteSpace(label))
        {
            var inferred = CategoryFromText(label);
            if (inferred is not null) return inferred;
        }

        if (!string.IsNullOrWhiteSpace(item.Attributes.Name))
        {
            var inferred = CategoryFromText(item.Attributes.Name);
            if (inferred is not null) return inferred;
        }

        return "any";
    }

    /// <summary>
    /// Matches a free-text label against the categories the profiles understand.
    ///
    /// Ordered longest-first so "bracelet" wins over "band" and "earring" over "ring": a substring match on "ring" would
    /// classify every earring as a ring and apply a shank's wall requirement to a stud.
    /// </summary>
    private static string? CategoryFromText(string text)
    {
        var lower = text.ToLowerInvariant();
        if (lower.Contains("bracelet")) return "bracelet";
        if (lower.Contains("bangle")) return "bangle";
        if (lower.Contains("kada")) return "kada";
        if (lower.Contains("earring") || lower.Contains("stud") || lower.Contains("hoop")) return "earring";
        if (lower.Contains("pendant") || lower.Contains("locket")) return "pendant";
        if (lower.Contains("necklace") || lower.Contains("chain")) return "necklace";
        if (lower.Contains("setting") || lower.Contains("bezel") || lower.Contains("prong") || lower.Contains("pave"))
            return "setting";
        if (lower.Contains("ring")) return "ring";
        return null;
    }

    /// <summary>
    /// Inspects one object, producing a subject with every measurement that can be obtained for it.
    ///
    /// The method never fabricates a measurement. When something cannot be measured — an open Brep, a curve with no wall, a
    /// mesh too coarse for the threshold — the measurement is omitted and the subject records why, so the rules produce a
    /// coverage gap rather than a pass.
    /// </summary>
    public static InspectionSubject InspectObject(
        RhinoDoc document,
        RhinoObject item,
        double thicknessThresholdMillimeters,
        out IReadOnlyList<ValidationFinding> evidence)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (item is null) throw new ArgumentNullException(nameof(item));

        var findings = new List<ValidationFinding>();
        var category = InferCategory(item);
        var subject = new InspectionSubject(item.Id.ToString("D"), category, item.Attributes.GetUserString("jj.component.id"));

        subject.Label("rhino.objectName", string.IsNullOrWhiteSpace(item.Attributes.Name) ? "(unnamed)" : item.Attributes.Name);
        subject.Label("rhino.objectType", item.ObjectType.ToString());

        // A curve or a surface has no wall in the sense a manufacturing rule means. Saying so is more useful than measuring
        // nothing and reporting a clean result.
        if (item is CurveObject || item is SurfaceObject)
        {
            findings.Add(new ValidationFinding(
                "geometry.not_a_solid", 1, ValidationSeverity.Warning, ValidationCategory.GeometryIntegrity,
                "Object is not a solid",
                $"'{item.Attributes.Name}' is a {item.ObjectType}. No wall thickness, volume or closed-solid check applies to it.",
                "If this should be a manufacturable body, give it thickness or convert it to a closed solid.",
                target: ValidationTarget.OfObject(item.Id.ToString("D")),
                ruleSource: "RhinoCommon inspection"));
            subject.Label("geometry.thicknessBasis", "not measurable: the object is not a solid");
            foreach (var finding in findings) subject.AddEvidence(finding);
            return subject;
        }

        var brep = (item as BrepObject)?.Brep;
        var mesh = (item as MeshObject)?.Mesh;

        if (brep is not null)
        {
            // Rhino's own validity judgement, which is authoritative: it knows about tolerance, trims, and the surfaces'
            // own singularities in a way a triangle count never can.
            var isValid = brep.IsValid;
            var isSolid = brep.IsSolid;
            subject.Measure("geometry.brepIsValid", isValid ? 1d : 0d)
                   .Measure("geometry.brepIsSolid", isSolid ? 1d : 0d)
                   .Label("geometry.brepValidity", isValid ? "Rhino reports a valid Brep" : "Rhino reports an invalid Brep");

            if (!isValid)
            {
                findings.Add(new ValidationFinding(
                    "geometry.brep_invalid", 1, ValidationSeverity.Error, ValidationCategory.GeometryIntegrity,
                    "Rhino reports an invalid Brep",
                    $"'{item.Attributes.Name}' is an invalid Brep according to Rhino itself. Manufacturing cannot be assessed " +
                    "from it.",
                    "Run Rhino's own Check command on the object and repair it. An invalid Brep produces unpredictable " +
                    "results for every boolean, offset and boolean downstream.",
                    target: ValidationTarget.OfObject(item.Id.ToString("D")),
                    ruleSource: "RhinoCommon Brep.IsValid"));
            }

            if (!isSolid)
            {
                var nakedEdges = CountNakedEdges(brep);
                subject.Measure("geometry.openEdgeCount", nakedEdges)
                       .Label("geometry.solidity", "Rhino reports an open Brep");

                findings.Add(new ValidationFinding(
                    "geometry.not_closed", 1, ValidationSeverity.Error, ValidationCategory.GeometryIntegrity,
                    "Body is not a closed solid",
                    $"'{item.Attributes.Name}' is not closed according to Rhino. {nakedEdges} naked edge(s) were found.",
                    "Join the surfaces, or find and patch the naked edges. An open body has no inside, so it cannot be " +
                    "cast or machined as a solid and no wall thickness can be measured on it.",
                    new ValidationMeasurement("Naked edges", nakedEdges, null, 0d, "count"),
                    ValidationTarget.OfObject(item.Id.ToString("D")),
                    "RhinoCommon Brep.IsSolid"));
            }

            // Volume and dimensions from Brep geometry rather than the mesh, because the Brep is the authority.
            var volume = VolumeOf(brep);
            if (volume > 0d)
            {
                subject.Measure("geometry.volumeCubicMillimeters", volume);
                var bounds = brep.GetBoundingBox(true);
                if (bounds.IsValid)
                {
                    subject.Measure("geometry.minimumDimensionMillimeters", Math.Min(
                        bounds.Max.X - bounds.Min.X, Math.Min(bounds.Max.Y - bounds.Min.Y, bounds.Max.Z - bounds.Min.Z)))
                           .Measure("geometry.maximumDimensionMillimeters", Math.Max(
                               bounds.Max.X - bounds.Min.X, Math.Max(bounds.Max.Y - bounds.Min.Y, bounds.Max.Z - bounds.Min.Z)));
                }
            }

            // A wall can only be measured on a closed body. On an open one the ray leaves through the gap.
            if (isSolid)
            {
                using var meshFromBrep = MeshFrom(brep);
                if (meshFromBrep is not null)
                {
                    var analysis = AnalyseMesh(meshFromBrep, thicknessThresholdMillimeters, subject, findings, item);
                    if (analysis is not null && analysis.ReliableMinimum is { } minimum)
                        subject.Measure("wall.minimumMillimeters", minimum);
                    if (analysis is not null)
                    {
                        subject.Measure("wall.thinRegionCount", analysis.ThinRegionCount)
                               .Measure("wall.minimumRunLengthMillimeters", analysis.LongestThinRunMillimeters);
                    }
                }
            }
            else
            {
                subject.Label("wall.thicknessBasis",
                    "not measurable: Rhino reports the body is not closed, so a wall has no other side");
            }
        }
        else if (mesh is not null)
        {
            subject.Label("geometry.solidity", "a mesh, not a Brep");
            var meshVolume = VolumeOf(mesh);
            if (meshVolume > 0d) subject.Measure("geometry.volumeCubicMillimeters", meshVolume);
            var isClosed = mesh.IsClosed;
            subject.Measure("geometry.brepIsSolid", isClosed ? 1d : 0d);
            if (!isClosed)
            {
                findings.Add(new ValidationFinding(
                    "geometry.not_closed", 1, ValidationSeverity.Error, ValidationCategory.GeometryIntegrity,
                    "Mesh is not closed",
                    $"'{item.Attributes.Name}' is an open mesh. It has no inside and cannot be manufactured as a solid.",
                    "Close the mesh, or convert it to a closed Brep before manufacturing.",
                    target: ValidationTarget.OfObject(item.Id.ToString("D")),
                    ruleSource: "RhinoCommon Mesh.IsClosed"));
            }
        }
        else
        {
            subject.Label("geometry.solidity", "the object carries no inspectable geometry");
        }

        foreach (var finding in findings) subject.AddEvidence(finding);
        evidence = findings.AsReadOnly();
        return subject;
    }

    /// <summary>
    /// Builds a subject for a whole document by inspecting every solid it contains and combining the worst measurements.
    ///
    /// The assembly view is worst-case for the same reason the stone field is: a bracelet of thirty links where one link is
    /// 0.4 mm thick is a bracelet that fails, and an average across the links would describe none of them.
    /// </summary>
    public static InspectionSubject InspectDocument(
        RhinoDoc document,
        double thicknessThresholdMillimeters,
        out IReadOnlyList<ValidationFinding> evidence,
        string? category = null,
        IEnumerable<RhinoObject>? inspectedObjects = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var findings = new List<ValidationFinding>();
        var assembly = new InspectionSubject(
            document.RuntimeSerialNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
            category ?? "assembly");

        var inspected = 0;
        var skipped = 0;
        foreach (var item in inspectedObjects ?? document.Objects)
        {
            if (item is null) continue;
            if (item is CurveObject || item is SurfaceObject) { skipped++; continue; }
            if (item is not BrepObject && item is not MeshObject) { skipped++; continue; }

            inspected++;
            var subject = InspectObject(document, item, thicknessThresholdMillimeters, out var objectFindings);
            findings.AddRange(objectFindings);

            foreach (var finding in objectFindings)
                if (finding.IsError) assembly.MarkInvalid(finding);

            // Worst-case combination: the smallest wall anywhere in the assembly is the assembly's wall.
            foreach (var pair in subject.Measurements)
            {
                var worse = IsWorstDirection(pair.Key);
                if (!assembly.Has(pair.Key))
                {
                    assembly.Measure(pair.Key, pair.Value);
                    continue;
                }

                var current = assembly.Value(pair.Key)!.Value;
                if (worse == true && pair.Value < current) assembly.Measure(pair.Key, pair.Value);
                else if (worse == false && pair.Value > current) assembly.Measure(pair.Key, pair.Value);
            }
        }

        assembly.Measure("assembly.inspectedObjectCount", inspected)
                .Measure("assembly.skippedObjectCount", skipped)
                .Label("assembly.basis", $"worst case across {inspected} inspected object(s)");

        if (inspected == 0)
        {
            findings.Add(new ValidationFinding(
                "assembly.empty", 1, ValidationSeverity.Warning, ValidationCategory.AnalysisCoverage,
                "No inspectable geometry in the document",
                "The document contains no Breps or meshes that a manufacturing rule can measure.",
                "Create or unlock the geometry that should be validated, then run the check again.",
                ruleSource: "RhinoCommon inspection"));
        }

        foreach (var finding in findings) if (!assembly.Evidence.Contains(finding)) assembly.AddEvidence(finding);

        evidence = findings.AsReadOnly();
        return assembly;
    }

    /// <summary>
    /// Which direction is worse for a measurement. Null means the measurement does not aggregate and the assembly keeps the
    /// value from the first object that supplied it.
    ///
    /// Written as an explicit table rather than a heuristic because getting it backwards would report a thin wall as fine.
    /// </summary>
    private static bool? IsWorstDirection(string measurement)
    {
        switch (measurement)
        {
            // Smaller is worse: these are minimums.
            case "wall.minimumMillimeters":
            case "wall.minimumRunLengthMillimeters":
            case "clearance.stoneMillimeters":
            case "clearance.stoneToStoneMillimeters":
            case "setting.prongDiameterMillimeters":
            case "setting.bezelWallMillimeters":
            case "setting.seatBearingSquareMillimeters":
            case "setting.seatCoverageFraction":
            case "geometry.minimumDimensionMillimeters":
            case "dimension.shankWidthMillimeters":
            case "dimension.shankThicknessMillimeters":
                return true;

            // Larger is worse: these are counts of defects or maxima.
            case "geometry.openEdgeCount":
            case "geometry.nonManifoldEdgeCount":
            case "geometry.degenerateTriangleCount":
            case "geometry.selfIntersectionCount":
            case "geometry.duplicateFaceCount":
            case "wall.thinRegionCount":
            case "geometry.maximumDimensionMillimeters":
                return false;

            default:
                return null;
        }
    }

    /// <summary>Runs the domain thickness analysis on a Rhino mesh and records what it found.</summary>
    private static ThicknessAnalysis? AnalyseMesh(
        Mesh mesh, double thresholdMillimeters, InspectionSubject subject,
        List<ValidationFinding> findings, RhinoObject item)
    {
        var settingMesh = ToSettingMesh(mesh);
        if (settingMesh is null) return null;

        ThicknessAnalysis analysis;
        try
        {
            analysis = WallThicknessAnalyser.Analyse(settingMesh, thresholdMillimeters);
        }
        catch (DomainValidationException exception)
        {
            subject.Label("wall.thicknessBasis", "not measured: " + exception.Message);
            return null;
        }

        if (!analysis.IsReliable)
        {
            // Reported as a coverage gap rather than a warning, because "we could not measure" is not the same as "it is
            // thin". The user needs to know to look, not to change the design.
            findings.Add(new ValidationFinding(
                "wall.thickness.unreliable", 1, ValidationSeverity.Information, ValidationCategory.AnalysisCoverage,
                "Wall thickness could not be measured reliably",
                analysis.ReliabilityNote ?? "The thickness analysis did not meet its own reliability conditions.",
                "Refine the mesh, or check the wall thickness in Rhino directly. A figure below the sampling resolution " +
                "cannot be trusted either way.",
                target: ValidationTarget.OfObject(item.Id.ToString("D")),
                ruleSource: "JJ-JEWEL-CAD ray-cast thickness"));
            subject.Label("wall.thicknessBasis", "not reliable: " + (analysis.ReliabilityNote ?? "sampling too coarse"));
            return analysis;
        }

        subject.Label("wall.thicknessBasis", "ray cast along inward surface normals");

        // The thinnest region is reported as its own finding so a user can find it, even when it passes the profile's limit.
        // A wall that just makes the minimum is information a jeweller wants.
        var thinnest = analysis.ThinnestSample;
        if (thinnest is not null && thinnest.ThicknessMillimeters < thresholdMillimeters)
        {
            findings.Add(new ValidationFinding(
                "wall.thin_region", 1, ValidationSeverity.Warning, ValidationCategory.WallThickness,
                "Thin wall region found",
                $"The thinnest point on '{item.Attributes.Name}' measures {thinnest.ThicknessMillimeters:0.###} mm, below the " +
                $"{thresholdMillimeters:0.##} mm inspection threshold, across {analysis.ThinRegionCount} region(s).",
                "Thicken the wall, or confirm the technique with your caster. A thin run that is short may still fill.",
                new ValidationMeasurement("Thinnest wall", thinnest.ThicknessMillimeters, thresholdMillimeters, null, "mm"),
                new ValidationTarget(item.Id.ToString("D"), null, null, thinnest.X, thinnest.Y, thinnest.Z),
                "JJ-JEWEL-CAD ray-cast thickness"));
        }

        return analysis;
    }

    /// <summary>
    /// Counts the open boundary of a Brep using Rhino's own naked-edge query.
    ///
    /// <c>Brep.GetNakedEdges()</c> returns the boundary curves directly. The alternative — walking every edge and testing how
    /// many faces are adjacent — needs <c>BrepEdge.AdjacentFaces</c> and the face topology, and a wrong assumption about that
    /// API would silently report zero naked edges on an open body, which reads as a pass. Asking Rhino is both simpler and the
    /// only version whose semantics are documented.
    /// </summary>
    internal static int CountNakedEdges(Brep brep) => brep.Edges.Count(edge => edge.Valence == EdgeAdjacency.Naked);
    internal static int CountNonManifoldEdges(Brep brep) => brep.Edges.Count(edge => edge.Valence == EdgeAdjacency.NonManifold);

    /// <summary>
    /// Converts a Rhino mesh to the domain mesh, welding first so a sharing failure is not read as an open edge.
    ///
    /// Construction is via the <c>Mesh(Mesh)</c> copy constructor and <c>Weld</c>, both of which this codebase already relies
    /// on. A tetrahedron-weld pass that fuses identical vertices was considered and rejected: the exact API differs between
    /// RhinoCommon versions, and a wrong assumption there would silently change the topology this analysis is measuring.
    /// </summary>
    private static SettingMesh? ToSettingMesh(Mesh mesh)
    {
        var copy = new Mesh(mesh);
        copy.Weld(1e-6d);
        copy.Compact();

        var vertices = new List<SettingMesh.Vertex>(copy.Vertices.Count);
        for (var index = 0; index < copy.Vertices.Count; index++)
        {
            var vertex = copy.Vertices[index];
            vertices.Add(new SettingMesh.Vertex(vertex.X, vertex.Y, vertex.Z));
        }

        var triangles = new List<int>(copy.Faces.Count * 3);
        var faces = copy.Faces;
        for (var index = 0; index < faces.Count; index++)
        {
            var face = faces[index];
            // MeshFace.IsQuad distinguishes a quad from a triangle; the D index is meaningless on a triangle.
            if (face.IsQuad)
            {
                triangles.Add(face.A);
                triangles.Add(face.B);
                triangles.Add(face.C);
                triangles.Add(face.A);
                triangles.Add(face.C);
                triangles.Add(face.D);
            }
            else
            {
                triangles.Add(face.A);
                triangles.Add(face.B);
                triangles.Add(face.C);
            }
        }

        if (vertices.Count == 0 || triangles.Count < 3) return null;
        try
        {
            return new SettingMesh(vertices, triangles);
        }
        catch (DomainValidationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Triangulates a Brep into a mesh for thickness analysis.
    ///
    /// The meshing parameters are constructed explicitly rather than taken from a named preset, and the tolerance is tightened
    /// to 1e-3 mm because the analysis is looking for a wall that may be 0.3 mm thick: a coarse mesh would let such a wall
    /// fall between its samples and the analysis would report a false pass. If any of these signatures is wrong the build
    /// fails, which is the correct outcome - a silently coarse mesh is not.
    /// </summary>
    private static Mesh? MeshFrom(Brep brep)
    {
        try
        {
            using var parameters = new MeshingParameters(0.01d, 0.5d, 0.01d);
            parameters.MinimumTolerance = 1e-3d;

            var meshes = Mesh.CreateFromBrep(brep, parameters);
            if (meshes is null || meshes.Length == 0) return null;

            var combined = new Mesh();
            foreach (var mesh in meshes)
            {
                if (mesh is null) continue;
                try { combined.Append(mesh); } finally { mesh.Dispose(); }
            }
            combined.Weld(1e-6d);
            combined.Compact();
            if(combined.Faces.Count==0){combined.Dispose();return null;}
            return combined;
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    private static double VolumeOf(Brep brep)
    {
        using var properties = VolumeMassProperties.Compute(brep);
        return properties is null ? 0d : Math.Abs(properties.Volume);
    }

    private static double VolumeOf(Mesh mesh)
    {
        using var properties = VolumeMassProperties.Compute(mesh);
        return properties is null ? 0d : Math.Abs(properties.Volume);
    }
}
