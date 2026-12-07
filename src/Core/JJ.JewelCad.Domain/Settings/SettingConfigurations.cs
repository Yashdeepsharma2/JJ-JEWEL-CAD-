namespace JJ.JewelCad.Domain;

/// <summary>Base contract every setting configuration satisfies, so the engine can stay polymorphic.</summary>
public interface ISettingConfiguration
{
    public SettingCategory Category { get; }

    /// <summary>Validates everything known before geometry is generated. Returns an empty list when sound.</summary>
    public IReadOnlyList<GeometryValidationIssue> Validate();
}

/// <summary>
/// Prong setting configuration: prong count/family, per-prong dimensions, tip shape and base shape.
/// Counts are bounded per family (three-prong to eight-prong, double, shared, V) so a hostile value cannot
/// request a million prongs.
/// </summary>
public sealed record ProngSettingConfiguration(
    ProngStyle Style,
    int ProngCount,
    ProngDimensions Prong,
    ProngTipShape TipShape,
    ProngBaseShape BaseShape,
    double GirdleGripMillimeters,
    bool AddGalleryRail,
    bool AddBasket,
    ProngLayout Layout = ProngLayout.Uniform)
    : ISettingConfiguration
{
    public SettingCategory Category => SettingCategory.Prong;

    public static ProngSettingConfiguration Default => new(
        ProngStyle.Round, 4, ProngDimensions.Default, ProngTipShape.Rounded, ProngBaseShape.Straight,
        GirdleGripMillimeters: 0.25d, AddGalleryRail: true, AddBasket: false);

    /// <summary>Allowed prong counts for the family. V-prongs are typically 2–4; shared prongs pair across stones.</summary>
    public IReadOnlyList<int> AllowedCounts => Style switch
    {
        ProngStyle.V => new[] { 2, 3, 4 },
        ProngStyle.Shared => new[] { 2, 4, 6, 8 },
        ProngStyle.Double => new[] { 4, 6, 8 },
        ProngStyle.Claw => new[] { 3, 4, 6, 8 },
        _ => new[] { 3, 4, 6, 8 }
    };

    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        if (!Enum.IsDefined(typeof(ProngStyle), Style))
            issues.Add(Error("setting.prong.style", "The prong style is unsupported."));
        if (!Enum.IsDefined(typeof(ProngTipShape), TipShape))
            issues.Add(Error("setting.prong.tip", "The prong tip shape is unsupported."));
        if (!Enum.IsDefined(typeof(ProngBaseShape), BaseShape))
            issues.Add(Error("setting.prong.base", "The prong base shape is unsupported."));

        if (!Enum.IsDefined(typeof(ProngLayout), Layout))
            issues.Add(Error("setting.prong.layout", "Unsupported prong layout."));
        if (Layout == ProngLayout.SixSidePairs && (ProngCount != 6 || Style != ProngStyle.Round))
            issues.Add(Error("setting.prong.layout", "Six side-pairs requires exactly six round prongs."));

        var allowed = AllowedCounts;
        var found = false;
        foreach (var count in allowed) if (count == ProngCount) found = true;
        if (!found)
            issues.Add(Error("setting.prong.count", $"A {Style} prong setting supports {string.Join(", ", allowed)} prongs; {ProngCount} was requested."));

        try { Prong.Validated(); }
        catch (DomainValidationException exception) { issues.Add(Error("setting.prong.dimensions", exception.Message)); }

        if (!Guard.IsFiniteValue(GirdleGripMillimeters) || GirdleGripMillimeters < 0d || GirdleGripMillimeters > 2d)
            issues.Add(Error("setting.prong.grip", "The girdle grip must be between 0 and 2 mm."));

        if (BaseShape == ProngBaseShape.Balled && AddGalleryRail)
            issues.Add(Error("setting.prong.conflict", "A balled prong base cannot be combined with a gallery rail; the rail needs a straight seat."));

        return issues.AsReadOnly();
    }

    internal static GeometryValidationIssue Error(string code, string message) =>
        new(code, message, GeometryValidationSeverity.Error);
}

/// <summary>Bezel configuration: style, wall/rim dimensions, seat depth and whether the rim rolls inward.</summary>
public sealed record BezelSettingConfiguration(
    BezelStyle Style,
    double WallThicknessMillimeters,
    double HeightMillimeters,
    double RimThicknessMillimeters,
    double SeatDepthMillimeters,
    double ClearanceMillimeters,
    double ArcDegrees,
    bool RolledRim,
    bool DecorativeMilgrain)
    : ISettingConfiguration
{
    public SettingCategory Category => SettingCategory.Bezel;

    public static BezelSettingConfiguration Default => new(
        BezelStyle.Full, 0.85d, 2.4d, 0.4d, 0.7d, 0.05d, 360d, RolledRim: false, DecorativeMilgrain: false);

    /// <summary>Half and partial bezels wrap only part of the girdle; the rest must be open for the stone to seat.</summary>
    public bool IsPartial => Style == BezelStyle.Half || Style == BezelStyle.Partial;

    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        if (!Enum.IsDefined(typeof(BezelStyle), Style))
            issues.Add(ProngSettingConfiguration.Error("setting.bezel.style", "The bezel style is unsupported."));

        issues.AddRange(SettingFamilyValidation.Dimension(nameof(WallThicknessMillimeters), "bezel wall thickness", WallThicknessMillimeters, 0.25d, 3d));
        issues.AddRange(SettingFamilyValidation.Dimension(nameof(HeightMillimeters), "bezel height", HeightMillimeters, 0.4d, 8d));
        issues.AddRange(SettingFamilyValidation.Dimension(nameof(RimThicknessMillimeters), "bezel rim thickness", RimThicknessMillimeters, 0.1d, 1.5d));
        issues.AddRange(SettingFamilyValidation.Dimension(nameof(SeatDepthMillimeters), "bezel seat depth", SeatDepthMillimeters, 0.1d, 5d));
        issues.AddRange(SettingFamilyValidation.Dimension(nameof(ClearanceMillimeters), "bezel clearance", ClearanceMillimeters, 0d, 0.5d, allowZero: true));

        if (!Guard.IsFiniteValue(ArcDegrees) || ArcDegrees <= 0d || ArcDegrees > 360d)
            issues.Add(ProngSettingConfiguration.Error("setting.bezel.arc", "The bezel arc must be within (0, 360] degrees."));
        if (IsPartial && ArcDegrees >= 359.9d)
            issues.Add(ProngSettingConfiguration.Error("setting.bezel.arc", "A half or partial bezel must span less than 360 degrees."));
        if (!IsPartial && ArcDegrees < 359.9d)
            issues.Add(ProngSettingConfiguration.Error("setting.bezel.arc", "A full bezel must span a complete 360 degrees."));
        if (RimThicknessMillimeters >= HeightMillimeters)
            issues.Add(ProngSettingConfiguration.Error("setting.bezel.rim", "The rim thickness must be smaller than the bezel height."));
        if (RolledRim && HeightMillimeters < WallThicknessMillimeters * 1.5d)
            issues.Add(ProngSettingConfiguration.Error("setting.bezel.rim", "A rolled rim needs a bezel at least 1.5× the wall thickness tall."));
        if (Style == BezelStyle.Open && RolledRim)
            issues.Add(ProngSettingConfiguration.Error("setting.bezel.conflict", "An open bezel cannot also have a rolled rim."));

        return issues.AsReadOnly();
    }
}

/// <summary>Channel configuration: wall geometry, floor, stone spacing and end treatment.</summary>
public sealed record ChannelSettingConfiguration(
    ChannelStyle Style,
    double WallThicknessMillimeters,
    double WallHeightMillimeters,
    double FloorThicknessMillimeters,
    double GrooveDepthMillimeters,
    double StoneSpacingMillimeters,
    double CurvatureDegrees,
    bool ClosedEnds,
    bool DecorativeRim,
    int StoneCount = 0)
    : ISettingConfiguration
{
    public SettingCategory Category => SettingCategory.Channel;

    public static ChannelSettingConfiguration Default => new(
        ChannelStyle.Straight, 0.9d, 2.2d, 1.0d, 0.45d, 0.3d, 0d, ClosedEnds: true, DecorativeRim: false, StoneCount: 3);

    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        if (StoneCount < 1 || StoneCount > ChannelStoneRun.MaximumStones)
            issues.Add(ProngSettingConfiguration.Error("setting.channel.count", "Explicit channel stone count 1–24 required; legacy inferred counts require reviewed migration."));
        if (!Enum.IsDefined(typeof(ChannelStyle), Style))
            issues.Add(ProngSettingConfiguration.Error("setting.channel.style", "The channel style is unsupported."));

        issues.AddRange(SettingFamilyValidation.Dimension(nameof(WallThicknessMillimeters), "channel wall thickness", WallThicknessMillimeters, 0.4d, 3d));
        issues.AddRange(SettingFamilyValidation.Dimension(nameof(WallHeightMillimeters), "channel wall height", WallHeightMillimeters, 0.6d, 8d));
        issues.AddRange(SettingFamilyValidation.Dimension(nameof(FloorThicknessMillimeters), "channel floor thickness", FloorThicknessMillimeters, 0.3d, 4d));
        issues.AddRange(SettingFamilyValidation.Dimension(nameof(GrooveDepthMillimeters), "channel groove depth", GrooveDepthMillimeters, 0.1d, 2d));
        issues.AddRange(SettingFamilyValidation.Dimension(nameof(StoneSpacingMillimeters), "channel stone spacing", StoneSpacingMillimeters, 0d, 3d, allowZero: true));

        if (GrooveDepthMillimeters >= WallHeightMillimeters * 0.75d)
            issues.Add(ProngSettingConfiguration.Error("setting.channel.groove",
                "The groove cannot consume more than 75% of the wall height; the remaining metal must retain the stone."));
        if (Style == ChannelStyle.Curved && CurvatureDegrees <= 0d)
            issues.Add(ProngSettingConfiguration.Error("setting.channel.curvature", "A curved channel requires a positive curvature angle."));
        if (Style != ChannelStyle.Curved && CurvatureDegrees > 0.01d)
            issues.Add(ProngSettingConfiguration.Error("setting.channel.curvature", "Only a curved channel may declare a curvature angle."));
        if (Style == ChannelStyle.SharedWall && WallThicknessMillimeters < 0.6d)
            issues.Add(ProngSettingConfiguration.Error("setting.channel.wall", "A shared-wall channel requires walls of at least 0.6 mm."));

        return issues.AsReadOnly();
    }
}

/// <summary>Pavé configuration: pattern, rows, spacing and the bead/prong treatment between stones.</summary>
public sealed record PaveSettingConfiguration(
    PaveStyle Style,
    int Rows,
    int StonesPerRow,
    double StoneSpacingMillimeters,
    double RowSpacingMillimeters,
    double BeadDiameterMillimeters,
    double PatternRotationDegrees,
    double SurfaceCurvatureRadiusMillimeters,
    bool UseBeads,
    double DrillDepthMillimeters)
    : ISettingConfiguration
{
    public SettingCategory Category => SettingCategory.Pave;

    public static PaveSettingConfiguration Default => new(
        PaveStyle.Standard, 1, 5, 0.15d, 1.2d, 0.35d, 0d, 0d, UseBeads: true, DrillDepthMillimeters: 0.3d);

    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        if (!Enum.IsDefined(typeof(PaveStyle), Style))
            issues.Add(ProngSettingConfiguration.Error("setting.pave.style", "The pavé style is unsupported."));

        if (Rows < 1 || Rows > 8)
            issues.Add(ProngSettingConfiguration.Error("setting.pave.rows", "A pavé field supports 1 to 8 rows."));
        if (StonesPerRow < 1 || StonesPerRow > 60)
            issues.Add(ProngSettingConfiguration.Error("setting.pave.stones", "A pavé row supports 1 to 60 stones."));

        issues.AddRange(SettingFamilyValidation.Dimension(nameof(StoneSpacingMillimeters), "pavé stone spacing", StoneSpacingMillimeters, 0d, 2d, allowZero: true));
        issues.AddRange(SettingFamilyValidation.Dimension(nameof(RowSpacingMillimeters), "pavé row spacing", RowSpacingMillimeters, 0.1d, 10d));
        issues.AddRange(SettingFamilyValidation.Dimension(nameof(BeadDiameterMillimeters), "pavé bead diameter", BeadDiameterMillimeters, 0.1d, 1.5d));
        issues.AddRange(SettingFamilyValidation.Dimension(nameof(DrillDepthMillimeters), "pavé drill depth", DrillDepthMillimeters, 0.05d, 2d));

        if (!Guard.IsFiniteValue(PatternRotationDegrees) || PatternRotationDegrees < -180d || PatternRotationDegrees > 180d)
            issues.Add(ProngSettingConfiguration.Error("setting.pave.rotation", "The pattern rotation must be within ±180 degrees."));
        if (!Guard.IsFiniteValue(SurfaceCurvatureRadiusMillimeters) || SurfaceCurvatureRadiusMillimeters < 0d || SurfaceCurvatureRadiusMillimeters > 200d)
            issues.Add(ProngSettingConfiguration.Error("setting.pave.curvature", "The surface curvature radius must be within [0, 200] mm (0 = flat)."));

        var expectedRows = Style switch
        {
            PaveStyle.SingleRow => 1,
            PaveStyle.DoubleRow => 2,
            PaveStyle.MultiRow => Math.Max(3, Rows),
            _ => Rows
        };
        if (Style == PaveStyle.SingleRow && Rows != 1)
            issues.Add(ProngSettingConfiguration.Error("setting.pave.rows", "A single-row pavé must declare exactly one row."));
        if (Style == PaveStyle.DoubleRow && Rows != 2)
            issues.Add(ProngSettingConfiguration.Error("setting.pave.rows", "A double-row pavé must declare exactly two rows."));
        if (Style == PaveStyle.MultiRow && Rows < 3)
            issues.Add(ProngSettingConfiguration.Error("setting.pave.rows", "A multi-row pavé requires at least three rows."));
        if (Style == PaveStyle.Micro && BeadDiameterMillimeters > 0.4d)
            issues.Add(ProngSettingConfiguration.Error("setting.pave.bead", "Micro-pavé beads must not exceed 0.4 mm."));
        if (Style == PaveStyle.Scattered && UseBeads)
            issues.Add(ProngSettingConfiguration.Error("setting.pave.conflict", "Scattered pavé places stones without shared beads; disable beads or use a shared-prong style."));
        if (!UseBeads && Style is PaveStyle.Bead or PaveStyle.BrightCut)
            issues.Add(ProngSettingConfiguration.Error("setting.pave.conflict", "Bead and bright-cut pavé require bead geometry."));
        if (RowSpacingMillimeters < BeadDiameterMillimeters * 1.2d && Rows > 1)
            issues.Add(ProngSettingConfiguration.Error("setting.pave.spacing",
                "Rows must be spaced at least 1.2× the bead diameter apart so the beads do not merge."));

        _ = expectedRows;
        return issues.AsReadOnly();
    }
}

/// <summary>Flush, gypsy, tension, bar, cluster, basket, gallery and peg-head families.</summary>
public sealed record AdvancedSettingConfiguration(
    AdvancedSettingStyle Style,
    double WallThicknessMillimeters,
    double HeightMillimeters,
    double SettingDepthMillimeters,
    double ClearanceMillimeters,
    double BandWidthMillimeters,
    double BandThicknessMillimeters,
    double BarAngleDegrees,
    int ClusterStoneCount,
    bool OpenGallery,
    bool ReportStructuralLimits)
    : ISettingConfiguration
{
    public SettingCategory Category => SettingCategory.Advanced;

    public static AdvancedSettingConfiguration DefaultFor(AdvancedSettingStyle style) => new(
        style,
        WallThicknessMillimeters: style == AdvancedSettingStyle.Tension ? 2.0d : 0.9d,
        HeightMillimeters: 2.6d,
        SettingDepthMillimeters: 0.9d,
        ClearanceMillimeters: 0.05d,
        BandWidthMillimeters: style == AdvancedSettingStyle.Tension ? 4.2d : 2.5d,
        BandThicknessMillimeters: style == AdvancedSettingStyle.Tension ? 2.4d : 1.6d,
        BarAngleDegrees: 0d,
        ClusterStoneCount: style == AdvancedSettingStyle.Cluster ? 6 : 0,
        OpenGallery: style == AdvancedSettingStyle.Gallery,
        ReportStructuralLimits: style == AdvancedSettingStyle.Tension);

    /// <summary>Tension settings are a modelling exercise: real force, alloy fatigue and stone fracture are out of scope.</summary>
    public bool IsTension => Style == AdvancedSettingStyle.Tension;

    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        if (!Enum.IsDefined(typeof(AdvancedSettingStyle), Style))
            issues.Add(ProngSettingConfiguration.Error("setting.advanced.style", "The advanced setting style is unsupported."));

        issues.AddRange(SettingFamilyValidation.Dimension(nameof(WallThicknessMillimeters), "setting wall thickness", WallThicknessMillimeters, 0.25d, 8d));
        issues.AddRange(SettingFamilyValidation.Dimension(nameof(HeightMillimeters), "setting height", HeightMillimeters, 0.5d, 12d));
        issues.AddRange(SettingFamilyValidation.Dimension(nameof(SettingDepthMillimeters), "setting depth", SettingDepthMillimeters, 0.1d, 6d));
        issues.AddRange(SettingFamilyValidation.Dimension(nameof(ClearanceMillimeters), "setting clearance", ClearanceMillimeters, 0d, 0.5d, allowZero: true));

        if (Style == AdvancedSettingStyle.Tension)
        {
            if (BandWidthMillimeters < 3d)
                issues.Add(ProngSettingConfiguration.Error("setting.tension.band", "A tension band must be at least 3 mm wide."));
            if (BandThicknessMillimeters < 2d)
                issues.Add(ProngSettingConfiguration.Error("setting.tension.band", "A tension band must be at least 2 mm thick."));
            if (!ReportStructuralLimits)
                issues.Add(ProngSettingConfiguration.Error("setting.tension.report", "A tension setting must report its structural limits."));
        }
        else
        {
            issues.AddRange(SettingFamilyValidation.Dimension(nameof(BandWidthMillimeters), "band width", BandWidthMillimeters, 0.5d, 8d));
            issues.AddRange(SettingFamilyValidation.Dimension(nameof(BandThicknessMillimeters), "band thickness", BandThicknessMillimeters, 0.4d, 6d));
        }

        if (Style == AdvancedSettingStyle.Bar && (!Guard.IsFiniteValue(BarAngleDegrees) || Math.Abs(BarAngleDegrees) > 45d))
            issues.Add(ProngSettingConfiguration.Error("setting.bar.angle", "A bar setting angle must be within ±45 degrees."));
        if (Style == AdvancedSettingStyle.Cluster && (ClusterStoneCount < 3 || ClusterStoneCount > 12))
            issues.Add(ProngSettingConfiguration.Error("setting.cluster.count", "A cluster setting supports 3 to 12 stones."));
        if (Style == AdvancedSettingStyle.Flush && SettingDepthMillimeters >= HeightMillimeters)
            issues.Add(ProngSettingConfiguration.Error("setting.flush.depth", "A flush setting must sit below the surface: depth must be less than height."));
        if (Style == AdvancedSettingStyle.Gypsy && WallThicknessMillimeters < 0.8d)
            issues.Add(ProngSettingConfiguration.Error("setting.gypsy.wall", "A gypsy setting needs at least 0.8 mm of surrounding metal."));

        return issues.AsReadOnly();
    }
}

/// <summary>Shared bound checks so every family reports the same way.</summary>
internal static class SettingFamilyValidation
{
    public static IReadOnlyList<GeometryValidationIssue> Dimension(
        string parameterName, string label, double value, double minimum, double maximum, bool allowZero = false)
    {
        if (!Guard.IsFiniteValue(value) || value < minimum || value > maximum || (!allowZero && minimum <= 0d && value <= 0d))
        {
            return new[]
            {
                ProngSettingConfiguration.Error("setting.dimension.invalid",
                    $"{label} must be finite and within {(allowZero ? "[" : "(")}{minimum}, {maximum}] mm (parameter {parameterName}).")
            };
        }
        return Array.Empty<GeometryValidationIssue>();
    }
}
