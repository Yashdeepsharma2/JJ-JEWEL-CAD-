namespace JJ.JewelCad.Domain;

/// <summary>Document-bound typed ring operation; scripts and arbitrary command text are not representable.</summary>
public sealed class JewelleryModellingRequest
{
    public JewelleryModellingRequest(
        JewelleryModellingOperationKind operation,
        string documentId,
        string documentRevision,
        string designId,
        string componentId,
        string? approvalId = null,
        RingBandParameters? ringBandParameters = null,
        RingDesignParameters? ringDesignParameters = null)
    {
        if (!Enum.IsDefined(typeof(JewelleryModellingOperationKind), operation))
            throw new DomainValidationException("Jewellery modelling operation is unsupported.", nameof(operation));
        Operation = operation;
        DocumentId = Guard.Required(documentId, nameof(documentId), 200);
        DocumentRevision = Guard.Required(documentRevision, nameof(documentRevision), 160);
        DesignId = Guard.Required(designId, nameof(designId), 80);
        ComponentId = Guard.Required(componentId, nameof(componentId), 80);
        if (operation is JewelleryModellingOperationKind.InspectRingBand or JewelleryModellingOperationKind.InspectRingDesign)
        {
            if (approvalId is not null || ringBandParameters is not null || ringDesignParameters is not null)
                throw new DomainValidationException("Inspection must not include an approval token or replacement parameters.", nameof(approvalId));
        }
        else if (operation is JewelleryModellingOperationKind.CreateRingDesign or JewelleryModellingOperationKind.RegenerateRingDesign)
        {
            if (ringBandParameters is not null)
                throw new DomainValidationException("A ring-band parameter payload cannot be used for an advanced ring design operation.", nameof(ringBandParameters));
            ApprovalId = RequireApprovalId(approvalId);
            RingDesignParameters = ringDesignParameters ?? throw new ArgumentNullException(nameof(ringDesignParameters));
        }
        else
        {
            ApprovalId = RequireApprovalId(approvalId);
            RingBandParameters = ringBandParameters ?? throw new ArgumentNullException(nameof(ringBandParameters));
        }
    }

    public JewelleryModellingOperationKind Operation { get; }
    public string DocumentId { get; }
    public string DocumentRevision { get; }
    public string DesignId { get; }
    public string ComponentId { get; }
    public string? ApprovalId { get; }
    public RingBandParameters? RingBandParameters { get; }
    public RingDesignParameters? RingDesignParameters { get; }

    private static string RequireApprovalId(string? value)
    {
        var approvalId = Guard.Required(value ?? string.Empty, nameof(value), 64);
        if (approvalId.Length != 64 || !approvalId.All(Uri.IsHexDigit))
            throw new DomainValidationException("Approval ID must be a one-time 256-bit hexadecimal token.", nameof(value));
        return approvalId;
    }
}
