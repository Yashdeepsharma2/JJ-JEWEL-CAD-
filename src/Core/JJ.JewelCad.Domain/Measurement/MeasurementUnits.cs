using System.Globalization;

namespace JJ.JewelCad.Domain.Measurement;

/// <summary>
/// A unit a measurement can be expressed in.
///
/// The set is deliberately small and closed. A jewellery drawing uses millimetres, sometimes inches for an export, and
/// occasionally centimetres for a large piece; every one of these is exact against the millimetre, which is the internal unit.
/// </summary>
public enum MeasurementUnit
{
    /// <summary>No unit: counts, and coordinates treated as dimensionless.</summary>
    None = 0,

    /// <summary>Millimetres. The internal working unit for every length.</summary>
    Millimeter = 1,

    /// <summary>Centimetres. Exactly 10 mm.</summary>
    Centimeter = 2,

    /// <summary>Metres. Exactly 1000 mm.</summary>
    Meter = 3,

    /// <summary>Inches. Exactly 25.4 mm by definition, so this is an exact conversion, not an approximation.</summary>
    Inch = 4,

    /// <summary>Micrometres. Exactly 0.001 mm.</summary>
    Micrometer = 5,

    /// <summary>Square millimetres.</summary>
    SquareMillimeter = 6,

    /// <summary>Square centimetres.</summary>
    SquareCentimeter = 7,

    /// <summary>Square inches.</summary>
    SquareInch = 8,

    /// <summary>Cubic millimetres.</summary>
    CubicMillimeter = 9,

    /// <summary>Cubic centimetres.</summary>
    CubicCentimeter = 10,

    /// <summary>Cubic inches.</summary>
    CubicInch = 11,

    /// <summary>Grams. The only mass unit, because every density in the material database is grams per cubic centimetre.</summary>
    Gram = 12,

    /// <summary>Degrees. The only angle unit: a drawing quotes degrees.</summary>
    Degree = 13
}

/// <summary>
/// Conversion between units.
///
/// Every conversion is exact by definition: an inch is exactly 25.4 mm, a centimetre exactly 10 mm. There is no floating-point
/// fudge factor and no tolerance, because a unit conversion that is merely close is a source of drawings that disagree with
/// each other by a thousandth and nobody can say which is right.
///
/// Areas and volumes convert by the square and cube of the linear factor, derived rather than tabulated, so a new linear unit
/// needs no matching area and volume entries to stay correct.
/// </summary>
public static class MeasurementUnits
{
    /// <summary>Millimetres per unit of a linear length unit.</summary>
    public static double MillimetersPer(MeasurementUnit unit) => unit switch
    {
        MeasurementUnit.Micrometer => 0.001d,
        MeasurementUnit.Millimeter => 1d,
        MeasurementUnit.Centimeter => 10d,
        MeasurementUnit.Meter => 1000d,
        MeasurementUnit.Inch => 25.4d,
        _ => throw new DomainValidationException($"'{unit}' is not a linear length unit.", nameof(unit))
    };

    /// <summary>The short symbol a drawing prints after the number.</summary>
    public static string Symbol(MeasurementUnit unit) => unit switch
    {
        MeasurementUnit.None => string.Empty,
        MeasurementUnit.Millimeter => "mm",
        MeasurementUnit.Centimeter => "cm",
        MeasurementUnit.Meter => "m",
        MeasurementUnit.Inch => "in",
        MeasurementUnit.Micrometer => "µm",
        MeasurementUnit.SquareMillimeter => "mm²",
        MeasurementUnit.SquareCentimeter => "cm²",
        MeasurementUnit.SquareInch => "in²",
        MeasurementUnit.CubicMillimeter => "mm³",
        MeasurementUnit.CubicCentimeter => "cm³",
        MeasurementUnit.CubicInch => "in³",
        MeasurementUnit.Gram => "g",
        MeasurementUnit.Degree => "°",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "The unit has no symbol.")
    };

    /// <summary>The longer name used in prose, notes and error messages.</summary>
    public static string Name(MeasurementUnit unit) => unit switch
    {
        MeasurementUnit.None => "unitless",
        MeasurementUnit.Millimeter => "millimetres",
        MeasurementUnit.Centimeter => "centimetres",
        MeasurementUnit.Meter => "metres",
        MeasurementUnit.Inch => "inches",
        MeasurementUnit.Micrometer => "micrometres",
        MeasurementUnit.SquareMillimeter => "square millimetres",
        MeasurementUnit.SquareCentimeter => "square centimetres",
        MeasurementUnit.SquareInch => "square inches",
        MeasurementUnit.CubicMillimeter => "cubic millimetres",
        MeasurementUnit.CubicCentimeter => "cubic centimetres",
        MeasurementUnit.CubicInch => "cubic inches",
        MeasurementUnit.Gram => "grams",
        MeasurementUnit.Degree => "degrees",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "The unit has no name.")
    };

    /// <summary>The unit that a physical dimension is measured in at the base of the conversion chain.</summary>
    public static MeasurementUnit BaseUnit(QuantityDimension dimension) => dimension switch
    {
        QuantityDimension.Length => MeasurementUnit.Millimeter,
        QuantityDimension.Area => MeasurementUnit.SquareMillimeter,
        QuantityDimension.Volume => MeasurementUnit.CubicMillimeter,
        QuantityDimension.Mass => MeasurementUnit.Gram,
        QuantityDimension.Angle => MeasurementUnit.Degree,
        QuantityDimension.Count => MeasurementUnit.None,
        _ => throw new ArgumentOutOfRangeException(nameof(dimension), dimension, "The dimension has no base unit.")
    };

    /// <summary>
    /// The factor that turns a value in <paramref name="from"/> into the same quantity in <paramref name="to"/>.
    ///
    /// Derived per dimension rather than tabulated: an area factor is the square of the linear factor, a volume factor its
    /// cube. That is why adding a linear unit needs no new area or volume case, and why the three cannot drift apart.
    /// </summary>
    public static double Factor(MeasurementUnit from, MeasurementUnit to, QuantityDimension dimension)
    {
        if (from == to) return 1d;

        switch (dimension)
        {
            case QuantityDimension.Length:
            case QuantityDimension.Area:
            case QuantityDimension.Volume:
            {
                var linear = MillimetersPer(from) / MillimetersPer(to);
                return dimension switch
                {
                    QuantityDimension.Length => linear,
                    QuantityDimension.Area => linear * linear,
                    _ => linear * linear * linear
                };
            }

            // Angles and counts are single-unit dimensions; there is nothing to convert between, and a request to do so is
            // a caller error rather than a no-op.
            default:
                throw new DomainValidationException(
                    $"There is no conversion from '{from}' to '{to}' within the {dimension} dimension.", nameof(to));
        }
    }

    /// <summary>Converts a value between units of the same dimension.</summary>
    public static double Convert(double value, MeasurementUnit from, MeasurementUnit to, QuantityDimension dimension)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new DomainValidationException("A measurement cannot be NaN or infinite.", nameof(value));

        if (dimension is QuantityDimension.Angle or QuantityDimension.Count && from != to)
            throw new DomainValidationException($"A {dimension.ToString().ToLowerInvariant()} does not convert between units.", nameof(to));

        var result = value * Factor(from, to, dimension);
        if (double.IsNaN(result) || double.IsInfinity(result))
            throw new DomainValidationException("The conversion overflowed.", nameof(value));

        return result;
    }

    /// <summary>True when <paramref name="unit"/> is a unit of <paramref name="dimension"/>.</summary>
    public static bool IsUnitOf(MeasurementUnit unit, QuantityDimension dimension) => dimension switch
    {
        QuantityDimension.Length => unit is MeasurementUnit.Millimeter or MeasurementUnit.Centimeter
            or MeasurementUnit.Meter or MeasurementUnit.Inch or MeasurementUnit.Micrometer,
        QuantityDimension.Area => unit is MeasurementUnit.SquareMillimeter or MeasurementUnit.SquareCentimeter
            or MeasurementUnit.SquareInch,
        QuantityDimension.Volume => unit is MeasurementUnit.CubicMillimeter or MeasurementUnit.CubicCentimeter
            or MeasurementUnit.CubicInch,
        QuantityDimension.Mass => unit is MeasurementUnit.Gram,
        QuantityDimension.Angle => unit is MeasurementUnit.Degree,
        QuantityDimension.Count => unit is MeasurementUnit.None,
        _ => false
    };
}
