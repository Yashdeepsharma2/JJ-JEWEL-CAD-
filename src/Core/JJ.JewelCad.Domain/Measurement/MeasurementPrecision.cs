namespace JJ.JewelCad.Domain.Measurement;

/// <summary>
/// How much a measurement can be trusted, and on what grounds.
///
/// This is the distinction the phase brief calls out: never present an approximation as exact. It is an enum rather than a
/// boolean because the reasons differ and a user should see which one applies — a volume from a closed Brep and a volume from
/// a tessellated mesh are both "approximations" but only one of them can be improved by asking for a finer mesh.
/// </summary>
public enum MeasurementCertainty
{
    /// <summary>
    /// Exact for the geometry as modelled: a straight-line distance between two points, the radius of a true circle, the
    /// length of a line. No sampling, no tessellation, no tolerance beyond floating point.
    /// </summary>
    Exact = 0,

    /// <summary>
    /// Accurate to within a stated tolerance of the true geometry: a curve length integrated to a relative tolerance, an
    /// area from a closed planar region. The note says which tolerance.
    /// </summary>
    ToleranceBounded = 1,

    /// <summary>
    /// Derived from a tessellation and therefore dependent on its density: a mesh volume, an area from faceted triangulation.
    /// A finer mesh gives a different answer, so this is never printed as if it were exact.
    /// </summary>
    Tessellated = 2,

    /// <summary>
    /// An axis-aligned bounding box. It is exact for the box, but the box is larger than the object, so a "diameter" taken
    /// from it is an upper bound and not the diameter of anything round.
    /// </summary>
    BoundingEstimate = 3,

    /// <summary>A value the user typed. It is not a measurement of this geometry at all, and must be labelled as entered.</summary>
    UserEntered = 4
}

/// <summary>
/// Where a measurement came from: enough to trace a printed figure back to an object in the document.
///
/// A drawing that quotes a dimension with no link back to its geometry cannot be audited when the model changes, and cannot be
/// checked by anyone who was not in the room. The source is what makes a dimension associated rather than decorative.
/// </summary>
public sealed class MeasurementSource
{
    /// <summary>The longest object id or reference stored. Ids are identifiers, not descriptions.</summary>
    public const int MaximumReferenceLength = 160;

    private MeasurementSource(string? objectId, string reference, string geometryKind, string? componentId, string? label)
    {
        ObjectId = objectId;
        Reference = reference;
        GeometryKind = geometryKind;
        ComponentId = componentId;
        Label = label;
    }

    /// <summary>
    /// The Rhino object id, when the measurement was taken on a live document object. Null means the measurement was taken on
    /// geometry that is not in the document, or on a reference that cannot be resolved to one object.
    /// </summary>
    public string? ObjectId { get; }

    /// <summary>
    /// What exactly was measured, in a form that survives the object being renamed: a sub-object index, an edge index, a pair
    /// of point coordinates. Never empty.
    /// </summary>
    public string Reference { get; }

    /// <summary>The kind of geometry: "curve", "brep", "mesh", "point", "surface", "document".</summary>
    public string GeometryKind { get; }

    /// <summary>The Phase 12 component id, when the measurement belongs to a named design component.</summary>
    public string? ComponentId { get; }

    /// <summary>A human-readable name for the source, such as the object's name or "inner circumference".</summary>
    public string? Label { get; }

    /// <summary>Creates a source, refusing an empty reference because an untraceable measurement is not usable.</summary>
    public static MeasurementSource For(
        string geometryKind,
        string reference,
        string? objectId = null,
        string? componentId = null,
        string? label = null)
    {
        if ((geometryKind is null || string.IsNullOrWhiteSpace(geometryKind)))
            throw new DomainValidationException("A measurement source must name the geometry kind.", nameof(geometryKind));
        if ((reference is null || string.IsNullOrWhiteSpace(reference)))
            throw new DomainValidationException("A measurement source must describe what was measured.", nameof(reference));
        if (reference.Length > MaximumReferenceLength)
            throw new DomainValidationException(
                $"A measurement reference may be at most {MaximumReferenceLength} characters.", nameof(reference));

        if (objectId is not null && (objectId is null || string.IsNullOrWhiteSpace(objectId)))
            throw new DomainValidationException("An object id, when given, cannot be empty.", nameof(objectId));

        return new MeasurementSource(objectId, reference, geometryKind.ToLowerInvariant(), componentId, label);
    }

    /// <summary>A source that names only the document, for whole-document measurements.</summary>
    public static MeasurementSource Document(string reference, string? label = null) =>
        For("document", reference, label: label);

    /// <summary>
    /// Whether this source still refers to live geometry: true when there is no object id to check, because a source without
    /// an id was never bound to one object and so cannot go stale by that object being deleted.
    /// </summary>
    public bool IsBoundToObject => !(ObjectId is null || string.IsNullOrWhiteSpace(ObjectId));

    public override string ToString() =>
        Label is null ? $"{GeometryKind}:{Reference}" : $"{Label} ({GeometryKind}:{Reference})";
}

/// <summary>
/// How a measurement is rounded for display.
///
/// Rounding is a display concern and this type is only ever applied at the point a number becomes text. The value itself is
/// carried at full precision, so rounding never accumulates through a chain of conversions.
///
/// The decimal places are per-dimension on purpose: a wall thickness wants three decimals, a volume wants two, and a count
/// wants none and must never print "3.0 stones".
/// </summary>
public sealed class MeasurementPrecision
{
    /// <summary>The precision the application uses when nobody has configured one: 0.01 mm, 2 dp on areas and volumes.</summary>
    public static MeasurementPrecision Default { get; } = new(
        lengthDecimals: 2, angleDecimals: 1, areaDecimals: 2, volumeDecimals: 2, countDecimals: 0, massDecimals: 2);

    /// <summary>
    /// The precision a production drawing uses: three decimals on lengths, because a setting wall of 0.65 mm and one of 0.66 mm
    /// are a decision, and two decimals would print both as "0.65"/"0.66" while a two-decimal setting would hide a difference
    /// that matters.
    /// </summary>
    public static MeasurementPrecision Fine { get; } = new(
        lengthDecimals: 3, angleDecimals: 2, areaDecimals: 3, volumeDecimals: 3, countDecimals: 0, massDecimals: 3);

    public MeasurementPrecision(
        int lengthDecimals,
        int angleDecimals,
        int areaDecimals,
        int volumeDecimals,
        int countDecimals,
        int massDecimals)
    {
        LengthDecimals = Require(lengthDecimals, nameof(lengthDecimals));
        AngleDecimals = Require(angleDecimals, nameof(angleDecimals));
        AreaDecimals = Require(areaDecimals, nameof(areaDecimals));
        VolumeDecimals = Require(volumeDecimals, nameof(volumeDecimals));
        MassDecimals = Require(massDecimals, nameof(massDecimals));

        // A count is a whole number. Allowing decimals here is how "2.5 stones" reaches a drawing, and there is no
        // configuration under which that is wanted.
        if (countDecimals != 0)
            throw new DomainValidationException("A count is always a whole number and cannot have decimal places.", nameof(countDecimals));

        CountDecimals = countDecimals;
    }

    public int LengthDecimals { get; }
    public int AngleDecimals { get; }
    public int AreaDecimals { get; }
    public int VolumeDecimals { get; }
    public int CountDecimals { get; }
    public int MassDecimals { get; }

    /// <summary>The number of decimals this precision uses for a physical dimension.</summary>
    public int DecimalsFor(QuantityDimension dimension) => dimension switch
    {
        QuantityDimension.Length => LengthDecimals,
        QuantityDimension.Angle => AngleDecimals,
        QuantityDimension.Area => AreaDecimals,
        QuantityDimension.Volume => VolumeDecimals,
        QuantityDimension.Mass => MassDecimals,
        QuantityDimension.Count => CountDecimals,
        _ => throw new ArgumentOutOfRangeException(nameof(dimension), dimension, "The dimension has no precision.")
    };

    /// <summary>Formats a value at this precision, without a unit.</summary>
    public string Format(double value, QuantityDimension dimension)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new DomainValidationException("A measurement cannot be NaN or infinite.", nameof(value));

        var decimals = DecimalsFor(dimension);
        // "F" with an invariant culture: a drawing must print a decimal point, never a locale's comma, because the same
        // file is opened by a workshop and by a customer in another country.
        return value.ToString("F" + decimals.ToString(System.Globalization.CultureInfo.InvariantCulture),
            System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Formats a value with its unit symbol appended.</summary>
    public string FormatWithUnit(double value, MeasurementUnit unit, QuantityDimension dimension)
    {
        var text = Format(value, dimension);
        var symbol = MeasurementUnits.Symbol(unit);
        return symbol.Length == 0 ? text : text + " " + symbol;
    }

    /// <summary>
    /// The smallest difference this precision can express, in the measurement's own units.
    ///
    /// A drawing validator uses this to decide whether two dimensions that print identically are actually the same: two
    /// values 0.004 mm apart both print as "0.65" at two decimals and are indistinguishable on the sheet.
    /// </summary>
    public double ResolutionFor(QuantityDimension dimension)
    {
        var decimals = DecimalsFor(dimension);
        var resolution = 1d;
        for (var i = 0; i < decimals; i++) resolution /= 10d;
        return resolution;
    }

    /// <summary>True when two values are indistinguishable at this precision.</summary>
    public bool PrintsTheSame(double first, double second, QuantityDimension dimension)
    {
        // Half the resolution is the rounding boundary: values closer than that always land on the same printed text.
        return Math.Abs(first - second) < ResolutionFor(dimension) / 2d;
    }

    private static int Require(int decimals, string name)
    {
        if (decimals < 0 || decimals > 6)
            throw new DomainValidationException("Decimal places must be between 0 and 6.", name);
        return decimals;
    }
}
