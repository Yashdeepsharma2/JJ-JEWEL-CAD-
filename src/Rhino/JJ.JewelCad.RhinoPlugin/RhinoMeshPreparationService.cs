using JJ.JewelCad.Domain.Export;
using Microsoft.Extensions.Logging;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Builds meshes from the document's real solids and checks them before they go to a printer.
///
/// <para><b>What it measures, and with what.</b> Every check here calls a member that was read in McNeel's published source:
/// <c>Mesh.CreateFromBrep(Brep, MeshingParameters)</c>, <c>Mesh.IsClosed</c>, <c>Mesh.IsManifold()</c>, <c>Mesh.GetNakedEdges()</c>,
/// <c>Mesh.IsValid()</c> and <c>Mesh.Volume()</c>. Nothing is inferred from a name that looked plausible.</para>
///
/// <para><b>What it refuses to claim.</b> Self-intersection has no member in the inspected surface, so it is reported as
/// <see cref="MeshIssueKind.NotEvaluated"/> rather than omitted. An omitted check reads as a pass, and a pass on something never tested is the failure
/// mode this whole project is written against.</para>
///
/// <para><b>What it never does.</b> It does not repair. <c>Mesh.HealNakedEdges</c>, <c>Weld</c> and <c>UnweldEdge</c> are all real and all available,
/// and none is called. Repairing silently would change the geometry the user is about to manufacture; the report suggests, and a user decides.</para>
/// </summary>
internal sealed class RhinoMeshPreparationService
{
    private readonly ILogger<RhinoMeshPreparationService> _logger;

    public RhinoMeshPreparationService(ILogger<RhinoMeshPreparationService> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// The meshes for a set of document objects, built at the requested density.
    ///
    /// <para>Returns one mesh per source object rather than a flattened list, because a validation report has to say <i>which</i> object has a naked
    /// edge. A merged mesh would tell the user their ring has a hole without saying where.</para>
    /// </summary>
    public (IReadOnlyList<(string Name, Mesh Mesh)> Meshes, IReadOnlyList<string> Warnings) BuildMeshes(
        RhinoDoc document,
        IEnumerable<RhinoObject> objects,
        MeshPreparationSettings settings)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (objects is null) throw new ArgumentNullException(nameof(objects));
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        var meshes = new List<(string, Mesh)>();
        var warnings = new List<string>();

        using var meshingParameters = ToMeshingParameters(settings);

        foreach (var rhinoObject in objects)
        {
            var name = string.IsNullOrWhiteSpace(rhinoObject.Attributes.Name)
                ? $"{rhinoObject.ObjectType} {rhinoObject.Id.ToString("N")[..8]}"
                : rhinoObject.Attributes.Name;

            var geometry = rhinoObject.Geometry;

            try
            {
                switch (geometry)
                {
                    // A solid is the case that matters: a ring, a setting, a pendant body.
                    case Brep brep:
                    {
                        var built = Mesh.CreateFromBrep(brep, meshingParameters);
                        if (built is null || built.Length == 0)
                        {
                            warnings.Add($"'{name}' produced no mesh. The solid may be degenerate, or its surface may be open.");
                            continue;
                        }

                        // A brep that meshes into several pieces becomes one mesh, because a printer is sent one body per object. Joining
                        // loses the piece boundaries, which is why the warning says how many there were.
                        if (built.Length > 1)
                            warnings.Add($"'{name}' meshed into {built.Length} pieces and they were joined into one. Check it is still watertight.");

                        var combined = new Mesh();
                        foreach (var piece in built) { try { combined.Append(piece); } finally { piece.Dispose(); } }
                        combined.Compact();

                        meshes.Add((name, combined));
                        break;
                    }

                    case Mesh existing:
                        // Already a mesh: use it as it stands. Remeshing someone's imported mesh at their density would change geometry they did
                        // not ask to have changed.
                        warnings.Add($"'{name}' is already a mesh, so the density settings did not apply to it.");
                        meshes.Add((name, existing.DuplicateMesh()));
                        break;

                    case Extrusion extrusion:
                    {
                        var built = Mesh.CreateFromExtrusion(extrusion, meshingParameters);
                        if (built is null || built.Length == 0)
                        {
                            warnings.Add($"'{name}' is an extrusion that produced no mesh.");
                            continue;
                        }

                        var combined = new Mesh();
                        foreach (var piece in built) { try { combined.Append(piece); } finally { piece.Dispose(); } }
                        combined.Compact();
                        meshes.Add((name, combined));
                        break;
                    }

                    case Surface surface:
                    {
                        var built = Mesh.CreateFromSurface(surface, meshingParameters);
                        if (built is null)
                        {
                            warnings.Add($"'{name}' is an open surface that produced no mesh.");
                            continue;
                        }

                        // An open surface can never be watertight, and saying so here is more useful than letting the check discover it.
                        warnings.Add($"'{name}' is an open surface, not a solid, so it cannot be watertight.");
                        meshes.Add((name, built));
                        break;
                    }

                    default:
                        warnings.Add(
                            $"'{name}' is a {rhinoObject.ObjectType} and cannot be meshed. Curves, points and annotations are not printable.");
                        break;
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(new EventId(5110, "MeshBuildFailed"), exception,
                    "Meshing object {ObjectId} failed.", rhinoObject.Id);

                warnings.Add($"'{name}' could not be meshed: {exception.Message}");
            }
        }

        return (meshes, warnings);
    }

    /// <summary>
    /// Meshes every solid in a document, for an export that needs triangles.
    ///
    /// Done by selecting and exporting rather than by replacing the document's geometry, so the source design is untouched.
    /// </summary>
    public (IReadOnlyList<(string Name, Mesh Mesh)> Meshes, IReadOnlyList<string> Warnings) BuildMeshesForDocument(
        RhinoDoc document,
        MeshPreparationSettings settings)
    {
        var objects = document.Objects
            .Where(rhinoObject => rhinoObject.ObjectType is ObjectType.Brep or ObjectType.Extrusion or ObjectType.Mesh or ObjectType.Surface)
            .ToArray();

        return BuildMeshes(document, objects, settings);
    }

    /// <summary>
    /// Validates a set of meshes.
    ///
    /// <para>Every check that runs is named in <see cref="MeshValidationReport.ChecksRun"/>; every check that could have run but did not appears as a
    /// finding. That is what makes the report safe to read as a whole: its silence means nothing, and its <c>SkippedChecks</c> list is the honest
    /// answer.</para>
    /// </summary>
    public MeshValidationReport Validate(IReadOnlyList<(string Name, Mesh Mesh)> meshes)
    {
        if (meshes is null) throw new ArgumentNullException(nameof(meshes));

        var issues = new List<MeshIssue>();
        var checksRun = new HashSet<string>(StringComparer.Ordinal);

        var faceCount = 0;
        var vertexCount = 0;
        var volume = 0d;

        if (meshes.Count == 0)
        {
            // Nothing ran, so nothing is claimed. ChecksRun stays empty and every available check appears in SkippedChecks, which is the only
            // honest thing a report about no meshes can say.
            return new MeshValidationReport(issues: new[]
            {
                new MeshIssue(MeshIssueKind.EmptyMesh, MeshIssueSeverity.Blocking, "(nothing)",
                    "No object in the selection could be meshed, so there is nothing to validate.",
                    "Select a solid body and try again.")
            });
        }

        foreach (var (name, mesh) in meshes)
        {
            if (mesh.Faces.Count == 0)
            {
                issues.Add(new MeshIssue(MeshIssueKind.EmptyMesh, MeshIssueSeverity.Blocking, name, 0,
                    "The mesh has no faces.", "Check the source solid is not empty."));
                continue;
            }

            // Counted only for meshes that actually have faces, so the totals describe geometry rather than the attempt.
            faceCount += mesh.Faces.Count;
            vertexCount += mesh.Vertices.Count;

            // ---- closed
            checksRun.Add("closed");

            if (!mesh.IsClosed)
            {
                issues.Add(new MeshIssue(MeshIssueKind.NakedEdges, MeshIssueSeverity.Blocking, name, 0,
                    "The mesh is not closed, so it has open edges and is not watertight.",
                    "Join the solid in Rhino and remesh. A casting or print needs a sealed body."));
            }

            // ---- naked edges
            // GetNakedEdges() is a purpose-built member. Deriving this from topology would have been guesswork where the SDK already answers.
            checksRun.Add("naked edges");

            try
            {
                var naked = mesh.GetNakedEdges();

                if (naked is { Length: > 0 })
                {
                    issues.Add(new MeshIssue(MeshIssueKind.NakedEdges, MeshIssueSeverity.Blocking, name, naked.Length,
                        $"{naked.Length} open edge(s), which a printer cannot interpret as a solid boundary.",
                        "Close the holes in the source solid. In Rhino, ShowEdges with Naked Edges will locate them."));
                }
            }
            catch (Exception exception)
            {
                issues.Add(new MeshIssue(MeshIssueKind.NotEvaluated, MeshIssueSeverity.NotEvaluated, name, 0,
                    "Naked-edge detection could not run: " + exception.Message));
            }

            // ---- manifold
            checksRun.Add("non-manifold edges");

            try
            {
                if (!mesh.IsManifold())
                {
                    issues.Add(new MeshIssue(MeshIssueKind.NonManifoldEdges, MeshIssueSeverity.Blocking, name, 0,
                        "The mesh is non-manifold: at least one edge is shared by more than two faces.",
                        "A manifold body has exactly two faces per edge. Split or join the offending faces in the source solid."));
                }
            }
            catch (Exception exception)
            {
                issues.Add(new MeshIssue(MeshIssueKind.NotEvaluated, MeshIssueSeverity.NotEvaluated, name, 0,
                    "Manifold detection could not run: " + exception.Message));
            }

            // ---- validity
            checksRun.Add("validity");
            checksRun.Add("degenerate faces");

            try
            {
                if (!mesh.IsValid)
                {
                    issues.Add(new MeshIssue(MeshIssueKind.DegenerateFaces, MeshIssueSeverity.Blocking, name, 0,
                        "Rhino reports the mesh as invalid, which usually means zero-area faces or duplicate vertices.",
                        "Rebuild the mesh from the solid at a slightly different tolerance, or run MeshRepair in Rhino."));
                }
            }
            catch (Exception exception)
            {
                issues.Add(new MeshIssue(MeshIssueKind.NotEvaluated, MeshIssueSeverity.NotEvaluated, name, 0,
                    "Validity could not be checked: " + exception.Message));
            }

            // ---- normals
            checksRun.Add("normals");

            if (mesh.Normals.Count == 0)
            {
                issues.Add(new MeshIssue(MeshIssueKind.InvalidNormals, MeshIssueSeverity.Warning, name, 0,
                    "The mesh carries no vertex normals, so a printer must compute them and may pick a side.",
                    "Recalculate normals in Rhino before export if your printer is sensitive to winding."));
            }

            // ---- volume and orientation
            checksRun.Add("volume");
            checksRun.Add("orientation");

            try
            {
                var meshVolume = mesh.Volume();

                if (mesh.IsClosed && meshVolume < 0d)
                {
                    issues.Add(new MeshIssue(MeshIssueKind.InvertedOrientation, MeshIssueSeverity.Warning, name, 0,
                        $"The mesh is closed but its volume is negative ({meshVolume:0.###} mm³), so its faces are wound inwards.",
                        "Flip the mesh in Rhino. Most printers cope, but some slicers treat the inside as solid and print it hollow."));

                    volume += Math.Abs(meshVolume);
                }
                else
                {
                    volume += meshVolume;
                }
            }
            catch (Exception exception)
            {
                issues.Add(new MeshIssue(MeshIssueKind.NotEvaluated, MeshIssueSeverity.NotEvaluated, name, 0,
                    "Volume could not be measured: " + exception.Message));
            }
        }

        // ---- duplicate bodies
        // Compared by bounding box and face count rather than by identity: two placements of the same ring are usually the *same object*
        // instanced, and an instance is a legitimate way to print two of something, not an error. What is worth flagging is two distinct objects
        // occupying the same space, which is almost always an accidental copy left in the file.
        // The check is recorded as run only after it completes, further down.

        var duplicatePairs = OverlappingPairs(meshes);
        checksRun.Add("duplicate bodies");

        foreach (var pair in duplicatePairs)
        {
            issues.Add(new MeshIssue(MeshIssueKind.DuplicateBodies, MeshIssueSeverity.Warning, pair.A, 0,
                $"'{pair.A}' and '{pair.B}' occupy the same space. If that is not deliberate, delete one before printing.",
                "Check the document for a duplicated body."));
        }

        // ---- self-intersection
        // Not run, and reported rather than omitted. There is no self-intersection member on Mesh in the inspected surface.
        issues.Add(new MeshIssue(MeshIssueKind.NotEvaluated, MeshIssueSeverity.NotEvaluated, "(all objects)", 0,
            "Self-intersection was not tested: no self-intersection check exists in the Rhino surface this build can inspect.",
            "Use Rhino's own MeshIntersect or your slicer's repair step to check for self-intersecting faces."));

        return new MeshValidationReport(checksRun, issues, faceCount, vertexCount, volume, meshes.Count);
    }

    /// <summary>Pairs of distinct objects whose bounding boxes coincide closely enough to suggest a duplicate.</summary>
    private static IReadOnlyList<(string A, string B)> OverlappingPairs(IReadOnlyList<(string Name, Mesh Mesh)> meshes)
    {
        var pairs = new List<(string, string)>();

        for (var i = 0; i < meshes.Count; i++)
        {
            for (var j = i + 1; j < meshes.Count; j++)
            {
                if (meshes[i].Mesh.Faces.Count != meshes[j].Mesh.Faces.Count) continue;

                var first = meshes[i].Mesh.GetBoundingBox(false);
                var second = meshes[j].Mesh.GetBoundingBox(false);

                if (!first.IsValid || !second.IsValid) continue;

                // Within a tenth of a millimetre on every axis and the same face count: the same body twice.
                var tolerance = 0.1d;
                var coincident =
                    Math.Abs(first.Min.X - second.Min.X) < tolerance && Math.Abs(first.Max.X - second.Max.X) < tolerance &&
                    Math.Abs(first.Min.Y - second.Min.Y) < tolerance && Math.Abs(first.Max.Y - second.Max.Y) < tolerance &&
                    Math.Abs(first.Min.Z - second.Min.Z) < tolerance && Math.Abs(first.Max.Z - second.Max.Z) < tolerance;

                if (coincident) pairs.Add((meshes[i].Name, meshes[j].Name));
            }
        }

        return pairs;
    }

    /// <summary>
    /// Translates the domain settings into Rhino's meshing parameters.
    ///
    /// <para>Only the members that were verified are set. A member that looked right but was not read would compile into a call that either does not
    /// exist or silently does nothing, and the second is worse.</para>
    /// </summary>
    private static MeshingParameters ToMeshingParameters(MeshPreparationSettings settings)
    {
        // MeshingParameters.Default returns a fresh instance each call rather than a shared static, so this is a new object and disposing it at the
        // call site is correct rather than a use-after-free of someone else's parameter block. It is still disposed, because the type wraps an
        // unmanaged pointer and not disposing it is the kind of leak that only shows up on the tenth thousand export.
        var parameters = new MeshingParameters
        {
            // Tolerance is the chord height: McNeel's own doc comment defines it as the maximum allowed edge deviation measured between the
            // centre of a mesh edge and the surface. This is the number a casting service quotes.
            Tolerance = settings.ChordHeightMm,

            // RefineAngleInDegrees exists alongside RefineAngleInRadians-equivalent. Using the degrees member avoids a conversion nobody
            // would remember to check.
            RefineAngleInDegrees = settings.AngleToleranceDegrees,

            MaximumEdgeLength = settings.MaximumEdgeLengthMm,
            MinimumEdgeLength = settings.MinimumEdgeLengthMm,
            GridAmplification = settings.GridAmplification,
            ClosedObjectPostProcess = settings.ClosedObjectPostProcess,
            ComputeCurvature = settings.ComputeCurvature
        };

        return parameters;
    }
}
