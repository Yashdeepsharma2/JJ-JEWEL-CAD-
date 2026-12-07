using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

/// <summary>The advanced geometry operations the application can ask the Rhino host to perform.</summary>
public enum SurfaceModellingOperation
{
    /// <summary>Builds advanced geometry from a definition and adds the real object to the document.</summary>
    Generate = 0,

    /// <summary>Rebuilds one existing component in place from its stored definition.</summary>
    Regenerate = 1,

    /// <summary>Removes the design's advanced-geometry objects.</summary>
    Remove = 2,

    /// <summary>Reports the geometry already in the document without changing it.</summary>
    Inspect = 3,

    /// <summary>Runs a Boolean between two existing components on real Breps.</summary>
    Boolean = 4,

    /// <summary>Measures continuity between two existing components.</summary>
    AnalyseContinuity = 5
}

/// <summary>
/// A single advanced-geometry operation, bound to stable ids and the document revision it was built against.
///
/// The definition is carried whole, exactly as for wristwear: the domain configuration is the only thing the host
/// is allowed to build from, and carrying a parameter bag would let the panel and the host drift apart on defaults.
///
/// <see cref="OperationId"/> is the stable regeneration key. It is derived from the design, component and operation
/// kind, so asking for the same regeneration twice addresses the same stored definition — the host can use it to
/// recognise a repeat rather than build a second, subtly different solid.
/// </summary>
public sealed record AdvancedGeometryModellingRequest(
    SurfaceModellingOperation Operation,
    AdvancedGeometryCategory Category,
    string ApprovalId,
    string DocumentId,
    string DesignId,
    string ComponentId,
    string DocumentRevision,
    IReadOnlyList<SurfacePoint3>? ControlPoints = null,
    int Degree = 3,
    bool Closed = false,
    IReadOnlyList<IReadOnlyList<SurfacePoint3>>? LoftSections = null,
    SweepConfiguration? Sweep = null,
    LoftConfiguration? Loft = null,
    RevolveConfiguration? Revolve = null,
    SubdConfiguration? Subd = null,
    SurfaceDecorationBuilder.DecorationConfiguration? Decoration = null,
    string? BooleanLeftComponentId = null,
    string? BooleanRightComponentId = null,
    BooleanOperationKind BooleanOperation = BooleanOperationKind.Union,
    string? ContinuityFirstComponentId = null,
    string? ContinuitySecondComponentId = null,
    ContinuityLevel ContinuityRequested = ContinuityLevel.Tangent,
    ContinuityTolerance? ContinuityTolerance = null)
{
    public static AdvancedGeometryModellingRequest For(
        SurfaceModellingOperation operation,
        AdvancedGeometryCategory category,
        string approvalId,
        string documentId,
        string designId,
        string componentId,
        string documentRevision) =>
        new(operation, category, approvalId, documentId, designId, componentId, documentRevision);

    /// <summary>
    /// The stable operation key. Deterministic from (design, component, operation), never from a timestamp or a
    /// random value, so the same logical request maps to the same key across sessions and across a save/reopen.
    /// </summary>
    public string OperationId => $"{DesignId}/{ComponentId}/{Operation.ToString().ToLowerInvariant()}/1.0.0";

    /// <summary>True when this operation changes the document and so must carry an approval.</summary>
    public bool RequiresApproval => Operation is not (SurfaceModellingOperation.Inspect or
        SurfaceModellingOperation.AnalyseContinuity);

    /// <summary>Cheap structural validation performed before the payload reaches the host.</summary>
    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(SurfaceModellingOperation), Operation))
            return "The surface operation is unsupported.";
        if (!Enum.IsDefined(typeof(AdvancedGeometryCategory), Category))
            return "The advanced geometry category is unsupported.";
        if ((DocumentId is null || string.IsNullOrWhiteSpace(DocumentId))) return "A document id is required.";
        if ((DesignId is null || string.IsNullOrWhiteSpace(DesignId))) return "A design id is required.";
        if ((ComponentId is null || string.IsNullOrWhiteSpace(ComponentId))) return "A component id is required.";
        if (ComponentId.Length > 80) return "A component id must be at most 80 characters.";
        if ((DocumentRevision is null || string.IsNullOrWhiteSpace(DocumentRevision))) return "A document revision is required.";

        if (RequiresApproval)
        {
            if ((ApprovalId is null || string.IsNullOrWhiteSpace(ApprovalId)) || ApprovalId.Length != 64)
                return "A 64-character approval id is required.";
            foreach (var character in ApprovalId)
                if (!Uri.IsHexDigit(character)) return "The approval id must be hexadecimal.";
        }
        else if (!(ApprovalId is null || string.IsNullOrWhiteSpace(ApprovalId)))
        {
            return "An inspection must not carry an approval id.";
        }

        switch (Operation)
        {
            case SurfaceModellingOperation.Generate:
            case SurfaceModellingOperation.Regenerate:
                return ValidateDefinition();

            case SurfaceModellingOperation.Inspect:
            case SurfaceModellingOperation.Remove:
                return HasDefinitionPart()
                    ? "An inspection or removal must not carry a replacement definition."
                    : null;

            case SurfaceModellingOperation.Boolean:
                if (!Enum.IsDefined(typeof(BooleanOperationKind), BooleanOperation))
                    return "The Boolean operation is unsupported.";
                if ((BooleanLeftComponentId is null || string.IsNullOrWhiteSpace(BooleanLeftComponentId)) ||
                    (BooleanRightComponentId is null || string.IsNullOrWhiteSpace(BooleanRightComponentId)))
                    return "A Boolean requires two component ids.";
                if (string.Equals(BooleanLeftComponentId, BooleanRightComponentId, StringComparison.Ordinal))
                    return "A Boolean requires two different components.";
                return HasDefinitionPart() ? "A Boolean must not carry a replacement definition." : null;

            case SurfaceModellingOperation.AnalyseContinuity:
                if ((ContinuityFirstComponentId is null || string.IsNullOrWhiteSpace(ContinuityFirstComponentId)) ||
                    (ContinuitySecondComponentId is null || string.IsNullOrWhiteSpace(ContinuitySecondComponentId)))
                    return "A continuity analysis requires two component ids.";
                if (string.Equals(ContinuityFirstComponentId, ContinuitySecondComponentId,
                        StringComparison.Ordinal))
                    return "A continuity analysis requires two different components.";
                if (!Enum.IsDefined(typeof(ContinuityLevel), ContinuityRequested))
                    return "The requested continuity level is unsupported.";
                return HasDefinitionPart() ? "A continuity analysis must not carry a replacement definition." : null;

            default:
                return "The surface operation is unsupported.";
        }
    }

    private bool HasDefinitionPart() =>
        ControlPoints is not null || LoftSections is not null || Sweep is not null || Loft is not null ||
        Revolve is not null || Subd is not null || Decoration is not null;

    /// <summary>
    /// The definition must match the category: a swept-solid request with a loft configuration is a client bug, and
    /// reconciling it silently would build something the caller did not ask for.
    /// </summary>
    private string? ValidateDefinition()
    {
        var supplied = 0;
        if (ControlPoints is not null) supplied++;
        if (LoftSections is not null) supplied++;
        if (Sweep is not null) supplied++;
        if (Loft is not null) supplied++;
        if (Revolve is not null) supplied++;
        if (Subd is not null) supplied++;
        if (Decoration is not null) supplied++;
        if (supplied != 1)
            return "A build requires exactly one geometry definition.";

        switch (Category)
        {
            case AdvancedGeometryCategory.NurbsCurve:
                return ControlPoints is null
                    ? "A NURBS curve build requires control points."
                    : ControlPoints!.Count < Degree + 1
                        ? "The curve has fewer points than its degree requires."
                        : null;

            case AdvancedGeometryCategory.NurbsSurface:
                return ControlPoints is null && LoftSections is null
                    ? "A NURBS surface build requires a control net or boundary sections."
                    : null;

            case AdvancedGeometryCategory.SweptSolid:
                // A variable-radius pipe is a swept solid with a radius profile, so it arrives here as a sweep.
                return Sweep is null ? "A swept-solid build requires a sweep configuration." : null;

            case AdvancedGeometryCategory.LoftedSurface:
                return Loft is null && LoftSections is null
                    ? "A lofted-surface build requires sections or a loft configuration."
                    : null;

            case AdvancedGeometryCategory.RevolvedSurface:
                return Revolve is null ? "A revolved-solid build requires a revolve configuration." : null;

            case AdvancedGeometryCategory.SubdForm:
                return Subd is null ? "A SubD build requires a SubD configuration." : null;

            case AdvancedGeometryCategory.BooleanResult:
                return "A Boolean result is produced by the Boolean operation, not by a build.";

            case AdvancedGeometryCategory.DecorativeSurface:
                return Decoration is null && LoftSections is null
                    ? "A decorated surface requires a base surface or decoration configuration."
                    : null;

            default:
                return "The advanced geometry category is unsupported.";
        }
    }
}

/// <summary>
/// Result of an advanced-geometry operation: what the host built, the volumes it measured and why it refused
/// anything it refused.
///
/// <see cref="RecoveredFromVersion"/> is the field that keeps a failed regeneration honest: the previous geometry is
/// still in the document, and a result that said nothing would let a panel imply the model changed when it did not.
/// </summary>
public sealed record AdvancedGeometryModellingResult(
    bool Succeeded,
    string DesignId,
    string ComponentId,
    string OperationId,
    IReadOnlyList<AdvancedGeometryHostObject> Objects,
    IReadOnlyList<GeometryValidationIssue> Issues,
    string? FailureCode,
    double TotalVolumeCubicMillimeters,
    ContinuityLevel AchievedContinuity,
    string? RecoveredFromVersion,
    string? EngineVersion)
{
    public static AdvancedGeometryModellingResult Failure(string designId, string componentId,
        string operationId, string code, string message) =>
        new(false, designId, componentId, operationId, Array.Empty<AdvancedGeometryHostObject>(),
            new[] { new GeometryValidationIssue(code, message, GeometryValidationSeverity.Error) }, code, 0d,
            ContinuityLevel.Disconnected, null, null);

    /// <summary>True when the host could not confirm whether the operation landed - never retried automatically.</summary>
    public bool OutcomeUncertain =>
        !Succeeded && string.Equals(FailureCode, "surface.operation.state_uncertain", StringComparison.Ordinal);

    /// <summary>True when the objects in the document are the previous version, not a new one.</summary>
    public bool IsShowingPreviousGeometry => RecoveredFromVersion is not null;

    public int ErrorCount => Issues.Count(issue => issue.Severity == GeometryValidationSeverity.Error);
    public int WarningCount => Issues.Count(issue => issue.Severity == GeometryValidationSeverity.Warning);

    public int SolidCount => Objects.Count(item => item.IsClosedSolid);

    /// <summary>
    /// True when at least one limitation warning survived the round trip. A result that dropped "a SubD conversion
    /// does not preserve SubD editing" would let the UI imply editable SubD it no longer has.
    /// </summary>
    public bool CarriesGeometryLimitationDisclosure =>
        Issues.Any(issue =>
            issue.Message.IndexOf("does not preserve", StringComparison.OrdinalIgnoreCase) >= 0 ||
            issue.Message.IndexOf("not a", StringComparison.OrdinalIgnoreCase) >= 0 ||
            issue.Message.IndexOf("cannot be claimed", StringComparison.OrdinalIgnoreCase) >= 0);
}

/// <summary>One created Rhino object, keyed by the stable component id so component links survive regeneration.</summary>
public sealed record AdvancedGeometryHostObject(
    string UserStringKey,
    Guid ObjectId,
    string PartLabel,
    string PartKind,
    double VolumeCubicMillimeters,
    bool IsClosedSolid);

/// <summary>The transport the application uses to place advanced geometry in Rhino.</summary>
public interface IAdvancedGeometryModellingService
{
    public Task<AdvancedGeometryModellingResult> ExecuteAsync(AdvancedGeometryModellingRequest request,
        CancellationToken cancellationToken);
}
