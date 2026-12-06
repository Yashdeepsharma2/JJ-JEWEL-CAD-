using System.Globalization;
using System.Security.Cryptography;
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
/// Creates, inspects, regenerates and removes parametric ornament solids in a live Rhino document. Mirrors the setting,
/// gemstone and ring-design service guarantees: document/revision binding, one-time approval replay protection, managed
/// object identity checks, staged add plus replace with rollback, an undo record, a post-condition check, and user-string
/// persistence so a design survives a Rhino restart.
/// </summary>
internal sealed class RhinoOrnamentCommandService
{
    private const int MaximumRememberedApprovals = 1024;
    private const string ManagedKey = "JJ.JewelCad.Managed";
    private const string DesignIdKey = "JJ.JewelCad.DesignId";
    private const string ComponentIdKey = "JJ.JewelCad.ComponentId";
    private const string OrnamentIdKey = "JJ.JewelCad.OrnamentId";
    private const string CategoryKey = "JJ.JewelCad.Category";
    private const string DisplayNameKey = "JJ.JewelCad.DisplayName";
    private const string SchemaVersionKey = "JJ.JewelCad.SchemaVersion";
    private const string ParameterVersionKey = "JJ.JewelCad.ParameterVersion";
    private const string ParameterJsonKey = "JJ.JewelCad.Parameters";
    private const string ParameterFingerprintKey = "JJ.JewelCad.ParameterFingerprint";
    private const string VolumeKey = "JJ.JewelCad.VolumeCubicMillimeters";
    private const string PartIndexKey = "JJ.JewelCad.PartIndex";
    private const string PartLabelKey = "JJ.JewelCad.PartLabel";
    private const string InstanceCountKey = "JJ.JewelCad.InstanceCount";
    private const int ComponentSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 32,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false
    };

    private readonly DocumentRevisionTracker _revisions;
    private readonly OrnamentComponentManager _components;
    private readonly LinkedList<string> _approvalOrder = new();
    private readonly Dictionary<string, string> _approvalFingerprints = new(StringComparer.Ordinal);

    public RhinoOrnamentCommandService(DocumentRevisionTracker revisions, OrnamentComponentManager? components = null)
    {
        _revisions = revisions ?? throw new ArgumentNullException(nameof(revisions));
        _components = components ?? new OrnamentComponentManager(OrnamentEngine.CreateDefault());
    }

    public RhinoOrnamentResult Execute(
        IpcEnvelope<RhinoToolRequest> envelope, RhinoDoc document, CancellationToken cancellationToken)
    {
        if (envelope is null) throw new ArgumentNullException(nameof(envelope));
        if (document is null) throw new ArgumentNullException(nameof(document));
        cancellationToken.ThrowIfCancellationRequested();
        var owned = new List<(Mesh Mesh, Brep Brep)>();
        void Own(IReadOnlyList<(OrnamentPart Part, Mesh Mesh, Brep Brep)> values)
        { foreach (var item in values) owned.Add((item.Mesh, item.Brep)); }
        try
        {
        var request = envelope.Payload.Ornament;
        if (request is null)
            return Failure(string.Empty, 0, "ipc.payload.shape", "No ornament payload was supplied.");

        var validation = request.Validate();
        if (validation is not null)
            return Failure(request.OrnamentId ?? string.Empty, 0, "ornament.request.invalid", validation);

        var currentRevision = _revisions.GetRevision(document);
        if (!string.Equals(envelope.DocumentRevision, currentRevision, StringComparison.Ordinal))
            return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision),
                "document.revision.stale",
                "The request was built against a different document revision; refresh the design and retry.");

        if (request.DocumentId != document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture))
            return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision), "approval.document.mismatch", "Ornament targets a different document.");
        var existing = FindOrnamentObjects(document, request.OrnamentId!);
        if (request.Operation == RhinoOrnamentOperationKind.CreateOrnament && existing.Length != 0)
            return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision), "ornament.already_exists", "Create cannot overwrite an existing ornament.");
        if (request.Operation == RhinoOrnamentOperationKind.RegenerateOrnament && existing.Length == 0)
            return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision), "ornament.missing", "Regeneration requires existing managed geometry.");
        if (existing.Any(o => o.Attributes.GetUserString(ManagedKey) != "1" ||
            o.Attributes.GetUserString(DesignIdKey) != request.DesignId || o.Attributes.GetUserString(ComponentIdKey) != request.ComponentId ||
            o.IsLocked || o.IsHidden || o.IsReference))
            return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision), "ornament.identity.mismatch", "Existing ornament identity/editability does not match the request.");
        var operation = request.Operation;

        if (operation == RhinoOrnamentOperationKind.InspectOrnament)
            return Inspect(request, currentRevision, existing);

        if (operation == RhinoOrnamentOperationKind.RemoveOrnament)
            return Remove(envelope, request, document, currentRevision, existing);

        // Create and regenerate share the staged replacement path.
        var componentId = request.ComponentId!;
        OrnamentComponent component;
        try
        {
            component = RhinoOrnamentGeometryEngine.ToComponent(request.OrnamentParameters!, componentId);
        }
        catch (DomainValidationException exception)
        {
            return Failure(request.OrnamentId!,
                ReadDocumentRevision(currentRevision), "ornament.parameters.invalid", exception.Message);
        }

        // Reuse the persisted component id when regenerating so the design's ids stay stable.
        if (operation == RhinoOrnamentOperationKind.RegenerateOrnament && existing.Length > 0)
        {
            var storedId = existing[0].Attributes.GetUserString(ComponentIdKey);
            if (!string.IsNullOrWhiteSpace(storedId) && !string.Equals(storedId, componentId, StringComparison.Ordinal))
                return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision),
                    "ornament.identity.mismatch",
                    "The persisted ornament was created for a different component; refusing to overwrite it.");
        }

        var approvalId = request.ApprovalId!;
        var fingerprint = ApprovalFingerprint(envelope, request, currentRevision);
        if (WasApprovalUsed(approvalId, fingerprint))
            return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision),
                "ornament.approval.replayed",
                "This approval identifier was already used for a different ornament operation.");

        var parameterJson = SerializeParameters(request.OrnamentParameters!);
        if (parameterJson is null)
            return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision),
                "ornament.parameters.persistence_failed",
                "The ornament parameters could not be serialized for in-document persistence.");

        // Chain ornaments take the instanced path so a long chain does not generate hundreds of independent solids.
        IReadOnlyList<(OrnamentPart Part, Mesh Mesh, Brep Brep)> parts;
        OrnamentGenerationResult? geometry;
        var instanceCount = 1;
        if (component.Configuration is NecklaceConfiguration &&
            _components.Engine.Generators.FirstOrDefault(g => g is NecklaceGenerator) is NecklaceGenerator necklaceGenerator)
        {
            if (!RhinoOrnamentGeometryEngine.TryBuildInstancedParts(component, necklaceGenerator, out parts, out var instanced) ||
                instanced is null)
            {
                Own(parts);
                var failedResult = instanced?.Result
                    ?? OrnamentGenerationResult.Failure(component.ComponentId, "ornament.geometry.invalid",
                        "The chain geometry could not be built.");
                return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision),
                    FirstErrorCode(failedResult), FirstErrorMessage(failedResult), failedResult.Issues);
            }
            Own(parts);
            instanceCount = instanced.Placements.Count;
            geometry = instanced.Result;
            // Materialise each placement as its own part so Rhino receives real, individually editable solids.
            var expanded = new List<(OrnamentPart, Mesh, Brep)>(instanceCount * parts.Count);
            for (var index = 0; index < instanceCount; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var placement = instanced.Placements[index];
                foreach (var (part, _, brep) in parts)
                {
                    var transform = Transform.PlaneToPlane(
                        Plane.WorldXY,
                        new Plane(
                            new Point3d(placement.XMillimeters, placement.YMillimeters, placement.ZMillimeters),
                            new Vector3d(Math.Cos(placement.RotationRadians), Math.Sin(placement.RotationRadians), 0d),
                            new Vector3d(-Math.Sin(placement.RotationRadians), Math.Cos(placement.RotationRadians), 0d)));
                    var copy = brep.DuplicateBrep();
                    var instanceMesh = new Mesh(); owned.Add((instanceMesh, copy));
                    if (!copy.Transform(transform))
                    {
                        return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision),
                            "ornament.geometry.transform_failed",
                            $"Chain instance {index + 1} could not be placed in the document.");
                    }
                    expanded.Add((part with { Label = $"{part.Label} {index + 1}" }, instanceMesh, copy));
                }
            }
            parts = expanded;
        }
        else
        {
            var generated = RhinoOrnamentGeometryEngine.TryBuildBrepParts(component, _components.Engine, out parts, out geometry);
            Own(parts);
            if (!generated || geometry is null)
            {
                var failed = geometry ?? OrnamentGenerationResult.Failure(component.ComponentId,
                    "ornament.geometry.invalid", "The ornament geometry could not be built.");
                return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision),
                    FirstErrorCode(failed), FirstErrorMessage(failed), failed.Issues);
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (parts.Count > RhinoOrnamentResult.MaximumParts)
            return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision), "ornament.parts.budget", "Part count exceeds the supported result budget; no geometry added.");

        if (parts.Count == 0)
            return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision),
                "ornament.geometry.empty", "The configuration produced no metal parts.");

        if (!Workspace.NativeHostPreviewApproval.Review(document, parts.Select(p => p.Brep), "Ornament", parameterJson, cancellationToken, envelope.Deadline))
            return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision), "preview.cancelled_or_stale", "Geometry approval cancelled or document changed; nothing committed.");
        var priorRevision = currentRevision;
        var priorSequence = _revisions.GetCurrentSequence();
        var undoRecord = document.BeginUndoRecord(operation == RhinoOrnamentOperationKind.CreateOrnament
            ? "JJ-JEWEL-CAD create ornament"
            : "JJ-JEWEL-CAD regenerate ornament");
        if (undoRecord == 0)
            return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision),
                "rhino.undo.unavailable", "Rhino could not open an undo record; no ornament geometry was changed.");

        var createdIds = new List<Guid>(parts.Count);
        var completed = false;
        var cleanupFailed = false;
        Exception? undoFinalizationFailure = null;
        try
        {
            var fingerprintOfParameters = Fingerprint(parameterJson);
            for (var index = 0; index < parts.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var attributes = CreateAttributes(request, parameterJson, fingerprintOfParameters,
                    parts[index].Part, index, parts.Count, instanceCount);
                var id = document.Objects.AddBrep(parts[index].Brep, attributes);
                if (id == Guid.Empty)
                {
                    RollBackStaged(document, createdIds, out var rollbackFailed);
                    cleanupFailed = rollbackFailed;
                    return Failure(request.OrnamentId!, ReadDocumentRevision(_revisions.GetRevision(document)),
                        cleanupFailed ? "ornament.operation.partial_failure" : "ornament.geometry.add_failed",
                        cleanupFailed
                            ? "Rhino rejected an ornament part and could not remove the parts already added. Inspect the document before retrying."
                            : "Rhino rejected a validated ornament part; the staged parts were removed and existing geometry remains.");
                }
                createdIds.Add(id);
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (existing.Length > 0 && !Workspace.NativeComponentReplacement.TrySwap(document, existing, createdIds, out var swapUncertain))
            {
                RollBackStaged(document, createdIds, out var rollbackFailed);
                cleanupFailed = rollbackFailed || swapUncertain;
                return Failure(request.OrnamentId!, ReadDocumentRevision(_revisions.GetRevision(document)),
                    cleanupFailed ? "ornament.regeneration.partial_failure" : "ornament.regeneration.replace_failed",
                    cleanupFailed
                        ? "Rhino could not remove the previous ornament or the staged replacement. Inspect the document before any retry."
                        : "Stable-ID regeneration refused (including changed part count). Staged output removed and original geometry restored.");
            }

            completed = true;
            RememberApproval(approvalId, fingerprint);
        }
        catch (OperationCanceledException)
        {
            RollBackStaged(document, createdIds, out var rollbackFailed);
            cleanupFailed = rollbackFailed;
            return Failure(request.OrnamentId!, ReadDocumentRevision(_revisions.GetRevision(document)),
                cleanupFailed ? "ornament.cancellation.partial_failure" : "operation.canceled",
                cleanupFailed
                    ? "Cancellation arrived after Rhino created ornament geometry and Rhino could not remove it. Inspect the document before any retry."
                    : "The ornament operation was canceled before a committed geometry replacement.");
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException)
        {
            RollBackStaged(document, createdIds, out var rollbackFailed);
            cleanupFailed = rollbackFailed;
            return Failure(request.OrnamentId!, ReadDocumentRevision(_revisions.GetRevision(document)),
                cleanupFailed ? "ornament.operation.partial_failure" : "ornament.operation.failed",
                cleanupFailed
                    ? "Rhino reported a partial ornament update that could not be rolled back. Inspect the document before retrying."
                    : "Rhino rejected the staged ornament operation. The previous valid component was preserved.");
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
            operation == RhinoOrnamentOperationKind.CreateOrnament ? "ornament.created" : "ornament.regenerated",
            createdIds.Select(id => id.ToString("D")), incrementsRevision: true);

        var resultRevision = _revisions.GetRevision(document);
        var resultingObjects = FindOrnamentObjects(document, request.OrnamentId!);
        if (!completed || resultingObjects.Length != parts.Count)
            return Failure(request.OrnamentId!, ReadDocumentRevision(resultRevision),
                "ornament.operation.state_uncertain",
                "Rhino completed a write, but the resulting ornament state could not be confirmed. Inspect Rhino before retrying.");

        var summaries = new List<RhinoOrnamentPartSummary>(resultingObjects.Length);
        foreach (var item in resultingObjects)
        {
            summaries.Add(new RhinoOrnamentPartSummary(
                item.Attributes.GetUserString(PartLabelKey) ?? "Part",
                item.Attributes.GetUserString(CategoryKey) ?? "Ornament",
                item.Id.ToString("D"),
                ReadPersistedVolume(item) ?? 0d,
                IsValidEditableSolid(item)));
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
        if (undoFinalizationFailure is not null)
            warnings.Add("rhino.undo.finalization_warning: Rhino created the ornament, but reported an undo-record finalization problem.");

        return new RhinoOrnamentResult(
            true, request.OrnamentId!, ReadDocumentRevision(resultRevision), null,
            summaries.AsReadOnly(), errors.AsReadOnly(), warnings.AsReadOnly(), diagnostics.AsReadOnly(),
            instanceCount, geometry.MetalVolumeCubicMillimeters, RhinoOrnamentGeometryEngine.EngineVersion);
        }
        finally { foreach (var item in owned) { item.Mesh.Dispose(); item.Brep.Dispose(); } }
    }

    private RhinoOrnamentResult Inspect(RhinoOrnamentRequest request, string currentRevision, RhinoObject[] existing)
    {
        if (existing.Length == 0)
            return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision), "component.geometry.missing",
                "No persisted ornament geometry is associated with this ornament identifier.");

        var parts = new List<RhinoOrnamentPartSummary>(existing.Length);
        foreach (var item in existing)
        {
            parts.Add(new RhinoOrnamentPartSummary(
                item.Attributes.GetUserString(PartLabelKey) ?? "Part",
                item.Attributes.GetUserString(CategoryKey) ?? "Ornament",
                item.Id.ToString("D"),
                ReadPersistedVolume(item) ?? 0d,
                IsValidEditableSolid(item)));
        }
        parts.Sort((left, right) => string.CompareOrdinal(left.Label, right.Label));

        var diagnostics = new List<string>();
        var storedComponent = existing[0].Attributes.GetUserString(ComponentIdKey);
        diagnostics.Add(storedComponent is null
            ? "ornament.component.link_missing: The persisted parts do not carry a component link."
            : $"ornament.component.link: All parts are linked to component '{storedComponent}'.");
        var instanceCount = int.TryParse(existing[0].Attributes.GetUserString(InstanceCountKey),
            NumberStyles.Integer, CultureInfo.InvariantCulture, out var instances) ? instances : 1;

        return new RhinoOrnamentResult(true, request.OrnamentId!, ReadDocumentRevision(currentRevision), null,
            parts.AsReadOnly(), Array.Empty<string>(), Array.Empty<string>(), diagnostics.AsReadOnly(),
            instanceCount, existing.Sum(item => ReadPersistedVolume(item) ?? 0d),
            RhinoOrnamentGeometryEngine.EngineVersion);
    }

    private RhinoOrnamentResult Remove(
        IpcEnvelope<RhinoToolRequest> envelope, RhinoOrnamentRequest request, RhinoDoc document,
        string currentRevision, RhinoObject[] existing)
    {
        if (existing.Length == 0)
            return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision), "component.geometry.missing",
                "No ornament geometry exists to remove.");

        var approvalId = request.ApprovalId!;
        var fingerprint = ApprovalFingerprint(envelope, request, currentRevision);
        if (WasApprovalUsed(approvalId, fingerprint))
            return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision), "ornament.approval.replayed",
                "This approval identifier was already used for a different ornament operation.");

        var priorSequence = _revisions.GetCurrentSequence();
        var undoRecord = document.BeginUndoRecord("JJ-JEWEL-CAD remove ornament");
        if (undoRecord == 0)
            return Failure(request.OrnamentId!, ReadDocumentRevision(currentRevision), "rhino.undo.unavailable",
                "Rhino could not open an undo record; no ornament geometry was removed.");
        var removed = false;
        try
        {
            removed = DeleteAll(document, existing);
            if (removed) RememberApproval(approvalId, fingerprint);
        }
        finally
        {
            try { document.EndUndoRecord(undoRecord); }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException)
            {
                _ = exception;
            }
        }

        if (!removed)
            return Failure(request.OrnamentId!, ReadDocumentRevision(_revisions.GetRevision(document)),
                "ornament.remove.failed", "Rhino could not remove every ornament part; inspect the document.");

        _revisions.RecordChangeIfUnchanged(document, currentRevision, priorSequence, "ornament.removed",
            existing.Select(item => item.Id.ToString("D")), incrementsRevision: true);
        return new RhinoOrnamentResult(true, request.OrnamentId!, ReadDocumentRevision(_revisions.GetRevision(document)), null,
            Array.Empty<RhinoOrnamentPartSummary>(), Array.Empty<string>(), Array.Empty<string>(),
            new[] { "ornament.removed: All ornament parts were removed from the document." },
            0, 0d, RhinoOrnamentGeometryEngine.EngineVersion);
    }

    private static ObjectAttributes CreateAttributes(
        RhinoOrnamentRequest request, string parameterJson, string fingerprint,
        OrnamentPart part, int index, int total, int instanceCount)
    {
        var attributes = new ObjectAttributes
        {
            Name = $"{request.OrnamentParameters!.DisplayName} - {part.Label}"
        };
        attributes.SetUserString(ManagedKey, "1");
        attributes.SetUserString(DesignIdKey, request.DesignId);
        attributes.SetUserString(ComponentIdKey, request.ComponentId);
        attributes.SetUserString(OrnamentIdKey, request.OrnamentId);
        attributes.SetUserString(CategoryKey, request.OrnamentParameters.Category.ToString());
        attributes.SetUserString(DisplayNameKey, request.OrnamentParameters.DisplayName);
        attributes.SetUserString(SchemaVersionKey, ComponentSchemaVersion.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString(ParameterVersionKey, request.OrnamentParameters.ParameterVersion.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString(ParameterJsonKey, parameterJson);
        attributes.SetUserString(ParameterFingerprintKey, fingerprint);
        attributes.SetUserString(VolumeKey, part.VolumeCubicMillimeters.ToString("R", CultureInfo.InvariantCulture));
        attributes.SetUserString(PartIndexKey, index.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString(PartLabelKey, part.Label);
        attributes.SetUserString(InstanceCountKey, instanceCount.ToString(CultureInfo.InvariantCulture));
        _ = total;
        return attributes;
    }

    private static string ApprovalFingerprint(IpcEnvelope<RhinoToolRequest> envelope, RhinoOrnamentRequest request, string revision)
    {
        var text = string.Join("|", envelope.RequestId, envelope.CorrelationId, envelope.Operation,
            request.OrnamentId, request.ComponentId, request.DocumentId, revision);
        return Fingerprint(text);
    }

    private static string Fingerprint(string text)
    {
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
        var builder = new StringBuilder(bytes.Length * 2);
        foreach (var value in bytes) builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
        return builder.ToString();
    }

    private bool WasApprovalUsed(string approvalId, string fingerprint) =>
        _approvalFingerprints.TryGetValue(approvalId, out var stored) &&
        string.Equals(stored, fingerprint, StringComparison.Ordinal);

    private void RememberApproval(string approvalId, string fingerprint)
    {
        if (!_approvalFingerprints.ContainsKey(approvalId)) _approvalOrder.AddLast(approvalId);
        _approvalFingerprints[approvalId] = fingerprint;
        while (_approvalOrder.Count > MaximumRememberedApprovals)
        {
            var oldest = _approvalOrder.First!.Value;
            _approvalOrder.RemoveFirst();
            _approvalFingerprints.Remove(oldest);
        }
    }

    private static string? SerializeParameters(RhinoOrnamentParameters parameters)
    {
        try
        {
            var json = JsonSerializer.Serialize(parameters, JsonOptions);
            return json.Length > 524_288 ? null : json;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private static RhinoObject[] FindOrnamentObjects(RhinoDoc document, string ornamentId)
    {
        var matches = new List<RhinoObject>();
        foreach (var item in document.Objects)
        {
            if (item is null || item.IsDeleted) continue;
            if (item.Attributes.GetUserString(ManagedKey) != "1") continue;
            if (!string.Equals(item.Attributes.GetUserString(OrnamentIdKey), ornamentId, StringComparison.Ordinal)) continue;
            matches.Add(item);
        }
        return matches.ToArray();
    }

    private static bool DeleteAll(RhinoDoc document, RhinoObject[] existing)
    {
        var failed = false;
        foreach (var item in existing)
        {
            if (item is null || item.IsDeleted) continue;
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
            if (item is null || item.IsDeleted) continue;
            if (!document.Objects.Delete(item, true)) failed = true;
        }
        createdIds.Clear();
    }

    private static bool IsValidEditableSolid(RhinoObject item) =>
        item.IsSelectable() && item.Geometry is Brep brep && brep.IsValid && brep.IsSolid;

    private static double? ReadPersistedVolume(RhinoObject item)
    {
        var text = item.Attributes.GetUserString(VolumeKey);
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var volume) && volume >= 0d
            ? volume
            : (double?)null;
    }

    private static int ReadDocumentRevision(string revision) =>
        int.TryParse(revision?.Split(':').LastOrDefault(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            && value >= 0 ? value : 0;

    private static string FirstErrorCode(OrnamentGenerationResult result) =>
        result.Issues.FirstOrDefault(issue => issue.Severity == GeometryValidationSeverity.Error)?.Code
        ?? "ornament.geometry.invalid";

    private static string FirstErrorMessage(OrnamentGenerationResult result) =>
        result.Issues.FirstOrDefault(issue => issue.Severity == GeometryValidationSeverity.Error)?.Message
        ?? "The ornament geometry could not be built.";

    private static RhinoOrnamentResult Failure(string ornamentId, int revision, string code, string message) =>
        new(false, ornamentId, revision, code, Array.Empty<RhinoOrnamentPartSummary>(),
            new[] { $"{code}: {message}" }, Array.Empty<string>(), Array.Empty<string>(), 0, 0d,
            RhinoOrnamentGeometryEngine.EngineVersion);

    private static RhinoOrnamentResult Failure(
        string ornamentId, int revision, string code, string message, IReadOnlyList<GeometryValidationIssue> issues)
    {
        var errors = new List<string> { $"{code}: {message}" };
        foreach (var issue in issues)
            if (issue.Severity == GeometryValidationSeverity.Error) errors.Add($"{issue.Code}: {issue.Message}");
        return new RhinoOrnamentResult(false, ornamentId, revision, code, Array.Empty<RhinoOrnamentPartSummary>(),
            errors.AsReadOnly(), Array.Empty<string>(), Array.Empty<string>(), 0, 0d,
            RhinoOrnamentGeometryEngine.EngineVersion);
    }

}
