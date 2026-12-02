namespace JJ.JewelCad.Contracts;

/// <summary>Wire shoulder pair parameters. Side selection is explicit so one shoulder can be inspected/regenerated independently.</summary>
public sealed class RhinoRingShoulderParameters
{
    public RhinoRingShoulderParameters(
        RhinoRingShoulderKind kind,
        double width,
        double height,
        double thickness,
        double headHeight,
        RhinoLengthUnit unit,
        double headPosition = 0d,
        RhinoRingSide side = RhinoRingSide.Both,
        bool symmetric = true)
    {
        Kind = kind;
        Width = width;
        Height = height;
        Thickness = thickness;
        HeadHeight = headHeight;
        Unit = unit;
        HeadPosition = headPosition;
        Side = side;
        Symmetric = symmetric;
    }

    public RhinoRingShoulderKind Kind { get; }
    public double Width { get; }
    public double Height { get; }
    public double Thickness { get; }
    public double HeadHeight { get; }
    public RhinoLengthUnit Unit { get; }
    public double HeadPosition { get; }
    public RhinoRingSide Side { get; }
    public bool Symmetric { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoRingShoulderKind), Kind))
            return "Shoulder kind is unsupported.";
        if (!RhinoGemstoneParameters.IsFinitePositive(Width, 30d) || !RhinoGemstoneParameters.IsFinitePositive(Height, 30d) ||
            !RhinoGemstoneParameters.IsFinitePositive(Thickness, 30d))
            return "Shoulder width, height, and thickness must be finite and within (0, 30] mm.";
        if (!RhinoGemstoneParameters.IsFinite(HeadHeight) || HeadHeight < 0d || HeadHeight > 25d)
            return "Shoulder head height must be finite and within [0, 25] mm.";
        if (!Enum.IsDefined(typeof(RhinoLengthUnit), Unit))
            return "Shoulder unit is unsupported.";
        if (!RhinoGemstoneParameters.IsFinite(HeadPosition) || HeadPosition is < -1d or > 1d)
            return "Shoulder head position must be finite and between -1 and 1.";
        if (!Enum.IsDefined(typeof(RhinoRingSide), Side))
            return "Shoulder side selection is unsupported.";
        return null;
    }
}
