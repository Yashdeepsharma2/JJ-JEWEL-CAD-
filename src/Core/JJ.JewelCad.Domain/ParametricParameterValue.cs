namespace JJ.JewelCad.Domain;

/// <summary>Small immutable value union for persisted, typed parametric state.</summary>
public sealed class ParametricParameterValue : IEquatable<ParametricParameterValue>
{
    private ParametricParameterValue(ParametricParameterKind kind, double number, bool boolean, string? text)
    {
        Kind = kind;
        Number = number;
        Boolean = boolean;
        Text = text;
    }

    public ParametricParameterKind Kind { get; }
    /// <summary>Dimensionless value for Number; canonical millimetres for Length.</summary>
    public double Number { get; }
    public bool Boolean { get; }
    public string? Text { get; }

    public static ParametricParameterValue FromNumber(double value)
    {
        EnsureFinite(value, nameof(value));
        return new ParametricParameterValue(ParametricParameterKind.Number, value, false, null);
    }

    public static ParametricParameterValue FromLength(Length value)
    {
        if (!value.IsFinite) throw new DomainValidationException("Parameter length must be finite.", nameof(value));
        return new ParametricParameterValue(ParametricParameterKind.Length, value.Millimeters, false, null);
    }

    public static ParametricParameterValue FromBoolean(bool value) =>
        new(ParametricParameterKind.Boolean, 0d, value, null);

    public static ParametricParameterValue FromText(string value, bool choice = false) =>
        new(choice ? ParametricParameterKind.Choice : ParametricParameterKind.Text, 0d, false,
            Guard.Required(value, nameof(value), 256));

    public Length AsLength()
    {
        EnsureKind(ParametricParameterKind.Length);
        return Length.From(Number, LengthUnit.Millimeters);
    }

    public double AsNumber()
    {
        EnsureKind(ParametricParameterKind.Number);
        return Number;
    }

    public bool AsBoolean()
    {
        EnsureKind(ParametricParameterKind.Boolean);
        return Boolean;
    }

    public string AsText()
    {
        if (Kind is not ParametricParameterKind.Text and not ParametricParameterKind.Choice)
            throw new DomainValidationException("Parameter value is not text or a choice.", nameof(Kind));
        return Text!;
    }

    public bool Equals(ParametricParameterValue? other) =>
        other is not null && Kind == other.Kind && Number.Equals(other.Number) && Boolean == other.Boolean &&
        string.Equals(Text, other.Text, StringComparison.Ordinal);

    public override bool Equals(object? obj) => obj is ParametricParameterValue other && Equals(other);
    public override int GetHashCode() => (((int)Kind * 397) ^ Number.GetHashCode()) * 397 ^ Boolean.GetHashCode() ^ (Text?.GetHashCode() ?? 0);

    private void EnsureKind(ParametricParameterKind expected)
    {
        if (Kind != expected) throw new DomainValidationException($"Expected a {expected} parameter value, received {Kind}.", nameof(Kind));
    }

    private static void EnsureFinite(double value, string parameter)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new DomainValidationException("Parameter number must be finite.", parameter);
    }
}
