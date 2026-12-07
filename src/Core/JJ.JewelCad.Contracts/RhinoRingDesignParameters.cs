namespace JJ.JewelCad.Contracts;

/// <summary>Closed typed advanced-ring design payload. There is deliberately no free-text parameter bag.</summary>
public sealed class RhinoRingDesignParameters
{
    public RhinoRingDesignParameters(
        RhinoRingStyleKind style,
        double innerDiameter,
        RhinoLengthUnit unit,
        RhinoRingShankParameters shank,
        RhinoRingShoulderParameters shoulders,
        RhinoRingHeadParameters head,
        RhinoStoneArrangementParameters stones,
        string material,
        string displayName,
        int parameterVersion = 1)
    {
        Style = style;
        InnerDiameter = innerDiameter;
        Unit = unit;
        Shank = shank;
        Shoulders = shoulders;
        Head = head;
        Stones = stones;
        Material = material;
        DisplayName = displayName;
        ParameterVersion = parameterVersion;
    }

    public RhinoRingStyleKind Style { get; }
    public double InnerDiameter { get; }
    public RhinoLengthUnit Unit { get; }
    public RhinoRingShankParameters Shank { get; }
    public RhinoRingShoulderParameters Shoulders { get; }
    public RhinoRingHeadParameters Head { get; }
    public RhinoStoneArrangementParameters Stones { get; }
    public string Material { get; }
    public string DisplayName { get; }
    public int ParameterVersion { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoRingStyleKind), Style))
            return "Ring style is unsupported.";
        if (!RhinoGemstoneParameters.IsFinitePositive(InnerDiameter, 45d) || InnerDiameter < 10d)
            return "Inner diameter must be finite and within [10, 45] mm.";
        if (!Enum.IsDefined(typeof(RhinoLengthUnit), Unit))
            return "Design unit is unsupported.";
        var shankError = Shank?.Validate();
        if (shankError is not null) return shankError;
        var shoulderError = Shoulders?.Validate();
        if (shoulderError is not null) return shoulderError;
        var headError = Head?.Validate();
        if (headError is not null) return headError;
        var stoneError = Stones?.Validate();
        if (stoneError is not null) return stoneError;
        if ((Material is null || string.IsNullOrWhiteSpace(Material)) || Material.Length > 80 || Material.Any(character => !(char.IsLetterOrDigit(character) || character is ' ' or '-' or '(' or ')' or '+' or '.' or '/')))
            return "Material must be a bounded, plain text description.";
        if ((DisplayName is null || string.IsNullOrWhiteSpace(DisplayName)) || DisplayName.Length > 160 || DisplayName.Any(char.IsControl))
            return "Ring design display name must be 1 to 160 characters without control characters.";
        if (ParameterVersion < 1 || ParameterVersion > 1000)
            return "Ring design parameter version must be between 1 and 1000.";

        var required = Style switch
        {
            RhinoRingStyleKind.Solitaire => RhinoStoneArrangementKind.SingleCenter,
            RhinoRingStyleKind.Engagement => RhinoStoneArrangementKind.SingleCenter,
            RhinoRingStyleKind.Halo => RhinoStoneArrangementKind.CircularHalo,
            RhinoRingStyleKind.DoubleHalo => RhinoStoneArrangementKind.DoubleHalo,
            RhinoRingStyleKind.ThreeStone => RhinoStoneArrangementKind.ThreeStone,
            RhinoRingStyleKind.FiveStone => RhinoStoneArrangementKind.FiveStone,
            RhinoRingStyleKind.SevenStone => RhinoStoneArrangementKind.SevenStone,
            RhinoRingStyleKind.Eternity => RhinoStoneArrangementKind.FullEternity,
            RhinoRingStyleKind.HalfEternity => RhinoStoneArrangementKind.HalfEternity,
            RhinoRingStyleKind.WeddingBand => RhinoStoneArrangementKind.None,
            _ => RhinoStoneArrangementKind.None
        };
        if (Stones!.Kind != required)
            return $"The selected style expects a {required} stone arrangement.";
        var hasCentre = Stones.Kind is RhinoStoneArrangementKind.SingleCenter or RhinoStoneArrangementKind.ThreeStone
            or RhinoStoneArrangementKind.FiveStone or RhinoStoneArrangementKind.SevenStone
            or RhinoStoneArrangementKind.CircularHalo or RhinoStoneArrangementKind.DoubleHalo;
        if (hasCentre && Head!.Kind == RhinoRingHeadKind.None)
            return "The selected arrangement requires a head; choose a head kind other than None.";
        if (!hasCentre && Head!.Kind != RhinoRingHeadKind.None)
            return "The selected arrangement does not use a centre stone; remove the head.";
        return null;
    }
}
