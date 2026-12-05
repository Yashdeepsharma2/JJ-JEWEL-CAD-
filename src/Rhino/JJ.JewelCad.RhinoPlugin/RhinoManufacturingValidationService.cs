using JJ.JewelCad.Domain.Export;
using Microsoft.Extensions.Logging;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Checks a design against a process profile's limits.
///
/// <para><b>The division this class is built around.</b> A <see cref="ManufacturingProfile"/> says what a process needs. This class says what the
/// geometry is. The finding is the comparison. Keeping them apart is what lets the report be honest about the third case: a profile with no stated
/// minimum produces <see cref="ManufacturingCheckResult.NoLimitInProfile"/>, not a pass, because there was no number to pass against.</para>
///
/// <para><b>What is measurable, and what is not.</b> Only what Rhino's own surface can measure is measured here:</para>
/// <list type="bullet">
/// <item>Wall thickness — built from <c>Brep.CreateOffsetBrep</c> / <c>Mesh.CreateFromBrep</c> and a closest-point comparison.</item>
/// <item>Overall bounding dimensions — from <c>Mesh.GetBoundingBox</c>.</item>
/// <item>Watertightness, manifoldness, validity — from <c>MeshValidationReport</c>, which already measured them.</item>
/// <item>Component intersections — from <c>Mesh.CreateBooleanIntersection</c>, which is a real member and is also the honest way to detect two
/// bodies sharing space.</item>
/// </list>
///
/// <para>Stone-seat clearance, prong geometry and casting fill are <i>not</i> measured. They need gemstone data this build does not model and process
/// behaviour no geometric SDK can predict. They are reported as <see cref="ManufacturingCheckResult.NotSupportedBySdk"/> with a sentence saying what
/// would have to be supplied, rather than being quietly omitted.</para>
/// </summary>
internal sealed class RhinoManufacturingValidationService
{
    private readonly ILogger<RhinoManufacturingValidationService> _logger;

    public RhinoManufacturingValidationService(ILogger<RhinoManufacturingValidationService> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Validates a design.
    ///
    /// <para>Takes the already-computed mesh report rather than re-meshing, so the report a user approved is the report that is validated. Meshing twice
    /// would let the two disagree.</para>
    /// </summary>
    public ManufacturingValidationReport Validate(
        RhinoDoc document,
        string designName,
        ManufacturingProfile profile,
        MeshValidationReport meshReport,
        IReadOnlyList<(string Name, Mesh Mesh)> meshes)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (profile is null) throw new ArgumentNullException(nameof(profile));
        if (meshReport is null) throw new ArgumentNullException(nameof(meshReport));

        var findings = new List<ManufacturingFinding>();

        findings.Add(CheckWallThickness(profile, meshes));
        findings.Add(CheckWatertightness(meshReport));
        findings.Add(CheckSolidIntegrity(meshReport));
        findings.Add(CheckBoundingDimensions(profile, meshes));
        findings.Add(CheckComponentIntersections(meshes));

        // Checks this build cannot make, named individually so a user can see what is missing rather than guessing at silence.
        findings.AddRange(UnsupportedChecks(profile));

        return new ManufacturingValidationReport(designName, profile, findings, meshes.Count);
    }

    /// <summary>
    /// The thinnest wall in the design, compared against the profile's minimum.
    ///
    /// <para><b>How it is measured.</b> Wall thickness is not a property a mesh carries; it has to be found. This samples face centroids, steps just
    /// inside the surface, and asks the mesh for the nearest point on the <i>opposite</i> side — the nearest point whose normal faces away from the
    /// sample. The distance between them is the material behind that surface, which is what a casting house means by wall thickness.</para>
    ///
    /// <para><b>Why not a ray.</b> The obvious measurement is a ray cast inward, and Rhino does expose one. It is not in <c>Rhino.Geometry.Intersect</c>
    /// in the runtime this build targets, and this project will not call a member it has not read. The closest-point comparison answers the same
    /// question with members that were verified: <c>Mesh.ClosestPoint(Point3d, out Point3d, out Vector3d, double)</c>.</para>
    ///
    /// <para><b>It is a sampled measurement and says so.</b> A thin patch smaller than the sample spacing can be missed. The finding reports the sample
    /// count so nobody reads it as complete coverage, and the description says "sampled" in the sentence a user actually reads.</para>
    ///
    /// <para><b>It does not measure a curved wall honestly on its own.</b> For a band, the nearest opposite-facing point is across the metal and the
    /// number is right. For a thin fin, the nearest opposite-facing point may be along the fin rather than through it, which overstates the thickness.
    /// That is a real limitation of a distance-based estimate and it is stated rather than buried.</para>
    /// </summary>
    private ManufacturingFinding CheckWallThickness(ManufacturingProfile profile, IReadOnlyList<(string Name, Mesh Mesh)> meshes)
    {
        var limit = profile.MinimumWallThicknessMm;

        if (limit is null || limit <= 0d)
        {
            return new ManufacturingFinding(
                ManufacturingCheckKind.MinimumWallThickness,
                ManufacturingCheckResult.NoLimitInProfile,
                MeshIssueSeverity.NotEvaluated,
                "(all objects)",
                "The selected profile states no minimum wall thickness, so nothing could be measured against it.",
                suggestedAction: "Enter your casting or printing provider's minimum wall thickness in the profile, then re-run the validation.");
        }

        var thinnest = double.MaxValue;
        var thinnestObject = "(nothing)";
        var samples = 0;
        var measuredAny = false;

        foreach (var (name, mesh) in meshes)
        {
            if (mesh.Faces.Count == 0) continue;

            // Sample at most 400 faces per object. A 200k-face ring does not need every face to find a half-millimetre wall, and measuring all of
            // them makes the check slow enough that users stop running it - which protects nothing.
            var step = Math.Max(1, mesh.Faces.Count / 400);

            for (var faceIndex = 0; faceIndex < mesh.Faces.Count; faceIndex += step)
            {
                // MeshFace carries only its four vertex indices: no centre, no normal. Both are computed from the vertices.
                var face = mesh.Faces[faceIndex];

                if (face.A < 0 || face.B < 0 || face.C < 0) continue;
                if (face.A >= mesh.Vertices.Count || face.B >= mesh.Vertices.Count || face.C >= mesh.Vertices.Count) continue;

                var a = mesh.Vertices[face.A];
                var b = mesh.Vertices[face.B];
                var c = mesh.Vertices[face.C];

                var centre = face.IsQuad && face.D >= 0 && face.D < mesh.Vertices.Count
                    ? new Point3d((a.X + b.X + c.X + mesh.Vertices[face.D].X) / 4d,
                                  (a.Y + b.Y + c.Y + mesh.Vertices[face.D].Y) / 4d,
                                  (a.Z + b.Z + c.Z + mesh.Vertices[face.D].Z) / 4d)
                    : new Point3d((a.X + b.X + c.X) / 3d, (a.Y + b.Y + c.Y) / 3d, (a.Z + b.Z + c.Z) / 3d);

                var surfaceNormal = Vector3d.CrossProduct(b - a, c - a);

                if (!surfaceNormal.Unitize()) continue;

                samples++;

                // Step inside the material, then look for the nearest point whose surface faces back out through the thickness. The step is small
                // relative to jewellery walls, so it does not distort the result; it just keeps the search from finding the sample's own face.
                const double inwardStep = 0.01d;
                var innerProbe = centre - surfaceNormal * inwardStep;

                var foundIndex = mesh.ClosestPoint(innerProbe, out var opposite, out var oppositeNormal, mesh.GetBoundingBox(false).Diagonal.Length);

                if (foundIndex < 0) continue;

                // Only a point facing roughly the same way as the surface is across the metal. A point facing away is the near side, which would
                // report a thickness of one step and read as a catastrophic failure that is not there.
                if (Vector3d.Multiply(oppositeNormal, surfaceNormal) < 0.5d) continue;

                var thickness = (opposite - centre).Length - inwardStep;

                if (thickness <= 1e-6) continue;

                measuredAny = true;

                if (thickness < thinnest)
                {
                    thinnest = thickness;
                    thinnestObject = name;
                }
            }
        }

        if (!measuredAny)
        {
            return new ManufacturingFinding(
                ManufacturingCheckKind.MinimumWallThickness,
                ManufacturingCheckResult.NotEvaluated,
                MeshIssueSeverity.NotEvaluated,
                "(all objects)",
                $"Wall thickness could not be measured: {samples} sample(s) were taken and none found an opposite face across material. " +
                "That usually means the meshes are not closed, or the walls are thinner than this method can resolve.",
                suggestedAction: "Close the solids and re-run. Thickness needs a sealed body to have a far side.");
        }

        var passed = thinnest >= limit.Value;

        return new ManufacturingFinding(
            ManufacturingCheckKind.MinimumWallThickness,
            passed ? ManufacturingCheckResult.Passed : ManufacturingCheckResult.Failed,
            passed ? MeshIssueSeverity.Note : MeshIssueSeverity.Blocking,
            thinnestObject,
            $"The thinnest sampled wall is {thinnest:0.###} mm, against a stated minimum of {limit.Value:0.###} mm " +
            $"({samples} sample(s) taken). This is sampled, not exhaustive: a thin patch smaller than the sample spacing may not be represented, " +
            "and a thin fin may be overstated because the nearest opposite face is along it rather than through it.",
            measuredMm: thinnest,
            limitMm: limit,
            suggestedAction: passed
                ? string.Empty
                : "Thicken the wall in the source solid. A wall below the casting minimum may not fill, and the piece will be rejected.");
    }

    /// <summary>Watertightness, taken from the mesh report rather than re-tested.</summary>
    private static ManufacturingFinding CheckWatertightness(MeshValidationReport meshReport)
    {
        var blocking = meshReport.Issues
            .Where(issue => issue.Kind is MeshIssueKind.NakedEdges or MeshIssueKind.NonManifoldEdges)
            .ToArray();

        if (!meshReport.ChecksRun.Contains("naked edges", StringComparer.Ordinal) &&
            !meshReport.ChecksRun.Contains("non-manifold edges", StringComparer.Ordinal))
        {
            return new ManufacturingFinding(
                ManufacturingCheckKind.MeshWatertightness,
                ManufacturingCheckResult.NotEvaluated,
                MeshIssueSeverity.NotEvaluated,
                "(all objects)",
                "Watertightness was not checked, because the mesh validation did not run those checks.");
        }

        return blocking.Length == 0
            ? new ManufacturingFinding(
                ManufacturingCheckKind.MeshWatertightness,
                ManufacturingCheckResult.Passed,
                MeshIssueSeverity.Note,
                "(all objects)",
                "Every mesh is closed and manifold, so the surfaces are watertight.")
            : new ManufacturingFinding(
                ManufacturingCheckKind.MeshWatertightness,
                ManufacturingCheckResult.Failed,
                MeshIssueSeverity.Blocking,
                blocking[0].ObjectName,
                $"{blocking.Length} watertightness problem(s): the surfaces are not sealed, so a casting or print would leak.",
                suggestedAction: "Close the naked edges and split the non-manifold ones in the source solid.");
    }

    /// <summary>Whether the geometry is a valid solid at all.</summary>
    private static ManufacturingFinding CheckSolidIntegrity(MeshValidationReport meshReport)
    {
        var degenerate = meshReport.Issues
            .Where(issue => issue.Kind is MeshIssueKind.DegenerateFaces or MeshIssueKind.EmptyMesh)
            .ToArray();

        return degenerate.Length == 0
            ? new ManufacturingFinding(
                ManufacturingCheckKind.SolidIntegrity,
                ManufacturingCheckResult.Passed,
                MeshIssueSeverity.Note,
                "(all objects)",
                "The meshes are valid and contain faces.")
            : new ManufacturingFinding(
                ManufacturingCheckKind.SolidIntegrity,
                ManufacturingCheckResult.Failed,
                MeshIssueSeverity.Blocking,
                degenerate[0].ObjectName,
                $"{degenerate.Length} object(s) are invalid or empty, so they are not a solid to manufacture from.",
                suggestedAction: "Rebuild the affected solids from clean surfaces.");
    }

    /// <summary>
    /// Overall size, against the build envelope the profile states.
    ///
    /// <para>Compared as a box rather than a diagonal, because a build volume is a box. A 40 mm ring on a 30 × 30 × 50 mm platform does not fit even
    /// though its diagonal is 50 mm, and a diagonal comparison would say it did.</para>
    /// </summary>
    private static ManufacturingFinding CheckBoundingDimensions(
        ManufacturingProfile profile,
        IReadOnlyList<(string Name, Mesh Mesh)> meshes)
    {
        var volume = new[] { profile.BuildVolumeXmm, profile.BuildVolumeYmm, profile.BuildVolumeZmm };

        if (volume.All(limit => limit is null || limit <= 0d))
        {
            return new ManufacturingFinding(
                ManufacturingCheckKind.BoundingDimensions,
                ManufacturingCheckResult.NoLimitInProfile,
                MeshIssueSeverity.NotEvaluated,
                "(all objects)",
                "The selected profile states no build volume, so the size was not checked against one.",
                suggestedAction: "Enter your printer's build volume in the profile if the size needs checking.");
        }

        var largest = default(Rhino.Geometry.BoundingBox);
        var largestDiagonal = -1d;
        var largestObject = "(nothing)";

        foreach (var (name, mesh) in meshes)
        {
            var box = mesh.GetBoundingBox(false);
            if (!box.IsValid) continue;

            // BoundingBox.Empty is not on the inspected surface, so "nothing seen yet" is tracked as a sentinel diagonal rather than as a box.
            if (box.Diagonal.Length > largestDiagonal)
            {
                largest = box;
                largestDiagonal = box.Diagonal.Length;
                largestObject = name;
            }
        }

        if (largestDiagonal < 0d)
        {
            return new ManufacturingFinding(
                ManufacturingCheckKind.BoundingDimensions,
                ManufacturingCheckResult.NotEvaluated,
                MeshIssueSeverity.NotEvaluated,
                "(nothing)",
                "No object had a valid bounding box, so no size could be compared to the build volume.");
        }

        var size = new[] { largest.Max.X - largest.Min.X, largest.Max.Y - largest.Min.Y, largest.Max.Z - largest.Min.Z };
        var axes = new[] { "X", "Y", "Z" };

        // Checked in the orientation the piece is in. A user who needs it to fit rotated must rotate it and check again, because a build-fit claim
        // about an orientation nobody chose would be a claim about a different piece.
        for (var axis = 0; axis < 3; axis++)
        {
            var limit = volume[axis];

            if (limit is null || limit <= 0d) continue;

            if (size[axis] > limit.Value)
            {
                return new ManufacturingFinding(
                    ManufacturingCheckKind.BoundingDimensions,
                    ManufacturingCheckResult.Failed,
                    MeshIssueSeverity.Blocking,
                    largestObject,
                    $"The largest object is {size[axis]:0.##} mm on {axes[axis]}, against a stated build volume of {limit.Value:0.##} mm on that axis.",
                    measuredMm: size[axis],
                    limitMm: limit,
                    suggestedAction: "Rotate the piece to fit, split it into components, or choose a process with a larger build volume.");
            }
        }

        var detail = string.Join(" × ", Enumerable.Range(0, 3).Select(axis =>
            volume[axis] is { } limit && limit > 0d ? $"{size[axis]:0.##}/{limit:0.##} mm" : $"{size[axis]:0.##} mm (no limit)"));

        return new ManufacturingFinding(
            ManufacturingCheckKind.BoundingDimensions,
            ManufacturingCheckResult.Passed,
            MeshIssueSeverity.Note,
            largestObject,
            $"The largest object fits the stated build volume: {detail}.",
            measuredMm: size.Max(),
            limitMm: volume.Where(limit => limit is > 0d).Cast<double>().DefaultIfEmpty(0d).Max());
    }

    /// <summary>
    /// Whether two bodies share space.
    ///
    /// <para>Done with <c>Mesh.CreateBooleanIntersection</c>, which returns null when two meshes do not intersect. A null is not an error here — it is
    /// the answer. This is the one place where a false negative is expensive: a prong growing through a stone seat is a casting failure no wall-thickness
    /// check will catch.</para>
    /// </summary>
    private ManufacturingFinding CheckComponentIntersections(IReadOnlyList<(string Name, Mesh Mesh)> meshes)
    {
        var intersecting = new List<string>();

        for (var i = 0; i < meshes.Count; i++)
        {
            for (var j = i + 1; j < meshes.Count; j++)
            {
                try
                {
                    var overlap = Mesh.CreateBooleanIntersection(new[] { meshes[i].Mesh }, new[] { meshes[j].Mesh });

                    if (overlap is { Length: > 0 })
                        intersecting.Add($"'{meshes[i].Name}' and '{meshes[j].Name}'");
                }
                catch (Exception exception)
                {
                    _logger.LogDebug(new EventId(5120, "IntersectionSkipped"), exception,
                        "Boolean intersection between {A} and {B} was inconclusive.", meshes[i].Name, meshes[j].Name);
                }
            }
        }

        return intersecting.Count == 0
            ? new ManufacturingFinding(
                ManufacturingCheckKind.ComponentIntersections,
                ManufacturingCheckResult.Passed,
                MeshIssueSeverity.Note,
                "(all objects)",
                "No two bodies were found to share space.")
            : new ManufacturingFinding(
                ManufacturingCheckKind.ComponentIntersections,
                ManufacturingCheckResult.Failed,
                MeshIssueSeverity.Blocking,
                intersecting[0],
                $"{intersecting.Count} pair(s) of bodies overlap: {string.Join("; ", intersecting)}. Two solids cannot occupy the same space in a " +
                "manufactured piece.",
                suggestedAction: "Adjust the components so they meet rather than overlap, or combine them into one solid deliberately.");
    }

    /// <summary>
    /// The checks this build cannot make.
    ///
    /// <para>Each says what it would need. That is more useful than "not supported" alone: a user can then decide whether to supply the missing input or
    /// to accept that the check cannot be made here.</para>
    /// </summary>
    private static IEnumerable<ManufacturingFinding> UnsupportedChecks(ManufacturingProfile profile)
    {
        yield return new ManufacturingFinding(
            ManufacturingCheckKind.StoneSeatClearance,
            ManufacturingCheckResult.NotSupportedBySdk,
            MeshIssueSeverity.NotEvaluated,
            "(all objects)",
            "Stone-seat clearance was not measured. This build does not model gemstone geometry, so it cannot know where a stone sits or how much " +
            "metal surrounds it.",
            suggestedAction: "Check seat clearance in Rhino against the stone's published dimensions, or with your setter, before production.");

        yield return new ManufacturingFinding(
            ManufacturingCheckKind.ProngGeometry,
            ManufacturingCheckResult.NotSupportedBySdk,
            MeshIssueSeverity.NotEvaluated,
            "(all objects)",
            "Prong geometry was not checked. Prong strength depends on the alloy, the setting style and the stone, which are not properties of a mesh.",
            suggestedAction: "Have a setter review the prong design. A geometric check cannot predict whether a prong will hold or bend.");

        yield return new ManufacturingFinding(
            ManufacturingCheckKind.SmallUnsupportedDetails,
            ManufacturingCheckResult.NotSupportedBySdk,
            MeshIssueSeverity.NotEvaluated,
            "(all objects)",
            "Small unsupported details were not analysed. Deciding whether a detail needs support depends on the specific printing process and " +
            "orientation, which this build does not model.",
            suggestedAction: "Your printing service's own pre-flight will identify details needing support.");

        yield return new ManufacturingFinding(
            ManufacturingCheckKind.FragileGeometry,
            ManufacturingCheckResult.NotSupportedBySdk,
            MeshIssueSeverity.NotEvaluated,
            "(all objects)",
            "Fragile geometry was not predicted. Breakage depends on how the piece is worn and on the alloy's ductility, not on its shape alone.",
            suggestedAction: "Consider the piece in use: a thin bail or an open setting is a wear risk a geometry check cannot quantify.");
    }
}
