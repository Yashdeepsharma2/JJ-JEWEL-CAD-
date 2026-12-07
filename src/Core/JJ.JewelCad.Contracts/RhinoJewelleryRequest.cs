namespace JJ.JewelCad.Contracts;

/// <summary>Closed typed jewellery command. Supported commands never accept scripts or arbitrary Rhino command text.</summary>
public sealed class RhinoJewelleryRequest
{
    public RhinoJewelleryRequest(
        RhinoJewelleryOperationKind operation,
        string? documentId,
        string? designId,
        string? componentId,
        string? approvalId,
        RhinoRingBandParameters? ringBandParameters = null)
    {
        Operation = operation;
        DocumentId = documentId;
        DesignId = designId;
        ComponentId = componentId;
        ApprovalId = approvalId;
        RingBandParameters = ringBandParameters;
    }

    public RhinoJewelleryOperationKind Operation { get; }
    public string? DocumentId { get; }
    public string? DesignId { get; }
    public string? ComponentId { get; }
    public string? ApprovalId { get; }
    public RhinoRingBandParameters? RingBandParameters { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoJewelleryOperationKind), Operation))
            return "Jewellery operation is unsupported.";
        if (!IsBounded(DocumentId, 200) || !IsStableId(DesignId) || !IsStableId(ComponentId))
            return "Jewellery operation requires a bounded document ID and stable design/component identifiers.";

        var mutatesDocument = Operation is RhinoJewelleryOperationKind.CreateRingBand or
            RhinoJewelleryOperationKind.RegenerateRingBand;
        if (mutatesDocument && !IsApprovalId(ApprovalId))
            return "A valid one-time approval identifier is required for a jewellery mutation.";
        if (!mutatesDocument && ApprovalId is not null)
            return "Read-only jewellery inspection must not carry an approval identifier.";

        if (Operation is RhinoJewelleryOperationKind.CreateRingBand or RhinoJewelleryOperationKind.RegenerateRingBand)
            return RingBandParameters?.Validate() ?? "Ring parameters are required for creation or regeneration.";
        if (RingBandParameters is not null)
            return "This jewellery operation does not accept ring parameter payloads.";
        return null;
    }

    private static bool IsApprovalId(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool IsStableId(string? value) => IsBounded(value, 80) && Guid.TryParse(value, out _);
    private static bool IsBounded(string? value, int maximumLength) =>
        !(value is null || string.IsNullOrWhiteSpace(value)) && value.Length <= maximumLength && !value.Any(char.IsControl);
}
