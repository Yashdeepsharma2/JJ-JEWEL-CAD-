namespace JJ.JewelCad.Domain;

/// <summary>User-adjustable geometry tolerance and display rounding policy.</summary>
public sealed class ModellingPrecision
{
    public ModellingPrecision(Length tolerance, int decimalPlaces, LengthUnit displayUnit)
    {
        if (!tolerance.IsFinite || tolerance.Millimeters <= 0d)
            throw new DomainValidationException("Modelling tolerance must be a finite positive length.", nameof(tolerance));
        if (decimalPlaces is < 0 or > 12)
            throw new DomainValidationException("Display precision must be between zero and twelve decimal places.", nameof(decimalPlaces));
        if (!Enum.IsDefined(typeof(LengthUnit), displayUnit))
            throw new DomainValidationException("The display length unit is unsupported.", nameof(displayUnit));

        Tolerance = tolerance;
        DecimalPlaces = decimalPlaces;
        DisplayUnit = displayUnit;
    }

    public Length Tolerance { get; }
    public int DecimalPlaces { get; }
    public LengthUnit DisplayUnit { get; }

    public Length Round(Length value) => value.RoundTo(DecimalPlaces, DisplayUnit);

    public bool IsMeaningfullyPositive(Length value) =>
        value.IsFinite && value.Millimeters > Tolerance.Millimeters;

    public static ModellingPrecision DefaultFor(LengthUnit unit) =>
        new(Length.From(0.001d, LengthUnit.Millimeters), unit == LengthUnit.Inches || unit == LengthUnit.Feet ? 4 : 3, unit);
}
