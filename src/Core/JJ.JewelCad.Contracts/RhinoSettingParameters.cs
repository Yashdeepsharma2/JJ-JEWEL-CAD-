namespace JJ.JewelCad.Contracts;

/// <summary>
/// One complete, typed setting payload. Every family shares the common dimensions and carries exactly one family
/// block; the union is validated so a payload can never mix a prong and a bezel configuration.
/// </summary>
public sealed class RhinoSettingParameters
{
    public RhinoSettingParameters(
        RhinoSettingCategory category,
        RhinoSettingStoneSnapshot stone,
        double seatDepthMillimeters,
        double bearingWidthMillimeters,
        double girdleOverlapMillimeters,
        RhinoSettingSeatMode seatMode,
        double wallThicknessMillimeters,
        double heightMillimeters,
        double clearanceMillimeters,
        double toleranceMillimeters,
        double baseThicknessMillimeters,
        RhinoProngSettingParameters? prong = null,
        RhinoBezelSettingParameters? bezel = null,
        RhinoChannelSettingParameters? channel = null,
        RhinoPaveSettingParameters? pave = null,
        RhinoAdvancedSettingParameters? advanced = null,
        int parameterVersion = 1)
    {
        Category = category;
        Stone = stone;
        SeatDepthMillimeters = seatDepthMillimeters;
        BearingWidthMillimeters = bearingWidthMillimeters;
        GirdleOverlapMillimeters = girdleOverlapMillimeters;
        SeatMode = seatMode;
        WallThicknessMillimeters = wallThicknessMillimeters;
        HeightMillimeters = heightMillimeters;
        ClearanceMillimeters = clearanceMillimeters;
        ToleranceMillimeters = toleranceMillimeters;
        BaseThicknessMillimeters = baseThicknessMillimeters;
        Prong = prong;
        Bezel = bezel;
        Channel = channel;
        Pave = pave;
        Advanced = advanced;
        ParameterVersion = parameterVersion;
    }

    public RhinoSettingCategory Category { get; }
    public RhinoSettingStoneSnapshot Stone { get; }
    public double SeatDepthMillimeters { get; }
    public double BearingWidthMillimeters { get; }
    public double GirdleOverlapMillimeters { get; }
    public RhinoSettingSeatMode SeatMode { get; }
    public double WallThicknessMillimeters { get; }
    public double HeightMillimeters { get; }
    public double ClearanceMillimeters { get; }
    public double ToleranceMillimeters { get; }
    public double BaseThicknessMillimeters { get; }
    public RhinoProngSettingParameters? Prong { get; }
    public RhinoBezelSettingParameters? Bezel { get; }
    public RhinoChannelSettingParameters? Channel { get; }
    public RhinoPaveSettingParameters? Pave { get; }
    public RhinoAdvancedSettingParameters? Advanced { get; }
    public int ParameterVersion { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoSettingCategory), Category))
            return "The setting category is unsupported.";
        if (ParameterVersion is < 1 or > 16)
            return "The setting parameter version must be within 1-16.";

        var stoneError = Stone?.Validate();
        if (stoneError is not null) return stoneError;

        if (!Enum.IsDefined(typeof(RhinoSettingSeatMode), SeatMode))
            return "The stone seat mode is unsupported.";
        if (!IsMillimetres(SeatDepthMillimeters, 0.05d, 4d)) return "Seat depth must be finite and within [0.05, 4] mm.";
        if (!IsMillimetres(BearingWidthMillimeters, 0.05d, 3d)) return "Bearing width must be finite and within [0.05, 3] mm.";
        if (!IsMillimetres(GirdleOverlapMillimeters, 0d, 0.5d)) return "Girdle overlap must be finite and within [0, 0.5] mm.";
        if (!IsMillimetres(WallThicknessMillimeters, 0.2d, 8d)) return "Wall thickness must be finite and within [0.2, 8] mm.";
        if (!IsMillimetres(HeightMillimeters, 0.4d, 12d)) return "Setting height must be finite and within [0.4, 12] mm.";
        if (!IsMillimetres(ClearanceMillimeters, 0d, 0.5d)) return "Clearance must be finite and within [0, 0.5] mm.";
        if (!IsMillimetres(ToleranceMillimeters, 0d, 0.3d)) return "Tolerance must be finite and within [0, 0.3] mm.";
        if (!IsMillimetres(BaseThicknessMillimeters, 0.2d, 4d)) return "Base thickness must be finite and within [0.2, 4] mm.";

        var blocks = 0;
        if (Prong is not null) blocks++;
        if (Bezel is not null) blocks++;
        if (Channel is not null) blocks++;
        if (Pave is not null) blocks++;
        if (Advanced is not null) blocks++;
        if (blocks != 1)
            return "A setting payload must carry exactly one family configuration block.";
        if (Category == RhinoSettingCategory.Prong && Prong is null) return "A prong setting requires prong parameters.";
        if (Category == RhinoSettingCategory.Bezel && Bezel is null) return "A bezel setting requires bezel parameters.";
        if (Category == RhinoSettingCategory.Channel && Channel is null) return "A channel setting requires channel parameters.";
        if (Category == RhinoSettingCategory.Pave && Pave is null) return "A pave setting requires pave parameters.";
        if (Category == RhinoSettingCategory.Advanced && Advanced is null) return "An advanced setting requires advanced parameters.";

        if (Prong is not null) return Prong.Validate();
        if (Bezel is not null) return Bezel.Validate();
        if (Channel is not null) return Channel.Validate();
        if (Pave is not null) return Pave.Validate();
        return Advanced?.Validate();
    }

    internal static bool IsMillimetres(double value, double minimum, double maximum) =>
        RhinoSettingStoneSnapshot.IsBounded(value, minimum, maximum);
}

/// <summary>Prong family block: style, count, per-prong dimensions, tip/base shapes.</summary>
public sealed class RhinoProngSettingParameters
{
    public RhinoProngSettingParameters(
        RhinoSettingProngStyle style,
        int prongCount,
        double prongDiameterMillimeters,
        double prongBaseDiameterMillimeters,
        double prongHeightMillimeters,
        double prongAngleDegrees,
        double prongTipLengthMillimeters,
        RhinoSettingProngTip tipShape,
        double girdleGripMillimeters,
        bool addGalleryRail,
        bool addBasket,
        RhinoProngLayout layout = RhinoProngLayout.Uniform)
    {
        Style = style;
        ProngCount = prongCount;
        ProngDiameterMillimeters = prongDiameterMillimeters;
        ProngBaseDiameterMillimeters = prongBaseDiameterMillimeters;
        ProngHeightMillimeters = prongHeightMillimeters;
        ProngAngleDegrees = prongAngleDegrees;
        ProngTipLengthMillimeters = prongTipLengthMillimeters;
        TipShape = tipShape;
        GirdleGripMillimeters = girdleGripMillimeters;
        AddGalleryRail = addGalleryRail;
        AddBasket = addBasket; Layout = layout;
    }

    public RhinoSettingProngStyle Style { get; }
    public int ProngCount { get; }
    public double ProngDiameterMillimeters { get; }
    public double ProngBaseDiameterMillimeters { get; }
    public double ProngHeightMillimeters { get; }
    public double ProngAngleDegrees { get; }
    public double ProngTipLengthMillimeters { get; }
    public RhinoSettingProngTip TipShape { get; }
    public double GirdleGripMillimeters { get; }
    public bool AddGalleryRail { get; }
    public bool AddBasket { get; }
    public RhinoProngLayout Layout { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoSettingProngStyle), Style)) return "The prong style is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoSettingProngTip), TipShape)) return "The prong tip shape is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoProngLayout), Layout)) return "Unsupported prong layout.";
        if (Layout == RhinoProngLayout.SixSidePairs && (ProngCount != 6 || Style != RhinoSettingProngStyle.Round))
            return "Six side-pairs requires six round prongs.";
        if (ProngCount is < 2 or > 8) return "A prong setting supports 2 to 8 prongs.";
        if (!RhinoSettingParameters.IsMillimetres(ProngDiameterMillimeters, 0.15d, 4d)) return "Prong diameter must be within [0.15, 4] mm.";
        if (!RhinoSettingParameters.IsMillimetres(ProngBaseDiameterMillimeters, 0.2d, 6d)) return "Prong base diameter must be within [0.2, 6] mm.";
        if (!RhinoSettingParameters.IsMillimetres(ProngHeightMillimeters, 0.2d, 12d)) return "Prong height must be within [0.2, 12] mm.";
        if (!RhinoSettingParameters.IsMillimetres(ProngAngleDegrees, -45d, 60d)) return "Prong angle must be within +/-60 degrees.";
        if (!RhinoSettingParameters.IsMillimetres(ProngTipLengthMillimeters, 0.05d, 3d)) return "Prong tip length must be within [0.05, 3] mm.";
        if (!RhinoSettingParameters.IsMillimetres(GirdleGripMillimeters, 0d, 2d)) return "Girdle grip must be within [0, 2] mm.";
        if (ProngBaseDiameterMillimeters < ProngDiameterMillimeters * 0.5d) return "A prong base cannot be less than half the prong diameter.";
        return null;
    }
}

public sealed class RhinoBezelSettingParameters
{
    public RhinoBezelSettingParameters(
        RhinoSettingBezelStyle style,
        double wallThicknessMillimeters,
        double heightMillimeters,
        double rimThicknessMillimeters,
        double seatDepthMillimeters,
        double clearanceMillimeters,
        double arcDegrees,
        bool rolledRim,
        bool decorativeMilgrain)
    {
        Style = style;
        WallThicknessMillimeters = wallThicknessMillimeters;
        HeightMillimeters = heightMillimeters;
        RimThicknessMillimeters = rimThicknessMillimeters;
        SeatDepthMillimeters = seatDepthMillimeters;
        ClearanceMillimeters = clearanceMillimeters;
        ArcDegrees = arcDegrees;
        RolledRim = rolledRim;
        DecorativeMilgrain = decorativeMilgrain;
    }

    public RhinoSettingBezelStyle Style { get; }
    public double WallThicknessMillimeters { get; }
    public double HeightMillimeters { get; }
    public double RimThicknessMillimeters { get; }
    public double SeatDepthMillimeters { get; }
    public double ClearanceMillimeters { get; }
    public double ArcDegrees { get; }
    public bool RolledRim { get; }
    public bool DecorativeMilgrain { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoSettingBezelStyle), Style)) return "The bezel style is unsupported.";
        if (!RhinoSettingParameters.IsMillimetres(WallThicknessMillimeters, 0.25d, 3d)) return "Bezel wall thickness must be within [0.25, 3] mm.";
        if (!RhinoSettingParameters.IsMillimetres(HeightMillimeters, 0.4d, 8d)) return "Bezel height must be within [0.4, 8] mm.";
        if (!RhinoSettingParameters.IsMillimetres(RimThicknessMillimeters, 0.1d, 1.5d)) return "Bezel rim thickness must be within [0.1, 1.5] mm.";
        if (!RhinoSettingParameters.IsMillimetres(SeatDepthMillimeters, 0.1d, 5d)) return "Bezel seat depth must be within [0.1, 5] mm.";
        if (!RhinoSettingParameters.IsMillimetres(ClearanceMillimeters, 0d, 0.5d)) return "Bezel clearance must be within [0, 0.5] mm.";
        if (!RhinoSettingParameters.IsMillimetres(ArcDegrees, 1d, 360d)) return "Bezel arc must be within (0, 360] degrees.";
        if (RimThicknessMillimeters >= HeightMillimeters) return "Bezel rim thickness must be smaller than the height.";
        return null;
    }
}

public sealed class RhinoChannelSettingParameters
{
    public RhinoChannelSettingParameters(
        RhinoSettingChannelStyle style,
        double wallThicknessMillimeters,
        double wallHeightMillimeters,
        double floorThicknessMillimeters,
        double grooveDepthMillimeters,
        double stoneSpacingMillimeters,
        double curvatureDegrees,
        bool closedEnds,
        bool decorativeRim,
        int stoneCount = 0)
    {
        Style = style;
        WallThicknessMillimeters = wallThicknessMillimeters;
        WallHeightMillimeters = wallHeightMillimeters;
        FloorThicknessMillimeters = floorThicknessMillimeters;
        GrooveDepthMillimeters = grooveDepthMillimeters;
        StoneSpacingMillimeters = stoneSpacingMillimeters;
        CurvatureDegrees = curvatureDegrees;
        ClosedEnds = closedEnds;
        DecorativeRim = decorativeRim;
        StoneCount = stoneCount;
    }

    public RhinoSettingChannelStyle Style { get; }
    public double WallThicknessMillimeters { get; }
    public double WallHeightMillimeters { get; }
    public double FloorThicknessMillimeters { get; }
    public double GrooveDepthMillimeters { get; }
    public double StoneSpacingMillimeters { get; }
    public double CurvatureDegrees { get; }
    public bool ClosedEnds { get; }
    public bool DecorativeRim { get; }
    public int StoneCount { get; }

    public string? Validate()
    {
        if (StoneCount is < 1 or > 24) return "Explicit channel stone count 1–24 required; no legacy count inference.";
        if (!Enum.IsDefined(typeof(RhinoSettingChannelStyle), Style)) return "The channel style is unsupported.";
        if (!RhinoSettingParameters.IsMillimetres(WallThicknessMillimeters, 0.4d, 3d)) return "Channel wall thickness must be within [0.4, 3] mm.";
        if (!RhinoSettingParameters.IsMillimetres(WallHeightMillimeters, 0.6d, 8d)) return "Channel wall height must be within [0.6, 8] mm.";
        if (!RhinoSettingParameters.IsMillimetres(FloorThicknessMillimeters, 0.3d, 4d)) return "Channel floor thickness must be within [0.3, 4] mm.";
        if (!RhinoSettingParameters.IsMillimetres(GrooveDepthMillimeters, 0.1d, 2d)) return "Channel groove depth must be within [0.1, 2] mm.";
        if (!RhinoSettingParameters.IsMillimetres(StoneSpacingMillimeters, 0d, 3d)) return "Channel stone spacing must be within [0, 3] mm.";
        if (!RhinoSettingParameters.IsMillimetres(CurvatureDegrees, 0d, 360d)) return "Channel curvature must be within [0, 360] degrees.";
        if (GrooveDepthMillimeters >= WallHeightMillimeters * 0.75d) return "The groove cannot exceed 75% of the channel wall height.";
        return null;
    }
}

public sealed class RhinoPaveSettingParameters
{
    public RhinoPaveSettingParameters(
        RhinoSettingPaveStyle style,
        int rows,
        int stonesPerRow,
        double stoneSpacingMillimeters,
        double rowSpacingMillimeters,
        double beadDiameterMillimeters,
        double patternRotationDegrees,
        double surfaceCurvatureRadiusMillimeters,
        bool useBeads,
        double drillDepthMillimeters)
    {
        Style = style;
        Rows = rows;
        StonesPerRow = stonesPerRow;
        StoneSpacingMillimeters = stoneSpacingMillimeters;
        RowSpacingMillimeters = rowSpacingMillimeters;
        BeadDiameterMillimeters = beadDiameterMillimeters;
        PatternRotationDegrees = patternRotationDegrees;
        SurfaceCurvatureRadiusMillimeters = surfaceCurvatureRadiusMillimeters;
        UseBeads = useBeads;
        DrillDepthMillimeters = drillDepthMillimeters;
    }

    public RhinoSettingPaveStyle Style { get; }
    public int Rows { get; }
    public int StonesPerRow { get; }
    public double StoneSpacingMillimeters { get; }
    public double RowSpacingMillimeters { get; }
    public double BeadDiameterMillimeters { get; }
    public double PatternRotationDegrees { get; }
    public double SurfaceCurvatureRadiusMillimeters { get; }
    public bool UseBeads { get; }
    public double DrillDepthMillimeters { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoSettingPaveStyle), Style)) return "The pave style is unsupported.";
        if (Rows is < 1 or > 8) return "A pave field supports 1 to 8 rows.";
        if (StonesPerRow is < 1 or > 60) return "A pave row supports 1 to 60 stones.";
        if (Rows * StonesPerRow > 480) return "A pave field is limited to 480 stones.";
        if (!RhinoSettingParameters.IsMillimetres(StoneSpacingMillimeters, 0d, 2d)) return "Pave stone spacing must be within [0, 2] mm.";
        if (!RhinoSettingParameters.IsMillimetres(RowSpacingMillimeters, 0.1d, 10d)) return "Pave row spacing must be within [0.1, 10] mm.";
        if (!RhinoSettingParameters.IsMillimetres(BeadDiameterMillimeters, 0.1d, 1.5d)) return "Pave bead diameter must be within [0.1, 1.5] mm.";
        if (!RhinoSettingParameters.IsMillimetres(PatternRotationDegrees, -180d, 180d)) return "Pattern rotation must be within +/-180 degrees.";
        if (!RhinoSettingParameters.IsMillimetres(SurfaceCurvatureRadiusMillimeters, 0d, 200d)) return "Surface curvature must be within [0, 200] mm.";
        if (!RhinoSettingParameters.IsMillimetres(DrillDepthMillimeters, 0.05d, 2d)) return "Drill depth must be within [0.05, 2] mm.";
        return null;
    }
}

public sealed class RhinoAdvancedSettingParameters
{
    public RhinoAdvancedSettingParameters(
        RhinoSettingAdvancedStyle style,
        double wallThicknessMillimeters,
        double heightMillimeters,
        double settingDepthMillimeters,
        double clearanceMillimeters,
        double bandWidthMillimeters,
        double bandThicknessMillimeters,
        double barAngleDegrees,
        int clusterStoneCount,
        bool openGallery,
        bool reportStructuralLimits)
    {
        Style = style;
        WallThicknessMillimeters = wallThicknessMillimeters;
        HeightMillimeters = heightMillimeters;
        SettingDepthMillimeters = settingDepthMillimeters;
        ClearanceMillimeters = clearanceMillimeters;
        BandWidthMillimeters = bandWidthMillimeters;
        BandThicknessMillimeters = bandThicknessMillimeters;
        BarAngleDegrees = barAngleDegrees;
        ClusterStoneCount = clusterStoneCount;
        OpenGallery = openGallery;
        ReportStructuralLimits = reportStructuralLimits;
    }

    public RhinoSettingAdvancedStyle Style { get; }
    public double WallThicknessMillimeters { get; }
    public double HeightMillimeters { get; }
    public double SettingDepthMillimeters { get; }
    public double ClearanceMillimeters { get; }
    public double BandWidthMillimeters { get; }
    public double BandThicknessMillimeters { get; }
    public double BarAngleDegrees { get; }
    public int ClusterStoneCount { get; }
    public bool OpenGallery { get; }
    public bool ReportStructuralLimits { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoSettingAdvancedStyle), Style)) return "The advanced setting style is unsupported.";
        if (!RhinoSettingParameters.IsMillimetres(WallThicknessMillimeters, 0.25d, 8d)) return "Setting wall thickness must be within [0.25, 8] mm.";
        if (!RhinoSettingParameters.IsMillimetres(HeightMillimeters, 0.5d, 12d)) return "Setting height must be within [0.5, 12] mm.";
        if (!RhinoSettingParameters.IsMillimetres(SettingDepthMillimeters, 0.1d, 6d)) return "Setting depth must be within [0.1, 6] mm.";
        if (!RhinoSettingParameters.IsMillimetres(ClearanceMillimeters, 0d, 0.5d)) return "Setting clearance must be within [0, 0.5] mm.";
        if (!RhinoSettingParameters.IsMillimetres(BandWidthMillimeters, 0.5d, 8d)) return "Band width must be within [0.5, 8] mm.";
        if (!RhinoSettingParameters.IsMillimetres(BandThicknessMillimeters, 0.4d, 6d)) return "Band thickness must be within [0.4, 6] mm.";
        if (!RhinoSettingParameters.IsMillimetres(BarAngleDegrees, -45d, 45d)) return "Bar angle must be within +/-45 degrees.";
        if (ClusterStoneCount is < 0 or > 12) return "A cluster setting supports 0 to 12 companion stones.";
        if (Style == RhinoSettingAdvancedStyle.Tension && !ReportStructuralLimits)
            return "A tension setting must report its structural limits.";
        if (Style == RhinoSettingAdvancedStyle.Tension && (BandWidthMillimeters < 3d || BandThicknessMillimeters < 2d))
            return "A tension band must be at least 3 mm wide and 2 mm thick.";
        return null;
    }
}

/// <summary>Bounded angular placement; not equal outline arc lengths.</summary>
public enum RhinoProngLayout { Uniform = 0, SixSidePairs = 1 }
