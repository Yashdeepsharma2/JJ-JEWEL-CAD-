namespace JJ.JewelCad.Domain;

/// <summary>A finite physical length normalized to millimetres; conversions are always explicit at API boundaries.</summary>
public readonly struct Length : IEquatable<Length>, IComparable<Length>
{
    private const double MillimetersPerCentimeter = 10d;
    private const double MillimetersPerMeter = 1000d;
    private const double MillimetersPerInch = 25.4d;
    private const double MillimetersPerFoot = 304.8d;
    private readonly double _millimeters;

    private Length(double millimeters) => _millimeters = millimeters;

    public static Length Zero => new(0d);
    public double Millimeters => _millimeters;
    public bool IsFinite => !double.IsNaN(_millimeters) && !double.IsInfinity(_millimeters);

    public static Length From(double value, LengthUnit unit)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new DomainValidationException("Length must be a finite number.", nameof(value));
        return FromCanonical(value * MillimetersPer(unit), nameof(value));
    }

    public double In(LengthUnit unit)
    {
        if (!IsFinite) throw new DomainValidationException("Length must be finite before conversion.", nameof(unit));
        return _millimeters / MillimetersPer(unit);
    }

    public Length ConvertTo(LengthUnit unit) => From(In(unit), unit);

    public Length RoundTo(int decimalPlaces, LengthUnit unit)
    {
        if (decimalPlaces is < 0 or > 12) throw new ArgumentOutOfRangeException(nameof(decimalPlaces));
        var rounded = Math.Round(In(unit), decimalPlaces, MidpointRounding.AwayFromZero);
        return From(rounded, unit);
    }

    public static double MillimetersPer(LengthUnit unit) => unit switch
    {
        LengthUnit.Millimeters => 1d,
        LengthUnit.Centimeters => MillimetersPerCentimeter,
        LengthUnit.Meters => MillimetersPerMeter,
        LengthUnit.Inches => MillimetersPerInch,
        LengthUnit.Feet => MillimetersPerFoot,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported length unit.")
    };

    public int CompareTo(Length other) => _millimeters.CompareTo(other._millimeters);
    public bool Equals(Length other) => _millimeters.Equals(other._millimeters);
    public override bool Equals(object? obj) => obj is Length other && Equals(other);
    public override int GetHashCode() => _millimeters.GetHashCode();
    public override string ToString() => $"{_millimeters:G17} mm";

    public static Length Add(Length left, Length right) => FromCanonical(left._millimeters + right._millimeters, nameof(left));
    public static Length Subtract(Length left, Length right) => FromCanonical(left._millimeters - right._millimeters, nameof(left));
    public static Length Multiply(Length value, double factor)
    {
        if (double.IsNaN(factor) || double.IsInfinity(factor)) throw new DomainValidationException("Scale factor must be finite.", nameof(factor));
        return FromCanonical(value._millimeters * factor, nameof(factor));
    }

    private static Length FromCanonical(double millimeters, string parameterName)
    {
        if (double.IsNaN(millimeters) || double.IsInfinity(millimeters))
            throw new DomainValidationException("Length calculation overflowed the supported numeric range.", parameterName);
        return new Length(millimeters);
    }

    public static bool operator ==(Length left, Length right) => left.Equals(right);
    public static bool operator !=(Length left, Length right) => !left.Equals(right);
    public static bool operator <(Length left, Length right) => left._millimeters < right._millimeters;
    public static bool operator >(Length left, Length right) => left._millimeters > right._millimeters;
    public static bool operator <=(Length left, Length right) => left._millimeters <= right._millimeters;
    public static bool operator >=(Length left, Length right) => left._millimeters >= right._millimeters;
}
