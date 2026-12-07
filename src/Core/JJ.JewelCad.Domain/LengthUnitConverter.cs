namespace JJ.JewelCad.Domain;

/// <summary>Explicit Rhino/document unit detection and conversions for supported length units.</summary>
public static class LengthUnitConverter
{
    public static bool TryFromDocumentUnits(string? documentUnits, out LengthUnit unit)
    {
        var normalized = documentUnits?.Trim();
        if ((normalized is null || string.IsNullOrEmpty(normalized)))
        {
            unit = LengthUnit.Millimeters;
            return false;
        }

        if (Matches(normalized, "Millimeter", "Millimeters", "Millimetre", "Millimetres", "mm"))
            unit = LengthUnit.Millimeters;
        else if (Matches(normalized, "Centimeter", "Centimeters", "Centimetre", "Centimetres", "cm"))
            unit = LengthUnit.Centimeters;
        else if (Matches(normalized, "Meter", "Meters", "Metre", "Metres", "m"))
            unit = LengthUnit.Meters;
        else if (Matches(normalized, "Inch", "Inches", "in"))
            unit = LengthUnit.Inches;
        else if (Matches(normalized, "Foot", "Feet", "ft"))
            unit = LengthUnit.Feet;
        else
        {
            unit = LengthUnit.Millimeters;
            return false;
        }

        return true;
    }

    public static Length FromDocumentUnits(double value, string documentUnits)
    {
        if (!TryFromDocumentUnits(documentUnits, out var unit))
            throw new DomainValidationException($"The Rhino document unit '{documentUnits}' is not supported by the jewellery measurement engine.", nameof(documentUnits));
        return Length.From(value, unit);
    }

    public static double Convert(double value, LengthUnit from, LengthUnit to) => Length.From(value, from).In(to);

    public static string GetSymbol(LengthUnit unit) => unit switch
    {
        LengthUnit.Millimeters => "mm",
        LengthUnit.Centimeters => "cm",
        LengthUnit.Meters => "m",
        LengthUnit.Inches => "in",
        LengthUnit.Feet => "ft",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported length unit.")
    };

    private static bool Matches(string value, params string[] names) =>
        names.Any(name => string.Equals(value, name, StringComparison.OrdinalIgnoreCase));
}
