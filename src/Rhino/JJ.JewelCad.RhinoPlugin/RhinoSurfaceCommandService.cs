using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Creates, inspects, regenerates, removes, Booleans and analyses advanced NURBS, SubD and decorated geometry in a
/// live Rhino document.
///
/// The guarantees are the ones the ring, gemstone, setting, ornament and wristwear services make, because a user
/// cannot tell which phase a broken contract came from: document and revision binding, one-time approval replay
/// protection, managed-object identity checks, staged add-then-replace with rollback, an undo record, a
/// post-condition check, and user-string persistence so a design survives a Rhino restart.
///
/// Three guarantees are specific to this family.
///
/// A <b>Boolean</b> is planned before anything is touched. Both operands are inspected as real Breps; if either is
/// not a closed solid the operation is refused and the document keeps both originals. Rhino's Booleans are
/// destructive, so the operator is only replaced after a successful result, and the originals are removed under the
/// same undo record.
///
/// A <b>continuity claim</b> is measured, never inferred. The service samples the two components' real edges and
/// reports the level the numbers support. A requested G2 that measures as G1 is reported as G1 with the measured
/// curvature difference, and the result says the request was not met.
///
/// A <b>failed regeneration leaves the previous geometry</b> and says which state the document is in, rather than
/// implying the model changed.
/// </summary>
internal sealed class RhinoSurfaceCommandService
{
    private const int MaximumRememberedApprovals = 1024;
    private const string ManagedKey = "JJ.JewelCad.Managed";
    private const string DesignIdKey = "JJ.JewelCad.DesignId";
    private const string ComponentIdKey = "JJ.JewelCad.ComponentId";
    private const string CategoryKey = "JJ.JewelCad.SurfaceCategory";
    private const string SchemaVersionKey = "JJ.JewelCad.SchemaVersion";
    private const string ParameterJsonKey = "JJ.JewelCad.SurfaceParameters";
    private const string ParameterFingerprintKey = "JJ.JewelCad.SurfaceParameterFingerprint";
    private const string VolumeKey = "JJ.JewelCad.VolumeCubicMillimeters";
    private const string PartLabelKey = "JJ.JewelCad.PartLabel";
    private const string PartKindKey = "JJ.JewelCad.PartKind";
    private const string IsSolidKey = "JJ.JewelCad.IsClosedSolid";
    private const string EngineVersionKey = "JJ.JewelCad.SurfaceEngineVersion";
    private const int ComponentSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 32,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false
    };

    private readonly DocumentRevisionTracker _revisions;
    private readonly AdvancedGeometryEngine _engine;
    private readonly LinkedList<string> _approvalOrder = new();
    private readonly Dictionary<string, string> _approvalFingerprints = new(StringComparer.Ordinal);

    public RhinoSurfaceCommandService(DocumentRevisionTracker revisions, AdvancedGeometryEngine? engine = null)
    {
        _revisions = revisions ?? throw new ArgumentNullException(nameof(revisions));
        _engine = engine ?? new AdvancedGeometryEngine();
    }

    public RhinoSurfaceResult Execute(IpcEnvelope<RhinoToolRequest> envelope, RhinoDoc document,
        CancellationToken cancellationToken)
    {
        if (envelope is null) throw new ArgumentNullException(nameof(envelope));
        if (document is null) throw new ArgumentNullException(nameof(document));
        var request = envelope.Payload.Surface;
        if (request is null)
            return Failure(string.Empty, string.Empty, "ipc.payload.shape",
                "No advanced-surface payload was supplied.");

        var validation = request.Validate();
        if (validation is not null)
            return Failure(request.DesignId, request.ComponentId, "surface.request.invalid", validation);

        if (!RhinoSurfaceParameters.IsConsistent(request.Category, request.Parameters?.GeometryKind ??
                RhinoSurfaceGeometryKind.Solid) &&
            request.Operation is RhinoSurfaceOperationKind.CreateSurface
                or RhinoSurfaceOperationKind.RegenerateComponent)
            return Failure(request.DesignId, request.ComponentId, "surface.request.inconsistent",
                "The requested category and geometry kind describe different objects.");

        var currentRevision = _revisions.GetRevision(document);
        if (!string.Equals(envelope.DocumentRevision, currentRevision, StringComparison.Ordinal))
            return Failure(request.DesignId, request.ComponentId, "document.revision.stale",
                "The request was built against a different document revision; refresh the design and retry.",
                ReadDocumentRevision(currentRevision));

        var existing = FindSurfaceObjects(document, request.DesignId, request.ComponentId);
        if (request.Operation == RhinoSurfaceOperationKind.InspectSurface)
            return Inspect(request, currentRevision, existing);

        cancellationToken.ThrowIfCancellationRequested();

        return request.Operation switch
        {
            RhinoSurfaceOperationKind.RemoveSurface =>
                Remove(request, document, currentRevision, existing),
            RhinoSurfaceOperationKind.BooleanCombine =>
                Combine(request, document, currentRevision, cancellationToken),
            RhinoSurfaceOperationKind.AnalyseContinuity =>
                AnalyseContinuity(request, document, currentRevision, cancellationToken),
            _ => Build(request, document, currentRevision, existing, cancellationToken)
        };
    }

    // ------------------------------------------------------------------ build

    private RhinoSurfaceResult Build(RhinoSurfaceRequest request, RhinoDoc document, string currentRevision,
        RhinoObject[] existing, CancellationToken cancellationToken)
    {
        var parameters = request.Parameters!;
        var isRegeneration = request.Operation == RhinoSurfaceOperationKind.RegenerateComponent;

        try
        {
            RhinoAdvancedGeometryEngine.ValidateDefinition(parameters, request.Category);
        }
        catch (DomainValidationException exception)
        {
            return Failure(request.DesignId, request.ComponentId, "surface.parameters.invalid",
                exception.Message, ReadDocumentRevision(currentRevision));
        }

        // Reuse the persisted component id when regenerating, so a design's ids stay stable across sessions.
        if (isRegeneration && existing.Length > 0)
        {
            var storedId = existing[0].Attributes.GetUserString(ComponentIdKey);
            if (!string.IsNullOrWhiteSpace(storedId) &&
                !string.Equals(storedId, request.ComponentId, StringComparison.Ordinal))
                return Failure(request.DesignId, request.ComponentId, "surface.identity.mismatch",
                    "The persisted geometry was created for a different component; refusing to overwrite it.",
                    ReadDocumentRevision(currentRevision));
        }

        var approvalId = request.ApprovalId!;
        var fingerprint = ApprovalFingerprint(envelope: request.Operation.ToString(), request, currentRevision);
        if (WasApprovalUsed(approvalId, fingerprint))
            return Failure(request.DesignId, request.ComponentId, "surface.approval.replayed",
                "This approval identifier was already used for a different surface operation.",
                ReadDocumentRevision(currentRevision));

        var parameterJson = SerializeParameters(parameters);
        if (parameterJson is null)
            return Failure(request.DesignId, request.ComponentId, "surface.parameters.persistence_failed",
                "The surface parameters could not be serialized for in-document persistence.",
                ReadDocumentRevision(currentRevision));

        cancellationToken.ThrowIfCancellationRequested();

        // Geometry: the domain kernel builds it. A refusal here adds nothing to the document.
        var built = BuildParts(request, parameters);
        if (!built.Succeeded)
        {
            var code = FirstErrorCode(built.Issues, "surface.geometry.invalid");
            var message = FirstErrorMessage(built.Issues, "The advanced geometry could not be built.");
            return Failure(request.DesignId, request.ComponentId, code, message,
                ReadDocumentRevision(currentRevision), built.Issues);
        }

        if (built.Parts.Count == 0)
            return Failure(request.DesignId, request.ComponentId, "surface.geometry.empty",
                "The configuration produced no geometry.", ReadDocumentRevision(currentRevision));

        var shapes = new List<RhinoSurfaceShape>(built.Parts.Count);
        try
        {
            foreach (var part in built.Parts) shapes.Add(Convert(part));
        }
        catch (DomainValidationException exception)
        {
            return Failure(request.DesignId, request.ComponentId, "surface.geometry.conversion_failed",
                exception.Message, ReadDocumentRevision(currentRevision), built.Issues);
        }

        var priorRevision = currentRevision;
        var priorSequence = _revisions.GetCurrentSequence();
        var undoRecord = document.BeginUndoRecord(isRegeneration
            ? "JJ-JEWEL-CAD regenerate advanced geometry"
            : "JJ-JEWEL-CAD create advanced geometry");
        if (undoRecord == 0)
            return Failure(request.DesignId, request.ComponentId, "rhino.undo.unavailable",
                "Rhino could not open an undo record; no advanced geometry was changed.",
                ReadDocumentRevision(currentRevision));

        var createdIds = new List<Guid>(shapes.Count);
        var completed = false;
        var cleanupFailed = false;
        Exception? undoFinalizationFailure = null;
        try
        {
            var signature = Fingerprint(parameterJson);
            for (var index = 0; index < shapes.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var attributes = CreateAttributes(request, parameters, parameterJson, signature,
                    shapes[index], index, shapes.Count);
                var id = AddShape(document, shapes[index], attributes);
                if (id == Guid.Empty)
                {
                    RollBackStaged(document, createdIds, out var rollbackFailed);
                    cleanupFailed = rollbackFailed;
                    return Failure(request.DesignId, request.ComponentId,
                        cleanupFailed ? "surface.operation.partial_failure" : "surface.geometry.add_failed",
                        cleanupFailed
                            ? "Rhino rejected a part and could not remove the parts already added. Inspect the " +
                              "document before retrying."
                            : "Rhino rejected a validated part; the staged parts were removed and the previous " +
                              "geometry remains.",
                        ReadDocumentRevision(_revisions.GetRevision(document)));
                }
                createdIds.Add(id);
            }

            if (existing.Length > 0 && !DeleteAll(document, existing))
            {
                RollBackStaged(document, createdIds, out var rollbackFailed);
                cleanupFailed = rollbackFailed;
                return Failure(request.DesignId, request.ComponentId,
                    cleanupFailed
                        ? "surface.regeneration.partial_failure"
                        : "surface.regeneration.replace_failed",
                    cleanupFailed
                        ? "Rhino could not remove the previous geometry or the staged replacement. Inspect the " +
                          "document before any retry."
                        : "Rhino could not remove the previous geometry. The staged replacement was removed and " +
                          "the last valid geometry remains.",
                    ReadDocumentRevision(_revisions.GetRevision(document)));
            }

            completed = true;
            RememberApproval(approvalId, fingerprint);
        }
        catch (OperationCanceledException)
        {
            RollBackStaged(document, createdIds, out var rollbackFailed);
            cleanupFailed = rollbackFailed;
            return Failure(request.DesignId, request.ComponentId,
                cleanupFailed ? "surface.cancellation.partial_failure" : "operation.canceled",
                cleanupFailed
                    ? "Cancellation arrived after Rhino created geometry and Rhino could not remove it. " +
                      "Inspect the document before any retry."
                    : "The operation was canceled before a committed geometry replacement.",
                ReadDocumentRevision(_revisions.GetRevision(document)));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException
                                              or IOException)
        {
            RollBackStaged(document, createdIds, out var rollbackFailed);
            cleanupFailed = rollbackFailed;
            return Failure(request.DesignId, request.ComponentId,
                cleanupFailed ? "surface.operation.partial_failure" : "surface.operation.failed",
                cleanupFailed
                    ? "Rhino reported a partial update that could not be rolled back. Inspect the document " +
                      "before retrying."
                    : "Rhino rejected the staged operation. The previous valid component was preserved.",
                ReadDocumentRevision(_revisions.GetRevision(document)));
        }
        finally
        {
            try
            {
                document.EndUndoRecord(undoRecord);
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException
                                                  or IOException)
            {
                undoFinalizationFailure = exception;
            }
        }

        _revisions.RecordChangeIfUnchanged(document, priorRevision, priorSequence,
            isRegeneration ? "surface.regenerated" : "surface.created",
            createdIds.Select(id => id.ToString("D")), incrementsRevision: true);

        var resultRevision = _revisions.GetRevision(document);
        var resultingObjects = FindSurfaceObjects(document, request.DesignId, request.ComponentId);
        if (!completed || resultingObjects.Length != shapes.Count)
            return Failure(request.DesignId, request.ComponentId, "surface.operation.state_uncertain",
                "Rhino completed a write, but the resulting state could not be confirmed. Inspect Rhino before " +
                "retrying.", ReadDocumentRevision(resultRevision));

        var parts = new List<RhinoSurfacePart>(resultingObjects.Length);
        foreach (var item in resultingObjects)
        {
            parts.Add(new RhinoSurfacePart(
                item.Attributes.GetUserString(PartLabelKey) ?? "Part",
                item.Id.ToString("D"),
                ParseKind(item.Attributes.GetUserString(PartKindKey)),
                item.Attributes.Name ?? "Part",
                ReadPersistedDouble(item, VolumeKey) ?? 0d,
                AreaOf(item),
                string.Equals(item.Attributes.GetUserString(IsSolidKey), "1", StringComparison.Ordinal)));
        }
        parts.Sort((left, right) => string.CompareOrdinal(left.Label, right.Label));

        var errors = new List<string>();
        var warnings = new List<string>();
        foreach (var issue in built.Issues)
        {
            if (issue.Severity == GeometryValidationSeverity.Error) errors.Add(Describe(issue));
            else if (issue.Severity == GeometryValidationSeverity.Warning) warnings.Add(Describe(issue));
        }
        foreach (var warning in ParametersWarnings(request)) warnings.Add($"surface.limitation: {warning}");
        if (undoFinalizationFailure is not null)
            warnings.Add("rhino.undo.finalization_warning: Rhino created the geometry, but reported an " +
                         "undo-record finalization problem.");

        var disclosure = warnings.Any(warning => warning.Contains("limitation", StringComparison.Ordinal)) ||
                         built.Issues.Any(issue => issue.Severity == GeometryValidationSeverity.Warning);

        return new RhinoSurfaceResult(
            request.DesignId,
            request.ComponentId,
            true,
            parts,
            warnings,
            documentRevision: resultRevision,
            recoveredFromVersion: null,
            carriesGeometryLimitationDisclosure: disclosure);

        static string Describe(GeometryValidationIssue issue) => $"{issue.Code}: {issue.Message}";
    }

    /// <summary>Runs the domain builder for the requested category. Nothing is added to the document here.</summary>
    private AdvancedGeometryResult BuildParts(RhinoSurfaceRequest request, RhinoSurfaceParameters parameters)
    {
        var componentId = request.ComponentId;
        try
        {
            switch (request.Category)
            {
                case RhinoSurfaceCategory.NurbsCurve:
                    return _engine.BuildCurve(componentId, ToCurveDefinition(parameters));

                case RhinoSurfaceCategory.NurbsSurface:
                {
                    var net = RhinoAdvancedGeometryEngine.ToSurfaceNet(parameters, request.Category);
                    return _engine.BuildSurface(componentId,
                        new ControlNet(net, parameters.Degree,
                            Math.Max(1, Math.Min(parameters.Degree, net.GetLength(1) - 1))));
                }

                case RhinoSurfaceCategory.SweptSolid:
                {
                    var rail = new NurbsCurve3(
                        parameters.ControlPoints!.Select(p => new SurfacePoint3(p.X, p.Y, p.Z)).ToArray(),
                        parameters.Degree);
                    var sweep = new SweepConfiguration(SweepProfile.Circle,
                        parameters.ProfileWidthMillimeters, parameters.ProfileHeightMillimeters,
                        frame: SweepFrame.Rail, sections: parameters.SweepSections,
                        twistDegrees: parameters.TwistDegrees, taperRatio: parameters.TaperRatio,
                        capEnds: !parameters.Closed);
                    return _engine.BuildSweep(componentId, rail, sweep, parameters.Closed);
                }

                case RhinoSurfaceCategory.LoftedSurface:
                {
                    var sections = RhinoAdvancedGeometryEngine.ToLoftSections(parameters);
                    return _engine.BuildLoft(componentId, sections,
                        new LoftConfiguration(sections.Length, sections[0].Length,
                            closedSections: true, capEnds: !parameters.Closed));
                }

                case RhinoSurfaceCategory.RevolvedSurface:
                {
                    var profile = parameters.ControlPoints!
                        .Select(p => new SurfacePoint3(p.X, p.Y, p.Z)).ToArray();
                    return _engine.BuildRevolve(componentId, profile,
                        new RevolveConfiguration(parameters.RevolveAngleDegrees,
                            parameters.RevolveSegments, new SurfacePoint3(0d, 0d, 0d),
                            new SurfacePoint3(0d, 0d, parameters.SizeMillimeters)));
                }

                case RhinoSurfaceCategory.SubdForm:
                {
                    var configuration = new SubdConfiguration(
                        RhinoAdvancedGeometryEngine.ToSubdPrimitive(parameters.SubdPrimitive),
                        parameters.SizeMillimeters, parameters.SubdSubdivisions,
                        RhinoAdvancedGeometryEngine.ToSubdConversion(parameters.SubdConversion));
                    var cage = SubdPrimitives.Build(configuration);
                    var issues = new List<GeometryValidationIssue>(2)
                    {
                        new("surface.subd.cage", $"The {configuration.Primitive} cage has {cage.FaceCount} " +
                                                 "faces and subdivides to the limit surface Rhino computes.",
                            GeometryValidationSeverity.Information)
                    };
                    var (open, nonManifold) = cage.EdgeTopology();
                    if (configuration.Primitive != SubdPrimitive.Plane && (open != 0 || nonManifold != 0))
                        return AdvancedGeometryResult.Failure(componentId, "surface.subd.open",
                            $"The {configuration.Primitive} cage is not closed ({open} open, {nonManifold} " +
                            "non-manifold edges).");
                    if (open != 0)
                        issues.Add(new GeometryValidationIssue("surface.subd.boundary",
                            $"The {configuration.Primitive} is an open sheet with {open} boundary edges; it is a " +
                            "surface, not a solid.", GeometryValidationSeverity.Information));
                    issues.Add(new GeometryValidationIssue("surface.subd.conversion",
                        configuration.ConversionLimitation, GeometryValidationSeverity.Information));

                    var part = new AdvancedGeometryPart(AdvancedGeometryCategory.SubdForm,
                        $"{configuration.Primitive} cage", cage.Triangulate(), null, null);
                    return new AdvancedGeometryResult(componentId, true, new[] { part }, issues,
                        AdvancedGeometryEngine.Version);
                }

                case RhinoSurfaceCategory.DecorativeSurface:
                {
                    // The base panel is the ruled surface through the supplied sections; the decoration is applied
                    // to that surface, not to a mesh of it, so the relief parts follow the real curvature.
                    var sections = RhinoAdvancedGeometryEngine.ToLoftSections(parameters);
                    var decoration = new SurfaceDecorationBuilder.DecorationConfiguration(
                        RhinoAdvancedGeometryEngine.ToDecoration(parameters.Decoration),
                        parameters.DecorationDepthMillimeters, parameters.DecorationRepeatCount,
                        parameters.DecorationSymmetric);
                    return _engine.BuildDecoration(componentId, LoftToSurface(sections), decoration);
                }

                default:
                    return AdvancedGeometryResult.Failure(componentId, "surface.category.unsupported",
                        "The requested category cannot be built directly.");
            }
        }
        catch (DomainValidationException exception)
        {
            return AdvancedGeometryResult.Failure(componentId, "surface.parameters.invalid", exception.Message);
        }
    }

    private static CurveDefinition ToCurveDefinition(RhinoSurfaceParameters parameters) =>
        new(CurveDefinitionKind.ControlPoint,
            parameters.ControlPoints!.Select(p => new SurfacePoint3(p.X, p.Y, p.Z)).ToArray(),
            parameters.Degree, parameters.Closed);

    /// <summary>
    /// A lofted set of sections as an evaluable NURBS surface, used only as the base a decoration is applied to.
    /// The surface is the ruled interpolation of the sections, which is the shape the loft produces before caps.
    /// </summary>
    private static NurbsSurface4 LoftToSurface(IReadOnlyList<SurfacePoint3[]> sections)
    {
        if (sections.Count < 2)
            throw new DomainValidationException("A decorated panel needs at least two sections.",
                nameof(sections));
        var net = new SurfacePoint3[sections.Count, sections[0].Length];
        for (var i = 0; i < sections.Count; i++)
        for (var j = 0; j < sections[0].Length; j++)
            net[i, j] = sections[i][j];
        return new NurbsSurface4(net, 1, 1);
    }

    // ------------------------------------------------------------------ conversion

    /// <summary>Turns one domain part into real Rhino geometry, preserving what the part actually is.</summary>
    private static RhinoSurfaceShape Convert(AdvancedGeometryPart part)
    {
        if (part.Curve is not null)
            return new RhinoSurfaceShape(RhinoSurfaceGeometryKind.Curve, null,
                RhinoAdvancedGeometryEngine.ToNurbsCurve(part.Curve), null, null, part.Label);

        if (part.Surface is not null)
            return new RhinoSurfaceShape(RhinoSurfaceGeometryKind.Surface, null, null, null, null, part.Label)
            {
                Brep = Brep.CreateFromSurface(RhinoAdvancedGeometryEngine.ToNurbsSurface(part.Surface))
            };

        if (part.Mesh is null)
            throw new DomainValidationException("An advanced geometry part carries no geometry.",
                nameof(part));

        if (part.Category == AdvancedGeometryCategory.SubdForm)
        {
            var (subd, brep, mesh) = RhinoAdvancedGeometryEngine.ToSubdGeometry(part.Mesh,
                SubdConversion.None);
            return new RhinoSurfaceShape(RhinoSurfaceGeometryKind.Subd, mesh, null, brep, subd, part.Label);
        }

        var (solidBrep, isSolid) = RhinoAdvancedGeometryEngine.ToBrep(part.Mesh, part.Label);
        return new RhinoSurfaceShape(
            isSolid ? RhinoSurfaceGeometryKind.Solid : RhinoSurfaceGeometryKind.Surface,
            null, null, solidBrep, null, part.Label);
    }

    // ------------------------------------------------------------------ document operations

    private RhinoSurfaceResult Remove(RhinoSurfaceRequest request, RhinoDoc document,
        string currentRevision, RhinoObject[] existing)
    {
        if (existing.Length == 0)
            return new RhinoSurfaceResult(request.DesignId, request.ComponentId, true,
                Array.Empty<RhinoSurfacePart>(),
                new[] { "surface.remove.no_objects: No advanced geometry was present for this component." },
                documentRevision: ReadDocumentRevision(currentRevision));

        var undoRecord = document.BeginUndoRecord("JJ-JEWEL-CAD remove advanced geometry");
        if (undoRecord == 0)
            return Failure(request.DesignId, request.ComponentId, "rhino.undo.unavailable",
                "Rhino could not open an undo record; nothing was removed.",
                ReadDocumentRevision(currentRevision));

        var removed = new List<RhinoSurfacePart>(existing.Length);
        try
        {
            foreach (var item in existing)
            {
                removed.Add(new RhinoSurfacePart(
                    item.Attributes.GetUserString(PartLabelKey) ?? "Part",
                    item.Id.ToString("D"),
                    ParseKind(item.Attributes.GetUserString(PartKindKey)),
                    item.Attributes.Name ?? "Part",
                    ReadPersistedDouble(item, VolumeKey) ?? 0d,
                    AreaOf(item),
                    string.Equals(item.Attributes.GetUserString(IsSolidKey), "1", StringComparison.Ordinal)));

                if (!document.Objects.Delete(item, true))
                    throw new InvalidOperationException(
                        "Rhino refused to delete an advanced geometry object.");
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            return Failure(request.DesignId, request.ComponentId, "surface.remove.failed",
                "Rhino could not remove the advanced geometry; use Undo in Rhino to restore any part already " +
                "removed.", ReadDocumentRevision(currentRevision));
        }
        finally
        {
            try
            {
                document.EndUndoRecord(undoRecord);
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                _ = exception;
            }
        }

        _revisions.RecordChangeIfUnchanged(document, currentRevision, _revisions.GetCurrentSequence(),
            "surface.removed", removed.Select(item => item.RhinoObjectId), incrementsRevision: true);
        document.Views.Redraw();

        return new RhinoSurfaceResult(request.DesignId, request.ComponentId, true, removed,
            new[] { "surface.remove.complete: The advanced geometry was removed; Undo restores it." },
            documentRevision: ReadDocumentRevision(_revisions.GetRevision(document)));
    }

    private RhinoSurfaceResult Inspect(RhinoSurfaceRequest request, string currentRevision,
        RhinoObject[] existing)
    {
        var parts = new List<RhinoSurfacePart>(existing.Length);
        foreach (var item in existing)
        {
            parts.Add(new RhinoSurfacePart(
                item.Attributes.GetUserString(PartLabelKey) ?? "Part",
                item.Id.ToString("D"),
                ParseKind(item.Attributes.GetUserString(PartKindKey)),
                item.Attributes.Name ?? "Part",
                ReadPersistedDouble(item, VolumeKey) ?? 0d,
                AreaOf(item),
                string.Equals(item.Attributes.GetUserString(IsSolidKey), "1", StringComparison.Ordinal)));
        }
        parts.Sort((left, right) => string.CompareOrdinal(left.Label, right.Label));

        var warnings = new List<string>();
        if (existing.Length == 0)
            warnings.Add("surface.inspect.absent: No advanced geometry is present for this component.");
        var volume = 0d;
        foreach (var part in parts) volume += part.VolumeCubicMillimeters;
        if (volume > 0d)
            warnings.Add($"surface.inspect.volume: The component encloses {volume.ToString("0.###",
                CultureInfo.InvariantCulture)} mm3 of material.");

        return new RhinoSurfaceResult(request.DesignId, request.ComponentId, true, parts, warnings,
            documentRevision: ReadDocumentRevision(currentRevision));
    }

    /// <summary>
    /// A Boolean between two existing components on real Breps.
    ///
    /// The plan is the important part. Both operands are found, both are inspected, and the operation is refused
    /// before any mutation if either is not a closed solid. Rhino's Boolean is then run on duplicates so a host
    /// failure cannot have already consumed the originals; the originals are removed only after the result is a
    /// valid solid, inside the same undo record.
    /// </summary>
    private RhinoSurfaceResult Combine(RhinoSurfaceRequest request, RhinoDoc document, string currentRevision,
        CancellationToken cancellationToken)
    {
        var left = FindSurfaceObjects(document, request.DesignId, request.BooleanLeftComponentId!);
        var right = FindSurfaceObjects(document, request.DesignId, request.BooleanRightComponentId!);
        if (left.Length == 0 || right.Length == 0)
            return Failure(request.DesignId, request.ComponentId, "surface.boolean.operand_missing",
                "One of the Boolean operands is not present in this document.",
                ReadDocumentRevision(currentRevision));

        var leftBreps = CollectSolids(left);
        var rightBreps = CollectSolids(right);
        if (leftBreps.Count == 0 || rightBreps.Count == 0)
            return Failure(request.DesignId, request.ComponentId, "surface.boolean.open_operand",
                "The Boolean was refused because an operand is not a closed solid. Neither component was " +
                "changed.", ReadDocumentRevision(currentRevision));

        cancellationToken.ThrowIfCancellationRequested();

        var approvalId = request.ApprovalId!;
        var fingerprint = ApprovalFingerprint(request.Operation.ToString(), request, currentRevision);
        if (WasApprovalUsed(approvalId, fingerprint))
            return Failure(request.DesignId, request.ComponentId, "surface.approval.replayed",
                "This approval identifier was already used for a different surface operation.",
                ReadDocumentRevision(currentRevision));

        var undoRecord = document.BeginUndoRecord("JJ-JEWEL-CAD boolean advanced geometry");
        if (undoRecord == 0)
            return Failure(request.DesignId, request.ComponentId, "rhino.undo.unavailable",
                "Rhino could not open an undo record; no Boolean was attempted.",
                ReadDocumentRevision(currentRevision));

        var createdIds = new List<Guid>();
        var consumed = new List<RhinoObject>();
        try
        {
            var tolerance = document.ModelAbsoluteTolerance;
            Brep[] result = Array.Empty<Brep>();
            // Fold runs of operands: a component can hold several parts, and a Boolean of part sets is still the
            // same operation. The first left part is combined with each right part in turn.
            var accumulator = leftBreps[0].DuplicateBrep();
            foreach (var operand in rightBreps)
            {
                cancellationToken.ThrowIfCancellationRequested();
                result = RhinoAdvancedGeometryEngine.Boolean(accumulator, operand.DuplicateBrep(),
                    request.BooleanOperation, tolerance);
                if (result.Length == 0)
                    throw new InvalidOperationException("The Boolean produced no geometry.");
                accumulator = result[0].DuplicateBrep();
                for (var index = 1; index < result.Length; index++)
                {
                    var extra = document.Objects.AddBrep(result[index]);
                    if (extra == Guid.Empty)
                        throw new InvalidOperationException("Rhino rejected a Boolean result part.");
                    createdIds.Add(extra);
                }
            }

            if (accumulator is null || !accumulator.IsValid || !accumulator.IsSolid)
                throw new InvalidOperationException(
                    "The Boolean result is not a valid closed solid, so it replaces nothing.");

            var attributes = CreateBooleanAttributes(request, left.Length + right.Length);
            var primaryId = document.Objects.AddBrep(accumulator, attributes);
            if (primaryId == Guid.Empty)
                throw new InvalidOperationException("Rhino rejected the Boolean result.");

            // The staged result exists; now consume the operands.
            foreach (var item in left) if (!document.Objects.Delete(item, true))
                throw new InvalidOperationException("Rhino refused to remove a Boolean operand.");
            foreach (var item in right) if (!document.Objects.Delete(item, true))
                throw new InvalidOperationException("Rhino refused to remove a Boolean operand.");
            consumed.AddRange(left);
            consumed.AddRange(right);

            createdIds.Add(primaryId);
            RememberApproval(approvalId, fingerprint);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException
                                              or IOException)
        {
            // Removing the staged result and leaving the operands is the only safe ending: a half-consumed
            // Boolean would silently destroy geometry the user still has.
            RollBackStaged(document, createdIds, out var rollbackFailed);
            var operandsIntact = true;
            foreach (var item in consumed)
            {
                if (document.Objects.FindId(item.Id) is null) operandsIntact = false;
            }
            return Failure(request.DesignId, request.ComponentId,
                rollbackFailed || !operandsIntact
                    ? "surface.boolean.partial_failure"
                    : "surface.boolean.failed",
                rollbackFailed || !operandsIntact
                    ? "The Boolean failed after Rhino had started changing the document. Use Undo in Rhino and " +
                      "inspect the operands before retrying."
                    : $"The Boolean failed: {exception.Message} Both operands are still in the document.",
                ReadDocumentRevision(currentRevision));
        }
        finally
        {
            try
            {
                document.EndUndoRecord(undoRecord);
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                _ = exception;
            }
        }

        _revisions.RecordChangeIfUnchanged(document, currentRevision, _revisions.GetCurrentSequence(),
            "surface.boolean", createdIds.Select(id => id.ToString("D")), incrementsRevision: true);
        document.Views.Redraw();

        var parts = new List<RhinoSurfacePart>(createdIds.Count);
        foreach (var id in createdIds)
        {
            var item = document.Objects.FindId(id);
            if (item is null) continue;
            parts.Add(new RhinoSurfacePart(
                item.Attributes.GetUserString(PartLabelKey) ?? "Boolean result",
                item.Id.ToString("D"),
                RhinoSurfaceGeometryKind.Solid,
                item.Attributes.Name ?? "Boolean result",
                ReadPersistedDouble(item, VolumeKey) ?? 0d,
                AreaOf(item),
                true));
        }

        return new RhinoSurfaceResult(request.DesignId, request.ComponentId, true, parts,
            new[] { "surface.boolean.complete: The operands were replaced by the Boolean result; Undo restores them." },
            documentRevision: ReadDocumentRevision(_revisions.GetRevision(document)),
            carriesGeometryLimitationDisclosure: true);
    }

    /// <summary>
    /// Measures continuity between two components from their real edges and reports what the numbers support.
    ///
    /// The measurement samples the closest pair of edge points and the tangents there. It never infers a level from
    /// a visual match, and a requested level the numbers do not support is reported as unmet rather than rounded up.
    /// </summary>
    private RhinoSurfaceResult AnalyseContinuity(RhinoSurfaceRequest request, RhinoDoc document,
        string currentRevision, CancellationToken cancellationToken)
    {
        var first = FindSurfaceObjects(document, request.DesignId, request.ContinuityFirstComponentId!);
        var second = FindSurfaceObjects(document, request.DesignId, request.ContinuitySecondComponentId!);
        if (first.Length == 0 || second.Length == 0)
            return Failure(request.DesignId, request.ComponentId, "surface.continuity.component_missing",
                "One of the components to compare is not present in this document.",
                ReadDocumentRevision(currentRevision));

        var firstEdges = CollectEdges(first);
        var secondEdges = CollectEdges(second);
        if (firstEdges.Count == 0 || secondEdges.Count == 0)
            return Failure(request.DesignId, request.ComponentId, "surface.continuity.no_edges",
                "A continuity analysis needs two objects with edges to compare.",
                ReadDocumentRevision(currentRevision));

        cancellationToken.ThrowIfCancellationRequested();

        var gap = double.MaxValue;
        var angle = 180d;
        var curvature = double.MaxValue;
        Curve? firstNear = null;
        Curve? secondNear = null;
        var firstParameter = 0d;
        var secondParameter = 0d;

        foreach (var edge in firstEdges)
        foreach (var other in secondEdges)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var samples = Math.Clamp(edge.Span / 16, 8, 64);
            for (var index = 0; index <= samples; index++)
            {
                var t = edge.Domain.T0 + edge.Domain.Length * index / samples;
                var point = edge.PointAt(t);
                if (!other.ClosestPoint(point, out var u)) continue;
                var distance = point.DistanceTo(other.PointAt(u));
                if (distance >= gap) continue;
                gap = distance;
                firstNear = edge;
                secondNear = other;
                firstParameter = t;
                secondParameter = u;
            }
        }

        if (firstNear is null || secondNear is null || gap == double.MaxValue)
            return Failure(request.DesignId, request.ComponentId, "surface.continuity.unmeasured",
                "No measurable pair of edge points was found.",
                ReadDocumentRevision(currentRevision));

        var firstTangent = firstNear.TangentAt(firstParameter);
        var secondTangent = secondNear.TangentAt(secondParameter);
        if (firstTangent.IsValid && secondTangent.IsValid && firstTangent.Length > 0 && secondTangent.Length > 0)
        {
            var dot = Vector3d.Multiply(firstTangent, secondTangent) /
                      (firstTangent.Length * secondTangent.Length);
            dot = Math.Clamp(dot, -1d, 1d);
            angle = Math.Acos(dot) * 180d / Math.PI;
        }

        var firstCurvature = firstNear.CurvatureAt(firstParameter);
        var secondCurvature = secondNear.CurvatureAt(secondParameter);
        if (firstCurvature.IsValid && secondCurvature.IsValid)
        {
            var k1 = firstCurvature.Length;
            var k2 = secondCurvature.Length;
            var larger = Math.Max(k1, k2);
            curvature = larger <= 1e-12 ? 0d : Math.Abs(k1 - k2) / larger * 100d;
        }

        var achieved = ContinuityLevel.Disconnected;
        if (gap <= request.ContinuityGapToleranceMillimeters)
        {
            achieved = ContinuityLevel.Position;
            if (angle <= request.ContinuityTangentToleranceDegrees)
            {
                achieved = ContinuityLevel.Tangent;
                if (curvature <= request.ContinuityCurvatureTolerancePercent)
                    achieved = ContinuityLevel.Curvature;
            }
        }

        var explanation = new StringBuilder();
        explanation.Append("Measured from the closest pair of edge points: gap ")
            .Append(gap.ToString("0.#####", CultureInfo.InvariantCulture)).Append(" mm, tangent ")
            .Append(angle.ToString("0.###", CultureInfo.InvariantCulture)).Append(" degrees, curvature ")
            .Append(double.IsPositiveInfinity(curvature)
                ? "not comparable"
                : curvature.ToString("0.###", CultureInfo.InvariantCulture) + " percent difference");
        if (achieved < request.ContinuityRequested)
            explanation.Append(". The requested ")
                .Append(request.ContinuityRequested.ToString())
                .Append(" was not met; the measured level is ")
                .Append(achieved.ToString())
                .Append(". The components were not modified.");

        var report = new RhinoContinuityReport(
            ToRhinoLevel(request.ContinuityRequested),
            ToRhinoLevel(achieved),
            gap,
            angle,
            double.IsPositiveInfinity(curvature) ? double.NaN : curvature,
            explanation.ToString());

        var warnings = report.MeetsRequest
            ? Array.Empty<string>()
            : new[]
            {
                $"surface.continuity.unmet: The measured {achieved} does not satisfy the requested " +
                $"{request.ContinuityRequested}. This is a measurement, not an estimate."
            };

        return new RhinoSurfaceResult(request.DesignId, request.ComponentId, true,
            Array.Empty<RhinoSurfacePart>(), warnings,
            documentRevision: ReadDocumentRevision(currentRevision), continuity: report,
            carriesGeometryLimitationDisclosure: true);
    }

    private static RhinoContinuityLevel ToRhinoLevel(ContinuityLevel level) => level switch
    {
        ContinuityLevel.Position => RhinoContinuityLevel.Position,
        ContinuityLevel.Tangent => RhinoContinuityLevel.Tangent,
        ContinuityLevel.Curvature => RhinoContinuityLevel.Curvature,
        _ => RhinoContinuityLevel.Disconnected
    };

    /// <summary>The edges of a set of objects, in world coordinates, ready to compare.</summary>
    private static List<Curve> CollectEdges(RhinoObject[] objects)
    {
        var curves = new List<Curve>();
        foreach (var item in objects)
        {
            if (item.Geometry is Curve curve)
            {
                curves.Add(curve.DuplicateCurve());
                continue;
            }
            if (item.Geometry is not Brep brep) continue;
            foreach (var edge in brep.Edges)
            {
                var edgeCurve = edge.DuplicateCurve();
                if (edgeCurve is not null) curves.Add(edgeCurve);
            }
        }
        return curves;
    }

    /// <summary>The closed solids among a component's objects. An open Brep is not an operand.</summary>
    private static List<Brep> CollectSolids(RhinoObject[] objects)
    {
        var breps = new List<Brep>();
        foreach (var item in objects)
            if (item.Geometry is Brep brep && brep.IsSolid && brep.IsValid)
                breps.Add(brep);
        return breps;
    }

    // ------------------------------------------------------------------ persistence

    private static ObjectAttributes CreateAttributes(RhinoSurfaceRequest request,
        RhinoSurfaceParameters parameters, string parameterJson, string fingerprint,
        RhinoSurfaceShape shape, int index, int count)
    {
        var attributes = new ObjectAttributes
        {
            Name = RhinoAdvancedGeometryEngine.ObjectName(request.DesignId, request.ComponentId, shape.Label)
        };
        attributes.SetUserString(ManagedKey, "1");
        attributes.SetUserString(DesignIdKey, request.DesignId);
        attributes.SetUserString(ComponentIdKey, request.ComponentId);
        attributes.SetUserString(CategoryKey, request.Category.ToString());
        attributes.SetUserString(SchemaVersionKey, ComponentSchemaVersion.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString(ParameterJsonKey, parameterJson);
        attributes.SetUserString(ParameterFingerprintKey, fingerprint);
        attributes.SetUserString(PartLabelKey, shape.Label);
        attributes.SetUserString(PartKindKey, shape.Kind.ToString());
        attributes.SetUserString(VolumeKey, (Volume(shape) ?? 0d).ToString("R", CultureInfo.InvariantCulture));
        attributes.SetUserString(IsSolidKey, shape.IsClosedSolid ? "1" : "0");
        attributes.SetUserString(EngineVersionKey, RhinoAdvancedGeometryEngine.EngineVersion);
        attributes.SetUserString("JJ.JewelCad.PartIndex", index.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString("JJ.JewelCad.PartCount", count.ToString(CultureInfo.InvariantCulture));
        return attributes;
    }

    private static ObjectAttributes CreateBooleanAttributes(RhinoSurfaceRequest request, int operandCount)
    {
        var attributes = new ObjectAttributes
        {
            Name = RhinoAdvancedGeometryEngine.ObjectName(request.DesignId, request.ComponentId,
                "Boolean result")
        };
        attributes.SetUserString(ManagedKey, "1");
        attributes.SetUserString(DesignIdKey, request.DesignId);
        attributes.SetUserString(ComponentIdKey, request.ComponentId);
        attributes.SetUserString(CategoryKey, RhinoSurfaceCategory.BooleanResult.ToString());
        attributes.SetUserString(SchemaVersionKey, ComponentSchemaVersion.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString(PartLabelKey, "Boolean result");
        attributes.SetUserString(PartKindKey, RhinoSurfaceGeometryKind.Solid.ToString());
        attributes.SetUserString(IsSolidKey, "1");
        attributes.SetUserString(EngineVersionKey, RhinoAdvancedGeometryEngine.EngineVersion);
        attributes.SetUserString("JJ.JewelCad.BooleanOperands",
            operandCount.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString("JJ.JewelCad.BooleanOperation", request.BooleanOperation.ToString());
        return attributes;
    }

    private static string? SerializeParameters(RhinoSurfaceParameters parameters)
    {
        try
        {
            return JsonSerializer.Serialize(parameters, JsonOptions);
        }
        catch (NotSupportedException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static double? Volume(RhinoSurfaceShape shape)
    {
        if (shape.Brep is { IsSolid: true } brep)
        {
            var mass = VolumeMassProperties.Compute(brep);
            if (mass is not null && !double.IsNaN(mass.Volume)) return Math.Abs(mass.Volume);
        }
        if (shape.Mesh is { IsClosed: true } mesh)
        {
            var mass = VolumeMassProperties.Compute(mesh);
            if (mass is not null && !double.IsNaN(mass.Volume)) return Math.Abs(mass.Volume);
        }
        return null;
    }

    private static double AreaOf(RhinoObject item)
    {
        if (item.Geometry is Brep brep)
        {
            var mass = AreaMassProperties.Compute(brep);
            if (mass is not null && !double.IsNaN(mass.Area)) return mass.Area;
        }
        if (item.Geometry is Mesh mesh)
        {
            var mass = AreaMassProperties.Compute(mesh);
            if (mass is not null && !double.IsNaN(mass.Area)) return mass.Area;
        }
        return 0d;
    }

    // ------------------------------------------------------------------ helpers

    private static Guid AddShape(RhinoDoc document, RhinoSurfaceShape shape, ObjectAttributes attributes) =>
        shape.Subd is not null ? document.Objects.AddSubD(shape.Subd, attributes)
        : shape.Curve is not null ? document.Objects.AddCurve(shape.Curve, attributes)
        : shape.Brep is not null ? document.Objects.AddBrep(shape.Brep, attributes)
        : shape.Mesh is not null ? document.Objects.AddMesh(shape.Mesh, attributes)
        : Guid.Empty;

    private static RhinoSurfaceGeometryKind ParseKind(string? value) =>
        Enum.TryParse<RhinoSurfaceGeometryKind>(value, out var kind) &&
        Enum.IsDefined(typeof(RhinoSurfaceGeometryKind), kind)
            ? kind
            : RhinoSurfaceGeometryKind.Solid;

    private static IReadOnlyList<string> ParametersWarnings(RhinoSurfaceRequest request)
    {
        var warnings = new List<string>(3);
        if (request.Category == RhinoSurfaceCategory.SubdForm)
        {
            var conversion = request.Parameters!.SubdConversion;
            warnings.Add(conversion == RhinoSubdConversion.None
                ? "surface.subd.conversion: The form remains SubD and keeps its cage editing."
                : "surface.subd.conversion: The converted result does not preserve SubD cage editing.");
        }
        if (request.Category == RhinoSurfaceCategory.DecoratedSurface &&
            request.Parameters!.Decoration == RhinoSurfaceDecoration.Lettering)
            warnings.Add("surface.decoration.glyphs_delegated: Lettering needs a host font; the plate is " +
                         "geometry, the glyphs are supplied by the host.");
        if (request.Category == RhinoSurfaceCategory.SweptSolid)
            warnings.Add("surface.sweep.not_machined: A swept solid is design geometry, not a certified " +
                         "castable or machinable form.");
        return warnings;
    }

    private static RhinoObject[] FindSurfaceObjects(RhinoDoc document, string designId, string componentId)
    {
        var objects = new List<RhinoObject>();
        foreach (var item in document.Objects)
        {
            if (item?.Attributes is null) continue;
            if (!string.Equals(item.Attributes.GetUserString(ManagedKey), "1", StringComparison.Ordinal))
                continue;
            if (!string.Equals(item.Attributes.GetUserString(DesignIdKey), designId, StringComparison.Ordinal))
                continue;
            if (!string.Equals(item.Attributes.GetUserString(ComponentIdKey), componentId,
                    StringComparison.Ordinal))
                continue;
            objects.Add(item);
        }
        return objects.ToArray();
    }

    private static bool DeleteAll(RhinoDoc document, RhinoObject[] objects)
    {
        foreach (var item in objects)
            if (!document.Objects.Delete(item, true)) return false;
        return true;
    }

    private static void RollBackStaged(RhinoDoc document, List<Guid> createdIds, out bool rollbackFailed)
    {
        rollbackFailed = false;
        foreach (var id in createdIds.Reverse<Guid>())
        {
            var item = document.Objects.FindId(id);
            if (item is null) continue;
            if (!document.Objects.Delete(item, false)) rollbackFailed = true;
        }
        createdIds.Clear();
    }

    private bool WasApprovalUsed(string approvalId, string fingerprint)
    {
        if (!_approvalFingerprints.TryGetValue(approvalId, out var stored)) return false;
        return !string.Equals(stored, fingerprint, StringComparison.Ordinal);
    }

    private void RememberApproval(string approvalId, string fingerprint)
    {
        _approvalFingerprints[approvalId] = fingerprint;
        _approvalOrder.AddLast(approvalId);
        while (_approvalOrder.Count > MaximumRememberedApprovals)
        {
            var oldest = _approvalOrder.First!.Value;
            _approvalOrder.RemoveFirst();
            _approvalFingerprints.Remove(oldest);
        }
    }

    private static string ApprovalFingerprint(string operation, RhinoSurfaceRequest request,
        string revision) =>
        Fingerprint($"{operation}|{request.DesignId}|{request.ComponentId}|{request.Category}|" +
                    $"{request.BooleanLeftComponentId}|{request.BooleanRightComponentId}|{revision}");

    private static string Fingerprint(string value)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    }

    private static RhinoSurfaceResult Failure(string designId, string componentId, string code,
        string message, string? documentRevision = null,
        IReadOnlyList<GeometryValidationIssue>? issues = null)
    {
        var warnings = new List<string>();
        if (issues is not null)
            foreach (var issue in issues)
                if (issue.Severity != GeometryValidationSeverity.Error)
                    warnings.Add($"{issue.Code}: {issue.Message}");
        return new RhinoSurfaceResult(designId, componentId, false,
            Array.Empty<RhinoSurfacePart>(), warnings, code, message, documentRevision);
    }

    private static string FirstErrorCode(IReadOnlyList<GeometryValidationIssue> issues, string fallback)
    {
        foreach (var issue in issues)
            if (issue.Severity == GeometryValidationSeverity.Error) return issue.Code;
        return fallback;
    }

    private static string FirstErrorMessage(IReadOnlyList<GeometryValidationIssue> issues, string fallback)
    {
        foreach (var issue in issues)
            if (issue.Severity == GeometryValidationSeverity.Error) return issue.Message;
        return fallback;
    }

    private static string ReadDocumentRevision(string revision) => revision;

    private static double? ReadPersistedDouble(RhinoObject item, string key)
    {
        var raw = item.Attributes.GetUserString(key);
        if (string.IsNullOrWhiteSpace(raw)) return null;
        return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }
}
