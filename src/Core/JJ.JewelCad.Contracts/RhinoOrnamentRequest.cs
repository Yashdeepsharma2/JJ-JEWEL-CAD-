namespace JJ.JewelCad.Contracts;

/// <summary>
/// Closed typed ornament command. Mutations require a one-time 64-hex approval id; inspection must carry neither an
/// approval id nor a parameter payload.
/// </summary>
public sealed class RhinoOrnamentRequest
{
    public RhinoOrnamentRequest(
        RhinoOrnamentOperationKind operation,
        string? documentId,
        string? designId,
        string? componentId,
        string? ornamentId,
        string? approvalId,
        RhinoOrnamentParameters? ornamentParameters = null,
        RhinoOrnamentConnection[]? connections = null)
    {
        Operation = operation;
        DocumentId = documentId;
        DesignId = designId;
        ComponentId = componentId;
        OrnamentId = ornamentId;
        ApprovalId = approvalId;
        OrnamentParameters = ornamentParameters;
        Connections = connections;
    }

    public RhinoOrnamentOperationKind Operation { get; }
    public string? DocumentId { get; }
    public string? DesignId { get; }
    public string? ComponentId { get; }

    /// <summary>Stable ornament id (32 hex or GUID) so regeneration targets exactly one ornament.</summary>
    public string? OrnamentId { get; }
    public string? ApprovalId { get; }
    public RhinoOrnamentParameters? OrnamentParameters { get; }

    /// <summary>Optional joins to record with the created components. Never used for geometry.</summary>
    public RhinoOrnamentConnection[]? Connections { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoOrnamentOperationKind), Operation))
            return "The ornament operation is unsupported.";
        if (!IsBounded(DocumentId, 200) || !RhinoOrnamentConnection.IsStableId(DesignId) ||
            !RhinoOrnamentConnection.IsStableId(ComponentId))
            return "An ornament operation requires a bounded document id and stable design/component identifiers.";
        if (!RhinoOrnamentConnection.IsStableId(OrnamentId))
            return "An ornament operation requires a stable 32-character ornament id.";

        var mutatesDocument = Operation is RhinoOrnamentOperationKind.CreateOrnament
            or RhinoOrnamentOperationKind.RegenerateOrnament or RhinoOrnamentOperationKind.RemoveOrnament;

        if (mutatesDocument && !IsApprovalId(ApprovalId))
            return "A valid one-time approval identifier is required for an ornament mutation.";
        if (!mutatesDocument && ApprovalId is not null)
            return "Read-only ornament inspection must not carry an approval identifier.";

        if (mutatesDocument && Operation != RhinoOrnamentOperationKind.RemoveOrnament)
        {
            if (OrnamentParameters is null) return "Ornament parameters are required for creation or regeneration.";
            var parameterError = OrnamentParameters.Validate();
            if (parameterError is not null) return parameterError;
        }

        if (Operation == RhinoOrnamentOperationKind.RemoveOrnament && OrnamentParameters is not null)
            return "Removing an ornament does not accept a parameter payload.";
        if (!mutatesDocument && OrnamentParameters is not null)
            return "Ornament inspection does not accept a parameter payload.";

        if (Connections is not null)
        {
            if (Connections.Length > 64) return "At most 64 connections may be recorded with one ornament operation.";
            foreach (var connection in Connections)
            {
                if (connection is null) return "A recorded connection cannot be null.";
                var connectionError = connection.Validate();
                if (connectionError is not null) return connectionError;
            }
        }
        return null;
    }

    private static bool IsApprovalId(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool IsBounded(string? value, int maximumLength) =>
        !(value is null || string.IsNullOrWhiteSpace(value)) && value.Length <= maximumLength && !value.Any(char.IsControl);
}
