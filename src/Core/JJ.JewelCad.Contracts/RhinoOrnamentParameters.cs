namespace JJ.JewelCad.Contracts;

/// <summary>
/// One complete typed ornament payload. Carries the dimensional envelope plus exactly one family block, mirroring the
/// setting payload shape so the host validates the union the same way.
/// </summary>
public sealed class RhinoOrnamentParameters
{
    public RhinoOrnamentParameters(
        RhinoOrnamentCategory category,
        string displayName,
        RhinoOrnamentComponentRole role,
        RhinoOrnamentSide side,
        double widthMillimeters,
        double heightMillimeters,
        double thicknessMillimeters,
        double wallThicknessMillimeters,
        double profileRadiusMillimeters,
        RhinoEarringParameters? earring = null,
        RhinoPendantParameters? pendant = null,
        RhinoNecklaceParameters? necklace = null,
        int parameterVersion = 1)
    {
        Category = category;
        DisplayName = displayName;
        Role = role;
        Side = side;
        WidthMillimeters = widthMillimeters;
        HeightMillimeters = heightMillimeters;
        ThicknessMillimeters = thicknessMillimeters;
        WallThicknessMillimeters = wallThicknessMillimeters;
        ProfileRadiusMillimeters = profileRadiusMillimeters;
        Earring = earring;
        Pendant = pendant;
        Necklace = necklace;
        ParameterVersion = parameterVersion;
    }

    public RhinoOrnamentCategory Category { get; }
    public string DisplayName { get; }
    public RhinoOrnamentComponentRole Role { get; }
    public RhinoOrnamentSide Side { get; }
    public double WidthMillimeters { get; }
    public double HeightMillimeters { get; }
    public double ThicknessMillimeters { get; }
    public double WallThicknessMillimeters { get; }
    public double ProfileRadiusMillimeters { get; }
    public RhinoEarringParameters? Earring { get; }
    public RhinoPendantParameters? Pendant { get; }
    public RhinoNecklaceParameters? Necklace { get; }
    public int ParameterVersion { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoOrnamentCategory), Category)) return "The ornament category is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoOrnamentComponentRole), Role)) return "The ornament component role is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoOrnamentSide), Side)) return "The ornament side is unsupported.";
        if ((DisplayName is null || string.IsNullOrWhiteSpace(DisplayName)) || DisplayName.Length > 160 || DisplayName.Any(char.IsControl))
            return "An ornament display name is required and must be at most 160 characters.";
        if (ParameterVersion is < 1 or > 16) return "The ornament parameter version must be within 1-16.";
        if (!IsMillimetres(WidthMillimeters, 0.5d, 300d)) return "The ornament width must be within [0.5, 300] mm.";
        if (!IsMillimetres(HeightMillimeters, 0.5d, 300d)) return "The ornament height must be within [0.5, 300] mm.";
        if (!IsMillimetres(ThicknessMillimeters, 0.2d, 60d)) return "The ornament thickness must be within [0.2, 60] mm.";
        if (!IsMillimetres(WallThicknessMillimeters, 0.15d, 30d)) return "The ornament wall must be within [0.15, 30] mm.";
        if (!IsMillimetres(ProfileRadiusMillimeters, 0d, 300d)) return "The profile radius must be within [0, 300] mm.";

        var blocks = (Earring is null ? 0 : 1) + (Pendant is null ? 0 : 1) + (Necklace is null ? 0 : 1);
        if (blocks != 1) return "An ornament payload must carry exactly one family configuration block.";
        if (Category == RhinoOrnamentCategory.Earring && Earring is null) return "An earring ornament requires earring parameters.";
        if (Category == RhinoOrnamentCategory.Pendant && Pendant is null) return "A pendant ornament requires pendant parameters.";
        if (Category == RhinoOrnamentCategory.Necklace && Necklace is null) return "A necklace ornament requires necklace parameters.";

        if (Earring is not null) return Earring.Validate();
        if (Pendant is not null) return Pendant.Validate();
        return Necklace?.Validate();
    }

    internal static bool IsMillimetres(double value, double minimum, double maximum) =>
        !double.IsNaN(value) && !double.IsInfinity(value) && value >= minimum && value <= maximum;
}

/// <summary>Earring family block. The side is carried here as well so the pair contract is explicit.</summary>
public sealed class RhinoEarringParameters
{
    public RhinoEarringParameters(
        RhinoEarringStyle style,
        RhinoEarringBackStyle backStyle,
        RhinoOrnamentSide side,
        int stoneCount,
        double stoneDiameterMillimeters,
        double postLengthMillimeters,
        double hoopDiameterMillimeters,
        bool addDropConnector,
        bool addDecorativeFrame,
        RhinoStoneSeatShape seat = RhinoStoneSeatShape.Round)
    {
        Style = style;
        BackStyle = backStyle;
        Side = side;
        StoneCount = stoneCount;
        StoneDiameterMillimeters = stoneDiameterMillimeters;
        PostLengthMillimeters = postLengthMillimeters;
        HoopDiameterMillimeters = hoopDiameterMillimeters;
        AddDropConnector = addDropConnector;
        AddDecorativeFrame = addDecorativeFrame;
        Seat = seat;
    }

    public RhinoEarringStyle Style { get; }
    public RhinoEarringBackStyle BackStyle { get; }
    public RhinoOrnamentSide Side { get; }
    public int StoneCount { get; }
    public double StoneDiameterMillimeters { get; }
    public double PostLengthMillimeters { get; }
    public double HoopDiameterMillimeters { get; }
    public bool AddDropConnector { get; }
    public bool AddDecorativeFrame { get; }

    /// <summary>The stone seat outline. Round is the historical behaviour and the transport-safe default.</summary>
    public RhinoStoneSeatShape Seat { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoEarringStyle), Style)) return "The earring style is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoStoneSeatShape), Seat)) return "The stone seat shape is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoEarringBackStyle), BackStyle)) return "The earring back style is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoOrnamentSide), Side)) return "The earring side is unsupported.";
        if (StoneCount is < 0 or > 64) return "An earring supports 0 to 64 stones.";
        if (StoneCount > 0 && !RhinoOrnamentParameters.IsMillimetres(StoneDiameterMillimeters, 0.3d, 40d))
            return "The earring stone diameter must be within [0.3, 40] mm.";
        if (!RhinoOrnamentParameters.IsMillimetres(PostLengthMillimeters, 0.5d, 30d))
            return "The earring post length must be within [0.5, 30] mm.";
        if (!RhinoOrnamentParameters.IsMillimetres(HoopDiameterMillimeters, 1d, 120d))
            return "The hoop diameter must be within [1, 120] mm.";
        return null;
    }
}

/// <summary>Pendant and locket family block, including the cavity that makes a locket hollow.</summary>
public sealed class RhinoPendantParameters
{
    public RhinoPendantParameters(
        RhinoPendantStyle style,
        int stoneCount,
        double stoneDiameterMillimeters,
        bool hollowConstruction,
        double cavityDepthMillimeters,
        double bailInnerDiameterMillimeters,
        double bailWireMillimeters,
        bool raisedBezel,
        bool recessedCentre,
        string? initialText,
        RhinoStoneSeatShape seat = RhinoStoneSeatShape.Round)
    {
        Style = style;
        StoneCount = stoneCount;
        StoneDiameterMillimeters = stoneDiameterMillimeters;
        HollowConstruction = hollowConstruction;
        CavityDepthMillimeters = cavityDepthMillimeters;
        BailInnerDiameterMillimeters = bailInnerDiameterMillimeters;
        BailWireMillimeters = bailWireMillimeters;
        RaisedBezel = raisedBezel;
        RecessedCentre = recessedCentre;
        InitialText = initialText;
        Seat = seat;
    }

    public RhinoPendantStyle Style { get; }
    public int StoneCount { get; }
    public double StoneDiameterMillimeters { get; }
    public bool HollowConstruction { get; }
    public double CavityDepthMillimeters { get; }
    public double BailInnerDiameterMillimeters { get; }
    public double BailWireMillimeters { get; }
    public bool RaisedBezel { get; }
    public bool RecessedCentre { get; }
    public string? InitialText { get; }

    /// <summary>The stone seat outline. Round is the historical behaviour and the transport-safe default.</summary>
    public RhinoStoneSeatShape Seat { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoPendantStyle), Style)) return "The pendant style is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoStoneSeatShape), Seat)) return "The stone seat shape is unsupported.";
        if (StoneCount is < 0 or > 64) return "A pendant supports 0 to 64 stones.";
        if (StoneCount > 0 && !RhinoOrnamentParameters.IsMillimetres(StoneDiameterMillimeters, 0.3d, 40d))
            return "The pendant stone diameter must be within [0.3, 40] mm.";
        if (HollowConstruction && !RhinoOrnamentParameters.IsMillimetres(CavityDepthMillimeters, 0.1d, 20d))
            return "A hollow pendant requires a cavity depth within [0.1, 20] mm.";
        if (!HollowConstruction && CavityDepthMillimeters != 0d)
            return "A solid pendant must not carry a cavity depth.";
        if (!RhinoOrnamentParameters.IsMillimetres(BailWireMillimeters, 0.2d, 6d))
            return "The bail wire must be within [0.2, 6] mm.";
        if (!RhinoOrnamentParameters.IsMillimetres(BailInnerDiameterMillimeters, 0.5d, 20d))
            return "The bail inner diameter must be within [0.5, 20] mm.";
        if (BailInnerDiameterMillimeters < BailWireMillimeters * 2d)
            return "The bail inner diameter must be at least twice the bail wire.";
        if (!(InitialText is null || string.IsNullOrEmpty(InitialText)) && (InitialText!.Trim().Length > 4 || InitialText.Any(char.IsControl)))
            return "Engraved pendant text must be at most 4 characters and contain no control characters.";
        return null;
    }
}

/// <summary>Necklace and chain family block, including the link budget that keeps a long chain bounded.</summary>
public sealed class RhinoNecklaceParameters
{
    public const int MaximumLinks = 600;

    public RhinoNecklaceParameters(
        RhinoNecklaceStyle style,
        double lengthMillimeters,
        double linkLengthMillimeters,
        double linkWidthMillimeters,
        double linkThicknessMillimeters,
        double linkPitchMillimeters,
        int figureEightRepeat,
        bool addClasp,
        RhinoClaspStyle clasp,
        int beadCount,
        double beadDiameterMillimeters)
    {
        Style = style;
        LengthMillimeters = lengthMillimeters;
        LinkLengthMillimeters = linkLengthMillimeters;
        LinkWidthMillimeters = linkWidthMillimeters;
        LinkThicknessMillimeters = linkThicknessMillimeters;
        LinkPitchMillimeters = linkPitchMillimeters;
        FigureEightRepeat = figureEightRepeat;
        AddClasp = addClasp;
        Clasp = clasp;
        BeadCount = beadCount;
        BeadDiameterMillimeters = beadDiameterMillimeters;
    }

    public RhinoNecklaceStyle Style { get; }
    public double LengthMillimeters { get; }
    public double LinkLengthMillimeters { get; }
    public double LinkWidthMillimeters { get; }
    public double LinkThicknessMillimeters { get; }
    public double LinkPitchMillimeters { get; }
    public int FigureEightRepeat { get; }
    public bool AddClasp { get; }
    public RhinoClaspStyle Clasp { get; }
    public int BeadCount { get; }
    public double BeadDiameterMillimeters { get; }

    /// <summary>How many links this payload resolves to, clamped to the hard budget.</summary>
    public int ResolveLinkCount()
    {
        if (Style == RhinoNecklaceStyle.BeadNecklace) return Math.Min(BeadCount, MaximumLinks);
        var pitch = Math.Max(LinkPitchMillimeters, 0.5d);
        var count = (int)Math.Floor(LengthMillimeters / pitch);
        return Math.Min(count, MaximumLinks);
    }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoNecklaceStyle), Style)) return "The necklace style is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoClaspStyle), Clasp)) return "The clasp style is unsupported.";
        if (!RhinoOrnamentParameters.IsMillimetres(LengthMillimeters, 30d, 2000d))
            return "A necklace length must be within [30, 2000] mm.";
        if (!RhinoOrnamentParameters.IsMillimetres(LinkLengthMillimeters, 0.5d, 40d))
            return "The link length must be within [0.5, 40] mm.";
        if (!RhinoOrnamentParameters.IsMillimetres(LinkWidthMillimeters, 0.3d, 30d))
            return "The link width must be within [0.3, 30] mm.";
        if (!RhinoOrnamentParameters.IsMillimetres(LinkThicknessMillimeters, 0.2d, 15d))
            return "The link thickness must be within [0.2, 15] mm.";
        if (!RhinoOrnamentParameters.IsMillimetres(LinkPitchMillimeters, 0.5d, 60d))
            return "The link pitch must be within [0.5, 60] mm.";
        if (LinkPitchMillimeters < LinkLengthMillimeters * 0.4d)
            return "The link pitch is too small: consecutive links would overlap.";
        if (FigureEightRepeat is < 1 or > 8) return "A Figaro repeat must be within 1-8.";
        if (Style == RhinoNecklaceStyle.BeadNecklace)
        {
            if (BeadCount is < 3 or > MaximumLinks) return $"A bead necklace supports 3 to {MaximumLinks} beads.";
            if (!RhinoOrnamentParameters.IsMillimetres(BeadDiameterMillimeters, 1d, 30d))
                return "The bead diameter must be within [1, 30] mm.";
        }
        if (ResolveLinkCount() < 1) return "The requested length resolves to zero links.";
        return null;
    }
}

/// <summary>Standalone connector/clasp payload, for findings added to an existing design.</summary>
public sealed class RhinoConnectorParameters
{
    public RhinoConnectorParameters(
        RhinoClaspStyle style,
        double wireDiameterMillimeters,
        double outerDiameterMillimeters,
        double gapMillimeters)
    {
        Style = style;
        WireDiameterMillimeters = wireDiameterMillimeters;
        OuterDiameterMillimeters = outerDiameterMillimeters;
        GapMillimeters = gapMillimeters;
    }

    public RhinoClaspStyle Style { get; }
    public double WireDiameterMillimeters { get; }
    public double OuterDiameterMillimeters { get; }
    public double GapMillimeters { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoClaspStyle), Style)) return "The connector style is unsupported.";
        if (!RhinoOrnamentParameters.IsMillimetres(WireDiameterMillimeters, 0.2d, 6d))
            return "The connector wire must be within [0.2, 6] mm.";
        if (!RhinoOrnamentParameters.IsMillimetres(OuterDiameterMillimeters, 0.5d, 40d))
            return "The connector outer diameter must be within [0.5, 40] mm.";
        if (OuterDiameterMillimeters < WireDiameterMillimeters * 2d)
            return "The connector outer diameter must be at least twice the wire.";
        if (GapMillimeters < 0d || GapMillimeters >= OuterDiameterMillimeters * 0.5d)
            return "The connector opening must be within [0, half the outer diameter).";
        return null;
    }
}

/// <summary>A declared join between two ornament components' attachment points.</summary>
public sealed class RhinoOrnamentConnection
{
    public RhinoOrnamentConnection(
        string fromComponentId, string fromAttachment, string toComponentId, string toAttachment, RhinoClaspStyle? clasp)
    {
        FromComponentId = fromComponentId;
        FromAttachment = fromAttachment;
        ToComponentId = toComponentId;
        ToAttachment = toAttachment;
        Clasp = clasp;
    }

    public string FromComponentId { get; }
    public string FromAttachment { get; }
    public string ToComponentId { get; }
    public string ToAttachment { get; }
    public RhinoClaspStyle? Clasp { get; }

    public string? Validate()
    {
        if (!IsStableId(FromComponentId) || !IsStableId(ToComponentId))
            return "A connection requires two stable component identifiers.";
        if (string.Equals(FromComponentId, ToComponentId, StringComparison.Ordinal))
            return "A connection must join two different components.";
        if (!IsBounded(FromAttachment, 80) || !IsBounded(ToAttachment, 80))
            return "A connection requires two attachment point names.";
        if (Clasp is not null && !Enum.IsDefined(typeof(RhinoClaspStyle), Clasp.Value))
            return "The connection clasp style is unsupported.";
        return null;
    }

    internal static bool IsStableId(string? value) =>
        !(value is null || string.IsNullOrWhiteSpace(value)) && value.Length <= 80 &&
        (Guid.TryParse(value, out _) || (value.Length == 32 && value.All(Uri.IsHexDigit)));

    internal static bool IsBounded(string? value, int maximumLength) =>
        !(value is null || string.IsNullOrWhiteSpace(value)) && value.Length <= maximumLength && !value.Any(char.IsControl);
}
