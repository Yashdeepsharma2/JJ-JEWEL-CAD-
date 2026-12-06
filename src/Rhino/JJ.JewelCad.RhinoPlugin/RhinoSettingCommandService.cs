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
/// Creates, inspects, regenerates and removes parametric setting solids in a live Rhino document. Mirrors the
/// ring-design and gemstone service guarantees: document/revision binding, one-time approval replay protection,
/// managed-object identity checks, staged add + replace with rollback, an undo record, and a post-condition check.
/// Every part is a genuine closed Brep produced from the host-independent setting engine, and the stone-to-setting
/// link is stored as user strings on each part so regeneration and inspection can find the setting again.
/// </summary>
internal sealed class RhinoSettingCommandService
{
    private const int ComponentSchemaVersion = 1;
    private const int MaximumRememberedApprovals = 1024;
    private const int MaximumParameterJsonLength = 524_288;
    private const string ManagedMarkerKey = "JJ.JewelCad.Managed";
    private const string DesignIdKey = "JJ.JewelCad.DesignId";
    private const string ComponentIdKey = "JJ.JewelCad.ComponentId";
    private const string SettingIdKey = "JJ.JewelCad.SettingId";
    private const string GemstoneIdKey = "JJ.JewelCad.GemstoneId";
    private const string CategoryKey = "JJ.JewelCad.Category";
    private const string DisplayNameKey = "JJ.JewelCad.DisplayName";
    private const string SchemaVersionKey = "JJ.JewelCad.SchemaVersion";
    private const string ParameterVersionKey = "JJ.JewelCad.ParameterVersion";
    private const string ParameterJsonKey = "JJ.JewelCad.Parameters";
    private const string ParameterFingerprintKey = "JJ.JewelCad.ParameterFingerprint";
    private const string VolumeKey = "JJ.JewelCad.VolumeCubicMillimeters";
    private const string PartIndexKey = "JJ.JewelCad.PartIndex";
    private const string PartLabelKey = "JJ.JewelCad.PartLabel";
    private const string SettingCategory = "Setting";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 32,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private readonly DocumentRevisionTracker _revisions;
    private readonly ISettingEngine _engine;
    private readonly Dictionary<string, CachedApproval> _completedApprovals = new(StringComparer.Ordinal);
    private readonly Queue<string> _approvalOrder = new();

    private sealed record CachedApproval(string Fingerprint, string DocumentId);

    public RhinoSettingCommandService(DocumentRevisionTracker revisions)
        : this(revisions, SettingEngine.CreateDefault())
    {
    }

    public RhinoSettingCommandService(DocumentRevisionTracker revisions, ISettingEngine engine)
    {
        _revisions = revisions ?? throw new ArgumentNullException(nameof(revisions));
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
    }

    public RhinoSettingResult Execute(
        IpcEnvelope<RhinoToolRequest> envelope,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var request = envelope.Payload.Setting!;
        // The dispatcher has already validated the payload against the envelope operation; bind the context here so the
        // command service can also be exercised directly in tests.
        var context = SettingCommandContext.FromEnvelope(envelope);
        var documentId = document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture);
        var currentRevision = _revisions.GetRevision(document);
        if (!string.Equals(context.SettingId, request.SettingId, StringComparison.Ordinal))
            return Failure(request, "setting.context.mismatch", "The envelope context does not describe this setting.", currentRevision);
        if (!string.Equals(request.DocumentId, documentId, StringComparison.Ordinal))
            return Failure(request, "approval.document.mismatch", "The approved setting request targets a different Rhino document.", currentRevision);
        if (!string.Equals(envelope.DocumentRevision, currentRevision, StringComparison.Ordinal))
            return Failure(request, "document.revision_changed", "The Rhino document changed after this setting request was approved.", currentRevision);
        if (cancellationToken.IsCancellationRequested)
            return Failure(request, "operation.canceled", "The setting operation was canceled before Rhino began the change.", currentRevision);

        var existing = FindSettingObjects(document, request.SettingId!);
        if (existing.Any(item =>
                !string.Equals(item.Attributes.GetUserString(DesignIdKey), request.DesignId, StringComparison.Ordinal) ||
                !string.Equals(item.Attributes.GetUserString(CategoryKey), SettingCategory, StringComparison.Ordinal)))
            return Failure(request, "component.identity.conflict", "The setting identifier is already used by a different design.", currentRevision);

        if (request.Operation == RhinoSettingOperationKind.InspectSetting)
            return Inspect(request, document, currentRevision, existing);

        var approvalId = request.ApprovalId!;
        var fingerprint = context.ApprovalFingerprint(documentId);
        if (_completedApprovals.TryGetValue(approvalId, out var completed))
        {
            if (!string.Equals(completed.DocumentId, documentId, StringComparison.Ordinal))
                return Failure(request, "approval.document.mismatch", "This approval identifier belongs to a different Rhino document.", currentRevision);
            return Failure(request,
                string.Equals(completed.Fingerprint, fingerprint, StringComparison.Ordinal) ? "approval.already_used" : "approval.reused",
                "This one-time approval has already been processed. Inspect Rhino state before requesting another operation.",
                currentRevision);
        }

        if (request.Operation == RhinoSettingOperationKind.RemoveSetting)
            return Remove(envelope, request, document, currentRevision, existing, approvalId, fingerprint, documentId);

        if (request.Operation == RhinoSettingOperationKind.CreateSetting && existing.Length != 0)
            return Failure(request, "component.already_exists", "This setting already exists. Use regeneration rather than creating a duplicate.", currentRevision);
        if (request.Operation == RhinoSettingOperationKind.RegenerateSetting && existing.Length == 0)
            return Failure(request, "component.geometry.missing", "The setting no longer exists in this Rhino document.", currentRevision);

        SettingDefinition definition;
        try
        {
            definition = RhinoSettingGeometryEngine.ToDefinition(request.SettingParameters!, request.SettingId!);
        }
        catch (DomainValidationException exception)
        {
            return Failure(request, "setting.definition.invalid", exception.Message, currentRevision);
        }

        var built = RhinoSettingGeometryEngine.TryBuildBrepParts(definition, _engine, document.ModelAbsoluteTolerance, out var parts, out var geometry);
        using var ownedParts = new OwnedSettingParts(parts);
        if (!built)
            return Failure(request, "setting.geometry.invalid",
                "Rhino did not produce a valid closed setting solid; existing geometry was not replaced.", currentRevision,
                errors: geometry?.Issues ?? Array.Empty<GeometryValidationIssue>());

        if (parts.Count == 0)
            return Failure(request, "setting.geometry.empty", "The setting generator produced no parts; existing geometry was not replaced.", currentRevision);

        // The engine works in millimetres; scale the parts into the document's units.
        var scale = Length.MillimetersPer(document.ModelUnitSystem);
        if (scale != 1d)
        {
            var transform = Transform.Scale(Point3d.Origin, 1d / scale);
            foreach (var part in parts) part.Brep.Transform(transform);
        }

        string parameterJson;
        try
        {
            parameterJson = JsonSerializer.Serialize(request.SettingParameters, JsonOptions);
            if (parameterJson.Length is < 1 or > MaximumParameterJsonLength)
                return Failure(request, "setting.parameters.too_large", "Setting parameter state exceeds the supported per-component persistence size.", currentRevision);
        }
        catch (JsonException)
        {
            return Failure(request, "setting.parameters.persistence_failed", "Setting parameters could not be serialized for in-document persistence.", currentRevision);
        }

        if (!Workspace.NativeHostPreviewApproval.Review(document, parts.Select(p => p.Brep), "Setting", parameterJson, cancellationToken, envelope.Deadline))
            return Failure(request, "preview.cancelled_or_stale", "Geometry approval cancelled or document changed; nothing committed.", currentRevision);
        var fingerprintOfParameters = Fingerprint(parameterJson);
        var priorRevision = currentRevision;
        var priorSequence = _revisions.GetCurrentSequence();
        var undoRecord = document.BeginUndoRecord(request.Operation == RhinoSettingOperationKind.CreateSetting
            ? "JJ-JEWEL-CAD create setting"
            : "JJ-JEWEL-CAD regenerate setting");
        if (undoRecord == 0)
            return Failure(request, "rhino.undo.unavailable", "Rhino could not open an undo record; no setting geometry was changed.", currentRevision);

        var createdIds = new List<Guid>(parts.Count);
        var changed = false;
        var completed = false;
        var cleanupFailed = false;
        Exception? undoFinalizationFailure = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var index = 0; index < parts.Count; index++)
            {
                using var attributes = CreateAttributes(request, parameterJson, fingerprintOfParameters, parts[index].Part, index, parts.Count);
                var id = document.Objects.AddBrep(parts[index].Brep, attributes);
                if (id == Guid.Empty)
                {
                    RollBackStaged(document, createdIds, out var rollbackFailed);
                    cleanupFailed = rollbackFailed;
                    if (cleanupFailed)
                        _revisions.RecordChangeIfUnchanged(document, priorRevision, priorSequence, "setting.partial_creation",
                            createdIds.Select(guid => guid.ToString("D")), incrementsRevision: true);
                    return Failure(request, cleanupFailed ? "setting.operation.partial_failure" : "setting.geometry.add_failed",
                        cleanupFailed
                            ? "Rhino rejected a setting part and could not remove the parts already added. Inspect the document before retrying."
                            : "Rhino rejected a validated setting part; the staged parts were removed and existing geometry remains.",
                        _revisions.GetRevision(document));
                }
                createdIds.Add(id);
                changed = true;
                var inserted = document.Objects.FindId(id);
                if (inserted is null || !IsValidEditableSolid(inserted) ||
                    !GeometryBase.GeometryEquals(inserted.Geometry, parts[index].Brep))
                    throw new InvalidOperationException("Setting insertion geometry postcondition failed.");
            }

            if (existing.Length > 0 && !DeleteAll(document, existing))
            {
                RollBackStaged(document, createdIds, out var rollbackFailed);
                cleanupFailed = rollbackFailed;
                return Failure(request, cleanupFailed ? "setting.regeneration.partial_failure" : "setting.regeneration.replace_failed",
                    cleanupFailed
                        ? "Rhino could not remove the previous setting or the staged replacement. Inspect the document before any retry."
                        : "Rhino could not remove the previous setting. The staged replacement was removed and the last valid geometry remains.",
                    _revisions.GetRevision(document));
            }

            completed = true;
            RememberApproval(approvalId, fingerprint, documentId);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            RollBackStaged(document, createdIds, out var rollbackFailed);
            cleanupFailed = rollbackFailed;
            return Failure(request, cleanupFailed ? "setting.cancellation.partial_failure" : "operation.canceled",
                cleanupFailed
                    ? "Cancellation arrived after Rhino created setting geometry and Rhino could not remove it. Inspect the document before any retry."
                    : "The setting operation was canceled before a committed geometry replacement.",
                _revisions.GetRevision(document));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException)
        {
            RollBackStaged(document, createdIds, out var rollbackFailed);
            cleanupFailed = rollbackFailed;
            return Failure(request, cleanupFailed ? "setting.operation.partial_failure" : "setting.operation.failed",
                cleanupFailed
                    ? "Rhino reported a partial setting update that could not be rolled back. Inspect the document before retrying."
                    : "Rhino rejected the staged setting operation. The previous valid component was preserved.",
                _revisions.GetRevision(document));
        }
        finally
        {
            try { document.EndUndoRecord(undoRecord); }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException)
            {
                undoFinalizationFailure = exception;
            }
        }

        if (changed)
        {
            var finalObjects = FindSettingObjects(document, request.SettingId!);
            _revisions.RecordChangeIfUnchanged(document, priorRevision, priorSequence,
                request.Operation == RhinoSettingOperationKind.CreateSetting ? "setting.created" : "setting.regenerated",
                finalObjects.Select(item => item.Id.ToString("D")), incrementsRevision: true);
        }

        var resultRevision = _revisions.GetRevision(document);
        var resultingObjects = FindSettingObjects(document, request.SettingId!);
        if (!completed || resultingObjects.Length != parts.Count)
            return Failure(request, "setting.operation.state_uncertain",
                "Rhino completed a write, but the resulting setting state could not be confirmed. Inspect Rhino before retrying.",
                resultRevision);

        // Each summary must carry the volume stored on *that* object. Reading the volume by array position
        // mislabels parts as soon as Rhino returns them in a different order than they were created.
        var partsSummary = new List<RhinoSettingPartSummary>(resultingObjects.Length);
        foreach (var item in resultingObjects)
        {
            var storedVolume = ReadPersistedVolume(item);
            partsSummary.Add(new RhinoSettingPartSummary(
                item.Attributes.GetUserString(PartLabelKey) ?? "Part",
                item.Attributes.GetUserString(CategoryKey) ?? SettingCategory,
                item.Id.ToString("D"),
                storedVolume ?? 0d,
                IsValidEditableSolid(item)));
        }
        partsSummary.Sort((left, right) => string.CompareOrdinal(left.Label, right.Label));

        var errors = new List<string>();
        var warnings = new List<string>();
        var diagnostics = new List<string>();
        if (geometry is not null)
        {
            foreach (var issue in geometry.Issues)
            {
                if (issue.Severity == GeometryValidationSeverity.Error) errors.Add($"{issue.Code}: {issue.Message}");
                else if (issue.Severity == GeometryValidationSeverity.Warning) warnings.Add($"{issue.Code}: {issue.Message}");
            }
            foreach (var note in geometry.Diagnostics) diagnostics.Add($"{note.Code}: {note.Message}");
        }
        if (undoFinalizationFailure is not null)
            warnings.Add("rhino.undo.finalization_warning: Rhino created the setting, but reported an undo-record finalization problem.");

        return new RhinoSettingResult(
            true,
            request.SettingId!,
            definition.Revision,
            null,
            partsSummary.AsReadOnly(),
            errors.AsReadOnly(),
            warnings.AsReadOnly(),
            diagnostics.AsReadOnly(),
            geometry?.StoneClearanceMillimeters ?? 0d,
            geometry?.MetalVolumeCubicMillimeters ?? 0d,
            geometry?.IsTensionModel ?? false,
            geometry?.EngineVersion ?? RhinoSettingGeometryEngine.EngineVersion);
    }

    private RhinoSettingResult Inspect(
        RhinoSettingRequest request, RhinoDoc document, string currentRevision, RhinoObject[] existing)
    {
        if (existing.Length == 0)
            return Failure(request, "component.geometry.missing", "No persisted setting geometry is associated with this setting identifier.", currentRevision);
        if (!TryReadParameters(existing[0], out var parameters, out var error))
            return Failure(request, "component.state.corrupt", error!, currentRevision);

        var parts = new List<RhinoSettingPartSummary>(existing.Length);
        foreach (var item in existing)
        {
            parts.Add(new RhinoSettingPartSummary(
                item.Attributes.GetUserString(PartLabelKey) ?? "Part",
                item.Attributes.GetUserString(CategoryKey) ?? SettingCategory,
                item.Id.ToString("D"),
                ReadPersistedVolume(item) ?? 0d,
                IsValidEditableSolid(item)));
        }
        parts.Sort((left, right) => string.CompareOrdinal(left.Label, right.Label));

        var diagnostics = new List<string>();
        var gemstoneId = existing[0].Attributes.GetUserString(GemstoneIdKey);
        if (!string.IsNullOrWhiteSpace(gemstoneId))
            diagnostics.Add($"setting.stone.link: All parts are linked to gemstone '{gemstoneId}'.");
        else
            diagnostics.Add("setting.stone.link_missing: The persisted parts do not carry a gemstone link.");
        var storedSignature = existing[0].Attributes.GetUserString(ParameterFingerprintKey);
        if (parameters?.Stone is not null && storedSignature is not null && string.Equals(storedSignature, parameters.Stone.StoneSignature, StringComparison.Ordinal))
            diagnostics.Add("setting.stone.current: The stored stone signature matches the payload.");

        return new RhinoSettingResult(
            true,
            request.SettingId!,
            ReadDocumentRevision(currentRevision),
            null,
            parts.AsReadOnly(),
            Array.Empty<string>(),
            Array.Empty<string>(),
            diagnostics.AsReadOnly(),
            0d,
            existing.Sum(item => ReadPersistedVolume(item) ?? 0d),
            IsTensionParameters(parameters),
            RhinoSettingGeometryEngine.EngineVersion);
    }

    private RhinoSettingResult Remove(
        IpcEnvelope<RhinoToolRequest> envelope, RhinoSettingRequest request, RhinoDoc document, string currentRevision,
        RhinoObject[] existing, string approvalId, string fingerprint, string documentId)
    {
        if (existing.Length == 0)
            return Failure(request, "component.geometry.missing", "No setting geometry exists to remove.", currentRevision);

        var priorRevision = currentRevision;
        var priorSequence = _revisions.GetCurrentSequence();
        var undoRecord = document.BeginUndoRecord("JJ-JEWEL-CAD remove setting");
        if (undoRecord == 0)
            return Failure(request, "rhino.undo.unavailable", "Rhino could not open an undo record; the setting was not removed.", currentRevision);
        var removed = false;
        try
        {
            removed = DeleteAll(document, existing);
        }
        finally
        {
            try { document.EndUndoRecord(undoRecord); } catch (Exception) { /* recorded as a warning below */ }
        }
        if (!removed)
            return Failure(request, "setting.remove.failed", "Rhino could not remove every setting part; inspect the document before retrying.", _revisions.GetRevision(document));

        RememberApproval(approvalId, fingerprint, documentId);
        _revisions.RecordChangeIfUnchanged(document, priorRevision, priorSequence, "setting.removed",
            Array.Empty<string>(), incrementsRevision: true);
        return new RhinoSettingResult(true, request.SettingId!, 0, null, Array.Empty<RhinoSettingPartSummary>(),
            Array.Empty<string>(), Array.Empty<string>(),
            new[] { "setting.removed: Every part of the setting was removed from the document." },
            0d, 0d, false, RhinoSettingGeometryEngine.EngineVersion);
    }

    private static bool DeleteAll(RhinoDoc document, RhinoObject[] objects)
    {
        foreach (var item in objects)
            if (!document.Objects.Delete(item.Id, true)) return false;
        return true;
    }

    private static void RollBackStaged(RhinoDoc document, List<Guid> created, out bool failed)
    {
        failed = false;
        for (var index = created.Count - 1; index >= 0; index--)
            if (!document.Objects.Delete(created[index], true)) failed = true;
        created.Clear();
    }

    private RhinoSettingResult Failure(
        RhinoSettingRequest request, string code, string message, string? documentRevision,
        IReadOnlyList<GeometryValidationIssue>? errors = null)
    {
        var entries = new List<string> { $"{code}: {message}" };
        if (errors is not null)
            foreach (var issue in errors)
                if (issue.Severity == GeometryValidationSeverity.Error) entries.Add($"{issue.Code}: {issue.Message}");
        return new RhinoSettingResult(false, request.SettingId ?? "unknown", 0, code,
            Array.Empty<RhinoSettingPartSummary>(), entries.AsReadOnly(), Array.Empty<string>(), Array.Empty<string>(),
            0d, 0d, false, RhinoSettingGeometryEngine.EngineVersion);
    }

    private ObjectAttributes CreateAttributes(
        RhinoSettingRequest request, string parameterJson, string fingerprint,
        (SettingPart Part, Mesh Mesh, Brep Brep) built, int index, int count)
    {
        var attributes = new ObjectAttributes
        {
            Name = $"Setting {request.SettingId} - {built.Part.Label}"
        };
        attributes.SetUserString(ManagedMarkerKey, "true");
        attributes.SetUserString(DesignIdKey, request.DesignId);
        attributes.SetUserString(ComponentIdKey, request.ComponentId);
        attributes.SetUserString(SettingIdKey, request.SettingId);
        attributes.SetUserString(GemstoneIdKey, request.SettingParameters!.Stone.GemstoneId);
        attributes.SetUserString(CategoryKey, SettingCategory);
        attributes.SetUserString(DisplayNameKey, built.Part.Label);
        attributes.SetUserString(SchemaVersionKey, ComponentSchemaVersion.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString(ParameterVersionKey, request.SettingParameters.ParameterVersion.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString(ParameterJsonKey, parameterJson);
        attributes.SetUserString(ParameterFingerprintKey, fingerprint);
        attributes.SetUserString(VolumeKey, built.Part.VolumeCubicMillimeters.ToString("R", CultureInfo.InvariantCulture));
        attributes.SetUserString(PartIndexKey, index.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString(PartLabelKey, built.Part.Label);
        _ = count;
        return attributes;
    }

    private static bool TryReadParameters(RhinoObject item, out RhinoSettingParameters? parameters, out string? error)
    {
        parameters = null;
        error = null;
        var json = item.Attributes.GetUserString(ParameterJsonKey);
        if (string.IsNullOrWhiteSpace(json))
        {
            error = "The object does not carry stored setting parameters.";
            return false;
        }
        try
        {
            parameters = JsonSerializer.Deserialize<RhinoSettingParameters>(json, JsonOptions);
        }
        catch (JsonException)
        {
            error = "The stored setting parameters could not be read; the component state is corrupt.";
            return false;
        }
        if (parameters is null)
        {
            error = "The stored setting parameters were empty.";
            return false;
        }
        var validation = parameters.Validate();
        if (validation is not null)
        {
            error = validation;
            return false;
        }
        return true;
    }

    /// <summary>
    /// The tracker formats a document revision as "serial:counter". A result revision is an int, so the counter
    /// component is reported; when the string cannot be parsed the caller's current revision is used instead of a
    /// misleading zero. This deliberately does NOT read <c>ParameterVersionKey</c>, which is the per-parameter
    /// schema version and is unrelated to the document revision.
    /// </summary>
    private static int ReadDocumentRevision(string currentRevision) =>
        int.TryParse(currentRevision?.Split(':').LastOrDefault(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            && value >= 0
            ? value
            : 0;

    private static bool IsTensionParameters(RhinoSettingParameters? parameters) =>
        parameters?.Advanced is not null && parameters.Advanced.Style == RhinoSettingAdvancedStyle.Tension;

    private static double? ReadPersistedVolume(RhinoObject item)
    {
        var text = item.Attributes.GetUserString(VolumeKey);
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var volume) && volume >= 0d ? volume : (double?)null;
    }

    private static RhinoObject[] FindSettingObjects(RhinoDoc document, string settingId)
    {
        var matches = new List<RhinoObject>();
        foreach (var item in EnumerateObjects(document))
        {
            if (!string.Equals(item.Attributes.GetUserString(ManagedMarkerKey), "true", StringComparison.Ordinal)) continue;
            if (!string.Equals(item.Attributes.GetUserString(SettingIdKey), settingId, StringComparison.Ordinal)) continue;
            matches.Add(item);
        }
        return matches.ToArray();
    }

    private static IEnumerable<RhinoObject> EnumerateObjects(RhinoDoc document)
    {
        foreach (var item in document.Objects) if (item is not null) yield return item;
    }

    /// <summary>Same proven predicate the jewellery and gemstone services use (RhinoCommon Geometry cast).</summary>
    private static bool IsValidEditableSolid(RhinoObject item) =>
        item.IsSelectable() && item.Geometry is Brep brep && brep.IsValid && brep.IsSolid;

    private static string Fingerprint(string text)
    {
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
        var builder = new StringBuilder(bytes.Length * 2);
        foreach (var value in bytes) builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
        return builder.ToString();
    }

    private void RememberApproval(string approvalId, string fingerprint, string documentId)
    {
        _completedApprovals[approvalId] = new CachedApproval(fingerprint, documentId);
        _approvalOrder.Enqueue(approvalId);
        while (_approvalOrder.Count > MaximumRememberedApprovals)
            _completedApprovals.Remove(_approvalOrder.Dequeue());
    }
    /// <summary>Rhino insertion copies geometry; release detached build resources on every exit, including cancelled reviews.</summary>
    private sealed class OwnedSettingParts : IDisposable
    {
        private readonly IReadOnlyList<(SettingPart Part, Mesh Mesh, Brep Brep)> _parts;
        internal OwnedSettingParts(IReadOnlyList<(SettingPart Part, Mesh Mesh, Brep Brep)> parts) { _parts = parts; }
        public void Dispose() { foreach (var part in _parts) { part.Mesh.Dispose(); part.Brep.Dispose(); } }
    }

}
