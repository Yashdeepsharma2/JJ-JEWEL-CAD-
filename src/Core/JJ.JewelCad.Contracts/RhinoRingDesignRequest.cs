namespace JJ.JewelCad.Contracts;

/// <summary>Closed typed advanced ring command; scripts and arbitrary command text are not representable.</summary>
public sealed class RhinoRingDesignRequest
{
    public RhinoRingDesignRequest(
        RhinoRingDesignOperationKind operation,
        string? documentId,
        string? designId,
        string? componentId,
        string? approvalId,
        RhinoRingDesignParameters? ringDesignParameters = null)
    {
        Operation = operation;
        DocumentId = documentId;
        DesignId = designId;
        ComponentId = componentId;
        ApprovalId = approvalId;
        RingDesignParameters = ringDesignParameters;
    }

    public RhinoRingDesignOperationKind Operation { get; }
    public string? DocumentId { get; }
    public string? DesignId { get; }
    public string? ComponentId { get; }
    public string? ApprovalId { get; }
    public RhinoRingDesignParameters? RingDesignParameters { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoRingDesignOperationKind), Operation))
            return "Ring design operation is unsupported.";
        if (!IsBounded(DocumentId, 200) || !IsStableId(DesignId) || !IsStableId(ComponentId))
            return "Ring design operation requires a bounded document ID and stable design/component identifiers.";

        var mutatesDocument = Operation is RhinoRingDesignOperationKind.CreateRingDesign or
            RhinoRingDesignOperationKind.RegenerateRingDesign;
        if (mutatesDocument && !IsApprovalId(ApprovalId))
            return "A valid one-time approval identifier is required for a ring design mutation.";
        if (!mutatesDocument && ApprovalId is not null)
            return "Read-only ring design inspection must not carry an approval identifier.";

        if (Operation is RhinoRingDesignOperationKind.CreateRingDesign or RhinoRingDesignOperationKind.RegenerateRingDesign)
            return RingDesignParameters?.Validate() ?? "Ring design parameters are required for creation or regeneration.";
        if (RingDesignParameters is not null)
            return "This ring design operation does not accept parameter payloads.";
        return null;
    }

    private static bool IsApprovalId(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool IsStableId(string? value) => IsBounded(value, 80) && Guid.TryParse(value, out _);
    private static bool IsBounded(string? value, int maximumLength) =>
        !(value is null || string.IsNullOrWhiteSpace(value)) && value.Length <= maximumLength && !value.Any(char.IsControl);
}
