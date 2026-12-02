namespace JJ.JewelCad.Contracts;

/// <summary>Bounded wire description of one gemstone silhouette. All lengths are in the declared unit; mm everywhere in practice.</summary>
public sealed class RhinoGemstoneParameters
{
    public RhinoGemstoneParameters(
        RhinoStoneCutKind cut,
        double diameter,
        double width,
        double height,
        double rotationDegrees = 0d)
    {
        Cut = cut;
        Diameter = diameter;
        Width = width;
        Height = height;
        RotationDegrees = rotationDegrees;
    }

    public RhinoStoneCutKind Cut { get; }
    public double Diameter { get; }
    public double Width { get; }
    public double Height { get; }
    public double RotationDegrees { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoStoneCutKind), Cut))
            return "Stone cut is unsupported.";
        if (!IsFinitePositive(Diameter, 30d) || !IsFinitePositive(Width, 30d) || !IsFinitePositive(Height, 30d))
            return "Stone dimensions must be finite and within (0, 30] mm.";
        if (Width > Diameter + 1e-9d)
            return "Stone width must not exceed its primary axis.";
        if (Cut == RhinoStoneCutKind.Round && Math.Abs(Diameter - Width) > 1e-9d)
            return "A round stone requires width to equal diameter.";
        if (!IsFinite(RotationDegrees) || Math.Abs(RotationDegrees) > 180d)
            return "Stone rotation must be finite and within ±180 degrees.";
        return null;
    }

    internal static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    internal static bool IsFinitePositive(double value, double maximum) =>
        IsFinite(value) && value > 0d && value <= maximum;
}
