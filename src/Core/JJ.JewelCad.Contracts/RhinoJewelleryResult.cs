namespace JJ.JewelCad.Contracts;

/// <summary>Typed result reports the actual Rhino operation outcome and preserves prior references on failure.</summary>
public sealed class RhinoJewelleryResult
{
    private readonly RhinoGeometryReferenceDto[] _geometryReferences;
    private readonly RhinoValidationIssueDto[] _validationIssues;

    public RhinoJewelleryResult(
        bool succeeded,
        bool geometryChanged,
        string operationId,
        string? designId,
        string? componentId,
        string? documentRevision,
        string? errorCode,
        string? message,
        RhinoGeometryReferenceDto[]? geometryReferences = null,
        RhinoValidationIssueDto[]? validationIssues = null,
        RhinoRingBandParameters? persistedRingParameters = null)
    {
        Succeeded = succeeded;
        GeometryChanged = geometryChanged;
        OperationId = operationId;
        DesignId = designId;
        ComponentId = componentId;
        DocumentRevision = documentRevision;
        ErrorCode = errorCode;
        Message = message;
        _geometryReferences = geometryReferences is null ? Array.Empty<RhinoGeometryReferenceDto>() : (RhinoGeometryReferenceDto[])geometryReferences.Clone();
        _validationIssues = validationIssues is null ? Array.Empty<RhinoValidationIssueDto>() : (RhinoValidationIssueDto[])validationIssues.Clone();
        PersistedRingParameters = persistedRingParameters;
    }

    public bool Succeeded { get; }
    public bool GeometryChanged { get; }
    public string OperationId { get; }
    public string? DesignId { get; }
    public string? ComponentId { get; }
    public string? DocumentRevision { get; }
    public string? ErrorCode { get; }
    public string? Message { get; }
    public RhinoGeometryReferenceDto[] GeometryReferences => (RhinoGeometryReferenceDto[])_geometryReferences.Clone();
    public RhinoValidationIssueDto[] ValidationIssues => (RhinoValidationIssueDto[])_validationIssues.Clone();
    public RhinoRingBandParameters? PersistedRingParameters { get; }

    public string? Validate()
    {
        if (!IsBounded(OperationId, 80) || (DesignId is not null && !IsStableId(DesignId)) ||
            (ComponentId is not null && !IsStableId(ComponentId)) ||
            (DocumentRevision is not null && !IsBounded(DocumentRevision, 160)) ||
            (ErrorCode is not null && !IsBounded(ErrorCode, 100)) ||
            (Message is not null && !IsBounded(Message, 512)))
            return "Jewellery result metadata is invalid or unbounded.";
        if (_geometryReferences.Length > 256 || _geometryReferences.Any(reference => reference is null || reference.Validate() is not null))
            return "Jewellery result geometry references are invalid or excessive.";
        if (_validationIssues.Length > 128 || _validationIssues.Any(issue => issue is null || issue.Validate() is not null))
            return "Jewellery result validation issues are invalid or excessive.";
        if (PersistedRingParameters is not null && PersistedRingParameters.Validate() is not null)
            return "Persisted ring parameter state is invalid.";
        if (Succeeded)
        {
            if (ErrorCode is not null || string.IsNullOrWhiteSpace(DocumentRevision) || _validationIssues.Any(issue => issue.Severity == RhinoValidationSeverity.Error))
                return "Successful jewellery result metadata is inconsistent.";
            if (GeometryChanged && _geometryReferences.Length == 0)
                return "A geometry-changing jewellery result must reference its actual Rhino geometry.";
            if (DesignId is null || ComponentId is null)
                return "Successful jewellery results must identify their design and component.";
            return null;
        }

        if ((ErrorCode is null || string.IsNullOrWhiteSpace(ErrorCode)) || string.IsNullOrWhiteSpace(Message))
            return "Failed jewellery results must contain a structured error code and message.";
        if (GeometryChanged && (DocumentRevision is null || string.IsNullOrWhiteSpace(DocumentRevision)))
            return "A partial geometry change must report the resulting document revision.";
        return null;
    }

    private static bool IsStableId(string value) => IsBounded(value, 80) && Guid.TryParse(value, out _);
    private static bool IsBounded(string? value, int maximumLength) =>
        !(value is null || string.IsNullOrWhiteSpace(value)) && value.Length <= maximumLength && !value.Any(char.IsControl);
}
