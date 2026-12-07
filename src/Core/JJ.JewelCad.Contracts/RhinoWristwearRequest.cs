namespace JJ.JewelCad.Contracts;

/// <summary>
/// One typed wristwear command. Mutations carry a one-time 64-hex approval id; inspection carries neither an
/// approval id nor a parameter payload, so a read can never be turned into a write by a client that reuses a
/// request object.
///
/// Note what is NOT here: no script, no expression, no file path, no assembly name. The AI layer compiles a
/// user's intent into one of the five operations plus a parameter block, and that is the whole vocabulary it
/// has. There is no way to express "run this" through this type.
/// </summary>
public sealed class RhinoWristwearRequest
{
    public RhinoWristwearRequest(
        RhinoWristwearOperationKind operation,
        string? documentId,
        string? designId,
        string? componentId,
        string? approvalId,
        RhinoWristwearParameters? parameters = null)
    {
        Operation = operation;
        DocumentId = documentId;
        DesignId = designId;
        ComponentId = componentId;
        ApprovalId = approvalId;
        Parameters = parameters;
    }

    public RhinoWristwearOperationKind Operation { get; }
    public string? DocumentId { get; }

    /// <summary>Stable design id, so regeneration targets exactly one design.</summary>
    public string? DesignId { get; }

    /// <summary>Stable component id; required for component-level regeneration and inspected results.</summary>
    public string? ComponentId { get; }

    public string? ApprovalId { get; }
    public RhinoWristwearParameters? Parameters { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoWristwearOperationKind), Operation))
            return "The wristwear operation is unsupported.";
        if (!IsBounded(DocumentId, 200))
            return "A wristwear operation requires a bounded document id.";
        if (!RhinoWristwearParameters.IsStableId(DesignId))
            return "A wristwear operation requires a stable design id.";

        var mutatesDocument = Operation is RhinoWristwearOperationKind.CreateWristwear
            or RhinoWristwearOperationKind.RegenerateComponent
            or RhinoWristwearOperationKind.RemoveWristwear
            or RhinoWristwearOperationKind.SimulateOpening;

        if (mutatesDocument && !IsApprovalId(ApprovalId))
            return "A valid one-time approval identifier is required for a wristwear operation that changes the " +
                   "document.";
        if (!mutatesDocument && ApprovalId is not null)
            return "Read-only wristwear inspection must not carry an approval identifier.";

        if (Operation == RhinoWristwearOperationKind.RegenerateComponent &&
            !RhinoWristwearParameters.IsStableId(ComponentId))
            return "Component-level regeneration requires a stable component id.";
        if (Operation == RhinoWristwearOperationKind.SimulateOpening &&
            !RhinoWristwearParameters.IsStableId(ComponentId))
            return "An opening simulation requires a stable hinge component id.";

        if (Operation is RhinoWristwearOperationKind.CreateWristwear
            or RhinoWristwearOperationKind.RegenerateComponent
            or RhinoWristwearOperationKind.SimulateOpening)
        {
            if (Parameters is null) return "Wristwear parameters are required for this operation.";
            var parameterError = Parameters.Validate();
            if (parameterError is not null) return parameterError;
        }

        if (Operation == RhinoWristwearOperationKind.RemoveWristwear && Parameters is not null)
            return "Removing a wristwear design does not accept a parameter payload.";
        if (Operation == RhinoWristwearOperationKind.InspectWristwear && Parameters is not null)
            return "Wristwear inspection does not accept a parameter payload.";
        return null;
    }

    private static bool IsApprovalId(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static bool IsBounded(string? value, int maximumLength) =>
        !(value is null || string.IsNullOrWhiteSpace(value)) && value.Length <= maximumLength && !value.Any(char.IsControl);
}
