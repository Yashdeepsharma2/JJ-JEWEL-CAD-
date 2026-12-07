using static JJ.JewelCad.Domain.OrnamentIssues;

namespace JJ.JewelCad.Domain;

/// <summary>
/// Common dimensional envelope shared by every ornament. Independently validated so a generator can never be handed
/// a negative wall or a zero-height body.
/// </summary>
public sealed record OrnamentDimensions
{
    public const double MaximumMillimeters = 300d;
    public const double MinimumWallMillimeters = 0.15d;
    public const double MinimumThicknessMillimeters = 0.2d;

    public OrnamentDimensions(
        double widthMillimeters,
        double heightMillimeters,
        double thicknessMillimeters,
        double wallThicknessMillimeters,
        double profileRadiusMillimeters)
    {
        WidthMillimeters = GuardDimension(widthMillimeters, nameof(widthMillimeters), 0.5d);
        HeightMillimeters = GuardDimension(heightMillimeters, nameof(heightMillimeters), 0.5d);
        ThicknessMillimeters = GuardDimension(thicknessMillimeters, nameof(thicknessMillimeters), MinimumThicknessMillimeters);
        WallThicknessMillimeters = GuardDimension(wallThicknessMillimeters, nameof(wallThicknessMillimeters), MinimumWallMillimeters);
        if (!Guard.IsFiniteValue(profileRadiusMillimeters) || profileRadiusMillimeters < 0d || profileRadiusMillimeters > MaximumMillimeters)
            throw new DomainValidationException("A profile radius must be finite and within [0, 300] mm.", nameof(profileRadiusMillimeters));
        ProfileRadiusMillimeters = profileRadiusMillimeters;
    }

    public double WidthMillimeters { get; }
    public double HeightMillimeters { get; }
    public double ThicknessMillimeters { get; }
    public double WallThicknessMillimeters { get; }

    /// <summary>Edge round-over applied to plates and bodies. Zero means a hard edge.</summary>
    public double ProfileRadiusMillimeters { get; }

    /// <summary>Default envelope used by the templates and the WPF defaults.</summary>
    public static OrnamentDimensions Default(OrnamentCategory category) => category switch
    {
        OrnamentCategory.Earring => new OrnamentDimensions(12d, 18d, 1.2d, 0.8d, 0.4d),
        OrnamentCategory.Pendant => new OrnamentDimensions(16d, 22d, 1.4d, 0.9d, 0.5d),
        _ => new OrnamentDimensions(18d, 20d, 1.2d, 0.8d, 0.4d)
    };

    private static double GuardDimension(double value, string parameterName, double minimum)
    {
        if (!Guard.IsFiniteValue(value) || value < minimum || value > MaximumMillimeters)
            throw new DomainValidationException(
                $"The value must be finite and within [{minimum}, {MaximumMillimeters}] mm.", parameterName);
        return value;
    }
}

/// <summary>Base contract for every ornament configuration so the engine can validate uniformly.</summary>
public interface IOrnamentConfiguration
{
    public OrnamentCategory Category { get; }
    public OrnamentDimensions Dimensions { get; }
    public IReadOnlyList<GeometryValidationIssue> Validate();
}

/// <summary>Earring configuration. A pair is one configuration rendered twice with a side flag.</summary>
public sealed record EarringConfiguration(
    EarringStyle Style,
    OrnamentDimensions Dimensions,
    EarringBackStyle BackStyle,
    OrnamentSide Side,
    int StoneCount,
    double StoneDiameterMillimeters,
    bool AddDropConnector,
    bool AddDecorativeFrame,
    double PostLengthMillimeters,
    double HoopDiameterMillimeters,
    StoneSeatShape StoneSeat = StoneSeatShape.Round) : IOrnamentConfiguration
{
    public OrnamentCategory Category => OrnamentCategory.Earring;

    /// <summary>The face-on shape of every stone seat. Round is the circular seat the generator has always built.</summary>
    public double StoneAspectRatio => StoneSeat is StoneSeatShape.Round or StoneSeatShape.Cushion
        ? 1d
        : StoneSeat is StoneSeatShape.Oval ? 0.66d : 0.5d;

    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        if (!Enum.IsDefined(typeof(EarringStyle), Style))
            issues.Add(Error("ornament.earring.style", "The earring style is unsupported."));
        if (!Enum.IsDefined(typeof(EarringBackStyle), BackStyle))
            issues.Add(Error("ornament.earring.back", "The earring back style is unsupported."));
        if (!Enum.IsDefined(typeof(StoneSeatShape), StoneSeat))
            issues.Add(Error("ornament.earring.stone_outline", "The stone outline is unsupported."));
        if (!Enum.IsDefined(typeof(OrnamentSide), Side))
            issues.Add(Error("ornament.earring.side", "The earring side is unsupported."));
        if (StoneCount < 0 || StoneCount > 64)
            issues.Add(Error("ornament.earring.stones", "An earring supports 0 to 64 stones."));
        if (StoneCount > 0 && (StoneDiameterMillimeters <= 0d || StoneDiameterMillimeters > 40d))
            issues.Add(Error("ornament.earring.stone_size", "The stone diameter must be within (0, 40] mm."));
        if (PostLengthMillimeters <= 0d || PostLengthMillimeters > 30d)
            issues.Add(Error("ornament.earring.post", "The post length must be within (0, 30] mm."));
        if (HoopDiameterMillimeters <= 0d || HoopDiameterMillimeters > 120d)
            issues.Add(Error("ornament.earring.hoop", "The hoop diameter must be within (0, 120] mm."));
        if (Style is EarringStyle.Hoop or EarringStyle.Huggie &&
            HoopDiameterMillimeters < Dimensions.WidthMillimeters * 0.5d)
            issues.Add(Error("ornament.earring.hoop_small", "A hoop diameter cannot be less than half the earring width."));
        if (Style == EarringStyle.EarCuff && BackStyle != EarringBackStyle.None)
            issues.Add(Warning("ornament.earring.cuff_back", "An ear cuff has no back fitting; the back style is ignored."));
        if (Dim(Dimensions.WidthMillimeters, Dimensions.HeightMillimeters) is { } ratioError)
            issues.Add(ratioError);
        return issues.AsReadOnly();
    }

    public static EarringConfiguration Default(EarringStyle style = EarringStyle.Stud) => new(
        style, OrnamentDimensions.Default(OrnamentCategory.Earring),
        style == EarringStyle.EarCuff ? EarringBackStyle.None : EarringBackStyle.PushBack,
        OrnamentSide.Left, 1, 4.5d, style is EarringStyle.Drop or EarringStyle.Dangle or EarringStyle.Chandelier,
        style is EarringStyle.Dangle or EarringStyle.Jhumka or EarringStyle.Chandelier, 10.5d, 22d);

    private static GeometryValidationIssue? Dim(double width, double height) =>
        width > height * 6d || height > width * 6d
            ? new GeometryValidationIssue("ornament.earring.aspect", "The earring aspect ratio exceeds 6:1.", GeometryValidationSeverity.Warning)
            : null;
}

/// <summary>Pendant and locket configuration, including the locket cavity when the style is hollow.</summary>
public sealed record PendantConfiguration(
    PendantStyle Style,
    OrnamentDimensions Dimensions,
    int StoneCount,
    double StoneDiameterMillimeters,
    bool HollowConstruction,
    double CavityDepthMillimeters,
    double BailInnerDiameterMillimeters,
    double BailWireMillimeters,
    bool RaisedBezel,
    bool RecessedCentre,
    string? InitialText,
    StoneSeatShape StoneSeat = StoneSeatShape.Round) : IOrnamentConfiguration
{
    /// <summary>Feature-name limits keep the initial/name pendants inside the engraved-plate budget.</summary>
    public const int MaximumFeatureCharacters = 4;

    public OrnamentCategory Category => OrnamentCategory.Pendant;

    public bool IsLocket => Style is PendantStyle.PhotoLocket or PendantStyle.HeartLocket;

    /// <summary>The face-on shape of the centre stone seat. Round and cushion are built as circles.</summary>
    public double StoneAspectRatio => StoneSeat is StoneSeatShape.Round or StoneSeatShape.Cushion
        ? 1d
        : StoneSeat is StoneSeatShape.Oval ? 0.66d : 0.5d;

    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        if (!Enum.IsDefined(typeof(PendantStyle), Style))
            issues.Add(Error("ornament.pendant.style", "The pendant style is unsupported."));
        if (StoneCount < 0 || StoneCount > 64)
            issues.Add(Error("ornament.pendant.stones", "A pendant supports 0 to 64 stones."));
        if (StoneCount > 0 && (StoneDiameterMillimeters <= 0d || StoneDiameterMillimeters > 40d))
            issues.Add(Error("ornament.pendant.stone_size", "The stone diameter must be within (0, 40] mm."));
        if (HollowConstruction)
        {
            if (CavityDepthMillimeters <= 0d || CavityDepthMillimeters > 20d)
                issues.Add(Error("ornament.pendant.cavity", "A hollow pendant requires a cavity depth within (0, 20] mm."));
            if (CavityDepthMillimeters >= Dimensions.ThicknessMillimeters)
                issues.Add(Error("ornament.pendant.cavity_through",
                    "The locket cavity is deeper than the pendant is thick; the plate would be cut through."));
        }
        else if (CavityDepthMillimeters > 0d)
        {
            issues.Add(Warning("ornament.pendant.cavity_ignored", "A solid pendant ignores the cavity depth."));
        }
        if (BailWireMillimeters < 0.2d || BailWireMillimeters > 6d)
            issues.Add(Error("ornament.pendant.bail_wire", "The bail wire must be within [0.2, 6] mm."));
        if (BailInnerDiameterMillimeters < BailWireMillimeters * 2d || BailInnerDiameterMillimeters > 20d)
            issues.Add(Error("ornament.pendant.bail_size",
                "The bail inner diameter must be at least twice the wire diameter and at most 20 mm."));
        if (Style is PendantStyle.Initial or PendantStyle.Name)
        {
            if ((InitialText is null || string.IsNullOrWhiteSpace(InitialText)))
                issues.Add(Error("ornament.pendant.text_missing", "An initial or name pendant requires text."));
            else if (InitialText.Trim().Length > MaximumFeatureCharacters)
                issues.Add(Error("ornament.pendant.text_long",
                    $"An engraved pendant supports at most {MaximumFeatureCharacters} characters."));
        }
        if (IsLocket)
        {
            if (!HollowConstruction)
                issues.Add(Error("ornament.pendant.locket_solid", "A locket must use hollow construction."));
            if (CavityDepthMillimeters <= Dimensions.WallThicknessMillimeters * 1.5d)
                issues.Add(Warning("ornament.pendant.locket_thin",
                    "The locket cavity leaves less than 1.5x the wall thickness for the front plate."));
        }
        return issues.AsReadOnly();
    }

    public static PendantConfiguration Default(PendantStyle style = PendantStyle.Solitaire) => new(
        style, OrnamentDimensions.Default(OrnamentCategory.Pendant), 1, 5d,
        style is PendantStyle.PhotoLocket or PendantStyle.HeartLocket, 1.2d, 4d, 0.9d,
        style is PendantStyle.Solitaire or PendantStyle.Halo, style == PendantStyle.PhotoLocket,
        style is PendantStyle.Initial or PendantStyle.Name ? "A" : null);
}

/// <summary>
/// Necklace and chain configuration. The chain is built from a repeated link along a path; <see cref="LinkCount"/>
/// is derived from the length and the pitch when zero.
/// </summary>
public sealed record NecklaceConfiguration(
    NecklaceStyle Style,
    double LengthMillimeters,
    double LinkLengthMillimeters,
    double LinkWidthMillimeters,
    double LinkThicknessMillimeters,
    double LinkPitchMillimeters,
    int FigureEightRepeat,
    bool AddClasp,
    ClaspStyle Clasp,
    bool HollowLinks,
    int BeadCount,
    double BeadDiameterMillimeters) : IOrnamentConfiguration
{
    /// <summary>Hard cap so a long chain cannot be asked to build an unbounded number of solids.</summary>
    public const int MaximumLinks = 600;

    public OrnamentCategory Category => OrnamentCategory.Necklace;

    /// <summary>Envelope for the necklace body; the length is the dominant dimension.</summary>
    public OrnamentDimensions Dimensions => new(
        Math.Min(OrnamentDimensions.MaximumMillimeters, Math.Max(0.5d, LengthMillimeters)),
        Math.Max(0.5d, LinkWidthMillimeters),
        Math.Max(OrnamentDimensions.MinimumThicknessMillimeters, LinkThicknessMillimeters),
        Math.Max(OrnamentDimensions.MinimumWallMillimeters, LinkThicknessMillimeters * 0.5d),
        0d);

    /// <summary>How many links the run needs, or -1 when the requested length cannot hold even one.</summary>
    public int ResolvedLinkCount()
    {
        if (Style == NecklaceStyle.BeadNecklace) return BeadCount;
        var pitch = Math.Max(LinkPitchMillimeters, 0.5d);
        var count = (int)Math.Floor(LengthMillimeters / pitch);
        return count <= 0 ? -1 : Math.Min(count, MaximumLinks);
    }

    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        var numeric = new[] { LengthMillimeters, LinkLengthMillimeters, LinkWidthMillimeters,
            LinkThicknessMillimeters, LinkPitchMillimeters, BeadDiameterMillimeters };
        if (numeric.Any(v => !Guard.IsFiniteValue(v)))
        {
            issues.Add(Error("ornament.necklace.nonfinite", "All chain dimensions and spacing must be finite millimetres."));
            return issues.AsReadOnly();
        }
        if (Style != NecklaceStyle.BeadNecklace && LinkPitchMillimeters > 0d &&
            Math.Floor(LengthMillimeters / Math.Max(LinkPitchMillimeters, 0.5d)) > MaximumLinks)
            issues.Add(Error("ornament.necklace.count_limit", "Requested length/pitch exceeds 600 links. Increase pitch or split the design explicitly; no silent chain truncation."));

        if (!Enum.IsDefined(typeof(NecklaceStyle), Style))
            issues.Add(Error("ornament.necklace.style", "The necklace style is unsupported."));
        if (LengthMillimeters < 30d || LengthMillimeters > 2000d)
            issues.Add(Error("ornament.necklace.length", "A necklace length must be within [30, 2000] mm."));
        if (LinkLengthMillimeters < 0.5d || LinkLengthMillimeters > 40d)
            issues.Add(Error("ornament.necklace.link_length", "The link length must be within [0.5, 40] mm."));
        if (LinkWidthMillimeters < 0.3d || LinkWidthMillimeters > 30d)
            issues.Add(Error("ornament.necklace.link_width", "The link width must be within [0.3, 30] mm."));
        if (LinkThicknessMillimeters < 0.2d || LinkThicknessMillimeters > 15d)
            issues.Add(Error("ornament.necklace.link_thickness", "The link thickness must be within [0.2, 15] mm."));
        if (LinkThicknessMillimeters >= LinkLengthMillimeters * 0.5d)
            issues.Add(Warning("ornament.necklace.link_stubby",
                "The link is thicker than half its length; the chain will look like a solid tube."));
        if (LinkPitchMillimeters < LinkLengthMillimeters * 0.4d)
            issues.Add(Error("ornament.necklace.pitch",
                "The link pitch is too small: consecutive links would occupy the same space."));
        if (FigureEightRepeat < 1 || FigureEightRepeat > 8)
            issues.Add(Error("ornament.necklace.figaro", "A Figaro repeat must be within 1-8."));
        if (Style != NecklaceStyle.BeadNecklace && ResolvedLinkCount() < 0)
            issues.Add(Error("ornament.necklace.too_short", "The requested length is shorter than one link pitch."));
        if (Style == NecklaceStyle.BeadNecklace)
        {
            if (BeadCount < 3 || BeadCount > MaximumLinks)
                issues.Add(Error("ornament.necklace.bead_count", $"A bead necklace supports 3 to {MaximumLinks} beads."));
            if (BeadDiameterMillimeters < 1d || BeadDiameterMillimeters > 30d)
                issues.Add(Error("ornament.necklace.bead_size", "The bead diameter must be within [1, 30] mm."));
            if (BeadCount > 1 && BeadCount * BeadDiameterMillimeters > LengthMillimeters * 1.05d)
                issues.Add(Warning("ornament.necklace.bead_crowded",
                    "The requested beads do not fit the arc length; spacing will be compressed."));
        }
        if (AddClasp && !Enum.IsDefined(typeof(ClaspStyle), Clasp))
            issues.Add(Error("ornament.necklace.clasp", "The clasp style is unsupported."));
        return issues.AsReadOnly();
    }

    public static NecklaceConfiguration Default(NecklaceStyle style = NecklaceStyle.Cable) => style switch
    {
        NecklaceStyle.Box => new NecklaceConfiguration(style, 450d, 3.2d, 3.2d, 0.9d, 3.0d, 4, true, ClaspStyle.Box, true, 0, 6d),
        NecklaceStyle.Rope => new NecklaceConfiguration(style, 450d, 4d, 2d, 0.8d, 3.2d, 4, true, ClaspStyle.Lobster, false, 0, 6d),
        NecklaceStyle.Snake => new NecklaceConfiguration(style, 450d, 2.4d, 2.4d, 1.0d, 2.0d, 4, true, ClaspStyle.Lobster, false, 0, 6d),
        NecklaceStyle.Curb => new NecklaceConfiguration(style, 450d, 5d, 3.5d, 1.1d, 3.6d, 4, true, ClaspStyle.Lobster, false, 0, 6d),
        NecklaceStyle.Figaro => new NecklaceConfiguration(style, 450d, 5d, 3d, 1.0d, 3.4d, 4, true, ClaspStyle.Lobster, false, 0, 6d),
        NecklaceStyle.Ball => new NecklaceConfiguration(style, 450d, 2d, 2d, 2.0d, 1.8d, 4, true, ClaspStyle.SpringRing, false, 0, 6d),
        NecklaceStyle.LinkChain => new NecklaceConfiguration(style, 450d, 6d, 4d, 1.2d, 4.2d, 4, true, ClaspStyle.Lobster, false, 0, 6d),
        NecklaceStyle.BeadNecklace => new NecklaceConfiguration(style, 450d, 6d, 6d, 6d, 6.2d, 4, true, ClaspStyle.SpringRing, false, 72, 6d),
        _ => new NecklaceConfiguration(style, 450d, 4d, 2.6d, 0.8d, 3.0d, 4, true, ClaspStyle.SpringRing, false, 0, 6d)
    };
}

/// <summary>Connector/clasp configuration used standalone (a finding added to an existing design).</summary>
public sealed record ConnectorConfiguration(
    ClaspStyle Style,
    double WireDiameterMillimeters,
    double OuterDiameterMillimeters,
    double GapMillimeters,
    bool SpringLoaded,
    string? EngravingText) : IOrnamentConfiguration
{
    public OrnamentCategory Category => OrnamentCategory.Necklace;

    public OrnamentDimensions Dimensions => new(
        Math.Min(OrnamentDimensions.MaximumMillimeters, Math.Max(0.5d, OuterDiameterMillimeters)),
        Math.Min(OrnamentDimensions.MaximumMillimeters, Math.Max(0.5d, OuterDiameterMillimeters)),
        Math.Max(OrnamentDimensions.MinimumThicknessMillimeters, WireDiameterMillimeters),
        Math.Max(OrnamentDimensions.MinimumWallMillimeters, WireDiameterMillimeters * 0.5d),
        WireDiameterMillimeters * 0.5d);

    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        if (!Enum.IsDefined(typeof(ClaspStyle), Style))
            issues.Add(new GeometryValidationIssue("ornament.connector.style", "The clasp style is unsupported.", GeometryValidationSeverity.Error));
        if (WireDiameterMillimeters < 0.2d || WireDiameterMillimeters > 6d)
            issues.Add(new GeometryValidationIssue("ornament.connector.wire", "The connector wire must be within [0.2, 6] mm.", GeometryValidationSeverity.Error));
        if (OuterDiameterMillimeters < WireDiameterMillimeters * 2d || OuterDiameterMillimeters > 40d)
            issues.Add(new GeometryValidationIssue("ornament.connector.diameter",
                "The connector outer diameter must be at least twice the wire and at most 40 mm.", GeometryValidationSeverity.Error));
        if (GapMillimeters < 0d || GapMillimeters >= OuterDiameterMillimeters * 0.5d)
            issues.Add(new GeometryValidationIssue("ornament.connector.gap",
                "The connector opening must be within [0, half the outer diameter).", GeometryValidationSeverity.Error));
        return issues.AsReadOnly();
    }

    public static ConnectorConfiguration Default(ClaspStyle style = ClaspStyle.SpringRing) => new(
        style, 0.9d, 6d, 1.2d, style is ClaspStyle.SpringRing or ClaspStyle.Box, null);
}

internal static class OrnamentIssues
{
    public static GeometryValidationIssue Error(string code, string message) =>
        new(code, message, GeometryValidationSeverity.Error);

    public static GeometryValidationIssue Warning(string code, string message) =>
        new(code, message, GeometryValidationSeverity.Warning);
}
