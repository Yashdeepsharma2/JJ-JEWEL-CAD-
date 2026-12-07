using System.Globalization;

namespace JJ.JewelCad.Domain.Measurement;

/// <summary>
/// What kind of quantity a measurement represents.
///
/// The kind is not decoration. Two measurements of the same numeric value but different kinds cannot be compared, summed or
/// substituted for one another, and a drawing that labels a radius as a diameter is wrong by a factor of two while looking
/// entirely reasonable. Carrying the kind through from the measurement to the printed text is what makes that class of error
/// a compile-time or test-time failure instead of a customer complaint.
/// </summary>
public enum MeasurementKind
{
    /// <summary>A straight-line distance between two points.</summary>
    Length = 0,

    /// <summary>The length along a curve, which for a straight line equals its <see cref="Length"/>.</summary>
    CurveLength = 1,

    /// <summary>An arc's length along its circular path.</summary>
    ArcLength = 2,

    /// <summary>The radius of a circle or arc.</summary>
    Radius = 3,

    /// <summary>The diameter of a circle or arc. Always twice the radius of the same geometry.</summary>
    Diameter = 4,

    /// <summary>An angle, stored in degrees.</summary>
    Angle = 5,

    /// <summary>Area of a surface or closed planar region.</summary>
    Area = 6,

    /// <summary>Volume of a closed solid.</summary>
    Volume = 7,

    /// <summary>An axis-aligned size along one direction: overall width, height or depth.</summary>
    Extent = 8,

    /// <summary>A point's coordinates in document space.</summary>
    Coordinate = 9,

    /// <summary>A dimensionless count: stones, links, prongs.</summary>
    Count = 10,

    /// <summary>Mass, derived from volume and a material density.</summary>
    Mass = 11
}

/// <summary>
/// The physical dimension a quantity has, as opposed to the kind of feature it was measured on.
///
/// <see cref="MeasurementKind"/> says "radius"; this says "that is a length, so it is expressed in millimetres and converts
/// as a length". Keeping them apart is what lets a single unit conversion serve every length-like measurement without a
/// switch over forty kinds, and it is what makes adding a new kind a compile error at the one place that must classify it.
/// </summary>
public enum QuantityDimension
{
    /// <summary>A length. Converts linearly with the length unit.</summary>
    Length = 0,

    /// <summary>An area. Converts with the square of the length factor.</summary>
    Area = 1,

    /// <summary>A volume. Converts with the cube of the length factor.</summary>
    Volume = 2,

    /// <summary>An angle in degrees. Not affected by the document's length unit.</summary>
    Angle = 3,

    /// <summary>A mass in grams. Converted by the mass unit, not the length unit.</summary>
    Mass = 4,

    /// <summary>A count. Unitless, never converted, never rounded to a decimal.</summary>
    Count = 5
}

/// <summary>
/// The measured quantity and everything needed to justify printing it.
///
/// A <see cref="Measurement"/> is immutable and is the only thing a dimension or a note may draw its number from. It records
/// not just the value but <em>which method produced it</em> and <em>what it came from</em>, because a drawing that says
/// "24.3 mm" and cannot say how 24.3 was arrived at is not evidence — and this whole application exists to produce evidence.
/// </summary>
public sealed class Measurement
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private Measurement(
        MeasurementKind kind,
        QuantityDimension dimension,
        double value,
        MeasurementUnit unit,
        string method,
        MeasurementSource source,
        MeasurementCertainty certainty,
        string? note)
    {
        Kind = kind;
        Dimension = dimension;
        Value = value;
        Unit = unit;
        Method = method;
        Source = source;
        Certainty = certainty;
        Note = note;
    }

    /// <summary>What was measured.</summary>
    public MeasurementKind Kind { get; }

    /// <summary>The physical dimension of the value, which governs unit conversion.</summary>
    public QuantityDimension Dimension { get; }

    /// <summary>The value, in <see cref="Unit"/>.</summary>
    public double Value { get; }

    /// <summary>The unit the value is expressed in. Angles are always degrees; counts are unitless.</summary>
    public MeasurementUnit Unit { get; }

    /// <summary>
    /// The calculation that produced the value, named so a reader can find the code and a report can say how the figure was
    /// obtained. Never empty.
    /// </summary>
    public string Method { get; }

    /// <summary>What the measurement was taken on: object id, reference, and geometry kind.</summary>
    public MeasurementSource Source { get; }

    /// <summary>How exact the value is, and why.</summary>
    public MeasurementCertainty Certainty { get; }

    /// <summary>An optional explanation the user should see — an approximation, an assumption, a tolerance applied.</summary>
    public string? Note { get; }

    /// <summary>True when the value is exact for the geometry as modelled; false when it is an approximation.</summary>
    public bool IsExact => Certainty == MeasurementCertainty.Exact;

    /// <summary>
    /// The physical dimension implied by a measurement kind.
    ///
    /// Total over the enum by design: a new kind without a dimension is a compile warning at worst and a wrong conversion at
    /// best, so the switch is exhaustive and the default throws rather than silently classifying a length as a count.
    /// </summary>
    public static QuantityDimension DimensionOf(MeasurementKind kind) => kind switch
    {
        MeasurementKind.Length => QuantityDimension.Length,
        MeasurementKind.CurveLength => QuantityDimension.Length,
        MeasurementKind.ArcLength => QuantityDimension.Length,
        MeasurementKind.Radius => QuantityDimension.Length,
        MeasurementKind.Diameter => QuantityDimension.Length,
        MeasurementKind.Extent => QuantityDimension.Length,
        MeasurementKind.Angle => QuantityDimension.Angle,
        MeasurementKind.Area => QuantityDimension.Area,
        MeasurementKind.Volume => QuantityDimension.Volume,
        MeasurementKind.Mass => QuantityDimension.Mass,
        MeasurementKind.Count => QuantityDimension.Count,
        // A coordinate is a point, not a distance; its components are lengths but the coordinate itself does not convert
        // as one. Treating it as a length would let a caller convert a point into millimetres as if it were a size.
        MeasurementKind.Coordinate => QuantityDimension.Count,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The measurement kind has no dimension.")
    };

    /// <summary>Creates a measurement, refusing values that no drawing should ever carry.</summary>
    public static Measurement Create(
        MeasurementKind kind,
        double value,
        MeasurementUnit unit,
        string method,
        MeasurementSource source,
        MeasurementCertainty certainty = MeasurementCertainty.Exact,
        string? note = null)
    {
        if (!Enum.IsDefined(typeof(MeasurementKind), kind))
            throw new DomainValidationException("The measurement kind is unsupported.", nameof(kind));

        // NaN and infinity reach here only through a defect in a calculator, and both would print as nonsense on a drawing.
        // Refusing them at construction means no downstream renderer has to defend against them.
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new DomainValidationException("A measurement cannot be NaN or infinite.", nameof(value));

        var dimension = DimensionOf(kind);

        // An angle is in degrees whatever the document unit; a count has no unit at all. Accepting a length unit for either
        // would let a caller then convert it, which is meaningless.
        if (dimension == QuantityDimension.Angle && unit != MeasurementUnit.Degree)
            throw new DomainValidationException("An angle is measured in degrees.", nameof(unit));
        if (dimension is QuantityDimension.Count && unit != MeasurementUnit.None)
            throw new DomainValidationException("A count has no unit.", nameof(unit));

        if (dimension is QuantityDimension.Area && unit is not (MeasurementUnit.SquareMillimeter or MeasurementUnit.SquareInch or MeasurementUnit.SquareCentimeter))
            throw new DomainValidationException("An area must be expressed in a square unit.", nameof(unit));
        if (dimension is QuantityDimension.Volume && unit is not (MeasurementUnit.CubicMillimeter or MeasurementUnit.CubicInch or MeasurementUnit.CubicCentimeter))
            throw new DomainValidationException("A volume must be expressed in a cubic unit.", nameof(unit));
        if (dimension is QuantityDimension.Mass && unit != MeasurementUnit.Gram)
            throw new DomainValidationException("A mass is expressed in grams.", nameof(unit));
        if (dimension is QuantityDimension.Length && unit is not (MeasurementUnit.Millimeter or MeasurementUnit.Centimeter or MeasurementUnit.Meter or MeasurementUnit.Inch or MeasurementUnit.Micrometer))
            throw new DomainValidationException("A length must be expressed in a length unit.", nameof(unit));

        if ((method is null || string.IsNullOrWhiteSpace(method)))
            throw new DomainValidationException("A measurement must name the method that produced it.", nameof(method));

        if (source is null) throw new ArgumentNullException(nameof(source));

        return new Measurement(kind, dimension, value, unit, method, source, certainty, note);
    }

    /// <summary>Returns the same measurement expressed in another unit, converting by its dimension.</summary>
    public Measurement ConvertTo(MeasurementUnit unit)
    {
        if (unit == Unit) return this;

        if (Dimension is QuantityDimension.Angle or QuantityDimension.Count)
            throw new DomainValidationException("An angle or count does not convert between units.", nameof(unit));

        var converted = MeasurementUnits.Convert(Value, Unit, unit, Dimension);
        return new Measurement(Kind, Dimension, converted, unit, Method, Source, Certainty, Note);
    }

    /// <summary>
    /// The value formatted for display at a given precision, without a unit suffix.
    ///
    /// Rounding happens here and only here, at the edge where a number becomes text. The stored value is never rounded, so a
    /// chain of conversions and comparisons uses full precision and only the printed figure is short.
    /// </summary>
    public string FormatValue(MeasurementPrecision precision)
    {
        if (precision is null) throw new ArgumentNullException(nameof(precision));
        return precision.Format(Value, Dimension);
    }

    /// <summary>The value with its unit suffix, as it should appear on a drawing.</summary>
    public string Format(MeasurementPrecision precision)
    {
        if (precision is null) throw new ArgumentNullException(nameof(precision));
        return precision.FormatWithUnit(Value, Unit, Dimension);
    }

    public override string ToString() => FormatValue(MeasurementPrecision.Default) + " " + MeasurementUnits.Symbol(Unit);
}
