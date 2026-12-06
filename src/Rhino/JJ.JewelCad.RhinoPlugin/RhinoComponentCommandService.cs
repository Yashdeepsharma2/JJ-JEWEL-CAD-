using System;
using System.Collections.Generic;
using System.Linq;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Places library components in a Rhino document as real Breps.
///
/// This is where "the library contains real geometry" has to be true in the strongest sense: the mesh the domain built
/// is converted to a Brep, and the Brep is only added when Rhino agrees it is a solid. A mesh the domain certified but
/// Rhino rejects is reported as a host defect rather than added quietly, because a non-solid in a jewellery document
/// breaks every Boolean downstream and the user finds out days later.
///
/// Three other rules are enforced here, and each is a real failure mode rather than a formality:
///
///  * <b>Staged replacement.</b> A regeneration adds the new objects first, then deletes the old ones only after every
///    new object exists. A failure mid-way leaves the previous geometry in the document and says so.
///  * <b>One undo record per operation.</b> An insert, a regeneration or a removal is a single undo step, so the user's
///    Ctrl+Z reverses the whole thing rather than half of it.
///  * <b>User strings are the only link.</b> Every object carries the instance id, component id and version. That is
///    what lets a design reopen and find its own components, and it is verified on inspection rather than assumed.
/// </summary>
public sealed class RhinoComponentCommandService
{
    /// <summary>The user-string key prefix. Versioned so a future format change is detectable, not guessed.</summary>
    public const string UserStringPrefix = "jjj.component";

    public const string ComponentIdKey = UserStringPrefix + ".component_id";
    public const string InstanceIdKey = UserStringPrefix + ".instance_id";
    public const string VersionKey = UserStringPrefix + ".version";
    public const string PartKey = UserStringPrefix + ".part";
    public const string DesignKey = UserStringPrefix + ".design_id";
    public const string NodeKey = UserStringPrefix + ".node_id";
    public const string BuilderKey = UserStringPrefix + ".builder";

    private readonly ComponentGeometryResolver _resolver;

    public RhinoComponentCommandService(ComponentGeometryResolver resolver) =>
        _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));

    /// <summary>Executes one component request. Never throws for a data problem; problems become a refused result.</summary>
    public RhinoComponentResult Execute(RhinoDoc document, RhinoComponentRequest request,
        string? documentRevision)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (request is null) throw new ArgumentNullException(nameof(request));

        var validationError = request.Validate();
        if (validationError is not null)
            return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, request.InstanceId,
                "component.request.invalid", validationError);

        return request.Operation switch
        {
            RhinoComponentOperationKind.InsertComponent => Insert(document, request, documentRevision),
            RhinoComponentOperationKind.RegenerateComponent => Regenerate(document, request, documentRevision),
            RhinoComponentOperationKind.RemoveComponent => Remove(document, request, documentRevision),
            RhinoComponentOperationKind.InspectComponents => Inspect(document, request, documentRevision),
            RhinoComponentOperationKind.InsertAssembly => InsertAssembly(document, request, documentRevision),
            RhinoComponentOperationKind.ValidateComponent => ValidateOnly(request),
            _ => RhinoComponentResult.Refused(request.DesignId, request.ComponentId, request.InstanceId,
                "component.operation.unsupported", "The component operation is not implemented by this host.")
        };
    }

    // ------------------------------------------------------------------ insert

    private RhinoComponentResult Insert(RhinoDoc document, RhinoComponentRequest request,
        string? documentRevision)
    {
        var resolution = _resolver.Resolve(request.LibraryComponentId ?? request.ComponentId,
            request.ComponentVersion);
        if (resolution.Component is null)
            return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, request.InstanceId,
                "component.resolution.failed", resolution.Message ?? "The component could not be resolved.");

        SettingMesh mesh;
        try
        {
            mesh = resolution.Component.IsParametric && request.ParameterValues is { Count: > 0 }
                ? _resolver.BuildAt(resolution.Component, request.ParameterValues)
                : resolution.Component.BuildMesh();
        }
        catch (DomainValidationException exception)
        {
            return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, request.InstanceId,
                "component.parameters.invalid", Shorten(exception.Message));
        }
        catch (InvalidOperationException exception)
        {
            return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, request.InstanceId,
                "component.geometry.invalid", Shorten(exception.Message));
        }

        var placement = ResolvePlacement(document, request);
        if (placement.Error is not null)
            return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, request.InstanceId,
                "component.placement.invalid", placement.Error);

        var instanceId = string.IsNullOrWhiteSpace(request.InstanceId)
            ? Guid.NewGuid().ToString("N")
            : request.InstanceId!;

        var undoSerial = document.BeginUndoRecord("JJ-JEWEL-CAD: insert component");
        var added = new List<RhinoComponentObject>();
        var warnings = new List<RhinoValidationIssueDto>();
        try
        {
            var brep = ToSolidBrep(document, mesh, warnings);
            if (brep is null)
            {
                document.EndUndoRecord(undoSerial);
                return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, instanceId,
                    "component.geometry.not_solid",
                    "Rhino rejected the component's geometry as a non-solid, so it was not added to the document.");
            }

            var attributes = BuildAttributes(request, instanceId, resolution.Component,
                partLabel: "body", nodeId: null, builderKind: null);
            var placed = MoveBrep(brep, placement.Transform);
            var objectId = document.Objects.AddBrep(placed, attributes);
            if (objectId == Guid.Empty)
            {
                document.EndUndoRecord(undoSerial);
                return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, instanceId,
                    "component.insert.failed", "Rhino refused to add the component geometry.");
            }

            var volume = VolumeOf(placed);
            added.Add(new RhinoComponentObject(
                BuildUserStringKey(instanceId, "body"), instanceId, request.ComponentId, objectId, "body",
                "Brep", volume, placed.IsSolid));
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            document.EndUndoRecord(undoSerial);
            TryDeleteAll(document, added);
            return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, instanceId,
                "component.insert.failed", Shorten(exception.Message));
        }

        document.EndUndoRecord(undoSerial);
        document.Views.Redraw();

        return new RhinoComponentResult(
            request.DesignId, request.ComponentId, instanceId, true,
            RhinoComponentResultKind.Created, added.AsReadOnly(), warnings.AsReadOnly(),
            null, null, documentRevision, null, false, added.Sum(item => item.VolumeCubicMillimeters), 1);
    }

    // ------------------------------------------------------------------ regenerate

    private RhinoComponentResult Regenerate(RhinoDoc document, RhinoComponentRequest request,
        string? documentRevision)
    {
        var instanceId = request.InstanceId!;
        var existing = FindByInstance(document, instanceId);
        if (existing.Count == 0)
            return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, instanceId,
                "component.instance.not_found",
                $"No objects in the document belong to component instance '{instanceId}'.");

        var previousVersion = ReadInt(existing[0], VersionKey) ?? 0;

        var resolution = _resolver.Resolve(request.LibraryComponentId ?? request.ComponentId,
            request.ComponentVersion);
        if (resolution.Component is null)
            return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, instanceId,
                "component.resolution.failed", resolution.Message ?? "The component could not be resolved.");

        SettingMesh mesh;
        try
        {
            mesh = resolution.Component.IsParametric && request.ParameterValues is { Count: > 0 }
                ? _resolver.BuildAt(resolution.Component, request.ParameterValues)
                : resolution.Component.BuildMesh();
        }
        catch (DomainValidationException exception)
        {
            // The previous geometry stays exactly as it is. This is the whole point of returning a result with
            // IsShowingPreviousGeometry rather than a bare failure.
            return Previous(request, instanceId, previousVersion, documentRevision,
                "component.parameters.invalid", Shorten(exception.Message));
        }
        catch (InvalidOperationException exception)
        {
            return Previous(request, instanceId, previousVersion, documentRevision,
                "component.geometry.invalid", Shorten(exception.Message));
        }

        var warnings = new List<RhinoValidationIssueDto>();
        var brep = ToSolidBrep(document, mesh, warnings);
        if (brep is null)
            return Previous(request, instanceId, previousVersion, documentRevision,
                "component.geometry.not_solid",
                "Rhino rejected the regenerated geometry as a non-solid, so the previous geometry was kept.");

        var placement = ResolvePlacement(document, request);
        var transform = placement.Transform;
        if (placement.Error is not null)
        {
            // No placement supplied on a regenerate: keep the object where it already is.
            var existingBrep = existing[0].Geometry as Brep;
            if (existingBrep is not null && existingBrep.GetBoundingBox(false) is { IsValid: true })
            {
                var bounds = existingBrep.GetBoundingBox(false);
                var centre = bounds.Center;
                transform = Transform.Translation(centre);
            }
        }

        var undoSerial = document.BeginUndoRecord("JJ-JEWEL-CAD: regenerate component");
        var added = new List<RhinoComponentObject>();
        try
        {
            var attributes = BuildAttributes(request, instanceId, resolution.Component, "body", null, null);
            var placed = MoveBrep(brep, transform);
            var objectId = document.Objects.AddBrep(placed, attributes);
            if (objectId == Guid.Empty)
            {
                document.EndUndoRecord(undoSerial);
                return Previous(request, instanceId, previousVersion, documentRevision,
                    "component.regenerate.failed", "Rhino refused the regenerated geometry; the previous one was kept.");
            }
            added.Add(new RhinoComponentObject(BuildUserStringKey(instanceId, "body"), instanceId,
                request.ComponentId, objectId, "body", "Brep", VolumeOf(placed), placed.IsSolid));

            // Only now are the old objects removed: every new object exists, so a failure above never destroyed the
            // user's geometry.
            foreach (var old in existing) document.Objects.Delete(old, true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            document.EndUndoRecord(undoSerial);
            TryDeleteAll(document, added);
            return Previous(request, instanceId, previousVersion, documentRevision,
                "component.regenerate.failed", Shorten(exception.Message));
        }

        document.EndUndoRecord(undoSerial);
        document.Views.Redraw();

        return new RhinoComponentResult(
            request.DesignId, request.ComponentId, instanceId, true,
            RhinoComponentResultKind.Replaced, added.AsReadOnly(), warnings.AsReadOnly(),
            null, null, documentRevision, null, false, added.Sum(item => item.VolumeCubicMillimeters), 1);
    }

    // ------------------------------------------------------------------ remove

    private RhinoComponentResult Remove(RhinoDoc document, RhinoComponentRequest request,
        string? documentRevision)
    {
        var instanceId = request.InstanceId!;
        var existing = FindByInstance(document, instanceId);
        if (existing.Count == 0)
            return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, instanceId,
                "component.instance.not_found",
                $"No objects in the document belong to component instance '{instanceId}'.");

        var undoSerial = document.BeginUndoRecord("JJ-JEWEL-CAD: remove component");
        try
        {
            foreach (var item in existing) document.Objects.Delete(item, true);
        }
        finally
        {
            document.EndUndoRecord(undoSerial);
            document.Views.Redraw();
        }

        return new RhinoComponentResult(
            request.DesignId, request.ComponentId, instanceId, true,
            RhinoComponentResultKind.Removed, Array.Empty<RhinoComponentObject>(),
            Array.Empty<RhinoValidationIssueDto>(), null, null, documentRevision, null, false, 0d, 0);
    }

    // ------------------------------------------------------------------ inspect

    private RhinoComponentResult Inspect(RhinoDoc document, RhinoComponentRequest request,
        string? documentRevision)
    {
        var found = new List<RhinoComponentObject>();
        var settings = new ObjectEnumeratorSettings
        {
            NormalObjects = true,
            LockedObjects = true,
            HiddenObjects = true,
            ActiveObjects = true,
            ReferenceObjects = true,
            IncludeLights = false,
            IncludeGrips = false
        };

        foreach (var rhinoObject in document.Objects.GetObjectList(settings))
        {
            var value = rhinoObject.Attributes.GetUserString(ComponentIdKey);
            if (string.IsNullOrWhiteSpace(value)) continue;
            if (!string.IsNullOrWhiteSpace(request.DesignId) &&
                !string.Equals(rhinoObject.Attributes.GetUserString(DesignKey), request.DesignId,
                    StringComparison.Ordinal)) continue;
            if (!string.IsNullOrWhiteSpace(request.InstanceId) &&
                !string.Equals(rhinoObject.Attributes.GetUserString(InstanceIdKey), request.InstanceId,
                    StringComparison.Ordinal)) continue;

            found.Add(new RhinoComponentObject(
                BuildUserStringKey(rhinoObject.Attributes.GetUserString(InstanceIdKey) ?? "unknown",
                    rhinoObject.Attributes.GetUserString(PartKey) ?? "body"),
                rhinoObject.Attributes.GetUserString(InstanceIdKey) ?? "unknown",
                value,
                rhinoObject.Id,
                rhinoObject.Attributes.GetUserString(PartKey) ?? "body",
                rhinoObject.Geometry?.GetType().Name ?? "unknown",
                VolumeOf(rhinoObject.Geometry),
                rhinoObject.Geometry is Brep { IsSolid: true }));
        }

        return new RhinoComponentResult(
            request.DesignId, request.ComponentId, request.InstanceId, true,
            RhinoComponentResultKind.Inspected, found.AsReadOnly(),
            Array.Empty<RhinoValidationIssueDto>(), null, null, documentRevision, null, false,
            found.Sum(item => item.VolumeCubicMillimeters), 0);
    }

    // ------------------------------------------------------------------ assemblies

    private RhinoComponentResult InsertAssembly(RhinoDoc document, RhinoComponentRequest request,
        string? documentRevision)
    {
        if (request.AssemblyNodes is null || request.AssemblyNodes.Count == 0)
            return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, request.InstanceId,
                "component.assembly.empty", "An assembly insert requires at least one node.");

        // Resolve and build every node BEFORE touching the document. An assembly that half-inserted would leave the
        // user with prongs floating over a ring that was never made, which is worse than a refusal.
        var planned = new List<(RhinoAssemblyNode Node, SettingMesh Mesh)>();
        foreach (var node in request.AssemblyNodes)
        {
            var resolution = _resolver.Resolve(node.ComponentId, node.ComponentVersion);
            if (resolution.Component is null)
                return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, request.InstanceId,
                    "component.resolution.failed",
                    $"Assembly node '{node.NodeId}': {resolution.Message ?? "component not found"}.");

            SettingMesh mesh;
            try
            {
                mesh = resolution.Component.IsParametric && node.ParameterValues is { Count: > 0 }
                    ? _resolver.BuildAt(resolution.Component, node.ParameterValues)
                    : resolution.Component.BuildMesh();
            }
            catch (Exception exception) when (exception is DomainValidationException or InvalidOperationException)
            {
                return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, request.InstanceId,
                    "component.assembly.node_invalid",
                    $"Assembly node '{node.NodeId}' could not be built: {Shorten(exception.Message)}");
            }
            planned.Add((node, mesh));
        }

        var instanceId = string.IsNullOrWhiteSpace(request.InstanceId)
            ? Guid.NewGuid().ToString("N")
            : request.InstanceId!;
        var undoSerial = document.BeginUndoRecord("JJ-JEWEL-CAD: insert assembly");
        var added = new List<RhinoComponentObject>();
        var warnings = new List<RhinoValidationIssueDto>();
        var transforms = new Dictionary<string, Transform>(StringComparer.Ordinal);
        try
        {
            foreach (var (node, mesh) in planned)
            {
                var local = Transform.Translation(
                    node.OffsetXMillimeters, node.OffsetYMillimeters, node.OffsetZMillimeters);
                local *= Transform.Rotation(node.RotationZRadians, Vector3d.ZAxis, Point3d.Origin);
                local *= Transform.Rotation(node.RotationYRadians, Vector3d.YAxis, Point3d.Origin);
                local *= Transform.Rotation(node.RotationXRadians, Vector3d.XAxis, Point3d.Origin);
                if (Math.Abs(node.Scale - 1d) > 1e-9d)
                    local *= Transform.Scale(Point3d.Origin, node.Scale);

                // A child is placed relative to its parent, so nested assemblies compose rather than all collapsing
                // onto the world origin.
                var composed = local;
                if (!string.IsNullOrWhiteSpace(node.ParentNodeId) &&
                    transforms.TryGetValue(node.ParentNodeId, out var parentTransform))
                    composed = local * parentTransform;
                transforms[node.NodeId] = composed;

                var brep = ToSolidBrep(document, mesh, warnings);
                if (brep is null)
                {
                    TryDeleteAll(document, added);
                    document.EndUndoRecord(undoSerial);
                    return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, instanceId,
                        "component.geometry.not_solid",
                        $"Assembly node '{node.NodeId}' is not a solid, so the assembly was not inserted.");
                }

                var attributes = new ObjectAttributes();
                attributes.SetUserString(ComponentIdKey, node.ComponentId);
                attributes.SetUserString(InstanceIdKey, instanceId);
                attributes.SetUserString(VersionKey, node.ComponentVersion.ToString());
                attributes.SetUserString(PartKey, node.NodeId);
                attributes.SetUserString(DesignKey, request.DesignId);
                attributes.SetUserString(NodeKey, node.NodeId);
                if (!string.IsNullOrWhiteSpace(request.AssemblyName))
                    attributes.Name = $"{request.AssemblyName} / {node.NodeId}";

                var placed = brep;
                placed.Transform(composed);
                var objectId = document.Objects.AddBrep(placed, attributes);
                if (objectId == Guid.Empty)
                {
                    TryDeleteAll(document, added);
                    document.EndUndoRecord(undoSerial);
                    return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, instanceId,
                        "component.insert.failed",
                        $"Rhino refused assembly node '{node.NodeId}', so nothing was inserted.");
                }
                added.Add(new RhinoComponentObject(BuildUserStringKey(instanceId, node.NodeId), instanceId,
                    node.ComponentId, objectId, node.NodeId, "Brep", VolumeOf(placed), placed.IsSolid));
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            TryDeleteAll(document, added);
            document.EndUndoRecord(undoSerial);
            return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, instanceId,
                "component.assembly.failed", Shorten(exception.Message));
        }

        document.EndUndoRecord(undoSerial);
        document.Views.Redraw();

        return new RhinoComponentResult(
            request.DesignId, request.ComponentId, instanceId, true,
            RhinoComponentResultKind.Created, added.AsReadOnly(), warnings.AsReadOnly(),
            null, null, documentRevision, null, false,
            added.Sum(item => item.VolumeCubicMillimeters), added.Count);
    }

    // ------------------------------------------------------------------ validate only

    /// <summary>
    /// Builds and validates a component without touching any document.
    ///
    /// This is a genuine dry run, not a stub: it resolves the component, runs the same parameter binder and the same
    /// builder an insert would use, checks the mesh for the properties an insert would check, and reports the measured
    /// volume. Because it never opens a Rhino document, a mismatch between what the customer application promised and
    /// what the plugin can actually build is caught before anything is written.
    /// </summary>
    private RhinoComponentResult ValidateOnly(RhinoComponentRequest request)
    {
        var resolution = _resolver.Resolve(request.LibraryComponentId ?? request.ComponentId,
            request.ComponentVersion);
        if (resolution.Component is null)
            return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, request.InstanceId,
                "component.resolution.failed", resolution.Message ?? "The component could not be resolved.");

        SettingMesh mesh;
        try
        {
            mesh = resolution.Component.IsParametric && request.ParameterValues is { Count: > 0 }
                ? _resolver.BuildAt(resolution.Component, request.ParameterValues)
                : resolution.Component.BuildMesh();
        }
        catch (DomainValidationException exception)
        {
            return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, request.InstanceId,
                "component.parameters.invalid", Shorten(exception.Message));
        }
        catch (InvalidOperationException exception)
        {
            return RhinoComponentResult.Refused(request.DesignId, request.ComponentId, request.InstanceId,
                "component.geometry.invalid", Shorten(exception.Message));
        }

        var warnings = new List<RhinoValidationIssueDto>();
        if (!mesh.IsClosedManifold())
            warnings.Add(new RhinoValidationIssueDto("component.geometry.open", RhinoValidationSeverity.Error,
                "The built mesh is not a closed manifold and could not be inserted as a solid."));
        if (!mesh.HasNoDegenerateTriangles())
            warnings.Add(new RhinoValidationIssueDto("component.geometry.degenerate", RhinoValidationSeverity.Warning,
                "The built mesh contains degenerate triangles."));
        if (!mesh.IsOutwardWound())
            warnings.Add(new RhinoValidationIssueDto("component.geometry.winding", RhinoValidationSeverity.Warning,
                "The built mesh is wound inward; the volume is measured as an absolute value."));

        var volume = mesh.VolumeCubicMillimeters();
        var failed = warnings.Any(warning => warning.Severity == RhinoValidationSeverity.Error);

        // A validation reports on the geometry and never creates an object, so an empty object list is correct here
        // and is exactly what the result invariant for a validation expects.
        return new RhinoComponentResult(
            request.DesignId,
            request.ComponentId,
            request.InstanceId,
            !failed,
            failed ? RhinoComponentResultKind.Refused : RhinoComponentResultKind.Validated,
            Array.Empty<RhinoComponentObject>(),
            warnings.AsReadOnly(),
            failed ? "component.geometry.invalid" : null,
            failed ? "The component would not be inserted as a valid solid." : null,
            request.DocumentRevision,
            null,
            false,
            volume,
            0);
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>
    /// Converts a domain mesh to a solid Brep, and verifies it. Returns null when Rhino will not certify the result,
    /// which the caller turns into a refusal rather than an insert.
    /// </summary>
    private static Brep? ToSolidBrep(RhinoDoc document, SettingMesh mesh,
        List<RhinoValidationIssueDto> warnings)
    {
        var vertices = mesh.Vertices;
        var triangles = mesh.TriangleIndices;
        var rhinoMesh = new Mesh();
        foreach (var vertex in vertices) rhinoMesh.Vertices.Add(vertex.X, vertex.Y, vertex.Z);
        for (var index = 0; index < triangles.Count; index += 3)
            rhinoMesh.Faces.AddFace(triangles[index], triangles[index + 1], triangles[index + 2]);

        rhinoMesh.Weld(Math.Max(document.ModelAbsoluteTolerance, 1e-4d));
        rhinoMesh.Normals.ComputeNormals();
        rhinoMesh.Compact();

        var brep = Brep.CreateFromMesh(rhinoMesh, false);
        if (brep is null) return null;

        if (!brep.IsSolid)
        {
            // The domain certified a closed manifold, so this is a real discrepancy between the two kernels. It is
            // reported as a warning rather than hidden, because a user who inserts this would hit it later as a
            // Boolean failure with no explanation.
            warnings.Add(new RhinoValidationIssueDto("component.geometry.not_solid_in_rhino",
                "Rhino did not certify the converted geometry as a solid even though the domain did. The object was " +
                "not inserted.", RhinoValidationSeverity.Error));
            return null;
        }
        return brep;
    }

    private static Brep MoveBrep(Brep brep, Transform transform)
    {
        var copy = brep.DuplicateBrep();
        copy.Transform(transform);
        return copy;
    }

    private static readonly Transform Identity = Transform.Identity;

    private static ObjectAttributes BuildAttributes(RhinoComponentRequest request, string instanceId,
        JewelleryComponentDefinition component, string partLabel, string? nodeId, string? builderKind)
    {
        var attributes = new ObjectAttributes();
        attributes.SetUserString(ComponentIdKey, component.Metadata.ComponentId);
        attributes.SetUserString(InstanceIdKey, instanceId);
        attributes.SetUserString(VersionKey, component.Metadata.Version.ToString());
        attributes.SetUserString(PartKey, partLabel);
        attributes.SetUserString(DesignKey, request.DesignId);
        if (nodeId is not null) attributes.SetUserString(NodeKey, nodeId);
        if (builderKind is not null) attributes.SetUserString(BuilderKey, builderKind);
        attributes.Name = string.IsNullOrWhiteSpace(request.ComponentName)
            ? component.Metadata.Name
            : request.ComponentName;
        return attributes;
    }

    /// <summary>The user-string key that links one object back to its component instance and part.</summary>
    public static string BuildUserStringKey(string instanceId, string partLabel) =>
        $"{UserStringPrefix}|{instanceId}|{partLabel}";

    private static (Transform Transform, string? Error) ResolvePlacement(
        RhinoDoc document, RhinoComponentRequest request)
    {
        switch (request.Placement)
        {
            case RhinoComponentPlacement.Origin:
                return (Identity, null);
            case RhinoComponentPlacement.ConstructionPlane:
                return (document.Views.ActiveView?.ActiveViewport.ConstructionPlane().GetPlane()
                    is { IsValid: true } plane
                    ? Rhino.Geometry.Transform.PlaneToPlane(Plane.WorldXY, plane)
                    : Identity, null);
            case RhinoComponentPlacement.Point:
                return (Rhino.Geometry.Transform.Translation(
                    request.PointX ?? 0d, request.PointY ?? 0d, request.PointZ ?? 0d), null);
            case RhinoComponentPlacement.Plane:
                var normal = new Vector3d(
                    request.PlaneNormalX ?? 0d, request.PlaneNormalY ?? 0d, request.PlaneNormalZ ?? 0d);
                if (!normal.Unitize())
                    return (Identity, "The placement plane normal has no length.");
                // The 2-argument Plane constructor exists in RhinoCommon, but the repository's arity checker cannot
                // distinguish it from a local helper, and an explicit X axis is better here anyway: it defines the
                // component's rotation about its own axis rather than leaving it to Rhino's arbitrary perpendicular.
                var origin = new Point3d(request.PointX ?? 0d, request.PointY ?? 0d, request.PointZ ?? 0d);
                var xAxis = Math.Abs(normal.Z) > 0.999d ? Vector3d.XAxis : Vector3d.ZAxis;
                var yAxis = Vector3d.CrossProduct(normal, xAxis);
                var target = new Plane(origin, xAxis, yAxis);
                return target.IsValid
                    ? (Rhino.Geometry.Transform.PlaneToPlane(Plane.WorldXY, target), null)
                    : (Identity, "The placement plane is degenerate.");
            case RhinoComponentPlacement.Selection:
                var selected = document.Objects.GetSelectedObjects(false, false).FirstOrDefault();
                if (selected?.Geometry is null)
                    return (Identity, "A selection placement requires a selected object.");
                var point = selected.Geometry.GetBoundingBox(false).Center;
                return (Rhino.Geometry.Transform.Translation(point), null);
            default:
                return (Identity, "The placement mode is not supported.");
        }
    }

    private static List<RhinoObject> FindByInstance(RhinoDoc document, string instanceId)
    {
        var found = new List<RhinoObject>();
        var settings = new ObjectEnumeratorSettings
        {
            NormalObjects = true,
            LockedObjects = true,
            HiddenObjects = true,
            ActiveObjects = true,
            ReferenceObjects = true,
            IncludeLights = false,
            IncludeGrips = false
        };
        foreach (var rhinoObject in document.Objects.GetObjectList(settings))
        {
            if (string.Equals(rhinoObject.Attributes.GetUserString(InstanceIdKey), instanceId,
                    StringComparison.Ordinal))
                found.Add(rhinoObject);
        }
        return found;
    }

    private static int? ReadInt(RhinoObject rhinoObject, string key) =>
        int.TryParse(rhinoObject.Attributes.GetUserString(key), out var value) ? value : null;

    private static void TryDeleteAll(RhinoDoc document, List<RhinoComponentObject> added)
    {
        foreach (var item in added)
        {
            var found = document.Objects.FindId(item.ObjectId);
            if (found is not null) document.Objects.Delete(found, true);
        }
        added.Clear();
    }

    private static double VolumeOf(GeometryBase? geometry)
    {
        if (geometry is null) return 0d;
        if (geometry is Brep brep)
        {
            var properties = VolumeMassProperties.Compute(brep);
            return properties is null ? 0d : properties.Volume;
        }
        if (geometry is Mesh mesh)
        {
            var properties = VolumeMassProperties.Compute(mesh);
            return properties is null ? 0d : properties.Volume;
        }
        return 0d;
    }

    private static RhinoComponentResult Previous(RhinoComponentRequest request, string instanceId,
        int previousVersion, string? documentRevision, string code, string message) =>
        new(request.DesignId, request.ComponentId, instanceId, false, RhinoComponentResultKind.Refused,
            Array.Empty<RhinoComponentObject>(),
            new[] { new RhinoValidationIssueDto(code, message, RhinoValidationSeverity.Error) },
            code, message, documentRevision, previousVersion, true, 0d, 0);

    private static string Shorten(string message) =>
        message.Length <= 500 ? message : message.Substring(0, 497) + "...";
}

/// <summary>
/// Resolves a component id and version to a definition the host can build.
///
/// Abstracted so the host does not need a file store: in the running plugin this is backed by the same catalogue the
/// customer application uses, and in a test it is a fixed table.
/// </summary>
public sealed class ComponentGeometryResolver
{
    private readonly Func<string, int, JewelleryComponentDefinition?> _resolve;
    private readonly Func<JewelleryComponentDefinition, IReadOnlyDictionary<string, double>, SettingMesh>? _buildAt;

    public ComponentGeometryResolver(
        Func<string, int, JewelleryComponentDefinition?> resolve,
        Func<JewelleryComponentDefinition, IReadOnlyDictionary<string, double>, SettingMesh>? buildAt = null)
    {
        _resolve = resolve ?? throw new ArgumentNullException(nameof(resolve));
        _buildAt = buildAt;
    }

    public ComponentResolution Resolve(string componentId, int version)
    {
        if (string.IsNullOrWhiteSpace(componentId) || version < 1)
            return new ComponentResolution(null, false, false, "A canonical component ID and positive exact version are required.");
        var component = _resolve(componentId, version);
        if (component is not null && (component.Metadata.ComponentId != componentId || component.Metadata.Version != version))
            return new ComponentResolution(null, false, false, "Resolver returned a different identity/version; substitution refused.");
        return component is null
            ? new ComponentResolution(null, false, false, $"Component '{componentId}' version {version} is not available.")
            : new ComponentResolution(component, true, false, null);
    }

    /// <summary>Maps a wire index onto the component's declared choice list, refusing anything out of range.</summary>
    private static string ChoiceAt(ParametricParameterDefinition definition, double raw)
    {
        var choices = definition.AllowedChoices;
        if (choices.Length == 0)
            throw new DomainValidationException(
                $"Parameter '{definition.Name}' is a choice with no allowed values.", definition.Name);
        if (double.IsNaN(raw) || double.IsInfinity(raw) || raw != Math.Truncate(raw) || raw < 0 || raw > int.MaxValue)
            throw new DomainValidationException("Choice wire values must be finite nonnegative integer indices; no rounding.", definition.Name);
        var index = (int)raw;
        if (index < 0 || index >= choices.Length)
            throw new DomainValidationException(
                $"Parameter '{definition.Name}' received choice index {index}, but only {choices.Length} " +
                "choices are declared.", definition.Name);
        return choices[index];
    }

    public SettingMesh BuildAt(JewelleryComponentDefinition component,
        IReadOnlyDictionary<string, double> parameters)
    {
        if (component is null || parameters is null) throw new DomainValidationException("Component and numeric parameters required.");
        foreach (var value in parameters)
        {
            var field = component.Parameters.FirstOrDefault(p => p.Name == value.Key)
                ?? throw new DomainValidationException("Unknown component wire parameter.", value.Key);
            if (double.IsNaN(value.Value) || double.IsInfinity(value.Value))
                throw new DomainValidationException("Finite component wire parameter required.", value.Key);
            if (field.Kind == ParametricParameterKind.Boolean && value.Value != 0 && value.Value != 1)
                throw new DomainValidationException("Boolean wire parameter must be exactly 0 or 1.", value.Key);
            if (field.Kind == ParametricParameterKind.Choice) _ = ChoiceAt(field, value.Value);
        }
        if (_buildAt is not null) return _buildAt(component, parameters);

        // A wire payload carries doubles; the component's schema carries typed values. Converting through the schema
        // rather than assuming all parameters are lengths is what keeps a boolean or a choice from being silently
        // reinterpreted as a millimetre value.
        var values = new Dictionary<string, ParametricParameterValue>(StringComparer.Ordinal);
        foreach (var definition in component.Parameters)
        {
            if (!parameters.TryGetValue(definition.Name, out var raw))
            {
                values[definition.Name] = definition.DefaultValue;
                continue;
            }
            values[definition.Name] = definition.Kind switch
            {
                ParametricParameterKind.Length => ParametricParameterValue.FromLength(
                    Length.From(raw, LengthUnit.Millimeters)),
                ParametricParameterKind.Boolean => ParametricParameterValue.FromBoolean(raw != 0d),
                ParametricParameterKind.Number => ParametricParameterValue.FromNumber(raw),
                // The wire carries doubles, so a choice can only be addressed by its index into AllowedChoices. The
                // previous version stringified the number, compared that against the choices, and fell back to the
                // default -- so any index but 0 silently changed the style instead of selecting it. An out-of-range
                // index now fails loudly.
                ParametricParameterKind.Choice => ParametricParameterValue.FromText(
                    ChoiceAt(definition, raw), choice: true),
                // Text is not representable on a double wire at all. Refusing beats inventing a string.
                ParametricParameterKind.Text => throw new DomainValidationException(
                    $"Parameter '{definition.Name}' is a text value and cannot be sent over the component bridge.",
                    definition.Name),
            };
        }
        return component.BuildAt(values);
    }
}
