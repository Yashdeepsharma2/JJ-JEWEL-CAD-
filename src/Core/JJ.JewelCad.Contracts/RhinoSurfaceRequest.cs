namespace JJ.JewelCad.Contracts;

/// <summary>
/// One typed advanced-surface operation.
///
/// Mutation operations (create, regenerate, Boolean) require a one-time 64-character hexadecimal approval; the
/// inspection operations forbid one. That asymmetry is what stops a replay: an approval that arrives with an
/// operation that does not mutate anything is itself suspicious and is refused.
/// </summary>
public sealed class RhinoSurfaceRequest
{
    public const int ApprovalLength = 64;

    public RhinoSurfaceRequest(
        RhinoSurfaceOperationKind operation,
        string designId,
        string componentId,
        string? displayName = null,
        RhinoSurfaceCategory category = RhinoSurfaceCategory.SweptSolid,
        RhinoSurfaceParameters? parameters = null,
        string? approvalId = null,
        string? booleanLeftComponentId = null,
        string? booleanRightComponentId = null,
        RhinoBooleanOperation booleanOperation = RhinoBooleanOperation.Union,
        string? continuityFirstComponentId = null,
        string? continuitySecondComponentId = null,
        RhinoContinuityLevel continuityRequested = RhinoContinuityLevel.Tangent,
        double continuityGapToleranceMillimeters = 0.002d,
        double continuityTangentToleranceDegrees = 0.5d,
        double continuityCurvatureTolerancePercent = 2d,
        string? parentComponentId = null,
        string? gemstoneId = null,
        string? settingId = null,
        string? documentId = null)
    {
        Operation = operation;
        DocumentId = documentId;
        DesignId = designId ?? string.Empty;
        ComponentId = componentId ?? string.Empty;
        DisplayName = displayName;
        Category = category;
        Parameters = parameters;
        ApprovalId = approvalId;
        BooleanLeftComponentId = booleanLeftComponentId;
        BooleanRightComponentId = booleanRightComponentId;
        BooleanOperation = booleanOperation;
        ContinuityFirstComponentId = continuityFirstComponentId;
        ContinuitySecondComponentId = continuitySecondComponentId;
        ContinuityRequested = continuityRequested;
        ContinuityGapToleranceMillimeters = continuityGapToleranceMillimeters;
        ContinuityTangentToleranceDegrees = continuityTangentToleranceDegrees;
        ContinuityCurvatureTolerancePercent = continuityCurvatureTolerancePercent;
        ParentComponentId = parentComponentId;
        GemstoneId = gemstoneId;
        SettingId = settingId;
    }

    public RhinoSurfaceOperationKind Operation { get; }

    /// <summary>
    /// The runtime document this operation targets.
    ///
    /// The dispatcher resolves the document from <c>payload.Surface?.DocumentId</c>, so this member is not optional: without
    /// it the dispatcher cannot compile, and with it left null every surface operation is refused as "document unavailable".
    /// It is appended last in the constructor so no existing positional call changes meaning.
    /// </summary>
    public string? DocumentId { get; }
    public string DesignId { get; }
    public string ComponentId { get; }
    public string? DisplayName { get; }
    public RhinoSurfaceCategory Category { get; }
    public RhinoSurfaceParameters? Parameters { get; }
    public string? ApprovalId { get; }
    public string? BooleanLeftComponentId { get; }
    public string? BooleanRightComponentId { get; }
    public RhinoBooleanOperation BooleanOperation { get; }
    public string? ContinuityFirstComponentId { get; }
    public string? ContinuitySecondComponentId { get; }
    public RhinoContinuityLevel ContinuityRequested { get; }
    public double ContinuityGapToleranceMillimeters { get; }
    public double ContinuityTangentToleranceDegrees { get; }
    public double ContinuityCurvatureTolerancePercent { get; }
    public string? ParentComponentId { get; }
    public string? GemstoneId { get; }
    public string? SettingId { get; }

    /// <summary>True when this operation changes the document and therefore needs a one-time approval.</summary>
    public static bool RequiresApproval(RhinoSurfaceOperationKind operation) => operation switch
    {
        RhinoSurfaceOperationKind.CreateSurface => true,
        RhinoSurfaceOperationKind.RegenerateComponent => true,
        RhinoSurfaceOperationKind.RemoveSurface => true,
        RhinoSurfaceOperationKind.BooleanCombine => true,
        RhinoSurfaceOperationKind.InspectSurface => false,
        RhinoSurfaceOperationKind.AnalyseContinuity => false,
        _ => true
    };

    /// <summary>Structural validation, run on both endpoints before any work starts.</summary>
    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoSurfaceOperationKind), Operation))
            return "The surface operation is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoSurfaceCategory), Category))
            return "The surface category is unsupported.";
        if ((DesignId is null || string.IsNullOrWhiteSpace(DesignId)))
            return "A surface operation requires a design id.";
        if ((ComponentId is null || string.IsNullOrWhiteSpace(ComponentId)))
            return "A surface operation requires a component id.";
        if (ComponentId.Length > 80)
            return "A component id must be at most 80 characters.";
        if (!IsStableId(ComponentId))
            return "A component id must be a stable 32-hex or GUID identifier.";
        if (DisplayName is not null && DisplayName.Length > 120)
            return "A display name must be at most 120 characters.";

        if (RequiresApproval(Operation))
        {
            if ((ApprovalId is null || string.IsNullOrWhiteSpace(ApprovalId)))
                return "This operation requires a one-time approval id.";
            if (ApprovalId!.Length != ApprovalLength)
                return $"An approval id must be exactly {ApprovalLength} characters.";
            foreach (var character in ApprovalId)
                if (!Uri.IsHexDigit(character)) return "An approval id must be hexadecimal.";
        }
        else if (!(ApprovalId is null || string.IsNullOrWhiteSpace(ApprovalId)))
        {
            return "An inspection request must not carry an approval id.";
        }

        switch (Operation)
        {
            case RhinoSurfaceOperationKind.CreateSurface:
            case RhinoSurfaceOperationKind.RegenerateComponent:
                if (Parameters is null)
                    return "Building geometry requires surface parameters.";
                var parameterError = Parameters!.Validate();
                if (parameterError is not null) return parameterError;
                if (Operation == RhinoSurfaceOperationKind.RegenerateComponent && Parameters!.ControlPoints is null &&
                    Parameters.LoftSections is null)
                    return "A regeneration has no geometry definition to rebuild from.";
                return null;

            case RhinoSurfaceOperationKind.InspectSurface:
                if (Parameters is not null)
                    return "An inspection must not carry replacement parameters.";
                return null;

            case RhinoSurfaceOperationKind.RemoveSurface:
                if (Parameters is not null)
                    return "A removal must not carry replacement parameters.";
                return null;

            case RhinoSurfaceOperationKind.BooleanCombine:
                if (!Enum.IsDefined(typeof(RhinoBooleanOperation), BooleanOperation))
                    return "The Boolean operation is unsupported.";
                if ((BooleanLeftComponentId is null || string.IsNullOrWhiteSpace(BooleanLeftComponentId)) ||
                    (BooleanRightComponentId is null || string.IsNullOrWhiteSpace(BooleanRightComponentId)))
                    return "A Boolean requires two component ids.";
                if (!IsStableId(BooleanLeftComponentId!) || !IsStableId(BooleanRightComponentId!))
                    return "Both Boolean operands must be stable 32-hex or GUID identifiers.";
                if (BooleanLeftComponentId == BooleanRightComponentId)
                    return "A Boolean requires two different components.";
                return null;

            case RhinoSurfaceOperationKind.AnalyseContinuity:
                if ((ContinuityFirstComponentId is null || string.IsNullOrWhiteSpace(ContinuityFirstComponentId)) ||
                    (ContinuitySecondComponentId is null || string.IsNullOrWhiteSpace(ContinuitySecondComponentId)))
                    return "A continuity analysis requires two component ids.";
                if (!IsStableId(ContinuityFirstComponentId!) || !IsStableId(ContinuitySecondComponentId!))
                    return "Both continuity components must be stable 32-hex or GUID identifiers.";
                if (ContinuityFirstComponentId == ContinuitySecondComponentId)
                    return "A continuity analysis requires two different components.";
                if (!Enum.IsDefined(typeof(RhinoContinuityLevel), ContinuityRequested))
                    return "The requested continuity level is unsupported.";
                if (!IsPositiveFinite(ContinuityGapToleranceMillimeters) ||
                    ContinuityGapToleranceMillimeters > 1d)
                    return "A continuity gap tolerance must be within (0, 1] mm.";
                if (!IsPositiveFinite(ContinuityTangentToleranceDegrees) ||
                    ContinuityTangentToleranceDegrees > 45d)
                    return "A continuity tangent tolerance must be within (0, 45] degrees.";
                if (!IsPositiveFinite(ContinuityCurvatureTolerancePercent) ||
                    ContinuityCurvatureTolerancePercent > 100d)
                    return "A continuity curvature tolerance must be within (0, 100] percent.";
                return null;

            default:
                return "The surface operation is unsupported.";
        }
    }

    private static bool IsStableId(string value)
    {
        var candidate = value.Replace("-", string.Empty);
        if (candidate.Length != 32) return false;
        foreach (var character in candidate)
            if (!Uri.IsHexDigit(character)) return false;
        return true;
    }

    private static bool IsPositiveFinite(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value) && value > 0d;
}
