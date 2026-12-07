namespace JJ.JewelCad.Domain;

/// <summary>Base contract so the engine can validate every wristwear family uniformly.</summary>
public interface IWristwearConfiguration
{
    public WristwearCategory Category { get; }
    public IReadOnlyList<GeometryValidationIssue> Validate();
}

/// <summary>
/// A bangle. The profile drives the cross-section; the dimensions drive the ring. A custom profile carries
/// its own counter-clockwise outline, validated at construction rather than at generation time.
/// </summary>
public sealed record BangleConfiguration(
    BangleStyle Style,
    BandDimensions Dimensions,
    BandProfile Profile,
    int RadialSegments = 64,
    IReadOnlyList<OutlinePoint>? CustomProfile = null,
    bool Closed = true) : IWristwearConfiguration
{
    public WristwearCategory Category => WristwearCategory.Bangle;

    public bool IsOpen => !Closed || Style == BangleStyle.OpenEnded;

    public double InnerCircumferenceMillimeters => Dimensions.InnerCircumferenceMillimeters;

    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        if (Dimensions is null)
        {
            issues.Add(OrnamentIssues.Error("wristwear.bangle.dimensions", "Band dimensions required."));
            return issues.AsReadOnly();
        }

        if (!Enum.IsDefined(typeof(BangleStyle), Style))
            issues.Add(OrnamentIssues.Error("wristwear.bangle.style", "The bangle style is unsupported."));
        if (!Enum.IsDefined(typeof(BandProfile), Profile))
            issues.Add(OrnamentIssues.Error("wristwear.bangle.profile", "The band profile is unsupported."));
        if (RadialSegments < 24 || RadialSegments > 256)
            issues.Add(OrnamentIssues.Error("wristwear.bangle.segments",
                "A bangle needs between 24 and 256 radial segments."));
        if (Profile == BandProfile.Custom && (CustomProfile is null || CustomProfile.Count < 3))
        {
            issues.Add(OrnamentIssues.Error("wristwear.bangle.custom_profile",
                "A custom-profile bangle requires at least three outline points."));
        }
        else if (Profile == BandProfile.Custom && CustomProfile is not null)
        {
            var area = OutlineGeometry.SignedArea(CustomProfile);
            if (Math.Abs(area) < 0.05d)
                issues.Add(OrnamentIssues.Error("wristwear.bangle.profile_degenerate",
                    $"The custom profile encloses {Math.Abs(area):0.000} mm2, which cannot become a solid."));
            if (Style == BangleStyle.Closed && Math.Abs(area) < Dimensions.CrossSectionArea * 0.02d)
                issues.Add(OrnamentIssues.Warning("wristwear.bangle.profile_tiny",
                    "The custom profile is far smaller than the requested band."));
        }
        if (Style == BangleStyle.Oval && Dimensions.OvalRatio >= 0.98d)
            issues.Add(OrnamentIssues.Warning("wristwear.bangle.oval_round",
                "An oval bangle with a ratio of 0.98 or above is a round bangle."));
        if (Style == BangleStyle.Tapered && Dimensions.TaperRatio >= 0.98d)
            issues.Add(OrnamentIssues.Warning("wristwear.bangle.taper_flat",
                "A tapered bangle with a ratio of 0.98 or above does not taper."));
        if (Dimensions.WidthMillimeters > Dimensions.InnerDiameterMillimeters * 0.9d)
            issues.Add(OrnamentIssues.Warning("wristwear.bangle.wide",
                $"A {Dimensions.WidthMillimeters:0.0} mm band on a {Dimensions.InnerDiameterMillimeters:0.0} mm " +
                "inner diameter is wider than the opening, so it cannot be slipped on."));
        return issues.AsReadOnly();
    }

    public static BangleConfiguration Default(BangleStyle style = BangleStyle.Round) => new(
        style, BandDimensions.Default(WristwearCategory.Bangle),
        style switch
        {
            BangleStyle.DShape => BandProfile.DShape,
            BangleStyle.Flat => BandProfile.Flat,
            BangleStyle.SquareProfile => BandProfile.Square,
            BangleStyle.RectangularProfile => BandProfile.Rectangular,
            BangleStyle.Oval => BandProfile.Round,
            _ => BandProfile.Round
        },
        Closed: style != BangleStyle.OpenEnded,
        CustomProfile: style == BangleStyle.CustomProfile ? OutlineShapes.Hexagonal(4d, 3d) : null);
}

/// <summary>
/// A kada: a wide rigid band. A hollow kada generates a shell and an enclosed cavity, and the engine reports
/// metal as shell minus cavity, so a hollow piece can never weigh the same as a solid one.
/// </summary>
public sealed record KadaConfiguration(
    KadaStyle Style,
    BandDimensions Dimensions,
    BandProfile Profile,
    double WallThicknessMillimeters = 1.6d,
    bool Closed = true,
    DecorationParameters? Decoration = null,
    int StoneCount = 0,
    double StoneDiameterMillimeters = 0d,
    IReadOnlyList<OutlinePoint>? CustomProfile = null) : IWristwearConfiguration
{
    public const double MinimumWallThickness = 0.8d;
    public const int MaximumStones = 64;

    public WristwearCategory Category => WristwearCategory.Kada;

    public bool IsHollow => Style == KadaStyle.Hollow;

    public double CrossSectionArea => Dimensions.WidthMillimeters * Dimensions.ThicknessMillimeters;

    /// <summary>The metal cross-section of a hollow kada: the outer rectangle minus the cavity.</summary>
    public double HollowWallArea =>
        Dimensions.WidthMillimeters * Dimensions.ThicknessMillimeters -
        Math.Max(0d, Dimensions.WidthMillimeters - WallThicknessMillimeters * 2d) *
        Math.Max(0d, Dimensions.ThicknessMillimeters - WallThicknessMillimeters * 2d);

    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        if (Dimensions is null || !Guard.IsFiniteValue(WallThicknessMillimeters) || !Guard.IsFiniteValue(StoneDiameterMillimeters))
        {
            issues.Add(OrnamentIssues.Error("wristwear.kada.nonfinite", "Dimensions are required and wall/stone sizes must be finite."));
            return issues.AsReadOnly();
        }

        if (!Enum.IsDefined(typeof(KadaStyle), Style))
            issues.Add(OrnamentIssues.Error("wristwear.kada.style", "The kada style is unsupported."));
        if (!Enum.IsDefined(typeof(BandProfile), Profile))
            issues.Add(OrnamentIssues.Error("wristwear.kada.profile", "The band profile is unsupported."));
        if (IsHollow)
        {
            if (WallThicknessMillimeters < MinimumWallThickness)
                issues.Add(OrnamentIssues.Error("wristwear.kada.wall_thin",
                    $"A hollow kada needs a wall of at least {MinimumWallThickness:0.0} mm; " +
                    $"{WallThicknessMillimeters:0.00} mm is below the configured geometry policy; no casting certification."));
            if (Dimensions.ThicknessMillimeters - WallThicknessMillimeters * 2d <= 0.1d)
                issues.Add(OrnamentIssues.Error("wristwear.kada.cavity_through",
                    "The wall closes the cavity; there is no hollow left to cut."));
            if (Dimensions.WidthMillimeters - WallThicknessMillimeters * 2d <= 0.1d)
                issues.Add(OrnamentIssues.Error("wristwear.kada.width_through",
                    "The side walls meet; the band has no width left."));
            if (HollowWallArea > 0d && HollowWallArea < CrossSectionArea * 0.15d)
                issues.Add(OrnamentIssues.Warning("wristwear.kada.wall_thick",
                    $"The cavity removes only {100d * (1d - HollowWallArea / CrossSectionArea):0.0}% of the section."));
        }
        if (StoneCount < 0 || StoneCount > MaximumStones)
            issues.Add(OrnamentIssues.Error("wristwear.kada.stones",
                $"A kada carries 0 to {MaximumStones} stones."));
        if (StoneCount > 0 && (StoneDiameterMillimeters <= 0d || StoneDiameterMillimeters > 20d))
            issues.Add(OrnamentIssues.Error("wristwear.kada.stone_size",
                "A kada stone diameter must be within (0, 20] mm."));
        if (StoneCount > 0 && Decoration is not null && !Decoration.CarriesGemstones)
            issues.Add(OrnamentIssues.Warning("wristwear.kada.decoration_no_stones",
                "The kada carries stones but the decoration was not configured to hold them."));
        if (Decoration is not null)
            issues.AddRange(Decoration.Validate());
        if (Profile == BandProfile.Custom && (CustomProfile is null || CustomProfile.Count < 3))
            issues.Add(OrnamentIssues.Error("wristwear.kada.custom_profile",
                "A custom-profile kada requires at least three outline points."));
        if (!Closed && Dimensions.WidthMillimeters > 30d)
            issues.Add(OrnamentIssues.Warning("wristwear.kada.open_wide",
                "Open kada width exceeds the 30 mm review threshold; wrist fit and flexibility are not evaluated."));
        return issues.AsReadOnly();
    }

    public static KadaConfiguration Default(KadaStyle style = KadaStyle.Solid) => new(
        style, BandDimensions.Default(WristwearCategory.Kada),
        style switch
        {
            KadaStyle.Flat => BandProfile.Flat,
            KadaStyle.Round => BandProfile.Round,
            KadaStyle.Square => BandProfile.Square,
            KadaStyle.Wide => BandProfile.Rectangular,
            KadaStyle.Hollow => BandProfile.Rectangular,
            _ => BandProfile.Rectangular
        },
        Closed: true,
        Decoration: style == KadaStyle.Decorative ? DecorationParameters.Default(DecorationPattern.Raised) : null,
        StoneCount: style == KadaStyle.Gemstone ? 12 : 0,
        StoneDiameterMillimeters: style == KadaStyle.Gemstone ? 3d : 0d,
        CustomProfile: style == KadaStyle.Custom ? OutlineShapes.Octagonal(13d, 3d) : null);
}

/// <summary>
/// A bracelet. The sizing record carries the length/allowance distinction; the style selects the repeated
/// unit. <see cref="ResolvedUnitCount"/> is what the generator actually builds.
/// </summary>
public sealed record BraceletConfiguration(
    BraceletStyle Style,
    BraceletSizing Sizing,
    double LinkLengthMillimeters = 5d,
    double LinkWidthMillimeters = 3d,
    double LinkThicknessMillimeters = 1.2d,
    double LinkPitchMillimeters = 4.2d,
    int Rows = 1,
    int StoneCount = 0,
    double StoneDiameterMillimeters = 0d,
    LockingParameters? Clasp = null,
    HingeParameters? Hinge = null,
    double BeadDiameterMillimeters = 0d) : IWristwearConfiguration
{
    public const int MaximumUnits = 600;

    public WristwearCategory Category => WristwearCategory.Bracelet;

    public bool IsRepeated => Style is BraceletStyle.Link or BraceletStyle.Tennis or BraceletStyle.Chain
        or BraceletStyle.Bead or BraceletStyle.MultiRow or BraceletStyle.Flexible or BraceletStyle.Gemstone;

    public int RowsResolved => Style == BraceletStyle.MultiRow ? Math.Max(1, Math.Min(Rows, 5)) : 1;

    /// <summary>
    /// The number of repeated units the generator builds. A bead bracelet counts its beads, everything else its
    /// links, and a rigid cuff is a single open band.
    /// </summary>
    public int ResolvedUnitCount()
    {
        if (Style == BraceletStyle.Cuff || Style == BraceletStyle.Rigid) return 1;
        var pitch = EffectivePitch;
        var perRow = (int)Math.Floor(Sizing.LengthMillimeters / pitch);
        if (perRow < 1) return 0;
        return Math.Min(perRow * RowsResolved, MaximumUnits);
    }

    /// <summary>
    /// A bead necklace-like band places one unit per bead diameter plus a small gap; every other style uses the
    /// link pitch. Getting this wrong is how a bead bracelet ends up with links overlapping.
    /// </summary>
    public double EffectivePitch => Style == BraceletStyle.Bead && BeadDiameterMillimeters > 0d
        ? BeadDiameterMillimeters + Math.Min(0.4d, BeadDiameterMillimeters * 0.05d)
        : LinkPitchMillimeters;

    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        if (Sizing is null || new[] {LinkLengthMillimeters, LinkWidthMillimeters, LinkThicknessMillimeters, LinkPitchMillimeters, BeadDiameterMillimeters, StoneDiameterMillimeters}.Any(v=>!Guard.IsFiniteValue(v)))
        {
            issues.Add(OrnamentIssues.Error("wristwear.bracelet.nonfinite", "Sizing is required and all link, bead and stone dimensions must be finite."));
            return issues.AsReadOnly();
        }
        if (LinkLengthMillimeters <= 0d || LinkWidthMillimeters <= 0d || LinkThicknessMillimeters <= 0d || LinkPitchMillimeters <= 0d)
        {
            issues.Add(OrnamentIssues.Error("wristwear.bracelet.dimensions", "Link length and pitch must be positive."));
            return issues.AsReadOnly();
        }

        if (!Enum.IsDefined(typeof(BraceletStyle), Style))
            issues.Add(OrnamentIssues.Error("wristwear.bracelet.style", "The bracelet style is unsupported."));
        if (LinkPitchMillimeters < LinkLengthMillimeters * 0.4d)
            issues.Add(OrnamentIssues.Error("wristwear.bracelet.pitch",
                $"A {LinkPitchMillimeters:0.00} mm pitch on a {LinkLengthMillimeters:0.00} mm link overlaps the links."));
        if (Style == BraceletStyle.Bead)
        {
            if (BeadDiameterMillimeters < 2d || BeadDiameterMillimeters > 20d)
                issues.Add(OrnamentIssues.Error("wristwear.bracelet.bead",
                    "A bead diameter must be within [2, 20] mm."));
            if (BeadDiameterMillimeters > Sizing.WidthMillimeters * 1.5d)
                issues.Add(OrnamentIssues.Warning("wristwear.bracelet.bead_wide",
                    $"A {BeadDiameterMillimeters:0.0} mm bead is wide for a {Sizing.WidthMillimeters:0.0} mm band."));
        }
        if (Rows < 1 || Rows > 5)
            issues.Add(OrnamentIssues.Error("wristwear.bracelet.rows", "A bracelet has 1 to 5 rows."));
        if (StoneCount < 0 || StoneCount > MaximumUnits)
            issues.Add(OrnamentIssues.Error("wristwear.bracelet.stones",
                $"A bracelet carries 0 to {MaximumUnits} stones."));
        if (StoneCount > 0 && (StoneDiameterMillimeters <= 0d || StoneDiameterMillimeters > 15d))
            issues.Add(OrnamentIssues.Error("wristwear.bracelet.stone_size",
                "A bracelet stone diameter must be within (0, 15] mm."));
        var units = ResolvedUnitCount();
        if (IsRepeated && units < 3)
            issues.Add(OrnamentIssues.Error("wristwear.bracelet.too_short",
                $"A {Sizing.LengthMillimeters:0.0} mm bracelet at a {EffectivePitch:0.00} mm pitch resolves to " +
                $"{units} unit(s); at least three are needed to form a band."));
        if (IsRepeated && Math.Floor(Sizing.LengthMillimeters / EffectivePitch) * RowsResolved > MaximumUnits)
            issues.Add(OrnamentIssues.Error("wristwear.bracelet.unit_cap",
                $"The requested length needs more than {MaximumUnits} units."));
        if (Style is BraceletStyle.Tennis or BraceletStyle.Gemstone && StoneCount == 0)
            issues.Add(OrnamentIssues.Warning("wristwear.bracelet.no_stones",
                "A tennis or gemstone bracelet was configured with no stones."));
        if (Clasp is not null)
            issues.AddRange(Clasp.Validate());
        if (Hinge is not null)
            issues.AddRange(Hinge.Validate());
        return issues.AsReadOnly();
    }

    public static BraceletConfiguration Default(BraceletStyle style = BraceletStyle.Link) => new(
        style,
        new BraceletSizing(180d, 12d, 8d),
        LinkLengthMillimeters: 5d,
        LinkWidthMillimeters: 3d,
        LinkThicknessMillimeters: 1.2d,
        LinkPitchMillimeters: 4.2d,
        Rows: style == BraceletStyle.MultiRow ? 3 : 1,
        StoneCount: style is BraceletStyle.Tennis or BraceletStyle.Gemstone ? 30 : 0,
        StoneDiameterMillimeters: style is BraceletStyle.Tennis or BraceletStyle.Gemstone ? 7d : 0d,
        Clasp: style is BraceletStyle.Cuff or BraceletStyle.Rigid ? null : LockingParameters.Default(),
        Hinge: style == BraceletStyle.Rigid ? HingeParameters.Default() : null,
        BeadDiameterMillimeters: style == BraceletStyle.Bead ? 6d : 0d);
}
