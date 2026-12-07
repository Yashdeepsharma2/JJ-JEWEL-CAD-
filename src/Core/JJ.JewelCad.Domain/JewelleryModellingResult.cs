namespace JJ.JewelCad.Domain;

public sealed class JewelleryModellingResult
{
    private readonly GeometryReference[] _geometryReferences;

    private JewelleryModellingResult(
        bool succeeded,
        bool geometryChanged,
        bool outcomeKnown,
        string operationId,
        string? errorCode,
        string? message,
        string? documentRevision,
        IEnumerable<GeometryReference>? geometryReferences,
        GeometryValidationResult validation,
        RingBandParameters? persistedParameters,
        RingDesignParameters? persistedRingDesignParameters)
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
        PersistedParameters = persistedParameters;
        PersistedRingDesignParameters = persistedRingDesignParameters;
        if (_geometryReferences.Length > 256 || _geometryReferences.Any(reference => reference is null))
            throw new DomainValidationException("Modelling result geometry references are invalid or excessive.", nameof(geometryReferences));
        if (succeeded && (!outcomeKnown || !validation.IsValid || string.IsNullOrWhiteSpace(documentRevision) ||
                          (geometryChanged && _geometryReferences.Length == 0)))
            throw new DomainValidationException("A successful modelling result requires valid validation, a document revision, a known outcome, and geometry when geometry changed.", nameof(succeeded));
        if (!succeeded && ((errorCode is null || string.IsNullOrWhiteSpace(errorCode)) || string.IsNullOrWhiteSpace(message)))
            throw new DomainValidationException("A failed modelling result requires an error code and message.", nameof(errorCode));
    }

    public bool Succeeded { get; }
    public bool GeometryChanged { get; }
    /// <summary>False means a transport failure left the client unable to determine whether Rhino completed the request.</summary>
    public bool OutcomeKnown { get; }
    public string OperationId { get; }
    public string? ErrorCode { get; }
    public string? Message { get; }
    public string? DocumentRevision { get; }
    public IReadOnlyList<GeometryReference> GeometryReferences => Array.AsReadOnly((GeometryReference[])_geometryReferences.Clone());
    public GeometryValidationResult Validation { get; }
    public RingBandParameters? PersistedParameters { get; }
    public RingDesignParameters? PersistedRingDesignParameters { get; }

    public static JewelleryModellingResult Success(
        string operationId,
        string documentRevision,
        IEnumerable<GeometryReference> references,
        GeometryValidationResult validation,
        bool geometryChanged = true,
        RingBandParameters? persistedParameters = null,
        RingDesignParameters? persistedRingDesignParameters = null) =>
        new(true, geometryChanged, true, operationId, null,
            geometryChanged ? "Genuine Rhino geometry was created or regenerated." : "The existing Rhino component was inspected without changes.",
            documentRevision, references, validation, persistedParameters, persistedRingDesignParameters);

    public static JewelleryModellingResult Failure(
        string operationId,
        string errorCode,
        string message,
        GeometryValidationResult? validation = null,
        IEnumerable<GeometryReference>? affectedGeometryReferences = null,
        bool geometryChanged = false,
        bool outcomeKnown = true,
        string? documentRevision = null) =>
        new(false, geometryChanged, outcomeKnown, operationId,
            Guard.Required(errorCode, nameof(errorCode), 100),
            Guard.Required(message, nameof(message), 512),
            documentRevision, affectedGeometryReferences, validation ?? GeometryValidationResult.Valid, null, null);
}
