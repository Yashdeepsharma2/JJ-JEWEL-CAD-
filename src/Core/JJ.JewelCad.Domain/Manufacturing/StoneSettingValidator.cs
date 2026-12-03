namespace JJ.JewelCad.Domain.Manufacturing;

/// <summary>
/// The facts about one stone and the setting around it that the setting rules need.
///
/// Kept as a plain record so a design can be validated from stored parameters without the stone's geometry being present, and
/// so the rules can be exercised in a test with a dictionary of numbers rather than a built gemstone.
/// </summary>
public sealed record StoneSettingFacts
{
    public StoneSettingFacts(
        string stoneId,
        string settingFamily,
        double stoneDiameterMillimeters,
        double stoneHeightMillimeters,
        int prongCount = 0,
        double prongDiameterMillimeters = 0d,
        double bezelWallMillimeters = 0d,
        double seatBearingSquareMillimeters = 0d,
        double seatCoverageFraction = 0d,
        double seatDepthMillimeters = 0d,
        double minimumRadialWallMillimeters = 0d,
        double channelWidthMillimeters = 0d,
        double gapToNextStoneMillimeters = double.NaN,
        double gapToNeighbouringGeometryMillimeters = double.NaN,
        bool seatIsAmbiguous = false,
        string? note = null)
    {
        StoneId = ValidationFinding.Require(stoneId, nameof(stoneId), 120);
        SettingFamily = ValidationFinding.Require(settingFamily, nameof(settingFamily), 60);
        if (double.IsNaN(stoneDiameterMillimeters) || stoneDiameterMillimeters <= 0d)
            throw new DomainValidationException("A stone must have a positive diameter.", nameof(stoneDiameterMillimeters));
        if (double.IsNaN(stoneHeightMillimeters) || stoneHeightMillimeters <= 0d)
            throw new DomainValidationException("A stone must have a positive height.", nameof(stoneHeightMillimeters));
        if (prongCount < 0)
            throw new DomainValidationException("A prong count cannot be negative.", nameof(prongCount));

        StoneDiameterMillimeters = stoneDiameterMillimeters;
        StoneHeightMillimeters = stoneHeightMillimeters;
        ProngCount = prongCount;
        ProngDiameterMillimeters = prongDiameterMillimeters;
        BezelWallMillimeters = bezelWallMillimeters;
        SeatBearingSquareMillimeters = seatBearingSquareMillimeters;
        SeatCoverageFraction = seatCoverageFraction;
        SeatDepthMillimeters = seatDepthMillimeters;
        MinimumRadialWallMillimeters = minimumRadialWallMillimeters;
        ChannelWidthMillimeters = channelWidthMillimeters;
        GapToNextStoneMillimeters = gapToNextStoneMillimeters;
        GapToNeighbouringGeometryMillimeters = gapToNeighbouringGeometryMillimeters;
        SeatIsAmbiguous = seatIsAmbiguous;
        Note = ValidationFinding.Optional(note, 240, nameof(note));
    }

    public string StoneId { get; }
    public string SettingFamily { get; }
    public double StoneDiameterMillimeters { get; }
    public double StoneHeightMillimeters { get; }
    public int ProngCount { get; }
    public double ProngDiameterMillimeters { get; }
    public double BezelWallMillimeters { get; }

    /// <summary>Total area of the pads the stone rests on, as <see cref="StoneSeatEngine"/> computes it.</summary>
    public double SeatBearingSquareMillimeters { get; }

    /// <summary>The fraction of the girdle the seat touches, as <see cref="StoneSeatEngine"/> computes it.</summary>
    public double SeatCoverageFraction { get; }

    public double SeatDepthMillimeters { get; }

    /// <summary>The thinnest metal left between the seat and the outside of the setting.</summary>
    public double MinimumRadialWallMillimeters { get; }

    public double ChannelWidthMillimeters { get; }

    /// <summary>The gap to the next stone along the row; NaN when the stone stands alone.</summary>
    public double GapToNextStoneMillimeters { get; }

    /// <summary>The gap to the nearest other body; NaN when nothing is near.</summary>
    public double GapToNeighbouringGeometryMillimeters { get; }

    /// <summary>
    /// True when the seat could be established in more than one way — a stone sitting on a flat pad rather than in a cut
    /// seat, or bearings that could each be the load-bearing one. Reported rather than resolved, because software guessing
    /// which contact was intended is how a stone gets set on the wrong face.
    /// </summary>
    public bool SeatIsAmbiguous { get; }

    public string? Note { get; }

    public bool HasProngs => ProngCount > 0;
    public bool HasBezel => BezelWallMillimeters > 0d;
    public bool HasChannel => ChannelWidthMillimeters > 0d;
    public bool HasNextStone => !double.IsNaN(GapToNextStoneMillimeters);
    public bool HasNeighbourGeometry => !double.IsNaN(GapToNeighbouringGeometryMillimeters);

    /// <summary>The gap to whatever is nearest, or null when nothing adjacent was measured.</summary>
    public double? NearestGapMillimeters
    {
        get
        {
            var gaps = new List<double>();
            if (HasNextStone) gaps.Add(GapToNextStoneMillimeters);
            if (HasNeighbourGeometry) gaps.Add(GapToNeighbouringGeometryMillimeters);
            return gaps.Count == 0 ? null : gaps.Min();
        }
    }

    /// <summary>
    /// Writes the facts onto a subject as measurements the setting rules read.
    ///
    /// Each stone gets its own measurement names, suffixed with the stone id, so an assembly of thirty pavé stones does not
    /// collapse into one averaged number that describes none of them.
    /// </summary>
    public InspectionSubject ApplyTo(InspectionSubject subject)
    {
        if (subject is null) throw new ArgumentNullException(nameof(subject));

        // The worst stone governs the piece, so a single-stone report uses the plain names and a multi-stone report records
        // the worst case under them. This is stated in the report label rather than left to be inferred.
        if (subject.Has("setting.stoneCount"))
        {
            var count = subject.Value("setting.stoneCount")!.Value;
            subject.Measure("setting.stoneCount", count + 1);

            // Only stones that actually have the feature may tighten that feature's worst case. A bezel stone has no prongs,
            // and folding its zero prong diameter into the minimum would fail the whole piece against a prong rule for a
            // prong that does not exist. Found by the t_setting_rules mirror, which reported a 0.0 mm prong diameter from a
            // mixed bezel-and-prong selection.
            if (ProngCount > 0)
            {
                subject.Measure("setting.prongDiameterMillimeters",
                    Math.Min(subject.Value("setting.prongDiameterMillimeters") ?? double.MaxValue, ProngDiameterMillimeters));
            }
            if (HasBezel)
            {
                subject.Measure("setting.bezelWallMillimeters",
                    Math.Min(subject.Value("setting.bezelWallMillimeters") ?? double.MaxValue, BezelWallMillimeters));
            }
            subject.Measure("setting.seatBearingSquareMillimeters",
                Math.Min(subject.Value("setting.seatBearingSquareMillimeters") ?? double.MaxValue,
                    SeatBearingSquareMillimeters));
            subject.Measure("setting.seatCoverageFraction",
                Math.Min(subject.Value("setting.seatCoverageFraction") ?? double.MaxValue, SeatCoverageFraction));
            // Channel width and seat depth were only ever written for the FIRST stone, so a run of stones reported the
            // first one's channel as the run's channel no matter how much narrower the others were. Worst case means
            // worst case for every measured feature, and a channel that narrows along a tennis bracelet is the defect
            // a jeweller most needs to see.
            if (HasChannel)
            {
                subject.Measure("setting.channelWidthMillimeters",
                    Math.Min(subject.Value("setting.channelWidthMillimeters") ?? double.MaxValue, ChannelWidthMillimeters));
            }
            if (SeatDepthMillimeters > 0d)
            {
                subject.Measure("setting.seatDepthMillimeters",
                    Math.Min(subject.Value("setting.seatDepthMillimeters") ?? double.MaxValue, SeatDepthMillimeters));
            }
            subject.Measure("clearance.stoneMillimeters",
                Math.Min(subject.Value("clearance.stoneMillimeters") ?? double.MaxValue, MinimumRadialWallMillimeters));
            if (NearestGapMillimeters is { } gap)
                subject.Measure("clearance.stoneToStoneMillimeters",
                    Math.Min(subject.Value("clearance.stoneToStoneMillimeters") ?? double.MaxValue, gap));
            if (ProngCount > 0)
                subject.Measure("setting.prongCount",
                    Math.Min(subject.Value("setting.prongCount") ?? double.MaxValue, ProngCount));
            return subject;
        }

        subject.Measure("setting.stoneCount", 1)
            .Measure("setting.stoneDiameterMillimeters", StoneDiameterMillimeters)
            .Measure("setting.stoneHeightMillimeters", StoneHeightMillimeters)
            .Measure("setting.seatBearingSquareMillimeters", SeatBearingSquareMillimeters)
            .Measure("setting.seatCoverageFraction", SeatCoverageFraction)
            .Measure("setting.seatDepthMillimeters", SeatDepthMillimeters)
            .Measure("clearance.stoneMillimeters", MinimumRadialWallMillimeters);

        if (ProngCount > 0)
        {
            subject.Measure("setting.prongCount", ProngCount)
                   .Measure("setting.prongDiameterMillimeters", ProngDiameterMillimeters);
        }
        if (HasBezel) subject.Measure("setting.bezelWallMillimeters", BezelWallMillimeters);
        if (HasChannel) subject.Measure("setting.channelWidthMillimeters", ChannelWidthMillimeters);
        if (NearestGapMillimeters is { } nearest) subject.Measure("clearance.stoneToStoneMillimeters", nearest);

        subject.Label("setting.family", SettingFamily);
        subject.Label("setting.measurementBasis", "worst case across all stones in the selection");
        return subject;
    }

    /// <summary>
    /// The findings that come from the facts themselves rather than from a configurable threshold.
    ///
    /// These are the cases where the answer is wrong no matter what profile is selected: a stone with no seat at all, a seat
    /// that is ambiguous, a bezel with no wall.
    /// </summary>
    public IReadOnlyList<ValidationFinding> IntrinsicFindings()
    {
        var findings = new List<ValidationFinding>();
        var target = new ValidationTarget(null, null, SettingFamily);

        if (SeatIsAmbiguous)
        {
            findings.Add(new ValidationFinding(
                "setting.seat_ambiguous", 1, ValidationSeverity.Warning, ValidationCategory.StoneSetting,
                "Stone contact is ambiguous",
                $"The seat under stone '{StoneId}' could be established in more than one way, so the engine cannot say which " +
                "contact is carrying the stone.",
                "Inspect the setting in Rhino and confirm the intended seat. Until it is clear, any bearing or coverage " +
                "figure in this report describes one possible reading, not the design's intent.",
                target: target, ruleSource: "JJ-JEWEL-CAD inspection"));
        }

        if (SettingFamily.IndexOf("prong", StringComparison.OrdinalIgnoreCase) >= 0 && ProngCount == 0)
        {
            findings.Add(new ValidationFinding(
                "setting.prong_missing", 1, ValidationSeverity.Error, ValidationCategory.StoneSetting,
                "Prong setting has no prongs",
                $"Stone '{StoneId}' is recorded as a prong setting but no prongs were found around it.",
                "Add prongs, or change the setting family to match what is actually modelled.",
                target: target, ruleSource: "JJ-JEWEL-CAD inspection"));
        }

        if (SettingFamily.IndexOf("bezel", StringComparison.OrdinalIgnoreCase) >= 0 && !HasBezel)
        {
            findings.Add(new ValidationFinding(
                "setting.bezel_missing", 1, ValidationSeverity.Error, ValidationCategory.StoneSetting,
                "Bezel setting has no bezel wall",
                $"Stone '{StoneId}' is recorded as a bezel setting but the surrounding wall could not be measured.",
                "Model the bezel wall, or change the setting family to match what is actually modelled.",
                target: target, ruleSource: "JJ-JEWEL-CAD inspection"));
        }

        if (SettingFamily.IndexOf("channel", StringComparison.OrdinalIgnoreCase) >= 0 && !HasChannel)
        {
            findings.Add(new ValidationFinding(
                "setting.channel_missing", 1, ValidationSeverity.Warning, ValidationCategory.StoneSetting,
                "Channel setting has no measured channel width",
                $"Stone '{StoneId}' is recorded as a channel setting but the channel width was not measured.",
                "Check that the channel walls are modelled; without them the stone has nothing to sit between.",
                target: target, ruleSource: "JJ-JEWEL-CAD inspection"));
        }

        // A crowded row can have geometry that is individually fine and collectively impossible.
        if (GapToNextStoneMillimeters < 0d)
        {
            findings.Add(new ValidationFinding(
                "setting.stone_collision", 1, ValidationSeverity.Error, ValidationCategory.StoneSetting,
                "Stones overlap",
                $"Stone '{StoneId}' overlaps its neighbour by {Math.Abs(GapToNextStoneMillimeters):0.###} mm.",
                "Reduce the stone size, increase the spacing, or remove a stone from the row. Overlapping stones cannot " +
                "both be set.",
                new ValidationMeasurement("Gap to next stone", GapToNextStoneMillimeters, 0d, null, "mm"),
                target, "JJ-JEWEL-CAD inspection"));
        }

        if (GapToNeighbouringGeometryMillimeters < 0d)
        {
            findings.Add(new ValidationFinding(
                "setting.geometry_collision", 1, ValidationSeverity.Error, ValidationCategory.StoneSetting,
                "Setting collides with nearby geometry",
                $"Stone '{StoneId}' intersects neighbouring geometry by " +
                $"{Math.Abs(GapToNeighbouringGeometryMillimeters):0.###} mm.",
                "Move the stone or the neighbouring geometry apart. Interpenetrating solids cannot be manufactured " +
                "separately and will not cast cleanly where they meet.",
                new ValidationMeasurement("Gap to neighbouring geometry", GapToNeighbouringGeometryMillimeters, 0d, null, "mm"),
                target, "JJ-JEWEL-CAD inspection"));
        }

        return findings.AsReadOnly();
    }
}

/// <summary>
/// Validates a collection of stones and settings against the stone-setting rules of a profile.
///
/// The assembly-level view is deliberately worst-case rather than average. A pavé field of forty stones where one has a
/// 0.2 mm bearing is a piece that will lose a stone, and an average bearing of 0.5 mm across the field would describe none of
/// the forty.
/// </summary>
public static class StoneSettingValidator
{
    /// <summary>
    /// Applies every stone's facts to a subject and returns the intrinsic findings plus the subject, ready for the rules.
    ///
    /// The subject must already carry the piece's category; the settings rules in a profile apply to that category exactly as
    /// the wall rules do.
    /// </summary>
    public static (InspectionSubject Subject, IReadOnlyList<ValidationFinding> Findings) Apply(
        InspectionSubject subject, IEnumerable<StoneSettingFacts> stones)
    {
        if (subject is null) throw new ArgumentNullException(nameof(subject));
        if (stones is null) throw new ArgumentNullException(nameof(stones));

        var findings = new List<ValidationFinding>();
        var count = 0;
        foreach (var stone in stones)
        {
            if (stone is null) continue;
            count++;
            stone.ApplyTo(subject);
            findings.AddRange(stone.IntrinsicFindings());
        }

        if (count == 0)
        {
            findings.Add(new ValidationFinding(
                "setting.none", 1, ValidationSeverity.Information, ValidationCategory.AnalysisCoverage,
                "No stones in the selection",
                "The selection contains no stones, so no stone-setting rules were evaluated. This is a coverage note, not a " +
                "pass on setting quality.",
                "Select the setting components as well as the metal if setting rules should be checked.",
                ruleSource: "JJ-JEWEL-CAD inspection"));
        }
        else
        {
            subject.Label("setting.stoneCount", count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return (subject, findings.AsReadOnly());
    }

    /// <summary>
    /// Whether a stone's dimensions are physically consistent with its setting family.
    ///
    /// A prong setting for a stone taller than its diameter needs prongs long enough to reach the crown, and a channel needs
    /// the stone to be shorter than the channel is deep. These are not thresholds from a profile; they are constraints the
    /// setting's own construction imposes, so they are checked here.
    /// </summary>
    public static IReadOnlyList<ValidationFinding> CheckProportions(StoneSettingFacts facts)
    {
        if (facts is null) throw new ArgumentNullException(nameof(facts));

        var findings = new List<ValidationFinding>();
        var target = new ValidationTarget(null, null, facts.SettingFamily);

        if (facts.HasChannel && facts.StoneHeightMillimeters > facts.ChannelWidthMillimeters * 2d)
        {
            findings.Add(new ValidationFinding(
                "setting.channel_depth", 1, ValidationSeverity.Warning, ValidationCategory.StoneSetting,
                "Stone is deep for its channel",
                $"Stone '{facts.StoneId}' is {facts.StoneHeightMillimeters:0.##} mm deep in a channel " +
                $"{facts.ChannelWidthMillimeters:0.##} mm wide, so more than half the stone stands above the channel.",
                "Deepen the channel, choose a shallower stone, or accept that the stone will be held mainly by its " +
                "girdle rather than by the channel walls.",
                new ValidationMeasurement("Stone depth to channel width ratio",
                    facts.StoneHeightMillimeters / facts.ChannelWidthMillimeters, null, 2d, "ratio"),
                target, "JJ-JEWEL-CAD inspection"));
        }

        // A prong must be long enough to reach over the girdle; a stone much taller than its diameter needs longer prongs than
        // a shallow one and is more likely to be knocked loose.
        if (facts.HasProngs && facts.StoneHeightMillimeters > facts.StoneDiameterMillimeters)
        {
            findings.Add(new ValidationFinding(
                "setting.prong_reach", 1, ValidationSeverity.Warning, ValidationCategory.StoneSetting,
                "Stone is tall for a prong setting",
                $"Stone '{facts.StoneId}' is {facts.StoneHeightMillimeters:0.##} mm deep against a " +
                $"{facts.StoneDiameterMillimeters:0.##} mm diameter, so its pavilion sits deep and the prongs must reach " +
                "further over the crown.",
                "Confirm the prong length in Rhino, or choose a shallower stone. A tall stone in a short prong setting is " +
                "the classic reason a stone is lost.",
                new ValidationMeasurement("Stone depth to diameter ratio",
                    facts.StoneHeightMillimeters / facts.StoneDiameterMillimeters, null, 1d, "ratio"),
                target, "JJ-JEWEL-CAD inspection"));
        }

        return findings.AsReadOnly();
    }
}
