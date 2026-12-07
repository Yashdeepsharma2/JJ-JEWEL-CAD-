namespace JJ.JewelCad.Contracts;

/// <summary>What a measurement request asks the host to measure.</summary>
public enum RhinoMeasurementOperationKind
{
    /// <summary>
    /// Measures each selected object with every measurement that object supports, and reports what each one was.
    ///
    /// This is the entry point the workspace uses when a user selects geometry: rather than the user naming a measurement
    /// type, the host reports which measurements the selection supports and which it does not, so the UI can offer only
    /// what is real.
    /// </summary>
    MeasureSelection = 0,

    /// <summary>Measures the straight-line distance between two named points, in document units.</summary>
    MeasureDistance = 1,

    /// <summary>Measures a curve's length.</summary>
    MeasureCurveLength = 2,

    /// <summary>Measures the radius of a circle or arc.</summary>
    MeasureRadius = 3,

    /// <summary>Measures the diameter of a circle or arc.</summary>
    MeasureDiameter = 4,

    /// <summary>Measures the angle between two curves' start tangents, or between two named directions.</summary>
    MeasureAngle = 5,

    /// <summary>Measures the surface area of a Brep or surface.</summary>
    MeasureArea = 6,

    /// <summary>Measures the volume of a closed solid.</summary>
    MeasureVolume = 7,

    /// <summary>Measures the axis-aligned extents of an object: overall width, depth and height.</summary>
    MeasureExtents = 8,

    /// <summary>
    /// Measures a ring: inner and outer diameter, and the shank width at a stated position, from the selected body.
    /// </summary>
    MeasureRing = 9,

    /// <summary>Measures overall jewellery dimensions for a bracelet, bangle, pendant or earring.</summary>
    MeasureJewellery = 10
}

/// <summary>
/// A measurement request.
///
/// The request names geometry and a kind; it carries no measured value. A client that could send its own measurement could
/// send a convenient one, and the drawing that resulted would no longer be evidence about the model.
/// </summary>
public sealed class RhinoMeasurementRequest
{
    /// <summary>The largest number of object ids a request may name.</summary>
    public const int MaximumTargets = 200;

    /// <summary>The longest reference string accepted.</summary>
    public const int MaximumReferenceLength = 160;

    public RhinoMeasurementRequest(
        RhinoMeasurementOperationKind operation,
        IReadOnlyList<string>? targetObjectIds = null,
        IReadOnlyList<double>? firstPoint = null,
        IReadOnlyList<double>? secondPoint = null,
        double? rotationDegrees = null,
        string? positionLabel = null,
        double? documentToleranceMillimeters = null,
        string? documentId = null)
    {
        if (!Enum.IsDefined(typeof(RhinoMeasurementOperationKind), operation))
            throw new ArgumentException("The measurement operation is unsupported.", nameof(operation));

        var targets = targetObjectIds ?? Array.Empty<string>();
        if (targets.Count > MaximumTargets)
            throw new ArgumentException($"At most {MaximumTargets} objects can be measured at once.", nameof(targetObjectIds));

        foreach (var id in targets)
            if (!Guid.TryParse(id, out _))
                throw new ArgumentException($"'{id}' is not a Rhino object id.", nameof(targetObjectIds));

        if (positionLabel is not null && positionLabel.Length > MaximumReferenceLength)
            throw new ArgumentException($"A position label may be at most {MaximumReferenceLength} characters.", nameof(positionLabel));

        if (documentToleranceMillimeters is { } tolerance && (!(tolerance > 0d) || double.IsNaN(tolerance)))
            throw new ArgumentException("A tolerance must be positive.", nameof(documentToleranceMillimeters));

        Operation = operation;
        TargetObjectIds = Array.AsReadOnly(targets.ToArray());
        FirstPoint = Point(firstPoint, nameof(firstPoint));
        SecondPoint = Point(secondPoint, nameof(secondPoint));
        RotationDegrees = Finite(rotationDegrees, nameof(rotationDegrees));
        PositionLabel = (positionLabel is null || string.IsNullOrWhiteSpace(positionLabel)) ? null : positionLabel.Trim();
        DocumentToleranceMillimeters = documentToleranceMillimeters;
        DocumentId = documentId;
    }

    public RhinoMeasurementOperationKind Operation { get; }
    public IReadOnlyList<string> TargetObjectIds { get; }

    /// <summary>An explicit first point for a distance or angle measurement, in document units.</summary>
    public IReadOnlyList<double>? FirstPoint { get; }

    /// <summary>An explicit second point for a distance or angle measurement, in document units.</summary>
    public IReadOnlyList<double>? SecondPoint { get; }

    /// <summary>A rotation applied to a measurement's reference frame, for a dimension on a rotated feature.</summary>
    public double? RotationDegrees { get; }

    /// <summary>Where on a tapered feature the measurement was taken, recorded so the figure means something.</summary>
    public string? PositionLabel { get; }

    /// <summary>A tolerance override in document units, when the document's own is not wanted.</summary>
    public double? DocumentToleranceMillimeters { get; }

    /// <summary>
    /// The runtime document to measure.
    ///
    /// The dispatcher resolves a document from this member before calling the measurement service. It was missing, which
    /// meant every measurement request would have been refused as "document unavailable" before running — the request was
    /// well-formed and could never succeed.
    /// </summary>
    public string? DocumentId { get; }

    /// <summary>Validates the shape of the request against its operation.</summary>
    public ServiceError? Validate()
    {
        switch (Operation)
        {
            case RhinoMeasurementOperationKind.MeasureDistance:
            case RhinoMeasurementOperationKind.MeasureAngle:
                if (FirstPoint is null || SecondPoint is null)
                    return new ServiceError("measurement.request.points",
                        "A distance or angle measurement needs both points. Nothing was measured.");
                if (TargetObjectIds.Count > 0)
                    return new ServiceError("measurement.request.shape",
                        "A point measurement does not take object ids; it measures between two points.");
                return null;

            case RhinoMeasurementOperationKind.MeasureSelection:
            case RhinoMeasurementOperationKind.MeasureRing:
            case RhinoMeasurementOperationKind.MeasureJewellery:
                if (TargetObjectIds.Count == 0)
                    return new ServiceError("measurement.request.targets",
                        "This measurement needs at least one target object. Nothing was measured.");
                return null;

            case RhinoMeasurementOperationKind.MeasureCurveLength:
            case RhinoMeasurementOperationKind.MeasureRadius:
            case RhinoMeasurementOperationKind.MeasureDiameter:
            case RhinoMeasurementOperationKind.MeasureArea:
            case RhinoMeasurementOperationKind.MeasureVolume:
            case RhinoMeasurementOperationKind.MeasureExtents:
                if (TargetObjectIds.Count == 0)
                    return new ServiceError("measurement.request.targets",
                        "This measurement needs at least one target object. Nothing was measured.");
                return null;

            default:
                return new ServiceError("measurement.request.operation", "The measurement operation is unsupported.");
        }
    }

    private static IReadOnlyList<double>? Point(IReadOnlyList<double>? values, string name)
    {
        if (values is null) return null;
        if (values.Count != 3)
            throw new ArgumentException("A point must have exactly three coordinates.", name);
        foreach (var value in values)
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentException("A point coordinate must be finite.", name);
        return Array.AsReadOnly(new[] { values[0], values[1], values[2] });
    }

    private static double? Finite(double? value, string name)
    {
        if (value is { } v && (double.IsNaN(v) || double.IsInfinity(v)))
            throw new ArgumentException("The value must be finite.", name);
        return value;
    }
}

/// <summary>How certain a measured figure is, on the wire.</summary>
public enum RhinoMeasurementCertainty
{
    /// <summary>Exact for the geometry as modelled.</summary>
    Exact = 0,

    /// <summary>Accurate to a stated tolerance.</summary>
    ToleranceBounded = 1,

    /// <summary>Derived from a tessellation and dependent on its density.</summary>
    Tessellated = 2,

    /// <summary>An axis-aligned bounding box, which is an upper bound.</summary>
    BoundingEstimate = 3,

    /// <summary>
    /// A value the user typed. It is not a measurement of this geometry, and a drawing must label it as entered.
    /// </summary>
    UserEntered = 4
}

/// <summary>What kind of quantity a measured value is, on the wire.</summary>
public enum RhinoMeasurementKind
{
    Length = 0,
    CurveLength = 1,
    ArcLength = 2,
    Radius = 3,
    Diameter = 4,
    Angle = 5,
    Area = 6,
    Volume = 7,
    Extent = 8,
    Coordinate = 9,
    Count = 10,
    Mass = 11
}

/// <summary>One measured value, with everything needed to justify printing it on an engineering drawing.</summary>
public sealed class RhinoMeasurementDto
{
    public const int MaximumMethodLength = 200;
    public const int MaximumNoteLength = 600;

    public RhinoMeasurementDto(
        string id,
        RhinoMeasurementKind kind,
        double value,
        string unit,
        string method,
        RhinoMeasurementCertainty certainty,
        string? objectId = null,
        string? reference = null,
        string? geometryKind = null,
        string? componentId = null,
        string? label = null,
        string? note = null,
        double? modelX = null,
        double? modelY = null,
        double? modelZ = null)
    {
        if ((id is null || string.IsNullOrWhiteSpace(id)))
            throw new ArgumentException("A measurement must have an id.", nameof(id));
        if (!Enum.IsDefined(typeof(RhinoMeasurementKind), kind))
            throw new ArgumentException("The measurement kind is unsupported.", nameof(kind));
        if (!Enum.IsDefined(typeof(RhinoMeasurementCertainty), certainty))
            throw new ArgumentException("The certainty is unsupported.", nameof(certainty));

        // NaN and infinity are refused at the wire boundary, not merely at the domain boundary: a client deserialising
        // JSON can produce them from a hostile or buggy payload, and they would render as nonsense on a drawing.
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new ArgumentException("A measured value must be finite.", nameof(value));

        if ((unit is null || string.IsNullOrWhiteSpace(unit)))
            throw new ArgumentException("A measurement must state its unit.", nameof(unit));
        if (unit.Length > 16)
            throw new ArgumentException("A unit symbol may be at most 16 characters.", nameof(unit));

        if ((method is null || string.IsNullOrWhiteSpace(method)))
            throw new ArgumentException("A measurement must name the method that produced it.", nameof(method));
        if (method.Length > MaximumMethodLength)
            throw new ArgumentException($"A method description may be at most {MaximumMethodLength} characters.", nameof(method));

        if (note is not null && note.Length > MaximumNoteLength)
            throw new ArgumentException($"A note may be at most {MaximumNoteLength} characters.", nameof(note));

        Id = id;
        Kind = kind;
        Value = value;
        Unit = unit;
        Method = method;
        Certainty = certainty;
        ObjectId = objectId;
        Reference = reference;
        GeometryKind = geometryKind;
        ComponentId = componentId;
        Label = label;
        Note = note;
        ModelX = modelX;
        ModelY = modelY;
        ModelZ = modelZ;
    }

    public string Id { get; }
    public RhinoMeasurementKind Kind { get; }
    public double Value { get; }
    public string Unit { get; }
    public string Method { get; }
    public RhinoMeasurementCertainty Certainty { get; }
    public string? ObjectId { get; }
    public string? Reference { get; }
    public string? GeometryKind { get; }
    public string? ComponentId { get; }
    public string? Label { get; }
    public string? Note { get; }

    /// <summary>The point in the model the measurement was taken at, when it was taken at a point.</summary>
    public double? ModelX { get; }
    public double? ModelY { get; }
    public double? ModelZ { get; }

    /// <summary>True when the figure is exact for the geometry as modelled.</summary>
    public bool IsExact => Certainty == RhinoMeasurementCertainty.Exact;
}

/// <summary>A measurement that could not be taken, and why.</summary>
public sealed class RhinoMeasurementRefusalDto
{
    public RhinoMeasurementRefusalDto(string code, string objectId, string reason, string? guidance = null)
    {
        Code = code ?? throw new ArgumentNullException(nameof(code));
        ObjectId = objectId ?? throw new ArgumentNullException(nameof(objectId));
        Reason = reason ?? throw new ArgumentNullException(nameof(reason));
        Guidance = guidance;
    }

    /// <summary>A machine-readable code: <c>measurement.geometry.unsupported</c>, <c>measurement.geometry.open</c>.</summary>
    public string Code { get; }

    /// <summary>The object that could not be measured.</summary>
    public string ObjectId { get; }

    /// <summary>What was found instead of the measurement.</summary>
    public string Reason { get; }

    public string? Guidance { get; }
}

/// <summary>
/// The result of a measurement request: the measurements that succeeded, the ones that were refused, and the document's units.
///
/// Both lists are always present. A result with measurements and no refusals means every requested measurement succeeded; a
/// result with refusals and no measurements means none did. Returning only successes would let a client conclude that every
/// object it selected was measurable, which is exactly the fabrication this phase forbids.
/// </summary>
public sealed class RhinoMeasurementResult
{
    public const int MaximumMeasurements = 2000;
    public const int MaximumRefusals = 500;

    public RhinoMeasurementResult(
        string documentId,
        string documentUnits,
        double documentToleranceMillimeters,
        string measurementMethod,
        IReadOnlyList<RhinoMeasurementDto> measurements,
        IReadOnlyList<RhinoMeasurementRefusalDto> refusals,
        DateTimeOffset generatedAt,
        long documentRevision = 0)
    {
        if ((documentId is null || string.IsNullOrWhiteSpace(documentId)))
            throw new ArgumentException("A result must name the document it measured.", nameof(documentId));
        if ((measurementMethod is null || string.IsNullOrWhiteSpace(measurementMethod)))
            throw new ArgumentException("A result must name the method that produced its numbers.", nameof(measurementMethod));

        measurements ??= Array.Empty<RhinoMeasurementDto>();
        refusals ??= Array.Empty<RhinoMeasurementRefusalDto>();

        if (measurements.Count > MaximumMeasurements)
            throw new ArgumentException($"At most {MaximumMeasurements} measurements can be returned.", nameof(measurements));
        if (refusals.Count > MaximumRefusals)
            throw new ArgumentException($"At most {MaximumRefusals} refusals can be returned.", nameof(refusals));

        // Duplicate measurement ids would make a dimension's reference ambiguous, and a drawing cites measurements by id.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var measurement in measurements)
            if (!seen.Add(measurement.Id))
                throw new ArgumentException($"The measurement id '{measurement.Id}' appears more than once.", nameof(measurements));

        DocumentId = documentId;
        DocumentUnits = documentUnits;
        DocumentToleranceMillimeters = documentToleranceMillimeters;
        MeasurementMethod = measurementMethod;
        Measurements = Array.AsReadOnly(measurements.ToArray());
        Refusals = Array.AsReadOnly(refusals.ToArray());
        GeneratedAt = generatedAt;
        DocumentRevision = documentRevision;
    }

    public string DocumentId { get; }

    /// <summary>The document's model units at the time of measurement, e.g. "mm".</summary>
    public string DocumentUnits { get; }

    public double DocumentToleranceMillimeters { get; }

    /// <summary>How the numbers were produced: the API family and version.</summary>
    public string MeasurementMethod { get; }

    public IReadOnlyList<RhinoMeasurementDto> Measurements { get; }

    public IReadOnlyList<RhinoMeasurementRefusalDto> Refusals { get; }

    public DateTimeOffset GeneratedAt { get; }

    public long DocumentRevision { get; }

    /// <summary>True when at least one measurement was produced.</summary>
    public bool HasMeasurements => Measurements.Count > 0;

    /// <summary>True when at least one requested measurement was refused.</summary>
    public bool HasRefusals => Refusals.Count > 0;

    /// <summary>
    /// True when the result is a complete answer to the request: something was measured and nothing was refused.
    ///
    /// Deliberately not the same as <see cref="HasMeasurements"/>. A selection where half the objects could not be measured
    /// has measurements and is not a complete answer.
    /// </summary>
    public bool IsComplete => HasMeasurements && !HasRefusals;
}
