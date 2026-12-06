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

/// <summary>Creates, inspects, and regenerates real ring solids, preserving the last valid Brep until replacement succeeds.</summary>
internal sealed class RhinoJewelleryCommandService
{
    private const int ComponentSchemaVersion = 1;
    private const int MaximumRememberedApprovals = 1024;
    private const string ManagedMarkerKey = "JJ.JewelCad.Managed";
    private const string DesignIdKey = "JJ.JewelCad.DesignId";
    private const string ComponentIdKey = "JJ.JewelCad.ComponentId";
    private const string CategoryKey = "JJ.JewelCad.Category";
    private const string DisplayNameKey = "JJ.JewelCad.DisplayName";
    private const string SchemaVersionKey = "JJ.JewelCad.SchemaVersion";
    private const string ParameterVersionKey = "JJ.JewelCad.ParameterVersion";
    private const string ParameterJsonKey = "JJ.JewelCad.Parameters";
    private const string ParameterFingerprintKey = "JJ.JewelCad.ParameterFingerprint";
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

    public RhinoJewelleryCommandService(DocumentRevisionTracker revisions)
    {
        _revisions = revisions ?? throw new ArgumentNullException(nameof(revisions));
    }

    // Native dimension edits must not silently discard manual Rhino transforms or geometry edits.
    internal bool TryReadNativeEdit(RhinoDoc document, RhinoObject item, out RhinoRingBandParameters? parameters, out string? error)
    {
        parameters = null;
        error = "Only unchanged, editable managed ring-band solids are supported by the native dimension editor.";
        if (!IsValidEditableSolid(item) || !TryReadParameters(item, out parameters, out error) || parameters is null) return false;
        if (!TryGetDocumentPrecision(document, out var precision, out error)) return false;
        using var expected = RhinoRingBandGeometryEngine.Create(ToDomainParameters(parameters), precision, out var validation);
        if (expected is null || !validation.IsValid || !GeometryBase.GeometryEquals(expected, item.Geometry))
        {
            parameters = null;
            error = "Geometry differs from its stored origin-based recipe. Manual edits/transforms cannot safely be regenerated here.";
            return false;
        }
        return true;
    }

    public RhinoJewelleryResult Execute(
        IpcEnvelope<RhinoToolRequest> envelope,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var request = envelope.Payload.Jewellery!;
        var documentId = document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture);
        var currentRevision = _revisions.GetRevision(document);
        if (!string.Equals(request.DocumentId, documentId, StringComparison.Ordinal))
            return Failure(envelope, request, "approval.document.mismatch", "The approved jewellery request targets a different Rhino document.", documentRevision: currentRevision);
        if (!string.Equals(envelope.DocumentRevision, currentRevision, StringComparison.Ordinal))
            return Failure(envelope, request, "document.revision_changed", "The Rhino document changed after this jewellery request was approved.", documentRevision: currentRevision);
        if (cancellationToken.IsCancellationRequested)
            return Failure(envelope, request, "operation.canceled", "The jewellery operation was canceled before Rhino began the change.", documentRevision: currentRevision);

        var existing = FindComponentObjects(document, request.ComponentId!);
        if (existing.Any(item => !string.Equals(item.Attributes.GetUserString(DesignIdKey), request.DesignId, StringComparison.Ordinal) ||
                                 !string.Equals(item.Attributes.GetUserString(CategoryKey), "RingBand", StringComparison.Ordinal)))
            return Failure(envelope, request, "component.identity.conflict", "The component identifier is already used by a different design.", documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));
        if (existing.Length > 1)
            return Failure(envelope, request, "component.geometry.ambiguous", "The component has multiple Rhino objects; regeneration was refused to preserve all existing geometry.", documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));

        if (request.Operation == RhinoJewelleryOperationKind.InspectRingBand)
            return Inspect(envelope, request, document, currentRevision, existing);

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

        if (request.Operation == RhinoJewelleryOperationKind.CreateRingBand && existing.Length != 0)
            return Failure(envelope, request, "component.already_exists", "This ring component already exists. Use regeneration rather than creating a duplicate.", documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));
        if (request.Operation == RhinoJewelleryOperationKind.RegenerateRingBand && existing.Length == 0)
            return Failure(envelope, request, "component.geometry.missing", "The ring component no longer exists in this Rhino document.", documentRevision: currentRevision);
        if (request.Operation == RhinoJewelleryOperationKind.RegenerateRingBand && !IsValidEditableSolid(existing[0]))
            return Failure(envelope, request, "component.geometry.not_editable", "The existing component is invalid, locked, hidden, or not a closed Rhino solid; the last geometry was left untouched.", documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));

        if (!TryGetDocumentPrecision(document, out var precision, out var unitError))
            return Failure(envelope, request, "document.units.unsupported", unitError!, documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));

        RingBandParameters domainParameters;
        try
        {
            domainParameters = ToDomainParameters(request.RingBandParameters!);
        }
        catch (DomainValidationException)
        {
            var issue = new RhinoValidationIssueDto("ring.parameters.invalid", "Ring parameters could not be represented by the validated jewellery domain model.", RhinoValidationSeverity.Error);
            return Failure(envelope, request, "ring.parameters.invalid", issue.Message, documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing), validationIssues: new[] { issue });
        }

        var preflight = domainParameters.Validate(precision);
        if (!preflight.IsValid)
            return Failure(envelope, request, "ring.validation.failed", "Ring parameters do not meet the active Rhino document tolerance or jewellery-domain constraints.",
                documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing),
                validationIssues: ToContractIssues(preflight));

        using var newBrep = RhinoRingBandGeometryEngine.Create(domainParameters, precision, out var geometryValidation);
        if (newBrep is null || !geometryValidation.IsValid)
            return Failure(envelope, request, "ring.geometry.invalid", "Rhino did not produce a valid closed ring solid; existing geometry was not replaced.",
                documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing),
                validationIssues: ToContractIssues(geometryValidation));

        string parameterJson;
        try
        {
            parameterJson = JsonSerializer.Serialize(request.RingBandParameters, JsonOptions);
            if (parameterJson.Length is < 1 or > 65_536)
                return Failure(envelope, request, "ring.parameters.too_large", "Ring parameter state exceeds the supported per-component persistence size.",
                    documentRevision: currentRevision, geometryReferences: ToReferences(document, existing));
        }
        catch (JsonException)
        {
            return Failure(envelope, request, "ring.parameters.persistence_failed", "Ring parameters could not be serialized for in-document persistence.",
                documentRevision: currentRevision, geometryReferences: ToReferences(document, existing));
        }

        if (!Workspace.NativeHostPreviewApproval.Review(document, new[] { newBrep }, "Ring band", parameterJson, cancellationToken, envelope.Deadline))
            return Failure(envelope, request, "preview.cancelled_or_stale", "Geometry approval cancelled or document changed; nothing committed.", documentRevision: currentRevision);
        var attributes = CreateAttributes(request, parameterJson);
        var priorRevision = currentRevision;
        var priorSequence = _revisions.GetCurrentSequence();
        var undoRecord = document.BeginUndoRecord(request.Operation == RhinoJewelleryOperationKind.CreateRingBand
            ? "JJ-JEWEL-CAD create ring band"
            : "JJ-JEWEL-CAD regenerate ring band");
        if (undoRecord == 0)
            return Failure(envelope, request, "rhino.undo.unavailable", "Rhino could not open an undo record; no ring geometry was changed.", documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));

        var createdId = Guid.Empty;
        var changed = false;
        var completedOperation = false;
        var cleanupFailed = false;
        Exception? undoFinalizationFailure = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            createdId = document.Objects.AddBrep(newBrep, attributes);
            if (createdId == Guid.Empty)
                return Failure(envelope, request, "ring.geometry.add_failed", "Rhino rejected the validated ring Brep; the existing component remains unchanged.",
                    documentRevision: _revisions.GetRevision(document), geometryReferences: ToReferences(document, existing));
            changed = true;

            if (existing.Length == 1 && !document.Objects.Delete(existing[0].Id, true))
            {
                var removedStagedObject = document.Objects.Delete(createdId, true);
                cleanupFailed = !removedStagedObject;
                var refs = ToReferences(document, FindComponentObjects(document, request.ComponentId!));
                if (cleanupFailed)
                    _revisions.RecordChangeIfUnchanged(document, priorRevision, priorSequence, "jewellery.ring_band.partial_regeneration", refs.Select(reference => reference.ObjectId), incrementsRevision: true);
                return Failure(envelope, request, cleanupFailed ? "ring.regeneration.partial_failure" : "ring.regeneration.replace_failed",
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
                _revisions.RecordChangeIfUnchanged(document, priorRevision, priorSequence, "jewellery.ring_band.partial_cancellation", new[] { createdId.ToString("D") }, incrementsRevision: true);
            return Failure(envelope, request, cleanupFailed ? "ring.cancellation.partial_failure" : "operation.canceled",
                cleanupFailed
                    ? "Cancellation arrived after Rhino created geometry and Rhino could not remove it. Inspect the document before any retry."
                    : "The ring operation was canceled before a committed geometry replacement.",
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
                _revisions.RecordChangeIfUnchanged(document, priorRevision, priorSequence, "jewellery.ring_band.partial_failure", new[] { createdId.ToString("D") }, incrementsRevision: true);
            return Failure(envelope, request, cleanupFailed ? "ring.operation.partial_failure" : "ring.operation.failed",
                cleanupFailed
                    ? "Rhino reported a partial ring update that could not be rolled back. Inspect the document before retrying."
                    : "Rhino rejected the staged ring operation. The previous valid component was preserved.",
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
                request.Operation == RhinoJewelleryOperationKind.CreateRingBand ? "jewellery.ring_band.created" : "jewellery.ring_band.regenerated",
                finalReferences.Select(reference => reference.ObjectId), incrementsRevision: true);
        }

        var resultRevision = _revisions.GetRevision(document);
        var resultingObjects = FindComponentObjects(document, request.ComponentId!);
        var resultingReferences = ToReferences(document, resultingObjects);
        if (!completedOperation || resultingObjects.Length != 1)
            return Failure(envelope, request, "ring.operation.state_uncertain", "Rhino completed a write, but the resulting component state could not be confirmed. Inspect Rhino before retrying.",
                documentRevision: resultRevision, geometryChanged: changed, geometryReferences: resultingReferences);

        var validation = geometryValidation;
        if (undoFinalizationFailure is not null)
            validation = new GeometryValidationResult(validation.Issues.Append(new GeometryValidationIssue(
                "rhino.undo.finalization_warning",
                "Rhino created the ring, but reported an undo-record finalization problem. Verify the Undo command in Rhino before continuing.",
                GeometryValidationSeverity.Warning)));
        var response = new RhinoJewelleryResult(
            true,
            true,
            envelope.RequestId,
            request.DesignId,
            request.ComponentId,
            resultRevision,
            null,
            undoFinalizationFailure is null ? "A validated Rhino ring solid was created and stored with versioned parameters." :
                "A validated Rhino ring solid was created; Rhino reported an undo-record finalization warning.",
            resultingReferences,
            ToContractIssues(validation),
            request.RingBandParameters);
        return response;
    }

    private RhinoJewelleryResult Inspect(
        IpcEnvelope<RhinoToolRequest> envelope,
        RhinoJewelleryRequest request,
        RhinoDoc document,
        string currentRevision,
        RhinoObject[] existing)
    {
        if (existing.Length == 0)
            return Failure(envelope, request, "component.geometry.missing", "No persisted ring geometry is associated with this component identifier.", documentRevision: currentRevision);
        if (!IsValidEditableSolid(existing[0]))
            return Failure(envelope, request, "component.geometry.invalid", "The component is not a valid closed Rhino solid.", documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));
        if (!TryReadParameters(existing[0], out var parameters, out var error))
            return Failure(envelope, request, "component.state.corrupt", error!, documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));
        return new RhinoJewelleryResult(
            true,
            false,
            envelope.RequestId,
            request.DesignId,
            request.ComponentId,
            currentRevision,
            null,
            "Persisted ring parameters and genuine Rhino solid were inspected without changing the document.",
            ToReferences(document, existing),
            Array.Empty<RhinoValidationIssueDto>(),
            parameters);
    }

    private RhinoJewelleryResult Failure(
        IpcEnvelope<RhinoToolRequest> envelope,
        RhinoJewelleryRequest request,
        string errorCode,
        string message,
        string? documentRevision = null,
        bool geometryChanged = false,
        RhinoGeometryReferenceDto[]? geometryReferences = null,
        RhinoValidationIssueDto[]? validationIssues = null) =>
        new(false, geometryChanged, envelope.RequestId, request.DesignId, request.ComponentId,
            documentRevision, errorCode, message, geometryReferences, validationIssues);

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

    private static ObjectAttributes CreateAttributes(RhinoJewelleryRequest request, string parameterJson)
    {
        var attributes = new ObjectAttributes { Name = request.RingBandParameters!.DisplayName };
        attributes.SetUserString(ManagedMarkerKey, "1");
        attributes.SetUserString(DesignIdKey, request.DesignId);
        attributes.SetUserString(ComponentIdKey, request.ComponentId);
        attributes.SetUserString(CategoryKey, "RingBand");
        attributes.SetUserString(DisplayNameKey, request.RingBandParameters.DisplayName);
        attributes.SetUserString(SchemaVersionKey, ComponentSchemaVersion.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString(ParameterVersionKey, request.RingBandParameters.ParameterVersion.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString(ParameterJsonKey, parameterJson);
        attributes.SetUserString(ParameterFingerprintKey, Fingerprint(parameterJson));
        return attributes;
    }

    private static bool TryReadParameters(RhinoObject item, out RhinoRingBandParameters? parameters, out string? error)
    {
        parameters = null;
        error = null;
        if (!int.TryParse(item.Attributes.GetUserString(SchemaVersionKey), NumberStyles.None, CultureInfo.InvariantCulture, out var schemaVersion) ||
            schemaVersion != ComponentSchemaVersion)
        {
            error = "The persisted ring component schema version is unsupported.";
            return false;
        }
        var json = item.Attributes.GetUserString(ParameterJsonKey);
        if (string.IsNullOrWhiteSpace(json) || json.Length > 65_536)
        {
            error = "The persisted ring parameter payload is missing or exceeds its safe size limit.";
            return false;
        }
        try
        {
            parameters = JsonSerializer.Deserialize<RhinoRingBandParameters>(json, JsonOptions);
        }
        catch (JsonException)
        {
            error = "The persisted ring parameter payload is malformed or contains unsupported fields.";
            return false;
        }
        if (parameters is null || parameters.Validate() is not null ||
            !string.Equals(item.Attributes.GetUserString(ParameterVersionKey), parameters.ParameterVersion.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) ||
            !string.Equals(item.Attributes.GetUserString(ParameterFingerprintKey), Fingerprint(json), StringComparison.Ordinal))
        {
            error = "The persisted ring parameter version, constraints, or fingerprint did not validate.";
            parameters = null;
            return false;
        }
        return true;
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

    private static string CreateFingerprint(IpcEnvelope<RhinoToolRequest> envelope, RhinoJewelleryRequest request, string documentId)
    {
        var parameters = JsonSerializer.Serialize(request.RingBandParameters, JsonOptions);
        var value = string.Join("|", envelope.Operation, documentId, envelope.DocumentRevision,
            request.Operation.ToString(), request.DesignId, request.ComponentId, Fingerprint(parameters));
        return Fingerprint(value);
    }

    private static RingBandParameters ToDomainParameters(RhinoRingBandParameters parameters)
    {
        var unit = ToDomainUnit(parameters.Unit);
        var profile = new JewelleryProfileDefinition(
            parameters.ProfileId,
            ToDomainProfile(parameters.ProfileKind),
            parameters.TaperRatio,
            parameters.CustomVertices.Select(vertex => new ProfileVertex(vertex.RadialFraction, vertex.AxialFraction)));
        return new RingBandParameters(
            Length.From(parameters.InnerDiameter, unit),
            Length.From(parameters.BandWidth, unit),
            Length.From(parameters.RadialThickness, unit),
            profile,
            parameters.DisplayName,
            parameters.ParameterVersion);
    }

    private static RhinoValidationIssueDto[] ToContractIssues(GeometryValidationResult result) =>
        result.Issues.Select(issue => new RhinoValidationIssueDto(
            issue.Code,
            issue.Message,
            issue.Severity switch
            {
                GeometryValidationSeverity.Information => RhinoValidationSeverity.Information,
                GeometryValidationSeverity.Warning => RhinoValidationSeverity.Warning,
                GeometryValidationSeverity.Error => RhinoValidationSeverity.Error,
                _ => RhinoValidationSeverity.Error
            })).ToArray();

    private static bool TryGetDocumentPrecision(RhinoDoc document, out ModellingPrecision precision, out string? error)
    {
        precision = null!;
        error = null;
        if (!TryGetDocumentUnit(document, out var unit))
        {
            error = "The active Rhino document uses a unit system not supported by the jewellery engine; document settings were not changed.";
            return false;
        }
        var tolerance = document.ModelAbsoluteTolerance;
        if (double.IsNaN(tolerance) || double.IsInfinity(tolerance) || tolerance <= 0d)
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

    private static LengthUnit ToDomainUnit(RhinoLengthUnit unit) => unit switch
    {
        RhinoLengthUnit.Millimeters => LengthUnit.Millimeters,
        RhinoLengthUnit.Centimeters => LengthUnit.Centimeters,
        RhinoLengthUnit.Meters => LengthUnit.Meters,
        RhinoLengthUnit.Inches => LengthUnit.Inches,
        RhinoLengthUnit.Feet => LengthUnit.Feet,
        _ => throw new DomainValidationException("Ring request uses an unsupported length unit.", nameof(unit))
    };

    private static RhinoLengthUnit ToContractUnit(LengthUnit unit) => unit switch
    {
        LengthUnit.Millimeters => RhinoLengthUnit.Millimeters,
        LengthUnit.Centimeters => RhinoLengthUnit.Centimeters,
        LengthUnit.Meters => RhinoLengthUnit.Meters,
        LengthUnit.Inches => RhinoLengthUnit.Inches,
        LengthUnit.Feet => RhinoLengthUnit.Feet,
        _ => RhinoLengthUnit.Millimeters
    };

    private static JewelleryProfileKind ToDomainProfile(RhinoJewelleryProfileKind kind) => kind switch
    {
        RhinoJewelleryProfileKind.Flat => JewelleryProfileKind.Flat,
        RhinoJewelleryProfileKind.Rounded => JewelleryProfileKind.Rounded,
        RhinoJewelleryProfileKind.Round => JewelleryProfileKind.Round,
        RhinoJewelleryProfileKind.HalfRound => JewelleryProfileKind.HalfRound,
        RhinoJewelleryProfileKind.Square => JewelleryProfileKind.Square,
        RhinoJewelleryProfileKind.Rectangular => JewelleryProfileKind.Rectangular,
        RhinoJewelleryProfileKind.Oval => JewelleryProfileKind.Oval,
        RhinoJewelleryProfileKind.Tapered => JewelleryProfileKind.Tapered,
        RhinoJewelleryProfileKind.CustomClosed => JewelleryProfileKind.CustomClosed,
        _ => throw new DomainValidationException("Ring profile kind is unsupported.", nameof(kind))
    };
}
