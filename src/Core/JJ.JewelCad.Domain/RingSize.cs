namespace JJ.JewelCad.Domain;

public enum RingSizeScale
{
    IsoCircumferenceMillimeters,
    UsCanada
}

/// <summary>Ring size conversion based on an explicitly supplied inner diameter.</summary>
public readonly struct RingSize : IEquatable<RingSize>
{
    private const double UsDiameterOffsetMillimeters = 11.63d;
    private const double UsSizeStepMillimeters = 0.8128d;

    public RingSize(double value, RingSizeScale scale)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0d)
            throw new DomainValidationException("Ring size must be a finite positive value.", nameof(value));
        if (!Enum.IsDefined(typeof(RingSizeScale), scale))
            throw new DomainValidationException("Ring size scale is unsupported.", nameof(scale));
        Value = value;
        Scale = scale;
    }

    public double Value { get; }
    public RingSizeScale Scale { get; }

    public static Length InnerCircumference(Length innerDiameter)
    {
        EnsurePositive(innerDiameter, nameof(innerDiameter));
        return Length.From(Math.PI * innerDiameter.Millimeters, LengthUnit.Millimeters);
    }

    public static RingSize FromInnerDiameter(Length innerDiameter, RingSizeScale scale)
    {
        EnsurePositive(innerDiameter, nameof(innerDiameter));
        return FromInnerCircumference(InnerCircumference(innerDiameter), scale);
    }

    public static RingSize FromInnerCircumference(Length innerCircumference, RingSizeScale scale)
    {
        EnsurePositive(innerCircumference, nameof(innerCircumference));
        var circumferenceMillimeters = innerCircumference.Millimeters;
        var diameterMillimeters = circumferenceMillimeters / Math.PI;
        var value = scale switch
        {
            RingSizeScale.IsoCircumferenceMillimeters => circumferenceMillimeters,
            RingSizeScale.UsCanada => (diameterMillimeters - UsDiameterOffsetMillimeters) / UsSizeStepMillimeters,
            _ => throw new ArgumentOutOfRangeException(nameof(scale), scale, "Unsupported ring size scale.")
        };
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0d)
            throw new DomainValidationException("Inner circumference is too small for the selected ring-size scale.", nameof(innerCircumference));
        return new RingSize(value, scale);
    }

    public Length ToInnerCircumference(LengthUnit resultUnit) =>
        RingSize.InnerCircumference(ToInnerDiameter(LengthUnit.Millimeters)).ConvertTo(resultUnit);

    public Length ToInnerDiameter(LengthUnit resultUnit) => Scale switch
    {
        RingSizeScale.IsoCircumferenceMillimeters => Length.From(Value / Math.PI, LengthUnit.Millimeters).ConvertTo(resultUnit),
        RingSizeScale.UsCanada => Length.From(Value * UsSizeStepMillimeters + UsDiameterOffsetMillimeters, LengthUnit.Millimeters).ConvertTo(resultUnit),
        _ => throw new ArgumentOutOfRangeException(nameof(Scale), Scale, "Unsupported ring size scale.")
    };

    public bool Equals(RingSize other) => Value.Equals(other.Value) && Scale == other.Scale;
    public override bool Equals(object? obj) => obj is RingSize other && Equals(other);
    public override int GetHashCode() => (Value.GetHashCode() * 397) ^ (int)Scale;
    public override string ToString() => $"{Value:G4} ({Scale})";

    private static void EnsurePositive(Length length, string parameter)
    {
        if (!length.IsFinite || length.Millimeters <= 0d)
            throw new DomainValidationException("A finite positive inner diameter is required.", parameter);
    }
}
