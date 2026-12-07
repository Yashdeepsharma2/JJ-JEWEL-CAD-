namespace JJ.JewelCad.Contracts;

/// <summary>Result union for typed gemstone operations. Arrays are defensively cloned on construction.</summary>
public sealed class RhinoGemstoneResult
{
    public RhinoGemstoneResult(
        bool succeeded,
        string? operationId,
        string? documentRevision,
        bool geometryChanged,
        RhinoGeometryReferenceDto[]? geometryReferences,
        RhinoValidationIssueDto[]? validationIssues,
        RhinoGemstoneDefinitionParameters? persistedParameters,
        double? measuredVolumeCubicMillimeters,
        double? estimatedCaratWeight,
        string? caratEstimateMethod,
        string? densitySource,
        bool caratIsApproximation,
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
        MeasuredVolumeCubicMillimeters = measuredVolumeCubicMillimeters;
        EstimatedCaratWeight = estimatedCaratWeight;
        CaratEstimateMethod = caratEstimateMethod;
        DensitySource = densitySource;
        CaratIsApproximation = caratIsApproximation;
        ErrorCode = errorCode;
        Message = message;
    }

    public bool Succeeded { get; }
    public string? OperationId { get; }
    public string? DocumentRevision { get; }
    public bool GeometryChanged { get; }
    public RhinoGeometryReferenceDto[] GeometryReferences { get; }
    public RhinoValidationIssueDto[] ValidationIssues { get; }
    public RhinoGemstoneDefinitionParameters? PersistedParameters { get; }

    /// <summary>Net solid volume measured by the Rhino host, in mm³. Null when no volume could be measured.</summary>
    public double? MeasuredVolumeCubicMillimeters { get; }

    /// <summary>Estimate derived from the measured volume and a recorded density. Never a certification.</summary>
    public double? EstimatedCaratWeight { get; }
    public string? CaratEstimateMethod { get; }
    public string? DensitySource { get; }
    public bool CaratIsApproximation { get; }
    public string? ErrorCode { get; }
    public string? Message { get; }

    /// <summary>Structural invariants checked on every successful response before mapping to the domain model.</summary>
    public string? Validate()
    {
        if (!Succeeded) return null;
        if ((OperationId is null || string.IsNullOrWhiteSpace(OperationId)) || OperationId.Length > 80)
            return "A successful gemstone result requires a bounded operation identifier.";
        if ((DocumentRevision is null || string.IsNullOrWhiteSpace(DocumentRevision)) || DocumentRevision.Length > 160)
            return "A successful gemstone result requires a bounded document revision.";
        if (GeometryChanged && GeometryReferences.Length == 0)
            return "A successful gemstone result that changed geometry requires at least one geometry reference.";
        if (GeometryReferences.Length > 256)
            return "The gemstone result carries too many geometry references.";
        if (GeometryReferences.Any(reference => reference is null ||
                                                (reference.ObjectId is null || string.IsNullOrWhiteSpace(reference.ObjectId)) ||
                                                (reference.GeometryKind is null || string.IsNullOrWhiteSpace(reference.GeometryKind))))
            return "The gemstone result carries an invalid geometry reference.";
        if (ValidationIssues.Length > 256 || ValidationIssues.Any(issue => issue is null ||
                                                                          (issue.Code is null || string.IsNullOrWhiteSpace(issue.Code)) ||
                                                                          (issue.Message is null || string.IsNullOrWhiteSpace(issue.Message))))
            return "The gemstone result carries an invalid validation issue.";
        if (MeasuredVolumeCubicMillimeters is { } volume && (!IsFinite(volume) || volume <= 0d || volume > 1_000_000d))
            return "The measured gemstone volume is outside the supported range.";
        if (EstimatedCaratWeight is { } carat && (!IsFinite(carat) || carat <= 0d || carat > 2_000d))
            return "The estimated carat weight is outside the supported range.";
        if (EstimatedCaratWeight is not null &&
            ((CaratEstimateMethod is null || string.IsNullOrWhiteSpace(CaratEstimateMethod)) || string.IsNullOrWhiteSpace(DensitySource)))
            return "A carat estimate must declare its method and density source.";
        return null;
    }

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
