using JJ.JewelCad.RhinoPlugin.Workspace;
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
/// Creates, inspects, and regenerates parametric gemstone solids in a live Rhino document.
/// Mirrors the ring-design service guarantees: document/revision binding, one-time approval replay
/// protection, managed-object identity checks, staged add + replace with rollback, an undo record,
/// and a post-condition check. All geometry arrives from the host-independent topology engine and is
/// measured for volume so carat figures come from the actual solid rather than a bounding estimate.
/// </summary>
internal sealed class RhinoGemstoneCommandService
{
    private const int ComponentSchemaVersion = 1;
    private const int MaximumRememberedApprovals = 1024;
    private const int MaximumParameterJsonLength = 262_144;
    private const string ManagedMarkerKey = "JJ.JewelCad.Managed";
    private const string DesignIdKey = "JJ.JewelCad.DesignId";
    private const string ComponentIdKey = "JJ.JewelCad.ComponentId";
    private const string CategoryKey = "JJ.JewelCad.Category";
    private const string DisplayNameKey = "JJ.JewelCad.DisplayName";
    private const string SchemaVersionKey = "JJ.JewelCad.SchemaVersion";
    private const string ParameterVersionKey = "JJ.JewelCad.ParameterVersion";
    private const string ParameterJsonKey = "JJ.JewelCad.Parameters";
    private const string ParameterFingerprintKey = "JJ.JewelCad.ParameterFingerprint";
    private const string VolumeKey = "JJ.JewelCad.VolumeCubicMillimeters";
    private const string GemstoneCategory = "AdvancedGemstone";

    /// <summary>Fixed conversion: 1 cm³ = 1000 mm³.</summary>
    private const double MillimetersPerCubicCentimeter = 1000d;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 16,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private readonly DocumentRevisionTracker _revisions;
    private readonly Dictionary<string, CachedApproval> _completedApprovals = new(StringComparer.Ordinal);
    private readonly Queue<string> _approvalOrder = new();

    private sealed record CachedApproval(string Fingerprint, string DocumentId);

    public RhinoGemstoneCommandService(DocumentRevisionTracker revisions) =>
        _revisions = revisions ?? throw new ArgumentNullException(nameof(revisions));

    internal bool TryReadNativeStone(RhinoDoc document, RhinoObject item, out GemstoneDefinition? definition, out string? error)
    {
        definition = null;
        error = "Select one unchanged editable managed gemstone.";
        if (item.Attributes.GetUserString(ManagedMarkerKey) != "1" || item.Attributes.GetUserString(CategoryKey) != GemstoneCategory ||
            !IsValidEditableSolid(item) || !Guid.TryParse(item.Attributes.GetUserString(ComponentIdKey), out var component)) return false;
        if (!TryReadParameters(item, out var parameters, out error) || parameters is null) return false;
        if (!TryGetDocumentPrecision(document, out var precision, out error)) return false;
        using var expected = RhinoGemstoneGeometryEngine.Create(parameters, document.ModelAbsoluteTolerance, out var validation);
        if (expected is null || !validation.IsValid) { error = "Stored gemstone recipe did not regenerate safely."; return false; }
        var scale = Length.MillimetersPer(precision.DisplayUnit);
        if (scale != 1d) expected.Brep.Transform(Transform.Scale(Point3d.Origin, 1d / scale));
        if (!ManagedGemstonePose.TryRead(item.Attributes, out var pose) || !ManagedGemstonePose.Apply(expected.Brep, document, pose))
        { error = "Stored gemstone placement is invalid."; return false; }
        if (!GeometryBase.GeometryEquals(expected.Brep, item.Geometry))
        { error = "Stone was transformed or manually modified. This origin-based setting tool refuses it rather than misplacing metal."; return false; }
        definition = expected.Definition with { Id = component.ToString("D") };
        return true;
    }

    internal bool TryReadNativeParameters(RhinoDoc document, RhinoObject item, out RhinoGemstoneDefinitionParameters? parameters, out string? error)
    {
        parameters = null;
        return TryReadNativeStone(document, item, out _, out error) && TryReadParameters(item, out parameters, out error);
    }

    public RhinoGemstoneResult Execute(
        IpcEnvelope<RhinoToolRequest> envelope,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var request = envelope.Payload.Gemstone!;
        var documentId = document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture);
        var currentRevision = _revisions.GetRevision(document);
        if (!string.Equals(request.DocumentId, documentId, StringComparison.Ordinal))
            return Failure(envelope, request, "approval.document.mismatch", "The approved gemstone request targets a different Rhino document.", documentRevision: currentRevision);
        if (!string.Equals(envelope.DocumentRevision, currentRevision, StringComparison.Ordinal))
            return Failure(envelope, request, "document.revision_changed", "The Rhino document changed after this gemstone request was approved.", documentRevision: currentRevision);
        if (cancellationToken.IsCancellationRequested)
            return Failure(envelope, request, "operation.canceled", "The gemstone operation was canceled before Rhino began the change.", documentRevision: currentRevision);

        var existing = FindComponentObjects(document, request.ComponentId!);
        if (existing.Any(item => !string.Equals(item.Attributes.GetUserString(DesignIdKey), request.DesignId, StringComparison.Ordinal) ||
                                 !string.Equals(item.Attributes.GetUserString(CategoryKey), GemstoneCategory, StringComparison.Ordinal)))
            return Failure(envelope, request, "component.identity.conflict", "The component identifier is already used by a different design.", documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));
        if (existing.Length > 1)
            return Failure(envelope, request, "component.geometry.ambiguous", "The component has multiple Rhino objects; regeneration was refused to preserve all existing geometry.", documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));

        if (request.Operation == RhinoGemstoneOperationKind.InspectGemstone)
            return Inspect(envelope, request, document, currentRevision, existing);

        if (request.Operation == RhinoGemstoneOperationKind.RegenerateGemstone && ManagedGemstonePose.HasSettingDependencies(document, request.ComponentId!))
            return Failure(envelope, request, "gemstone.dependencies.require_assembly_edit", "Linked settings exist. Use an assembly-aware edit; individual stone regeneration was refused.", documentRevision: currentRevision);
        var approvalId = request.ApprovalId!;
        var fingerprint = CreateFingerprint(envelope, request, documentId);
        if (_completedApprovals.TryGetValue(approvalId, out var completed))
        {
            if (!string.Equals(completed.DocumentId, documentId, StringComparison.Ordinal))
                return Failure(envelope, request, "approval.document.mismatch", "This approval identifier belongs to a different Rhino document.", documentRevision: currentRevision,
                    geometryReferences: ToReferences(document, existing));
            return Failure(envelope, request,
                string.Equals(completed.Fingerprint, fingerprint, StringComparison.Ordinal) ? "approval.already_used" : "approval.reused",
                "This one-time approval has already been processed. Inspect Rhino state before requesting another operation.",
                documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));
        }

        if (request.Operation == RhinoGemstoneOperationKind.CreateGemstone && existing.Length != 0)
            return Failure(envelope, request, "component.already_exists", "This gemstone component already exists. Use regeneration rather than creating a duplicate.", documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));
        if (request.Operation == RhinoGemstoneOperationKind.RegenerateGemstone && existing.Length == 0)
            return Failure(envelope, request, "component.geometry.missing", "The gemstone component no longer exists in this Rhino document.", documentRevision: currentRevision);
        if (request.Operation == RhinoGemstoneOperationKind.RegenerateGemstone && !IsValidEditableSolid(existing[0]))
            return Failure(envelope, request, "component.geometry.not_editable", "The existing component is invalid, locked, hidden, or not a closed Rhino solid; the last geometry was left untouched.", documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));

        if (!TryGetDocumentPrecision(document, out var precision, out var unitError))
            return Failure(envelope, request, "document.units.unsupported", unitError!, documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));

        // The topology engine works in millimetres; the document unit only scales the final Brep.
        var scale = Length.MillimetersPer(precision.DisplayUnit);
        using var build = RhinoGemstoneGeometryEngine.Create(request.GemstoneParameters!, document.ModelAbsoluteTolerance, out var geometryValidation);
        if (build is null || !geometryValidation.IsValid)
            return Failure(envelope, request, "gemstone.geometry.invalid", "Rhino did not produce a valid closed gemstone solid; existing geometry was not replaced.",
                documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing),
                validationIssues: ToContractIssues(geometryValidation));

        if (scale != 1d)
        {
            var transform = Transform.Scale(Point3d.Origin, 1d / scale);
            build.Brep.Transform(transform);
        }

        string parameterJson;
        try
        {
            parameterJson = JsonSerializer.Serialize(request.GemstoneParameters, JsonOptions);
            if (parameterJson.Length is < 1 or > MaximumParameterJsonLength)
                return Failure(envelope, request, "gemstone.parameters.too_large", "Gemstone parameter state exceeds the supported per-component persistence size.",
                    documentRevision: currentRevision, geometryReferences: ToReferences(document, existing));
        }
        catch (JsonException)
        {
            return Failure(envelope, request, "gemstone.parameters.persistence_failed", "Gemstone parameters could not be serialized for in-document persistence.",
                documentRevision: currentRevision, geometryReferences: ToReferences(document, existing));
        }

        if (existing.Length == 1)
        {
            if (!ManagedGemstonePose.TryRead(existing[0].Attributes, out var pose) || !ManagedGemstonePose.Apply(build.Brep, document, pose))
                return Failure(envelope, request, "gemstone.placement.invalid", "Stored placement is invalid; existing geometry remains untouched.", documentRevision: currentRevision);
        }
        if (!NativeHostPreviewApproval.Review(document, new[] { build.Brep }, "Gemstone", parameterJson, cancellationToken, envelope.Deadline))
            return Failure(envelope, request, "preview.cancelled_or_stale", "Geometry approval cancelled or document changed; nothing committed.", documentRevision: currentRevision);
        var caratEstimate = EstimateCaratWeight(request.GemstoneParameters!, build.VolumeCubicMillimeters);
        var attributes = CreateAttributes(request, parameterJson, build.VolumeCubicMillimeters);
        if (existing.Length == 1)
        {
            var preserved = existing[0].Attributes.Duplicate();
            foreach (var key in attributes.GetUserStrings().AllKeys)
                if (key is not null) preserved.SetUserString(key, attributes.GetUserString(key));
            preserved.Name = attributes.Name;
            attributes.Dispose();
            attributes = preserved; // Keep layer, material and unrelated user metadata during regeneration.
        }
        if (existing.Length == 1 && existing[0].Attributes.GetUserString(ManagedGemstonePose.Key) is string poseJson)
            attributes.SetUserString(ManagedGemstonePose.Key, poseJson);

        var priorRevision = currentRevision;
        var priorSequence = _revisions.GetCurrentSequence();
        var undoRecord = document.BeginUndoRecord(request.Operation == RhinoGemstoneOperationKind.CreateGemstone
            ? "JJ-JEWEL-CAD create gemstone"
            : "JJ-JEWEL-CAD regenerate gemstone");
        if (undoRecord == 0)
            return Failure(envelope, request, "rhino.undo.unavailable", "Rhino could not open an undo record; no gemstone geometry was changed.", documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));

        var createdId = Guid.Empty;
        var changed = false;
        var completedOperation = false;
        var cleanupFailed = false;
        Exception? undoFinalizationFailure = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            createdId = document.Objects.AddBrep(build.Brep, attributes);
            if (createdId == Guid.Empty)
                return Failure(envelope, request, "gemstone.geometry.add_failed", "Rhino rejected the validated gemstone Brep; the existing component remains unchanged.",
                    documentRevision: _revisions.GetRevision(document), geometryReferences: ToReferences(document, existing));
            changed = true;

            if (existing.Length == 1 && !document.Objects.Delete(existing[0].Id, true))
            {
                var removedStagedObject = document.Objects.Delete(createdId, true);
                cleanupFailed = !removedStagedObject;
                var refs = ToReferences(document, FindComponentObjects(document, request.ComponentId!));
                if (cleanupFailed)
                    _revisions.RecordChangeIfUnchanged(document, priorRevision, priorSequence, "gemstone.partial_regeneration", refs.Select(reference => reference.ObjectId), incrementsRevision: true);
                return Failure(envelope, request, cleanupFailed ? "gemstone.regeneration.partial_failure" : "gemstone.regeneration.replace_failed",
                    cleanupFailed
                        ? "Rhino could not remove the previous object or the staged replacement. Both document state and geometry references are reported; inspect the Rhino document before any retry."
                        : "Rhino could not remove the previous component. The staged replacement was removed and the last valid geometry remains.",
                    documentRevision: _revisions.GetRevision(document),
                    geometryChanged: cleanupFailed,
                    geometryReferences: refs);
            }

            completedOperation = true;
            RememberApproval(approvalId, fingerprint, documentId);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (createdId != Guid.Empty)
            {
                var removedStagedObject = document.Objects.Delete(createdId, true);
                cleanupFailed = !removedStagedObject;
            }
            if (cleanupFailed)
                _revisions.RecordChangeIfUnchanged(document, priorRevision, priorSequence, "gemstone.partial_cancellation", new[] { createdId.ToString("D") }, incrementsRevision: true);
            return Failure(envelope, request, cleanupFailed ? "gemstone.cancellation.partial_failure" : "operation.canceled",
                cleanupFailed
                    ? "Cancellation arrived after Rhino created geometry and Rhino could not remove it. Inspect the document before any retry."
                    : "The gemstone operation was canceled before a committed geometry replacement.",
                documentRevision: _revisions.GetRevision(document), geometryChanged: cleanupFailed,
                geometryReferences: ToReferences(document, FindComponentObjects(document, request.ComponentId!)));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException)
        {
            if (createdId != Guid.Empty && !completedOperation)
            {
                var removedStagedObject = document.Objects.Delete(createdId, true);
                cleanupFailed = !removedStagedObject;
            }
            if (cleanupFailed)
                _revisions.RecordChangeIfUnchanged(document, priorRevision, priorSequence, "gemstone.partial_failure", new[] { createdId.ToString("D") }, incrementsRevision: true);
            return Failure(envelope, request, cleanupFailed ? "gemstone.operation.partial_failure" : "gemstone.operation.failed",
                cleanupFailed
                    ? "Rhino reported a partial gemstone update that could not be rolled back. Inspect the document before retrying."
                    : "Rhino rejected the staged gemstone operation. The previous valid component was preserved.",
                documentRevision: _revisions.GetRevision(document), geometryChanged: cleanupFailed,
                geometryReferences: ToReferences(document, FindComponentObjects(document, request.ComponentId!)));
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
            var finalReferences = ToReferences(document, FindComponentObjects(document, request.ComponentId!));
            _revisions.RecordChangeIfUnchanged(document, priorRevision, priorSequence,
                request.Operation == RhinoGemstoneOperationKind.CreateGemstone ? "gemstone.created" : "gemstone.regenerated",
                finalReferences.Select(reference => reference.ObjectId), incrementsRevision: true);
        }

        var resultRevision = _revisions.GetRevision(document);
        var resultingObjects = FindComponentObjects(document, request.ComponentId!);
        var resultingReferences = ToReferences(document, resultingObjects);
        if (!completedOperation || resultingObjects.Length != 1)
            return Failure(envelope, request, "gemstone.operation.state_uncertain", "Rhino completed a write, but the resulting component state could not be confirmed. Inspect Rhino before retrying.",
                documentRevision: resultRevision, geometryChanged: changed, geometryReferences: resultingReferences);

        var validation = geometryValidation;
        if (undoFinalizationFailure is not null)
            validation = new GeometryValidationResult(validation.Issues.Append(new GeometryValidationIssue(
                "rhino.undo.finalization_warning",
                "Rhino created the gemstone, but reported an undo-record finalization problem. Verify the Undo command in Rhino before continuing.",
                GeometryValidationSeverity.Warning)));
        return new RhinoGemstoneResult(
            true,
            envelope.RequestId,
            resultRevision,
            changed,
            resultingReferences,
            ToContractIssues(validation),
            request.GemstoneParameters,
            build.VolumeCubicMillimeters,
            caratEstimate.Carats,
            caratEstimate.Method,
            caratEstimate.DensitySource,
            caratEstimate.IsApproximation,
            null,
            undoFinalizationFailure is null
                ? "A validated gemstone solid was created, measured, and stored with versioned parameters."
                : "A validated gemstone solid was created; Rhino reported an undo-record finalization warning.");
    }

    private RhinoGemstoneResult Inspect(
        IpcEnvelope<RhinoToolRequest> envelope,
        RhinoGemstoneRequest request,
        RhinoDoc document,
        string currentRevision,
        RhinoObject[] existing)
    {
        if (existing.Length == 0)
            return Failure(envelope, request, "component.geometry.missing", "No persisted gemstone geometry is associated with this component identifier.", documentRevision: currentRevision);
        if (!IsValidEditableSolid(existing[0]))
            return Failure(envelope, request, "component.geometry.invalid", "The component is not a valid closed Rhino solid.", documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));
        if (!TryReadParameters(existing[0], out var parameters, out var error))
            return Failure(envelope, request, "component.state.corrupt", error!, documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));

        var volume = ReadPersistedVolume(existing[0]);
        var carat = parameters is null ? default : EstimateCaratWeight(parameters, volume);
        return new RhinoGemstoneResult(
            true,
            envelope.RequestId,
            currentRevision,
            false,
            ToReferences(document, existing),
            Array.Empty<RhinoValidationIssueDto>(),
            parameters,
            volume,
            volume is null ? null : carat.Carats,
            volume is null ? null : carat.Method,
            volume is null ? null : carat.DensitySource,
            volume is null || carat.IsApproximation,
            null,
            "Persisted gemstone parameters and genuine Rhino solid were inspected without changing the document.");
    }

    private RhinoGemstoneResult Failure(
        IpcEnvelope<RhinoToolRequest> envelope,
        RhinoGemstoneRequest request,
        string errorCode,
        string message,
        string? documentRevision = null,
        bool geometryChanged = false,
        RhinoGeometryReferenceDto[]? geometryReferences = null,
        RhinoValidationIssueDto[]? validationIssues = null) =>
        new(false, null, documentRevision, geometryChanged, geometryReferences, validationIssues, null, null, null, null, null, false, errorCode, message);

    // ---------- carat estimation ----------

    private readonly struct CaratOutcome
    {
        public CaratOutcome(double? carats, string? method, string? densitySource, bool isApproximation)
        {
            Carats = carats;
            Method = method;
            DensitySource = densitySource;
            IsApproximation = isApproximation;
        }

        public double? Carats { get; }
        public string? Method { get; }
        public string? DensitySource { get; }
        public bool IsApproximation { get; }
    }

    /// <summary>
    /// Converts the measured solid volume into an indicative carat weight using the species' published
    /// density midpoint. The result is explicitly flagged as an approximation and never presented as
    /// a certificate. When no usable volume exists the estimate is omitted rather than guessed.
    /// </summary>
    private static CaratOutcome EstimateCaratWeight(RhinoGemstoneDefinitionParameters parameters, double? volumeCubicMillimeters)
    {
        if (volumeCubicMillimeters is not { } volume || volume <= 0d) return default;
        try
        {
            var category = RhinoGemstoneGeometryEngine.MapCategory(parameters.Category);
            var reference = GemstoneReferenceData.For(category);
            var grams = volume / MillimetersPerCubicCentimeter * reference.DensityGramsPerCubicCentimeter;
            return new CaratOutcome(grams / GemstoneCaratEstimate.GramsPerCarat, "GeometryVolume", reference.DensitySource, isApproximation: true);
        }
        catch (DomainValidationException)
        {
            return default;
        }
    }

    // ---------- persisted state ----------

    private static double? ReadPersistedVolume(RhinoObject item)
    {
        var text = item.Attributes.GetUserString(VolumeKey);
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var volume) &&
               Guard.IsFiniteValue(volume) && volume > 0d && volume <= 1_000_000d
            ? volume
            : null;
    }

    /// <summary>
    /// The stored volume is the millimetre-space mesh volume. It is used to keep carat estimates stable
    /// across document-unit changes, but it is re-validated on every read and never trusted blindly.
    /// </summary>
    private static ObjectAttributes CreateAttributes(RhinoGemstoneRequest request, string parameterJson, double volumeCubicMillimeters)
    {
        var attributes = new ObjectAttributes { Name = request.GemstoneParameters!.DisplayName };
        attributes.SetUserString(ManagedMarkerKey, "1");
        attributes.SetUserString(DesignIdKey, request.DesignId);
        attributes.SetUserString(ComponentIdKey, request.ComponentId);
        attributes.SetUserString(CategoryKey, GemstoneCategory);
        attributes.SetUserString(DisplayNameKey, request.GemstoneParameters.DisplayName);
        attributes.SetUserString(SchemaVersionKey, ComponentSchemaVersion.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString(ParameterVersionKey, request.GemstoneParameters.ParameterVersion.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString(ParameterJsonKey, parameterJson);
        attributes.SetUserString(ParameterFingerprintKey, Fingerprint(parameterJson));
        attributes.SetUserString(VolumeKey, volumeCubicMillimeters.ToString("R", CultureInfo.InvariantCulture));
        return attributes;
    }

    private static bool TryReadParameters(RhinoObject item, out RhinoGemstoneDefinitionParameters? parameters, out string? error)
    {
        parameters = null;
        error = null;
        if (!int.TryParse(item.Attributes.GetUserString(SchemaVersionKey), NumberStyles.None, CultureInfo.InvariantCulture, out var schemaVersion) ||
            schemaVersion != ComponentSchemaVersion)
        {
            error = "The persisted gemstone component schema version is unsupported.";
            return false;
        }
        var json = item.Attributes.GetUserString(ParameterJsonKey);
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaximumParameterJsonLength)
        {
            error = "The persisted gemstone parameter payload is missing or exceeds its safe size limit.";
            return false;
        }
        try
        {
            parameters = JsonSerializer.Deserialize<RhinoGemstoneDefinitionParameters>(json, JsonOptions);
        }
        catch (JsonException)
        {
            error = "The persisted gemstone parameter payload is malformed or contains unsupported fields.";
            return false;
        }
        if (parameters is null || parameters.Validate() is not null ||
            !string.Equals(item.Attributes.GetUserString(ParameterVersionKey), parameters.ParameterVersion.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) ||
            !string.Equals(item.Attributes.GetUserString(ParameterFingerprintKey), Fingerprint(json), StringComparison.Ordinal))
        {
            error = "The persisted gemstone parameter version, constraints, or fingerprint did not validate.";
            parameters = null;
            return false;
        }
        return true;
    }

    // ---------- shared helpers (mirrors the ring-design service) ----------

    private static RhinoObject[] FindComponentObjects(RhinoDoc document, string componentId) =>
        EnumerateObjects(document)
            .Where(item => string.Equals(item.Attributes.GetUserString(ManagedMarkerKey), "1", StringComparison.Ordinal) &&
                           string.Equals(item.Attributes.GetUserString(ComponentIdKey), componentId, StringComparison.Ordinal))
            .ToArray();

    private static IEnumerable<RhinoObject> EnumerateObjects(RhinoDoc document)
    {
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
        return document.Objects.GetObjectList(settings);
    }

    private static bool IsValidEditableSolid(RhinoObject item) =>
        item.IsSelectable() && item.Geometry is Brep brep && brep.IsValid && brep.IsSolid;

    private static RhinoGeometryReferenceDto[] ToReferences(RhinoDoc document, IEnumerable<RhinoObject> objects)
    {
        var unit = TryGetDocumentUnit(document, out var detected) ? ToContractUnit(detected) : RhinoLengthUnit.Millimeters;
        return objects.Select(item =>
        {
            var layerPath = string.Empty;
            var layerIndex = item.Attributes.LayerIndex;
            if (layerIndex >= 0 && layerIndex < document.Layers.Count)
                layerPath = document.Layers[layerIndex].FullPath ?? string.Empty;
            var kind = item.Geometry switch
            {
                Brep { IsSolid: true } => "Solid",
                Mesh => "Mesh",
                Curve => "Curve",
                _ => "Surface"
            };
            return new RhinoGeometryReferenceDto(item.Id.ToString("D"), kind, unit, layerPath);
        }).ToArray();
    }

    private static RhinoValidationIssueDto[] ToContractIssues(GeometryValidationResult validation) =>
        validation.Issues
            .Take(256)
            .Select(issue => new RhinoValidationIssueDto(
                Bounded(issue.Code, "gemstone.issue.invalid_code", 128),
                Bounded(issue.Message, "A gemstone validation issue had no message.", 512),
                issue.Severity == GeometryValidationSeverity.Error ? RhinoValidationSeverity.Error : RhinoValidationSeverity.Warning))
            .ToArray();

    private static string Bounded(string? value, string fallback, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        var cleaned = new string(value.Where(character => !char.IsControl(character)).ToArray());
        return cleaned.Length <= maximumLength ? cleaned : cleaned.Substring(0, maximumLength);
    }

    private static string Fingerprint(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        try { return Convert.ToHexString(SHA256.HashData(bytes)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private void RememberApproval(string approvalId, string fingerprint, string documentId)
    {
        _completedApprovals[approvalId] = new CachedApproval(fingerprint, documentId);
        _approvalOrder.Enqueue(approvalId);
        while (_approvalOrder.Count > MaximumRememberedApprovals)
        {
            var expired = _approvalOrder.Dequeue();
            _completedApprovals.Remove(expired);
        }
    }

    private static string CreateFingerprint(IpcEnvelope<RhinoToolRequest> envelope, RhinoGemstoneRequest request, string documentId)
    {
        var canonical = RhinoGemstoneGeometryEngine.Canonical(request.GemstoneParameters!);
        var value = string.Join("|", envelope.Operation, documentId, envelope.DocumentRevision,
            request.Operation.ToString(), request.DesignId, request.ComponentId, Fingerprint(canonical));
        return Fingerprint(value);
    }

    private static bool TryGetDocumentPrecision(RhinoDoc document, out ModellingPrecision precision, out string? error)
    {
        precision = null!;
        error = null;
        if (!TryGetDocumentUnit(document, out var unit))
        {
            error = "The active Rhino document uses a unit system not supported by the gemstone engine; document settings were not changed.";
            return false;
        }
        var tolerance = document.ModelAbsoluteTolerance;
        if (!Guard.IsFiniteValue(tolerance) || tolerance <= 0d)
        {
            error = "The active Rhino document has a non-positive or invalid absolute tolerance.";
            return false;
        }
        try
        {
            precision = new ModellingPrecision(Length.From(tolerance, unit), 3, unit);
            return true;
        }
        catch (DomainValidationException)
        {
            error = "The active Rhino document tolerance cannot be represented safely.";
            return false;
        }
    }

    private static bool TryGetDocumentUnit(RhinoDoc document, out LengthUnit unit) =>
        LengthUnitConverter.TryFromDocumentUnits(document.ModelUnitSystem.ToString(), out unit);

    private static RhinoLengthUnit ToContractUnit(LengthUnit unit) => unit switch
    {
        LengthUnit.Millimeters => RhinoLengthUnit.Millimeters,
        LengthUnit.Centimeters => RhinoLengthUnit.Centimeters,
        LengthUnit.Meters => RhinoLengthUnit.Meters,
        LengthUnit.Inches => RhinoLengthUnit.Inches,
        LengthUnit.Feet => RhinoLengthUnit.Feet,
        _ => RhinoLengthUnit.Millimeters
    };
}
