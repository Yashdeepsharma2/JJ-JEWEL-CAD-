namespace JJ.JewelCad.Domain;

/// <summary>Outcome of a typed gemstone operation, mapped back from the Rhino bridge.</summary>
public sealed class GemstoneModellingResult
{
    private readonly GeometryReference[] _geometryReferences;

    private GemstoneModellingResult(
        bool succeeded,
        bool geometryChanged,
        bool outcomeKnown,
        string operationId,
        string? errorCode,
        string? message,
        string? documentRevision,
        IEnumerable<GeometryReference>? geometryReferences,
        GeometryValidationResult validation,
        GemstoneDefinition? persistedDefinition,
        double? measuredVolumeCubicMillimeters)
    {
        Succeeded = succeeded;
        GeometryChanged = geometryChanged;
        OutcomeKnown = outcomeKnown;
        OperationId = Guard.Required(operationId, nameof(operationId), 80);
        ErrorCode = errorCode;
        Message = message;
        DocumentRevision = documentRevision;
        _geometryReferences = (geometryReferences ?? Array.Empty<GeometryReference>()).ToArray();
        Validation = validation ?? throw new ArgumentNullException(nameof(validation));
        PersistedDefinition = persistedDefinition;
        MeasuredVolumeCubicMillimeters = measuredVolumeCubicMillimeters;
        if (_geometryReferences.Length > 256 || _geometryReferences.Any(reference => reference is null))
            throw new DomainValidationException("Gemstone modelling result geometry references are invalid or excessive.", nameof(geometryReferences));
        if (succeeded && (!outcomeKnown || !validation.IsValid || string.IsNullOrWhiteSpace(documentRevision) ||
                          (geometryChanged && _geometryReferences.Length == 0)))
            throw new DomainValidationException("A successful gemstone result requires valid validation, a document revision, a known outcome, and geometry when geometry changed.", nameof(succeeded));
        if (!succeeded && ((errorCode is null || string.IsNullOrWhiteSpace(errorCode)) || string.IsNullOrWhiteSpace(message)))
            throw new DomainValidationException("A failed gemstone result requires an error code and message.", nameof(errorCode));
        if (measuredVolumeCubicMillimeters is { } volume && (!Guard.IsFiniteValue(volume) || volume <= 0d || volume > 1_000_000d))
            throw new DomainValidationException("Measured gemstone volume must be finite and within (0, 1,000,000] mm³.", nameof(measuredVolumeCubicMillimeters));
    }

    public bool Succeeded { get; }
    public bool GeometryChanged { get; }
    /// <summary>False means transport uncertainty; the client cannot tell whether Rhino completed the request.</summary>
    public bool OutcomeKnown { get; }
    public string OperationId { get; }
    public string? ErrorCode { get; }
    public string? Message { get; }
    public string? DocumentRevision { get; }
    public IReadOnlyList<GeometryReference> GeometryReferences => Array.AsReadOnly((GeometryReference[])_geometryReferences.Clone());
    public GeometryValidationResult Validation { get; }
    public GemstoneDefinition? PersistedDefinition { get; }

    /// <summary>Net solid volume measured by the Rhino engine after creation/regeneration. Null for inspect/failure or non-solid representations.</summary>
    public double? MeasuredVolumeCubicMillimeters { get; }

    public static GemstoneModellingResult Success(
        string operationId,
        string documentRevision,
        IEnumerable<GeometryReference> references,
        GeometryValidationResult validation,
        bool geometryChanged = true,
        GemstoneDefinition? persistedDefinition = null,
        double? measuredVolumeCubicMillimeters = null) =>
        new(true, geometryChanged, true, operationId, null,
            geometryChanged ? "A validated gemstone solid was created or regenerated in Rhino 8." : "The gemstone component was inspected without changes.",
            documentRevision, references, validation, persistedDefinition, measuredVolumeCubicMillimeters);

    public static GemstoneModellingResult Failure(
        string operationId,
        string errorCode,
        string message,
        GeometryValidationResult? validation = null,
        IEnumerable<GeometryReference>? affectedGeometryReferences = null,
        string? documentRevision = null,
        bool geometryChanged = false,
        bool outcomeKnown = true) =>
        new(false, geometryChanged, outcomeKnown, operationId,
            Guard.Required(errorCode, nameof(errorCode), 100),
            Guard.Required(message, nameof(message), 512),
            documentRevision, affectedGeometryReferences, validation ?? GeometryValidationResult.Valid, null, null);
}
