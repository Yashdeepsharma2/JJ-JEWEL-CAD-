namespace JJ.JewelCad.Domain;

/// <summary>Physical dimensions of one gemstone in millimetres, normalised to the domain's millimetre convention.</summary>
public sealed record GemstoneDimensions(double LengthMillimeters, double WidthMillimeters, double HeightMillimeters)
{
    public double LengthToWidthRatio => LengthMillimeters >= WidthMillimeters
        ? LengthMillimeters / WidthMillimeters
        : WidthMillimeters / LengthMillimeters;

    public double AverageGirdleDiameterMillimeters => (LengthMillimeters + WidthMillimeters) / 2d;

    public static GemstoneDimensions FromMillimeters(double length, double width, double height)
    {
        Guard(length, nameof(length));
        Guard(width, nameof(width));
        Guard(height, nameof(height));
        return new GemstoneDimensions(length, width, height);
    }

    private static void Guard(double value, string parameterName)
    {
        if (!JJ.JewelCad.Domain.Guard.IsFiniteValue(value) || value <= 0d || value > 80d)
            throw new DomainValidationException("A gemstone dimension must be finite and within (0, 80] mm.", parameterName);
    }
}
