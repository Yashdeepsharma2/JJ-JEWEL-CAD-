namespace JJ.JewelCad.Contracts;

/// <summary>Result union for typed ring design operations. Arrays are defensively cloned on read.</summary>
public sealed class RhinoRingDesignResult
{
    public RhinoRingDesignResult(
        bool succeeded,
        string? operationId,
        string? documentRevision,
        bool geometryChanged,
        RhinoGeometryReferenceDto[]? geometryReferences,
        RhinoValidationIssueDto[]? validationIssues,
        RhinoRingDesignParameters? persistedParameters,
        string? errorCode,
        string? message)
    {
        Succeeded = succeeded;
        OperationId = operationId;
        DocumentRevision = documentRevision;
        GeometryChanged = geometryChanged;
        GeometryReferences = geometryReferences is null ? Array.Empty<RhinoGeometryReferenceDto>() : (RhinoGeometryReferenceDto[])geometryReferences.Clone();
        ValidationIssues = validationIssues is null ? Array.Empty<RhinoValidationIssueDto>() : (RhinoValidationIssueDto[])validationIssues.Clone();
        PersistedParameters = persistedParameters;
        ErrorCode = errorCode;
        Message = message;
    }

    public bool Succeeded { get; }
    public string? OperationId { get; }
    public string? DocumentRevision { get; }
    public bool GeometryChanged { get; }
    public RhinoGeometryReferenceDto[] GeometryReferences { get; }
    public RhinoValidationIssueDto[] ValidationIssues { get; }
    public RhinoRingDesignParameters? PersistedParameters { get; }
    public string? ErrorCode { get; }
    public string? Message { get; }

    /// <summary>Structural invariants checked on every successful response before mapping to the domain model.</summary>
    public string? Validate()
    {
        if (!Succeeded) return null;
        if ((OperationId is null || string.IsNullOrWhiteSpace(OperationId)) || OperationId.Length > 80)
            return "A successful ring design result requires a bounded operation identifier.";
        if ((DocumentRevision is null || string.IsNullOrWhiteSpace(DocumentRevision)) || DocumentRevision.Length > 160)
            return "A successful ring design result requires a bounded document revision.";
        if (GeometryChanged && GeometryReferences.Length == 0)
            return "A successful ring design result that changed geometry requires at least one geometry reference.";
        if (GeometryReferences.Length > 256)
            return "The ring design result carries too many geometry references.";
        if (GeometryReferences.Any(reference => reference is null ||
                                                (reference.ObjectId is null || string.IsNullOrWhiteSpace(reference.ObjectId)) ||
                                                (reference.GeometryKind is null || string.IsNullOrWhiteSpace(reference.GeometryKind))))
            return "The ring design result carries an invalid geometry reference.";
        return null;
    }
}
