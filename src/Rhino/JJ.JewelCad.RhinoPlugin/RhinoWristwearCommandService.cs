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
/// Creates, inspects, regenerates and removes parametric bangles, kadas and bracelets in a live Rhino document.
///
/// The guarantees are the same ones the ornament, setting and gemstone services make, because a user cannot tell
/// which phase a broken contract came from: document/revision binding, one-time approval replay protection,
/// managed-object identity checks, staged add-then-replace with rollback, an undo record, a post-condition
/// check, and user-string persistence so a design survives a Rhino restart.
///
/// One guarantee is stronger here. A wristwear regeneration that FAILS leaves the previous solids in the
/// document and reports the recovery version, because a bangle that vanishes from the viewport while an error is
/// displayed is worse than the error itself. The result says which state the document is in rather than implying
/// it changed.
/// </summary>
internal sealed class RhinoWristwearCommandService
{
    private const int MaximumRememberedApprovals = 1024;
    private const string ManagedKey = "JJ.JewelCad.Managed";
    private const string DesignIdKey = "JJ.JewelCad.DesignId";
    private const string ComponentIdKey = "JJ.JewelCad.ComponentId";
    private const string CategoryKey = "JJ.JewelCad.WristwearCategory";
    private const string StyleKey = "JJ.JewelCad.WristwearStyle";
    private const string SchemaVersionKey = "JJ.JewelCad.SchemaVersion";
    private const string ParameterJsonKey = "JJ.JewelCad.WristwearParameters";
    private const string ParameterFingerprintKey = "JJ.JewelCad.WristwearParameterFingerprint";
    private const string VolumeKey = "JJ.JewelCad.VolumeCubicMillimeters";
    private const string CavityKey = "JJ.JewelCad.CavityCubicMillimeters";
    private const string PartIndexKey = "JJ.JewelCad.PartIndex";
    private const string PartLabelKey = "JJ.JewelCad.PartLabel";
    private const string PartKindKey = "JJ.JewelCad.PartKind";
    private const string IsCavityKey = "JJ.JewelCad.IsCavity";
    private const string InstanceCountKey = "JJ.JewelCad.InstanceCount";
    private const int ComponentSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 32,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false
    };

    private readonly DocumentRevisionTracker _revisions;
    private readonly WristwearEngine _engine;
    private readonly LinkedList<string> _approvalOrder = new();
    private readonly Dictionary<string, string> _approvalFingerprints = new(StringComparer.Ordinal);

    public RhinoWristwearCommandService(DocumentRevisionTracker revisions, WristwearEngine? engine = null)
    {
        _revisions = revisions ?? throw new ArgumentNullException(nameof(revisions));
        _engine = engine ?? new WristwearEngine();
    }

    public RhinoWristwearResult Execute(
        IpcEnvelope<RhinoToolRequest> envelope, RhinoDoc document, CancellationToken cancellationToken)
    {
        if (envelope is null) throw new ArgumentNullException(nameof(envelope));
        if (document is null) throw new ArgumentNullException(nameof(document));
        var request = envelope.Payload.Wristwear;
        if (request is null)
            return Failure(string.Empty, string.Empty, 0, "ipc.payload.shape", "No wristwear payload was supplied.");

        var validation = request.Validate();
        if (validation is not null)
            return Failure(request.DesignId ?? string.Empty, request.ComponentId ?? string.Empty, 0,
                "wristwear.request.invalid", validation);

        var currentRevision = _revisions.GetRevision(document);
        if (!string.Equals(envelope.DocumentRevision, currentRevision, StringComparison.Ordinal))
            return Failure(request.DesignId!, request.ComponentId ?? string.Empty,
                ReadDocumentRevision(currentRevision), "document.revision.stale",
                "The request was built against a different document revision; refresh the design and retry.");

        if (!string.Equals(request.DocumentId, document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
            return Failure(request.DesignId!, request.ComponentId ?? string.Empty, ReadDocumentRevision(currentRevision),
                "approval.document.mismatch", "Wristwear request targets a different document.");
        var existing = FindWristwearObjects(document, request.DesignId!, request.ComponentId);
        if (request.Operation == RhinoWristwearOperationKind.CreateWristwear &&
            FindWristwearObjects(document, request.DesignId!, null).Length != 0)
            return Failure(request.DesignId!, request.ComponentId ?? string.Empty, ReadDocumentRevision(currentRevision),
                "wristwear.design.exists", "Create cannot replace an existing design. Use a separately reviewed regeneration.");
        if (request.Operation == RhinoWristwearOperationKind.RegenerateComponent && existing.Length == 0)
            return Failure(request.DesignId!, request.ComponentId ?? string.Empty, ReadDocumentRevision(currentRevision),
                "wristwear.component.missing", "Regeneration requires existing managed geometry.");
        if (request.Operation == RhinoWristwearOperationKind.InspectWristwear)
            return Inspect(request, currentRevision, existing);

        cancellationToken.ThrowIfCancellationRequested();

        if (request.Operation == RhinoWristwearOperationKind.RemoveWristwear)
            return Remove(envelope, request, document, currentRevision, existing);

        if (request.Operation == RhinoWristwearOperationKind.SimulateOpening)
            return Simulate(request, document, currentRevision);

        return BuildOrRegenerate(envelope, request, document, currentRevision, existing, cancellationToken);
    }

    // ------------------------------------------------------------------ build

    private RhinoWristwearResult BuildOrRegenerate(
        IpcEnvelope<RhinoToolRequest> envelope, RhinoWristwearRequest request, RhinoDoc document,
        string currentRevision, RhinoObject[] existing, CancellationToken cancellationToken)
    {
        var ownedMeshes = new HashSet<Mesh>(ReferenceEqualityComparer.Instance);
        var ownedBreps = new HashSet<Brep>(ReferenceEqualityComparer.Instance);
        void Own(IReadOnlyList<(WristwearPart Part, Mesh Mesh, Brep Brep)> values)
        { foreach (var item in values) { ownedMeshes.Add(item.Mesh); ownedBreps.Add(item.Brep); } }
        try
        {
        var parameters = request.Parameters!;
        var componentId = request.ComponentId ?? Guid.NewGuid().ToString("N");
        if (!RhinoWristwearParameters.IsStableId(componentId))
            return Failure(request.DesignId!, componentId, ReadDocumentRevision(currentRevision),
                "wristwear.component.invalid", "A generated component needs a stable component id.");

        WristwearComponent component;
        try
        {
            component = RhinoWristwearGeometryEngine.ToComponent(parameters, componentId,
                parameters.GemstoneId, parameters.SettingId);
        }
        catch (DomainValidationException exception)
        {
            return Failure(request.DesignId!, componentId, ReadDocumentRevision(currentRevision),
                "wristwear.parameters.invalid", exception.Message);
        }

        // Reuse the persisted component id when regenerating so a design's ids stay stable across sessions.
        if (request.Operation == RhinoWristwearOperationKind.RegenerateComponent && existing.Length > 0)
        {
            var storedId = existing[0].Attributes.GetUserString(ComponentIdKey);
            if (!string.IsNullOrWhiteSpace(storedId) &&
                !string.Equals(storedId, component.ComponentId, StringComparison.Ordinal))
                return Failure(request.DesignId!, component.ComponentId, ReadDocumentRevision(currentRevision),
                    "wristwear.identity.mismatch",
                    "The persisted geometry was created for a different component; refusing to overwrite it.");
        }

        var approvalId = request.ApprovalId!;
        var fingerprint = ApprovalFingerprint(envelope, request, currentRevision);
        if (WasApprovalUsed(approvalId, fingerprint))
            return Failure(request.DesignId!, component.ComponentId, ReadDocumentRevision(currentRevision),
                "wristwear.approval.replayed",
                "This approval identifier was already used for a different wristwear operation.");

        var parameterJson = SerializeParameters(parameters);
        if (parameterJson is null)
            return Failure(request.DesignId!, component.ComponentId, ReadDocumentRevision(currentRevision),
                "wristwear.parameters.persistence_failed",
                "The wristwear parameters could not be serialized for in-document persistence.");

        cancellationToken.ThrowIfCancellationRequested();

        // Geometry. A repeated bracelet takes the instanced path; everything else builds its own parts.
        IReadOnlyList<(WristwearPart Part, Mesh Mesh, Brep Brep)> parts;
        WristwearGenerationResult? geometry;
        var instanceCount = 1;
        if (component.Configuration is BraceletConfiguration bracelet && bracelet.IsRepeated &&
            bracelet.Style != BraceletStyle.Cuff)
        {
            if (!RhinoWristwearGeometryEngine.TryBuildInstancedParts(component, new BraceletGenerator(),
                    out var instanced, out var instancedResult) || instancedResult is null)
            {
                foreach (var item in instanced) { ownedMeshes.Add(item.Mesh); ownedBreps.Add(item.Brep); }
                var failure = instancedResult is null
                    ? ("wristwear.geometry.invalid", "The bracelet geometry could not be built.")
                    : (FirstErrorCode(instancedResult.Issues), FirstErrorMessage(instancedResult.Issues));
                return Failure(request.DesignId!, component.ComponentId, ReadDocumentRevision(currentRevision),
                    failure.Item1, failure.Item2, instancedResult?.Issues);
            }

            instanceCount = instancedResult.Placements.Count;
            var expanded = new List<(WristwearPart, Mesh, Brep)>(instanced.Count);
            foreach (var item in instanced) { ownedMeshes.Add(item.Mesh); ownedBreps.Add(item.Brep); }
            foreach (var (part, mesh, brep, transform, index) in instanced)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ownedMeshes.Add(mesh); ownedBreps.Add(brep);
                var copy = brep.DuplicateBrep(); ownedBreps.Add(copy);
                if (!copy.Transform(transform))
                    return Failure(request.DesignId!, component.ComponentId, ReadDocumentRevision(currentRevision),
                        "wristwear.instance.transform_failed", "A bracelet instance placement failed; no document objects added.");
                var copyMesh = new Mesh(); ownedMeshes.Add(copyMesh);
                expanded.Add((part with { Label = part.Label + " " + (index + 1) }, copyMesh, copy));
            }
            parts = expanded;

            var issues = new List<GeometryValidationIssue>(instancedResult.Issues);
            geometry = new WristwearGenerationResult(component.ComponentId, true,
                instancedResult.SourceParts, issues.AsReadOnly(), BraceletGenerator.Version);
        }
        else
        {
            var generated = RhinoWristwearGeometryEngine.TryBuildBrepParts(component, _engine, out parts, out geometry);
            Own(parts);
            if (!generated || geometry is null)
            {
                var failed = geometry ?? WristwearGenerationResult.Failure(component.ComponentId,
                    "wristwear.geometry.invalid", "The wristwear geometry could not be built.");
                return Failure(request.DesignId!, component.ComponentId, ReadDocumentRevision(currentRevision),
                    FirstErrorCode(failed.Issues), FirstErrorMessage(failed.Issues), failed.Issues);
            }
        }
        cancellationToken.ThrowIfCancellationRequested();

        if (parts.Count == 0)
            return Failure(request.DesignId!, component.ComponentId, ReadDocumentRevision(currentRevision),
                "wristwear.geometry.empty", "The configuration produced no metal parts.");

        var transformed = TransformParts(parts, instanceCount);
        if (transformed is null)
            return Failure(request.DesignId!, component.ComponentId, ReadDocumentRevision(currentRevision),
                "wristwear.geometry.transform_failed",
                "A repeated unit could not be placed at its computed position.");

        if (!Workspace.NativeHostPreviewApproval.Review(document, transformed.Select(p => p.Brep), "Wristwear", parameterJson, cancellationToken, envelope.Deadline))
            return Failure(request.DesignId!, component.ComponentId, ReadDocumentRevision(currentRevision), "preview.cancelled_or_stale", "Geometry approval cancelled or document changed; nothing committed.");
        var priorRevision = currentRevision;
        var priorSequence = _revisions.GetCurrentSequence();
        var undoRecord = document.BeginUndoRecord(request.Operation == RhinoWristwearOperationKind.CreateWristwear
            ? "JJ-JEWEL-CAD create wristwear"
            : "JJ-JEWEL-CAD regenerate wristwear");
        if (undoRecord == 0)
            return Failure(request.DesignId!, component.ComponentId, ReadDocumentRevision(currentRevision),
                "rhino.undo.unavailable",
                "Rhino could not open an undo record; no wristwear geometry was changed.");

        var createdIds = new List<Guid>(transformed.Count);
        var completed = false;
        var cleanupFailed = false;
        Exception? undoFinalizationFailure = null;
        try
        {
            var fingerprintOfParameters = Fingerprint(parameterJson);
            for (var index = 0; index < transformed.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var attributes = CreateAttributes(request, parameters, parameterJson, fingerprintOfParameters,
                    transformed[index].Part, index, transformed.Count, instanceCount);
                var id = document.Objects.AddBrep(transformed[index].Brep, attributes);
                if (id == Guid.Empty)
                {
                    RollBackStaged(document, createdIds, out var rollbackFailed);
                    cleanupFailed = rollbackFailed;
                    return Failure(request.DesignId!, component.ComponentId,
                        ReadDocumentRevision(_revisions.GetRevision(document)),
                        cleanupFailed ? "wristwear.operation.partial_failure" : "wristwear.geometry.add_failed",
                        cleanupFailed
                            ? "Rhino rejected a wristwear part and could not remove the parts already added. " +
                              "Inspect the document before retrying."
                            : "Rhino rejected a validated wristwear part; the staged parts were removed and the " +
                              "previous geometry remains.");
                }
                createdIds.Add(id);
            }

            if (existing.Length > 0 && !Workspace.NativeComponentReplacement.TrySwap(document, existing, createdIds, out var swapUncertain))
            {
                RollBackStaged(document, createdIds, out var rollbackFailed);
                cleanupFailed = rollbackFailed || swapUncertain;
                return Failure(request.DesignId!, component.ComponentId,
                    ReadDocumentRevision(_revisions.GetRevision(document)),
                    cleanupFailed
                        ? "wristwear.regeneration.partial_failure"
                        : "wristwear.regeneration.replace_failed",
                    cleanupFailed
                        ? "Rhino could not remove the previous wristwear or the staged replacement. Inspect the " +
                          "document before any retry."
                        : "Stable-ID regeneration refused (including changed part count). Staged output removed and " +
                          "the last valid geometry remains.");
            }

            completed = true;
            RememberApproval(approvalId, fingerprint);
        }
        catch (OperationCanceledException)
        {
            RollBackStaged(document, createdIds, out var rollbackFailed);
            cleanupFailed = rollbackFailed;
            return Failure(request.DesignId!, component.ComponentId,
                ReadDocumentRevision(_revisions.GetRevision(document)),
                cleanupFailed ? "wristwear.cancellation.partial_failure" : "operation.canceled",
                cleanupFailed
                    ? "Cancellation arrived after Rhino created geometry and Rhino could not remove it. Inspect " +
                      "the document before any retry."
                    : "The wristwear operation was canceled before a committed geometry replacement.");
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException)
        {
            RollBackStaged(document, createdIds, out var rollbackFailed);
            cleanupFailed = rollbackFailed;
            return Failure(request.DesignId!, component.ComponentId,
                ReadDocumentRevision(_revisions.GetRevision(document)),
                cleanupFailed ? "wristwear.operation.partial_failure" : "wristwear.operation.failed",
                cleanupFailed
                    ? "Rhino reported a partial update that could not be rolled back. Inspect the document before " +
                      "retrying."
                    : "Rhino rejected the staged operation. The previous valid component was preserved.");
        }
        finally
        {
            try { document.EndUndoRecord(undoRecord); }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException)
            {
                undoFinalizationFailure = exception;
            }
        }

        _revisions.RecordChangeIfUnchanged(document, priorRevision, priorSequence,
            request.Operation == RhinoWristwearOperationKind.CreateWristwear
                ? "wristwear.created"
                : "wristwear.regenerated",
            createdIds.Select(id => id.ToString("D")), incrementsRevision: true);

        var resultRevision = _revisions.GetRevision(document);
        var resultingObjects = FindWristwearObjects(document, request.DesignId!, component.ComponentId);
        if (!completed || resultingObjects.Length != transformed.Count)
            return Failure(request.DesignId!, component.ComponentId, ReadDocumentRevision(resultRevision),
                "wristwear.operation.state_uncertain",
                "Rhino completed a write, but the resulting state could not be confirmed. Inspect Rhino before " +
                "retrying.");

        var summaries = new List<RhinoWristwearPartSummary>(resultingObjects.Length);
        foreach (var item in resultingObjects)
        {
            summaries.Add(new RhinoWristwearPartSummary(
                item.Attributes.GetUserString(PartLabelKey) ?? "Part",
                item.Attributes.GetUserString(PartKindKey) ?? "Band",
                item.Id.ToString("D"),
                ReadPersistedDouble(item, VolumeKey) ?? 0d,
                IsValidEditableSolid(item),
                string.Equals(item.Attributes.GetUserString(IsCavityKey), "1", StringComparison.Ordinal)));
        }
        summaries.Sort((left, right) => string.CompareOrdinal(left.Label, right.Label));

        var errors = new List<string>();
        var warnings = new List<string>();
        var diagnostics = new List<string>();
        foreach (var issue in geometry.Issues)
        {
            if (issue.Severity == GeometryValidationSeverity.Error) errors.Add($"{issue.Code}: {issue.Message}");
            else if (issue.Severity == GeometryValidationSeverity.Warning) warnings.Add($"{issue.Code}: {issue.Message}");
            else diagnostics.Add($"{issue.Code}: {issue.Message}");
        }
        foreach (var warning in parameters.Warnings) warnings.Add($"wristwear.limitation: {warning}");
        if (undoFinalizationFailure is not null)
            warnings.Add("rhino.undo.finalization_warning: Rhino created the geometry, but reported an undo-record " +
                         "finalization problem.");

        return new RhinoWristwearResult(
            true, request.DesignId!, component.ComponentId, ReadDocumentRevision(resultRevision), null,
            summaries.AsReadOnly(), errors.AsReadOnly(), warnings.AsReadOnly(), diagnostics.AsReadOnly(),
            instanceCount, geometry.MetalVolumeCubicMillimeters, geometry.VoidVolumeCubicMillimeters,
            RhinoWristwearGeometryEngine.EngineVersion);
        }
        finally
        {
            foreach (var mesh in ownedMeshes) mesh.Dispose();
            foreach (var brep in ownedBreps) brep.Dispose();
        }
    }

    /// <summary>
    /// A repeated unit is placed at its computed position. The engine already produced one Brep per placement in
    /// the instanced path, so this only groups them; it exists so a failure to place is a reported failure rather
    /// than a silently overlapping bracelet.
    /// </summary>
    private static IReadOnlyList<(WristwearPart Part, Mesh Mesh, Brep Brep)>? TransformParts(
        IReadOnlyList<(WristwearPart Part, Mesh Mesh, Brep Brep)> parts, int instanceCount)
    {
        if (parts.Count == 0) return null;
        var built = new List<(WristwearPart, Mesh, Brep)>(parts.Count);
        for (var index = 0; index < parts.Count; index++)
        {
            var part = parts[index];
            if (part.Brep is null || !part.Brep.IsValid || !part.Brep.IsSolid) return null;
            if (part.Brep.SolidOrientation == BrepSolidOrientation.Inward) part.Brep.Flip();
            if (part.Brep.SolidOrientation != BrepSolidOrientation.Outward) return null;
            if (instanceCount > 1)
            {
                // Label each repeated part so Rhino's object list is readable; the geometry is already placed.
                var suffix = index % instanceCount + 1;
                built.Add((part.Part with { Label = $"{part.Part.Label} {suffix}" }, part.Mesh, part.Brep));
            }
            else
            {
                built.Add(part);
            }
        }
        return built;
    }

    // ------------------------------------------------------------------ inspect / remove / simulate

    private RhinoWristwearResult Inspect(RhinoWristwearRequest request, string currentRevision,
        RhinoObject[] existing)
    {
        if (existing.Length == 0)
            return Failure(request.DesignId!, request.ComponentId ?? string.Empty,
                ReadDocumentRevision(currentRevision), "wristwear.geometry.missing",
                "No persisted wristwear geometry is associated with this design and component.");

        var summaries = new List<RhinoWristwearPartSummary>(existing.Length);
        var metal = 0d;
        var cavity = 0d;
        var warnings = new List<string>();
        var diagnostics = new List<string>();
        foreach (var item in existing)
        {
            var isCavity = string.Equals(item.Attributes.GetUserString(IsCavityKey), "1", StringComparison.Ordinal);
            var volume = ReadPersistedDouble(item, VolumeKey) ?? 0d;
            if (isCavity) cavity += volume; else metal += volume;
            if (!IsValidEditableSolid(item))
                warnings.Add($"wristwear.part.not_solid: '{item.Attributes.GetUserString(PartLabelKey)}' is not a " +
                             "valid closed solid any more.");
            summaries.Add(new RhinoWristwearPartSummary(
                item.Attributes.GetUserString(PartLabelKey) ?? "Part",
                item.Attributes.GetUserString(PartKindKey) ?? "Band",
                item.Id.ToString("D"), volume, IsValidEditableSolid(item), isCavity));
        }
        summaries.Sort((left, right) => string.CompareOrdinal(left.Label, right.Label));

        // The limitation text is reconstructed from the parameters, not from the previous run's warnings, so a
        // reopened design still states what the geometry is and is not.
        var parameters = ReadPersistedParameters(existing[0]);
        if (parameters is not null)
            foreach (var warning in parameters.Warnings) warnings.Add($"wristwear.limitation: {warning}");
        diagnostics.Add($"wristwear.inspect: {existing.Length} object(s) from component " +
                         $"'{request.ComponentId}' of design '{request.DesignId}'.");

        return new RhinoWristwearResult(true, request.DesignId!, request.ComponentId ?? string.Empty,
            ReadDocumentRevision(currentRevision), null, summaries.AsReadOnly(), Array.Empty<string>(),
            warnings.AsReadOnly(), diagnostics.AsReadOnly(),
            ReadPersistedInt(existing[0], InstanceCountKey) ?? 1, metal, cavity,
            RhinoWristwearGeometryEngine.EngineVersion);
    }

    private RhinoWristwearResult Remove(
        IpcEnvelope<RhinoToolRequest> envelope, RhinoWristwearRequest request, RhinoDoc document,
        string currentRevision, RhinoObject[] existing)
    {
        var approvalId = request.ApprovalId!;
        var fingerprint = ApprovalFingerprint(envelope, request, currentRevision);
        if (WasApprovalUsed(approvalId, fingerprint))
            return Failure(request.DesignId!, request.ComponentId ?? string.Empty,
                ReadDocumentRevision(currentRevision), "wristwear.approval.replayed",
                "This approval identifier was already used for a different wristwear operation.");
        if (existing.Length == 0)
            return Failure(request.DesignId!, request.ComponentId ?? string.Empty,
                ReadDocumentRevision(currentRevision), "wristwear.geometry.missing",
                "There is no wristwear geometry to remove for this design and component.");

        var priorRevision = currentRevision;
        var priorSequence = _revisions.GetCurrentSequence();
        var undoRecord = document.BeginUndoRecord("JJ-JEWEL-CAD remove wristwear");
        if (undoRecord == 0)
            return Failure(request.DesignId!, request.ComponentId ?? string.Empty,
                ReadDocumentRevision(currentRevision), "rhino.undo.unavailable",
                "Rhino could not open an undo record; no wristwear geometry was removed.");

        var removed = new List<string>(existing.Length);
        try
        {
            if (!DeleteAll(document, existing))
                return Failure(request.DesignId!, request.ComponentId ?? string.Empty,
                    ReadDocumentRevision(_revisions.GetRevision(document)), "wristwear.remove.failed",
                    "Rhino could not remove the wristwear geometry. Some objects may remain; inspect the document.");
            foreach (var item in existing) removed.Add(item.Id.ToString("D"));
            RememberApproval(approvalId, fingerprint);
        }
        finally
        {
            try { document.EndUndoRecord(undoRecord); }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException)
            {
                _ = exception;
            }
        }

        _revisions.RecordChangeIfUnchanged(document, priorRevision, priorSequence, "wristwear.removed",
            removed, incrementsRevision: true);
        return new RhinoWristwearResult(true, request.DesignId!, request.ComponentId ?? string.Empty,
            ReadDocumentRevision(_revisions.GetRevision(document)), null,
            Array.Empty<RhinoWristwearPartSummary>(), Array.Empty<string>(), Array.Empty<string>(),
            new[] { $"wristwear.removed: {removed.Count} object(s) removed." }, 0, 0d, 0d,
            RhinoWristwearGeometryEngine.EngineVersion);
    }

    /// <summary>
    /// Runs the opening sweep and reports clearance. It never writes geometry: a simulation of motion is not a
    /// document change, and pretending otherwise would let an "opened" state overwrite a closed design.
    /// </summary>
    private RhinoWristwearResult Simulate(RhinoWristwearRequest request, RhinoDoc document, string currentRevision)
    {
        var parameters = request.Parameters!;
        if (!parameters.HasHinge)
            return Failure(request.DesignId!, request.ComponentId!, ReadDocumentRevision(currentRevision),
                "wristwear.simulation.no_hinge",
                "An opening simulation needs a hinge; this component has none.");

        HingeParameters hinge;
        try
        {
            hinge = RhinoWristwearGeometryEngine.ToHinge(parameters);
        }
        catch (DomainValidationException exception)
        {
            return Failure(request.DesignId!, request.ComponentId!, ReadDocumentRevision(currentRevision),
                "wristwear.simulation.parameters", exception.Message);
        }

        var axisRadius = parameters.InnerDiameterMillimeters * 0.5d + parameters.ThicknessMillimeters * 0.5d;
        var issues = _engine.SimulateOpening(
            new WristwearComponent(request.ComponentId!, "hinge sweep", WristwearComponentRole.Hinge, hinge),
            parameters.ThicknessMillimeters, axisRadius);

        var warnings = new List<string>();
        var diagnostics = new List<string>();
        foreach (var issue in issues)
        {
            if (issue.Severity == GeometryValidationSeverity.Error)
                return Failure(request.DesignId!, request.ComponentId!, ReadDocumentRevision(currentRevision),
                    issue.Code, issue.Message, issues);
            if (issue.Severity == GeometryValidationSeverity.Warning) warnings.Add($"{issue.Code}: {issue.Message}");
            else diagnostics.Add($"{issue.Code}: {issue.Message}");
        }
        warnings.Add("wristwear.simulation.disclaimer: This is a geometric opening sweep at sampled angles. It is " +
                     "not a mechanical performance certification: no load, wear, fatigue, tolerance stack-up or " +
                     "safety claim follows from it.");

        return new RhinoWristwearResult(true, request.DesignId!, request.ComponentId!,
            ReadDocumentRevision(currentRevision), null, Array.Empty<RhinoWristwearPartSummary>(),
            Array.Empty<string>(), warnings.AsReadOnly(), diagnostics.AsReadOnly(), 0, 0d, 0d,
            RhinoWristwearGeometryEngine.EngineVersion);
    }

    // ------------------------------------------------------------------ document plumbing

    private RhinoObject[] FindWristwearObjects(RhinoDoc document, string designId, string? componentId)
    {
        var found = new List<RhinoObject>();
        var settings = new ObjectEnumeratorSettings
        {
            NormalObjects = true,
            LockedObjects = false,
            HiddenObjects = false,
            ObjectTypeFilter = ObjectType.Brep
        };
        foreach (var item in document.Objects.GetObjectList(settings))
        {
            if (item is null) continue;
            if (!string.Equals(item.Attributes.GetUserString(ManagedKey), "wristwear", StringComparison.Ordinal))
                continue;
            if (!string.Equals(item.Attributes.GetUserString(DesignIdKey), designId, StringComparison.Ordinal))
                continue;
            if (componentId is not null &&
                !string.Equals(item.Attributes.GetUserString(ComponentIdKey), componentId, StringComparison.Ordinal))
                continue;
            found.Add(item);
        }
        found.Sort((left, right) =>
            (ReadPersistedInt(left, PartIndexKey) ?? 0).CompareTo(ReadPersistedInt(right, PartIndexKey) ?? 0));
        return found.ToArray();
    }

    private ObjectAttributes CreateAttributes(RhinoWristwearRequest request, RhinoWristwearParameters parameters,
        string parameterJson, string fingerprintOfParameters, WristwearPart part, int index, int count,
        int instanceCount)
    {
        var attributes = new ObjectAttributes();
        attributes.SetUserString(ManagedKey, "wristwear");
        attributes.SetUserString(DesignIdKey, request.DesignId!);
        attributes.SetUserString(ComponentIdKey, part.ComponentId);
        attributes.SetUserString(CategoryKey, parameters.Category.ToString());
        attributes.SetUserString(StyleKey, $"{parameters.Style}/{parameters.Profile}");
        attributes.SetUserString(SchemaVersionKey, ComponentSchemaVersion.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString(ParameterJsonKey, parameterJson);
        attributes.SetUserString(ParameterFingerprintKey, fingerprintOfParameters);
        attributes.SetUserString(VolumeKey,
            part.VolumeCubicMillimeters.ToString("R", CultureInfo.InvariantCulture));
        attributes.SetUserString(CavityKey, "0");
        attributes.SetUserString(PartIndexKey, index.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString(PartLabelKey, part.Label);
        attributes.SetUserString(PartKindKey, part.Kind.ToString());
        attributes.SetUserString(IsCavityKey, part.IsVoid ? "1" : "0");
        attributes.SetUserString(InstanceCountKey, instanceCount.ToString(CultureInfo.InvariantCulture));
        attributes.Name = RhinoWristwearGeometryEngine.ObjectName(request.DesignId!, part.ComponentId, part);
        return attributes;
    }

    private static bool DeleteAll(RhinoDoc document, RhinoObject[] existing)
    {
        var failed = false;
        foreach (var item in existing)
        {
            if (item is null) continue;
            if (!string.Equals(item.Attributes.GetUserString(ManagedKey), "wristwear", StringComparison.Ordinal))
            {
                failed = true;
                continue;
            }
            if (!document.Objects.Delete(item, true)) failed = true;
        }
        return !failed;
    }

    private static void RollBackStaged(RhinoDoc document, List<Guid> createdIds, out bool failed)
    {
        failed = false;
        foreach (var id in createdIds)
        {
            var item = document.Objects.FindId(id);
            if (item is null) continue;
            try
            {
                if (!document.Objects.Delete(item, true)) failed = true;
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                failed = true;
            }
        }
    }

    private static bool IsValidEditableSolid(RhinoObject item)
    {
        if (item?.Geometry is not Brep brep) return false;
        return brep.IsValid && brep.IsSolid;
    }

    private static string ApprovalFingerprint(IpcEnvelope<RhinoToolRequest> envelope,
        RhinoWristwearRequest request, string revision)
    {
        var builder = new StringBuilder(256);
        builder.Append(request.Operation).Append('|')
            .Append(request.DesignId ?? string.Empty).Append('|')
            .Append(request.ComponentId ?? string.Empty).Append('|')
            .Append(envelope.Payload.Wristwear?.Parameters?.Describe() ?? string.Empty).Append('|')
            .Append(revision);
        return Fingerprint(builder.ToString());
    }

    private static string Fingerprint(string text)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
        var builder = new StringBuilder(hash.Length * 2);
        foreach (var value in hash) builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
        return builder.ToString();
    }

    private bool WasApprovalUsed(string approvalId, string fingerprint)
    {
        return _approvalFingerprints.TryGetValue(approvalId, out var existing) &&
               !string.Equals(existing, fingerprint, StringComparison.Ordinal);
    }

    private void RememberApproval(string approvalId, string fingerprint)
    {
        if (_approvalFingerprints.ContainsKey(approvalId)) return;
        _approvalFingerprints[approvalId] = fingerprint;
        _approvalOrder.AddLast(approvalId);
        while (_approvalOrder.Count > MaximumRememberedApprovals)
        {
            var oldest = _approvalOrder.First;
            if (oldest is null) break;
            _approvalOrder.RemoveFirst();
            _approvalFingerprints.Remove(oldest.Value);
        }
    }

    private static string? SerializeParameters(RhinoWristwearParameters parameters)
    {
        try
        {
            return JsonSerializer.Serialize(parameters, JsonOptions);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private static RhinoWristwearParameters? ReadPersistedParameters(RhinoObject item)
    {
        var json = item.Attributes.GetUserString(ParameterJsonKey);
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<RhinoWristwearParameters>(json, JsonOptions);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private static double? ReadPersistedDouble(RhinoObject item, string key)
    {
        var text = item.Attributes.GetUserString(key);
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static int? ReadPersistedInt(RhinoObject item, string key)
    {
        var text = item.Attributes.GetUserString(key);
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static string FirstErrorCode(IReadOnlyList<GeometryValidationIssue> issues)
    {
        foreach (var issue in issues)
            if (issue.Severity == GeometryValidationSeverity.Error) return issue.Code;
        return "wristwear.geometry.invalid";
    }

    private static string FirstErrorMessage(IReadOnlyList<GeometryValidationIssue> issues)
    {
        foreach (var issue in issues)
            if (issue.Severity == GeometryValidationSeverity.Error) return issue.Message;
        return "The wristwear geometry could not be built.";
    }

    private static string ReadDocumentRevision(string revision) => revision;

    private static RhinoWristwearResult Failure(string designId, string componentId, string revision,
        string code, string message, IReadOnlyList<GeometryValidationIssue>? issues = null)
    {
        var errors = new List<string> { $"{code}: {message}" };
        var warnings = new List<string>();
        var diagnostics = new List<string>();
        if (issues is not null)
        {
            foreach (var issue in issues)
            {
                if (issue.Severity == GeometryValidationSeverity.Error)
                {
                    var line = $"{issue.Code}: {issue.Message}";
                    if (!errors.Contains(line)) errors.Add(line);
                }
                else if (issue.Severity == GeometryValidationSeverity.Warning) warnings.Add($"{issue.Code}: {issue.Message}");
                else diagnostics.Add($"{issue.Code}: {issue.Message}");
            }
        }
        return new RhinoWristwearResult(false, designId, componentId, ParseRevision(revision), code,
            Array.Empty<RhinoWristwearPartSummary>(), errors.AsReadOnly(), warnings.AsReadOnly(),
            diagnostics.AsReadOnly(), 0, 0d, 0d, RhinoWristwearGeometryEngine.EngineVersion);
    }

    private static int ParseRevision(string revision) =>
        int.TryParse(revision, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;
}
