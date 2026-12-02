namespace JJ.JewelCad.Domain;

/// <summary>Typed gemstone operations understood by the Rhino bridge. No command/script text is representable.</summary>
public enum GemstoneModellingOperationKind
{
    CreateGemstone = 0,
    RegenerateGemstone = 1,
    InspectGemstone = 2
}

/// <summary>
/// Document-bound typed gemstone operation request. Creation and regeneration require a one-time
/// 256-bit approval token; inspection is read-only and must not carry one.
/// </summary>
public sealed class GemstoneModellingRequest
{
    public GemstoneModellingRequest(
        GemstoneModellingOperationKind operation,
        string documentId,
        string documentRevision,
        string designId,
        string componentId,
        string? approvalId = null,
        GemstoneDefinition? definition = null)
    {
        if (!Enum.IsDefined(typeof(GemstoneModellingOperationKind), operation))
            throw new DomainValidationException("Gemstone operation is unsupported.", nameof(operation));
        Operation = operation;
        DocumentId = Guard.Required(documentId, nameof(documentId), 200);
        DocumentRevision = Guard.Required(documentRevision, nameof(documentRevision), 160);
        DesignId = Guard.Required(designId, nameof(designId), 80);
        ComponentId = Guard.Required(componentId, nameof(componentId), 80);
        if (!Guid.TryParse(DesignId, out _) || !Guid.TryParse(ComponentId, out _))
            throw new DomainValidationException("Design and component identifiers must be stable GUIDs.", nameof(designId));

        var mutatesDocument = operation is GemstoneModellingOperationKind.CreateGemstone or GemstoneModellingOperationKind.RegenerateGemstone;
        if (mutatesDocument)
        {
            ApprovalId = RequireApprovalId(approvalId);
            if (definition is null)
                throw new DomainValidationException("A gemstone definition is required for creation or regeneration.", nameof(definition));
            if (!definition.Validate().IsValid)
                throw new DomainValidationException("The gemstone definition failed domain validation.", nameof(definition));
            Definition = definition;
        }
        else
        {
            if (approvalId is not null || definition is not null)
                throw new DomainValidationException("Inspection must not include an approval token or a gemstone definition.", nameof(approvalId));
            Definition = null;
        }
    }

    public GemstoneModellingOperationKind Operation { get; }
    public string DocumentId { get; }
    public string DocumentRevision { get; }
    public string DesignId { get; }
    public string ComponentId { get; }
    public string? ApprovalId { get; }
    public GemstoneDefinition? Definition { get; }

    private static string RequireApprovalId(string? value)
    {
        var approvalId = Guard.Required(value ?? string.Empty, nameof(value), 64);
        if (approvalId.Length != 64 || !approvalId.All(Uri.IsHexDigit))
            throw new DomainValidationException("Approval ID must be a one-time 256-bit hexadecimal token.", nameof(value));
        return approvalId;
    }
}
