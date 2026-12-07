namespace JJ.JewelCad.Contracts;

/// <summary>Wire shank parameters. Custom-profile shanks carry the shared closed-profile payload.</summary>
public sealed class RhinoRingShankParameters
{
    public RhinoRingShankParameters(
        RhinoRingShankKind kind,
        double width,
        double thickness,
        RhinoLengthUnit unit,
        double taperRatio = 0d,
        double splitDistance = 0d,
        double twistDegrees = 0d,
        double curvatureRatio = 0d,
        bool symmetric = true,
        string? customProfileId = null,
        RhinoJewelleryProfileKind customProfileKind = RhinoJewelleryProfileKind.Rectangular,
        RhinoProfileVertex[]? customVertices = null)
    {
        Kind = kind;
        Width = width;
        Thickness = thickness;
        Unit = unit;
        TaperRatio = taperRatio;
        SplitDistance = splitDistance;
        TwistDegrees = twistDegrees;
        CurvatureRatio = curvatureRatio;
        Symmetric = symmetric;
        CustomProfileId = customProfileId;
        CustomProfileKind = customProfileKind;
        CustomVertices = customVertices is null ? null : (RhinoProfileVertex[])customVertices.Clone();
    }

    public RhinoRingShankKind Kind { get; }
    public double Width { get; }
    public double Thickness { get; }
    public RhinoLengthUnit Unit { get; }
    public double TaperRatio { get; }
    public double SplitDistance { get; }
    public double TwistDegrees { get; }
    public double CurvatureRatio { get; }
    public bool Symmetric { get; }
    public string? CustomProfileId { get; }
    public RhinoJewelleryProfileKind CustomProfileKind { get; }
    public RhinoProfileVertex[]? CustomVertices { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoRingShankKind), Kind))
            return "Shank kind is unsupported.";
        if (!RhinoGemstoneParameters.IsFinitePositive(Width, 20d) || !RhinoGemstoneParameters.IsFinitePositive(Thickness, 12d))
            return "Shank width and thickness must be finite and within (0, 20]/(0, 12] mm.";
        if (!Enum.IsDefined(typeof(RhinoLengthUnit), Unit))
            return "Shank unit is unsupported.";
        var taper = TaperRatio;
        if (!RhinoGemstoneParameters.IsFinite(taper) || taper < 0d || taper >= 0.9d)
            return "Shank taper ratio must be finite and between zero and 0.9.";
        if (!RhinoGemstoneParameters.IsFinite(SplitDistance) || SplitDistance < 0d || SplitDistance > 10d)
            return "Shank split distance must be finite and within [0, 10] mm.";
        if (!RhinoGemstoneParameters.IsFinite(TwistDegrees) || Math.Abs(TwistDegrees) > 360d)
            return "Shank twist must be finite and within ±360 degrees.";
        if (!RhinoGemstoneParameters.IsFinite(CurvatureRatio) || CurvatureRatio < 0d || CurvatureRatio > 1d)
            return "Shank curvature ratio must be finite and between zero and one.";
        if (Kind is RhinoRingShankKind.Tapered or RhinoRingShankKind.ReverseTapered)
        {
            if (taper <= 0d) return "A tapered shank requires a positive taper ratio.";
        }
        else if (Kind is RhinoRingShankKind.Split or RhinoRingShankKind.Double)
        {
            if (SplitDistance <= 0d) return "A split or double shank requires a positive split distance.";
            if (SplitDistance >= Width) return "Shank split distance must be smaller than the shank width.";
        }
        else if (Kind == RhinoRingShankKind.Twisted)
        {
            if (TwistDegrees == 0d) return "A twisted shank requires a non-zero twist angle.";
        }
        if (Kind == RhinoRingShankKind.CustomProfile)
        {
            if ((CustomProfileId is null || string.IsNullOrWhiteSpace(CustomProfileId)) || CustomProfileId.Length > 80 || CustomProfileId.Any(char.IsControl))
                return "A custom-profile shank requires a bounded custom profile identifier.";
            if (!Enum.IsDefined(typeof(RhinoJewelleryProfileKind), CustomProfileKind))
                return "Custom-profile kind is unsupported.";
            if (CustomProfileKind == RhinoJewelleryProfileKind.Tapered && TaperRatio <= 0d)
                return "A tapered custom-profile shank requires a positive taper ratio.";
            if (CustomProfileKind == RhinoJewelleryProfileKind.CustomClosed &&
                (CustomVertices is null || CustomVertices.Length < 3 || CustomVertices.Length > 256 ||
                 CustomVertices.Any(vertex => !RhinoGemstoneParameters.IsFinite(vertex.RadialFraction) || !RhinoGemstoneParameters.IsFinite(vertex.AxialFraction))))
                return "A custom closed-profile shank requires three to 256 finite custom vertices.";
        }
        else if (CustomProfileId is not null || CustomVertices is not null)
        {
            return "Only a custom-profile shank may carry custom profile data.";
        }
        return null;
    }
}
