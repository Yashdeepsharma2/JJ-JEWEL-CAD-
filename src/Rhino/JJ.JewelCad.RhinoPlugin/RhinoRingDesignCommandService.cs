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

/// <summary>Creates, inspects, and regenerates advanced parametric ring solids, preserving the last valid Brep until replacement succeeds.</summary>
internal sealed class RhinoRingDesignCommandService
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
    private const string AdvancedRingCategory = "AdvancedRing";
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

    public RhinoRingDesignCommandService(DocumentRevisionTracker revisions)
    {
        _revisions = revisions ?? throw new ArgumentNullException(nameof(revisions));
    }

    public RhinoRingDesignResult Execute(
        IpcEnvelope<RhinoToolRequest> envelope,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var request = envelope.Payload.RingDesign!;
        var documentId = document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture);
        var currentRevision = _revisions.GetRevision(document);
        if (!string.Equals(request.DocumentId, documentId, StringComparison.Ordinal))
            return Failure(envelope, request, "approval.document.mismatch", "The approved ring design request targets a different Rhino document.", documentRevision: currentRevision);
        if (!string.Equals(envelope.DocumentRevision, currentRevision, StringComparison.Ordinal))
            return Failure(envelope, request, "document.revision_changed", "The Rhino document changed after this ring design request was approved.", documentRevision: currentRevision);
        if (cancellationToken.IsCancellationRequested)
            return Failure(envelope, request, "operation.canceled", "The ring design operation was canceled before Rhino began the change.", documentRevision: currentRevision);

        var existing = FindComponentObjects(document, request.ComponentId!);
        if (existing.Any(item => !string.Equals(item.Attributes.GetUserString(DesignIdKey), request.DesignId, StringComparison.Ordinal) ||
                                 !string.Equals(item.Attributes.GetUserString(CategoryKey), AdvancedRingCategory, StringComparison.Ordinal)))
            return Failure(envelope, request, "component.identity.conflict", "The component identifier is already used by a different design.", documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));
        if (existing.Length > 1)
            return Failure(envelope, request, "component.geometry.ambiguous", "The component has multiple Rhino objects; regeneration was refused to preserve all existing geometry.", documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));

        if (request.Operation == RhinoRingDesignOperationKind.InspectRingDesign)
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

        if (request.Operation == RhinoRingDesignOperationKind.CreateRingDesign && existing.Length != 0)
            return Failure(envelope, request, "component.already_exists", "This ring design component already exists. Use regeneration rather than creating a duplicate.", documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));
        if (request.Operation == RhinoRingDesignOperationKind.RegenerateRingDesign && existing.Length == 0)
            return Failure(envelope, request, "component.geometry.missing", "The ring design component no longer exists in this Rhino document.", documentRevision: currentRevision);
        if (request.Operation == RhinoRingDesignOperationKind.RegenerateRingDesign && !IsValidEditableSolid(existing[0]))
            return Failure(envelope, request, "component.geometry.not_editable", "The existing component is invalid, locked, hidden, or not a closed Rhino solid; the last geometry was left untouched.", documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));

        if (!TryGetDocumentPrecision(document, out var precision, out var unitError))
            return Failure(envelope, request, "document.units.unsupported", unitError!, documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));

        RingDesignParameters domainParameters;
        try
        {
            domainParameters = ToDomainParameters(request.RingDesignParameters!);
        }
        catch (DomainValidationException)
        {
            var issue = new RhinoValidationIssueDto("ring.parameters.invalid", "Ring design parameters could not be represented by the validated jewellery domain model.", RhinoValidationSeverity.Error);
            return Failure(envelope, request, "ring.parameters.invalid", issue.Message, documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing), validationIssues: new[] { issue });
        }

        var preflight = domainParameters.Validate(precision);
        if (!preflight.IsValid)
            return Failure(envelope, request, "ring.validation.failed", "Ring design parameters do not meet the active Rhino document tolerance or jewellery-domain constraints.",
                documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing),
                validationIssues: ToContractIssues(preflight));

        using var newBrep = RhinoRingDesignGeometryEngine.Create(domainParameters, precision, out var geometryValidation);
        if (newBrep is null || !geometryValidation.IsValid)
            return Failure(envelope, request, "ring.geometry.invalid", "Rhino did not produce a valid closed advanced ring solid; existing geometry was not replaced.",
                documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing),
                validationIssues: ToContractIssues(geometryValidation));

        string parameterJson;
        try
        {
            parameterJson = JsonSerializer.Serialize(request.RingDesignParameters, JsonOptions);
            if (parameterJson.Length is < 1 or > 262_144)
                return Failure(envelope, request, "ring.parameters.too_large", "Ring design parameter state exceeds the supported per-component persistence size.",
                    documentRevision: currentRevision, geometryReferences: ToReferences(document, existing));
        }
        catch (JsonException)
        {
            return Failure(envelope, request, "ring.parameters.persistence_failed", "Ring design parameters could not be serialized for in-document persistence.",
                documentRevision: currentRevision, geometryReferences: ToReferences(document, existing));
        }

        if (!Workspace.NativeHostPreviewApproval.Review(document, new[] { newBrep }, "Advanced ring", parameterJson, cancellationToken, envelope.Deadline))
            return Failure(envelope, request, "preview.cancelled_or_stale", "Geometry approval cancelled or document changed; nothing committed.", documentRevision: currentRevision);
        var attributes = CreateAttributes(request, parameterJson);
        var priorRevision = currentRevision;
        var priorSequence = _revisions.GetCurrentSequence();
        var undoRecord = document.BeginUndoRecord(request.Operation == RhinoRingDesignOperationKind.CreateRingDesign
            ? "JJ-JEWEL-CAD create advanced ring"
            : "JJ-JEWEL-CAD regenerate advanced ring");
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
                return Failure(envelope, request, "ring.geometry.add_failed", "Rhino rejected the validated ring design Brep; the existing component remains unchanged.",
                    documentRevision: _revisions.GetRevision(document), geometryReferences: ToReferences(document, existing));
            changed = true;

            if (existing.Length == 1 && !document.Objects.Delete(existing[0].Id, true))
            {
                var removedStagedObject = document.Objects.Delete(createdId, true);
                cleanupFailed = !removedStagedObject;
                var refs = ToReferences(document, FindComponentObjects(document, request.ComponentId!));
                if (cleanupFailed)
                    _revisions.RecordChangeIfUnchanged(document, priorRevision, priorSequence, "ring_design.partial_regeneration", refs.Select(reference => reference.ObjectId), incrementsRevision: true);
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
                _revisions.RecordChangeIfUnchanged(document, priorRevision, priorSequence, "ring_design.partial_cancellation", new[] { createdId.ToString("D") }, incrementsRevision: true);
            return Failure(envelope, request, cleanupFailed ? "ring.cancellation.partial_failure" : "operation.canceled",
                cleanupFailed
                    ? "Cancellation arrived after Rhino created geometry and Rhino could not remove it. Inspect the document before any retry."
                    : "The ring design operation was canceled before a committed geometry replacement.",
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
                _revisions.RecordChangeIfUnchanged(document, priorRevision, priorSequence, "ring_design.partial_failure", new[] { createdId.ToString("D") }, incrementsRevision: true);
            return Failure(envelope, request, cleanupFailed ? "ring.operation.partial_failure" : "ring.operation.failed",
                cleanupFailed
                    ? "Rhino reported a partial ring design update that could not be rolled back. Inspect the document before retrying."
                    : "Rhino rejected the staged ring design operation. The previous valid component was preserved.",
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
                request.Operation == RhinoRingDesignOperationKind.CreateRingDesign ? "ring_design.created" : "ring_design.regenerated",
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
                "Rhino created the ring design, but reported an undo-record finalization problem. Verify the Undo command in Rhino before continuing.",
                GeometryValidationSeverity.Warning)));
        var response = new RhinoRingDesignResult(
            true,
            envelope.RequestId,
            resultRevision,
            changed,
            resultingReferences,
            ToContractIssues(validation),
            request.RingDesignParameters,
            null,
            undoFinalizationFailure is null ? "A validated advanced ring design solid was created and stored with versioned parameters." :
                "A validated advanced ring design solid was created; Rhino reported an undo-record finalization warning.");
        return response;
    }

    private RhinoRingDesignResult Inspect(
        IpcEnvelope<RhinoToolRequest> envelope,
        RhinoRingDesignRequest request,
        RhinoDoc document,
        string currentRevision,
        RhinoObject[] existing)
    {
        if (existing.Length == 0)
            return Failure(envelope, request, "component.geometry.missing", "No persisted advanced ring geometry is associated with this component identifier.", documentRevision: currentRevision);
        if (!IsValidEditableSolid(existing[0]))
            return Failure(envelope, request, "component.geometry.invalid", "The component is not a valid closed Rhino solid.", documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));
        if (!TryReadParameters(existing[0], out var parameters, out var error))
            return Failure(envelope, request, "component.state.corrupt", error!, documentRevision: currentRevision,
                geometryReferences: ToReferences(document, existing));
        return new RhinoRingDesignResult(
            true,
            envelope.RequestId,
            currentRevision,
            false,
            ToReferences(document, existing),
            Array.Empty<RhinoValidationIssueDto>(),
            parameters,
            null,
            "Persisted advanced ring design parameters and genuine Rhino solid were inspected without changing the document.");
    }

    private RhinoRingDesignResult Failure(
        IpcEnvelope<RhinoToolRequest> envelope,
        RhinoRingDesignRequest request,
        string errorCode,
        string message,
        string? documentRevision = null,
        bool geometryChanged = false,
        RhinoGeometryReferenceDto[]? geometryReferences = null,
        RhinoValidationIssueDto[]? validationIssues = null) =>
        new(false, null, documentRevision, geometryChanged, geometryReferences, validationIssues, null, errorCode, message);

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

    private static ObjectAttributes CreateAttributes(RhinoRingDesignRequest request, string parameterJson)
    {
        var attributes = new ObjectAttributes { Name = request.RingDesignParameters!.DisplayName };
        attributes.SetUserString(ManagedMarkerKey, "1");
        attributes.SetUserString(DesignIdKey, request.DesignId);
        attributes.SetUserString(ComponentIdKey, request.ComponentId);
        attributes.SetUserString(CategoryKey, AdvancedRingCategory);
        attributes.SetUserString(DisplayNameKey, request.RingDesignParameters.DisplayName);
        attributes.SetUserString(SchemaVersionKey, ComponentSchemaVersion.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString(ParameterVersionKey, request.RingDesignParameters.ParameterVersion.ToString(CultureInfo.InvariantCulture));
        attributes.SetUserString(ParameterJsonKey, parameterJson);
        attributes.SetUserString(ParameterFingerprintKey, Fingerprint(parameterJson));
        return attributes;
    }

    private static bool TryReadParameters(RhinoObject item, out RhinoRingDesignParameters? parameters, out string? error)
    {
        parameters = null;
        error = null;
        if (!int.TryParse(item.Attributes.GetUserString(SchemaVersionKey), NumberStyles.None, CultureInfo.InvariantCulture, out var schemaVersion) ||
            schemaVersion != ComponentSchemaVersion)
        {
            error = "The persisted advanced ring component schema version is unsupported.";
            return false;
        }
        var json = item.Attributes.GetUserString(ParameterJsonKey);
        if (string.IsNullOrWhiteSpace(json) || json.Length > 262_144)
        {
            error = "The persisted ring design parameter payload is missing or exceeds its safe size limit.";
            return false;
        }
        try
        {
            parameters = JsonSerializer.Deserialize<RhinoRingDesignParameters>(json, JsonOptions);
        }
        catch (JsonException)
        {
            error = "The persisted ring design parameter payload is malformed or contains unsupported fields.";
            return false;
        }
        if (parameters is null || parameters.Validate() is not null ||
            !string.Equals(item.Attributes.GetUserString(ParameterVersionKey), parameters.ParameterVersion.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) ||
            !string.Equals(item.Attributes.GetUserString(ParameterFingerprintKey), Fingerprint(json), StringComparison.Ordinal))
        {
            error = "The persisted ring design parameter version, constraints, or fingerprint did not validate.";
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

    private static string CreateFingerprint(IpcEnvelope<RhinoToolRequest> envelope, RhinoRingDesignRequest request, string documentId)
    {
        var parameters = JsonSerializer.Serialize(request.RingDesignParameters, JsonOptions);
        var value = string.Join("|", envelope.Operation, documentId, envelope.DocumentRevision,
            request.Operation.ToString(), request.DesignId, request.ComponentId, Fingerprint(parameters));
        return Fingerprint(value);
    }

    private static RingDesignParameters ToDomainParameters(RhinoRingDesignParameters parameters)
    {
        var unit = ToDomainUnit(parameters.Unit);
        return new RingDesignParameters(
            FromContractStyle(parameters.Style),
            Length.From(parameters.InnerDiameter, unit),
            ToDomainShank(parameters.Shank),
            ToDomainShoulder(parameters.Shoulders),
            ToDomainHead(parameters.Head),
            ToDomainArrangement(parameters.Stones, parameters.Unit),
            parameters.Material,
            parameters.DisplayName,
            parameters.ParameterVersion);
    }

    private static RingShankParameters ToDomainShank(RhinoRingShankParameters shank)
    {
        var unit = ToDomainUnit(shank.Unit);
        var profile = shank.CustomProfileId is null ? null : new JewelleryProfileDefinition(
            shank.CustomProfileId,
            FromContractJewelleryProfileKind(shank.CustomProfileKind),
            shank.CustomProfileKind == RhinoJewelleryProfileKind.Tapered ? shank.TaperRatio : 0d,
            shank.CustomVertices?.Select(vertex => new ProfileVertex(vertex.RadialFraction, vertex.AxialFraction)));
        return new RingShankParameters(
            FromContractShankKind(shank.Kind),
            Length.From(shank.Width, unit),
            Length.From(shank.Thickness, unit),
            shank.TaperRatio,
            shank.SplitDistance > 0d ? Length.From(shank.SplitDistance, unit) : null,
            shank.TwistDegrees,
            shank.CurvatureRatio,
            shank.Symmetric,
            profile);
    }

    private static RingShoulderParameters ToDomainShoulder(RhinoRingShoulderParameters shoulders)
    {
        var unit = ToDomainUnit(shoulders.Unit);
        return new RingShoulderParameters(
            FromContractShoulderKind(shoulders.Kind),
            Length.From(shoulders.Width, unit),
            Length.From(shoulders.Height, unit),
            Length.From(shoulders.Thickness, unit),
            Length.From(shoulders.HeadHeight, unit),
            shoulders.HeadPosition,
            FromContractSide(shoulders.Side),
            shoulders.Symmetric);
    }

    private static RingHeadParameters ToDomainHead(RhinoRingHeadParameters head)
    {
        var unit = ToDomainUnit(head.Unit);
        return new RingHeadParameters(
            FromContractHeadKind(head.Kind),
            Length.From(head.HeightAboveShank, unit),
            head.ProngCount == 0 ? 4 : head.ProngCount,
            Length.From(head.BezelWallThickness, unit));
    }

    private static StoneArrangementParameters ToDomainArrangement(RhinoStoneArrangementParameters stones, RhinoLengthUnit designUnit)
    {
        var unit = ToDomainUnit(designUnit);
        return new StoneArrangementParameters(
            FromContractArrangementKind(stones.Kind),
            FromContractGemstone(stones.CenterStone, designUnit),
            FromContractGemstone(stones.SideStone, designUnit),
            FromContractGemstone(stones.HaloStone, designUnit),
            stones.HaloCount,
            Length.From(stones.Spacing, unit),
            Length.From(stones.Clearance, unit),
            Length.From(stones.HeightAboveSeat, unit),
            stones.ArcDegrees,
            stones.RowCount);
    }

    private static GemstoneParameters? FromContractGemstone(RhinoGemstoneParameters? stone, RhinoLengthUnit designUnit)
    {
        if (stone is null) return null;
        var unit = ToDomainUnit(designUnit);
        return new GemstoneParameters(
            FromContractCutKind(stone.Cut),
            Length.From(stone.Diameter, unit),
            Length.From(stone.Width, unit),
            Length.From(stone.Height, unit),
            stone.RotationDegrees);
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
        _ => throw new DomainValidationException("Ring design request uses an unsupported length unit.", nameof(unit))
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

    private static RingStyleKind FromContractStyle(RhinoRingStyleKind kind) => kind switch
    {
        RhinoRingStyleKind.Solitaire => RingStyleKind.Solitaire,
        RhinoRingStyleKind.Halo => RingStyleKind.Halo,
        RhinoRingStyleKind.DoubleHalo => RingStyleKind.DoubleHalo,
        RhinoRingStyleKind.ThreeStone => RingStyleKind.ThreeStone,
        RhinoRingStyleKind.FiveStone => RingStyleKind.FiveStone,
        RhinoRingStyleKind.SevenStone => RingStyleKind.SevenStone,
        RhinoRingStyleKind.Eternity => RingStyleKind.Eternity,
        RhinoRingStyleKind.HalfEternity => RingStyleKind.HalfEternity,
        RhinoRingStyleKind.WeddingBand => RingStyleKind.WeddingBand,
        RhinoRingStyleKind.Engagement => RingStyleKind.Engagement,
        _ => throw new DomainValidationException("Ring style kind is unsupported.", nameof(kind))
    };

    private static RingShankKind FromContractShankKind(RhinoRingShankKind kind) => kind switch
    {
        RhinoRingShankKind.Straight => RingShankKind.Straight,
        RhinoRingShankKind.Tapered => RingShankKind.Tapered,
        RhinoRingShankKind.ReverseTapered => RingShankKind.ReverseTapered,
        RhinoRingShankKind.Split => RingShankKind.Split,
        RhinoRingShankKind.Double => RingShankKind.Double,
        RhinoRingShankKind.Twisted => RingShankKind.Twisted,
        RhinoRingShankKind.Bypass => RingShankKind.Bypass,
        RhinoRingShankKind.KnifeEdge => RingShankKind.KnifeEdge,
        RhinoRingShankKind.Cathedral => RingShankKind.Cathedral,
        RhinoRingShankKind.CustomProfile => RingShankKind.CustomProfile,
        _ => throw new DomainValidationException("Shank kind is unsupported.", nameof(kind))
    };

    private static RingShoulderKind FromContractShoulderKind(RhinoRingShoulderKind kind) => kind switch
    {
        RhinoRingShoulderKind.Plain => RingShoulderKind.Plain,
        RhinoRingShoulderKind.StoneSet => RingShoulderKind.StoneSet,
        RhinoRingShoulderKind.Pave => RingShoulderKind.Pave,
        RhinoRingShoulderKind.Channel => RingShoulderKind.Channel,
        RhinoRingShoulderKind.Bezel => RingShoulderKind.Bezel,
        RhinoRingShoulderKind.Cathedral => RingShoulderKind.Cathedral,
        RhinoRingShoulderKind.Split => RingShoulderKind.Split,
        RhinoRingShoulderKind.Decorative => RingShoulderKind.Decorative,
        _ => throw new DomainValidationException("Shoulder kind is unsupported.", nameof(kind))
    };

    private static RingHeadKind FromContractHeadKind(RhinoRingHeadKind kind) => kind switch
    {
        RhinoRingHeadKind.None => RingHeadKind.None,
        RhinoRingHeadKind.Raised => RingHeadKind.Raised,
        RhinoRingHeadKind.Cathedral => RingHeadKind.Cathedral,
        RhinoRingHeadKind.Bezel => RingHeadKind.Bezel,
        RhinoRingHeadKind.ProngBasket => RingHeadKind.ProngBasket,
        RhinoRingHeadKind.Custom => RingHeadKind.Custom,
        _ => throw new DomainValidationException("Head kind is unsupported.", nameof(kind))
    };

    private static RingSide FromContractSide(RhinoRingSide side) => side switch
    {
        RhinoRingSide.Both => RingSide.Both,
        RhinoRingSide.Left => RingSide.Left,
        RhinoRingSide.Right => RingSide.Right,
        _ => throw new DomainValidationException("Shoulder side is unsupported.", nameof(side))
    };

    private static StoneArrangementKind FromContractArrangementKind(RhinoStoneArrangementKind kind) => kind switch
    {
        RhinoStoneArrangementKind.None => StoneArrangementKind.None,
        RhinoStoneArrangementKind.SingleCenter => StoneArrangementKind.SingleCenter,
        RhinoStoneArrangementKind.ThreeStone => StoneArrangementKind.ThreeStone,
        RhinoStoneArrangementKind.FiveStone => StoneArrangementKind.FiveStone,
        RhinoStoneArrangementKind.SevenStone => StoneArrangementKind.SevenStone,
        RhinoStoneArrangementKind.CircularHalo => StoneArrangementKind.CircularHalo,
        RhinoStoneArrangementKind.DoubleHalo => StoneArrangementKind.DoubleHalo,
        RhinoStoneArrangementKind.StraightRow => StoneArrangementKind.StraightRow,
        RhinoStoneArrangementKind.CurvedRow => StoneArrangementKind.CurvedRow,
        RhinoStoneArrangementKind.HalfEternity => StoneArrangementKind.HalfEternity,
        RhinoStoneArrangementKind.FullEternity => StoneArrangementKind.FullEternity,
        _ => throw new DomainValidationException("Stone arrangement kind is unsupported.", nameof(kind))
    };

    private static StoneCutKind FromContractCutKind(RhinoStoneCutKind cut) => cut switch
    {
        RhinoStoneCutKind.Round => StoneCutKind.Round,
        RhinoStoneCutKind.Princess => StoneCutKind.Princess,
        RhinoStoneCutKind.Oval => StoneCutKind.Oval,
        RhinoStoneCutKind.Pear => StoneCutKind.Pear,
        RhinoStoneCutKind.Emerald => StoneCutKind.Emerald,
        RhinoStoneCutKind.Marquise => StoneCutKind.Marquise,
        RhinoStoneCutKind.Cushion => StoneCutKind.Cushion,
        _ => throw new DomainValidationException("Stone cut kind is unsupported.", nameof(cut))
    };

    private static JewelleryProfileKind FromContractJewelleryProfileKind(RhinoJewelleryProfileKind kind) => kind switch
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
