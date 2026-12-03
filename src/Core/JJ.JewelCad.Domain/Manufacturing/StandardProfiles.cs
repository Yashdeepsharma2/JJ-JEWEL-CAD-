namespace JJ.JewelCad.Domain.Manufacturing;

/// <summary>
/// The profiles shipped with the application.
///
/// Every profile here is <see cref="ProfileAuthority.ApplicationDefault"/>, and that is a deliberate, permanent decision rather
/// than a placeholder. These numbers are plausible starting points drawn from common workshop practice; they are not a
/// published standard, they are not any particular workshop's process, and they are not a recommendation. A workshop that
/// publishes its own approved values replaces these with its own profile, which is why the whole profile machinery exists.
///
/// The rule identifiers are stable and versioned. Changing a limit requires a new rule version and a new profile version, so a
/// stored report stays attributable to the numbers that produced it.
/// </summary>
public static class StandardProfiles
{
    // ---------------------------------------------------------------- rule identifiers
    public const string WallMinimumId = "wall.minimum";
    public const string WallRunLengthId = "wall.minimum_run_length";
    public const string NarrowRegionCountId = "wall.narrow_region_count";
    public const string StoneClearanceId = "clearance.stone";
    public const string ComponentGapId = "clearance.component_gap";
    public const string ProngDiameterId = "setting.prong_diameter";
    public const string ProngCountId = "setting.prong_count";
    public const string BezelWallId = "setting.bezel_wall";
    public const string SeatBearingId = "setting.seat_bearing_area";
    public const string SeatCoverageId = "setting.seat_coverage";
    public const string ChannelWidthId = "setting.channel_width";
    public const string PaveSpacingId = "setting.pave_spacing";
    public const string ShankWidthId = "dimension.shank_width";
    public const string ShankThicknessId = "dimension.shank_thickness";
    public const string SettingHeightId = "dimension.setting_height";
    public const string OpenEdgeId = "geometry.open_edges";
    public const string SelfIntersectionId = "geometry.self_intersections";
    public const string NonManifoldId = "geometry.non_manifold_edges";
    public const string WeightToleranceId = "weight.measured_vs_model";

    /// <summary>The date the shipped profiles take effect. Fixed so a build's profiles do not drift with the clock.</summary>
    public static readonly DateTimeOffset EffectiveFrom = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private const string DefaultSource =
        "JJ-JEWEL-CAD starting guidance. Plausible workshop values, published as configurable defaults rather than as a " +
        "standard. Verify against your own process before relying on any limit.";

    /// <summary>
    /// Casting rules for a ring.
    ///
    /// The minimum wall is 0.8 mm below which a cast gold shank tends to short-run at the far side of the mould, and 1.0 mm
    /// is the figure most benches quote for a shank that will be worn daily. Both are stated as defaults, not as physics.
    /// </summary>
    public static ManufacturingProfile CastingRing { get; } = new(
        "jj.profile.casting.ring",
        "Casting - ring",
        1,
        ProfileAuthority.ApplicationDefault,
        ManufacturingWorkflow.Casting,
        "ring",
        new[]
        {
            Wall(WallMinimumId, "Minimum wall thickness", 0.8d,
                "A cast wall thinner than 0.8 mm is prone to short-running at the far side of the mould. Increase the wall, " +
                "or discuss a different casting technique with your caster."),
            Wall(WallRunLengthId, "Minimum length of an under-thickness wall run", 0.4d,
                "Short thin runs often fill; long ones fail. If a thin region is longer than this, thicken it rather than " +
                "relying on a local patch."),
            new(NarrowRegionCountId, 2, "Narrow regions", "wall.narrowRegionCount", null, 50d,
                ValidationSeverity.Warning, ValidationCategory.WallThickness,
                "Many narrow regions suggest the model was not designed around the casting process. Review the wall " +
                "distribution rather than thickening one place at a time.", unit: "count", source: DefaultSource,
                appliesTo: new[] { "ring" }),
            Clearance(StoneClearanceId, 0.15d,
                "Metal between a stone and the nearest surface below 0.15 mm is at risk of being cut through when the seat " +
                "is opened. Move the stone or thicken the metal behind it."),
            Prong(ProngDiameterId, 0.65d),
            Seat(SeatBearingId, 0.05d, SeatCoverageId, 0.05d),
            Shank(ShankWidthId, 1.8d, ShankThicknessId, 1.2d),
            Geometry(OpenEdgeId, SelfIntersectionId, NonManifoldId)
        },
        "JJ-JEWEL-CAD",
        EffectiveFrom,
        isReadOnly: true,
        sourceNote: DefaultSource);

    /// <summary>Casting rules for a pendant, which can carry thinner decorative walls than a shank that takes wear.</summary>
    public static ManufacturingProfile CastingPendant { get; } = new(
        "jj.profile.casting.pendant",
        "Casting - pendant",
        1,
        ProfileAuthority.ApplicationDefault,
        ManufacturingWorkflow.Casting,
        "pendant",
        new[]
        {
            Wall(WallMinimumId, "Minimum wall thickness", 0.7d,
                "A pendant is not subject to the wear a shank is, so a thinner wall can be acceptable, but below 0.7 mm a " +
                "cast wall reliably gives trouble. Thicken it, or confirm the technique with your caster."),
            Wall(WallRunLengthId, "Minimum length of an under-thickness wall run", 0.5d,
                "Thin decorative runs are more forgiving than structural ones. If the run is longer than this, thicken it."),
            Clearance(StoneClearanceId, 0.15d,
                "Increase the metal behind the stone, or move the stone away from the nearest surface."),
            Prong(ProngDiameterId, 0.6d),
            Seat(SeatBearingId, 0.05d, SeatCoverageId, 0.05d),
            Geometry(OpenEdgeId, SelfIntersectionId, NonManifoldId)
        },
        "JJ-JEWEL-CAD",
        EffectiveFrom,
        isReadOnly: true,
        sourceNote: DefaultSource);

    /// <summary>Rules that apply to a setting considered on its own, without the piece it sits in.</summary>
    public static ManufacturingProfile CastingSetting { get; } = new(
        "jj.profile.casting.setting",
        "Casting - setting",
        1,
        ProfileAuthority.ApplicationDefault,
        ManufacturingWorkflow.Casting,
        "setting",
        new[]
        {
            Wall(WallMinimumId, "Minimum wall thickness", 0.5d,
                "A setting head is small and cools quickly, so a thinner wall can cast than on a shank, but below 0.5 mm the " +
                "prongs and bezel tend to be fragile in the finished piece."),
            Clearance(StoneClearanceId, 0.1d,
                "The stone has too little metal between it and the outside of the setting. Thicken the seat or reduce the " +
                "stone's spread."),
            Prong(ProngDiameterId, 0.5d),
            Bezel(BezelWallId, 0.35d),
            Seat(SeatBearingId, 0.03d, SeatCoverageId, 0.05d),
            new(ProngCountId, 1, "Minimum prong count", "setting.prongCount", 3d, null,
                ValidationSeverity.Warning, ValidationCategory.StoneSetting,
                "A prong setting with fewer than three prongs cannot hold a stone flat and will rock. Add prongs, or use a " +
                "bezel if the design cannot carry them.", unit: "count", source: DefaultSource,
                appliesTo: new[] { "setting" }),
            Geometry(OpenEdgeId, SelfIntersectionId, NonManifoldId)
        },
        "JJ-JEWEL-CAD",
        EffectiveFrom,
        isReadOnly: true,
        sourceNote: DefaultSource);

    /// <summary>
    /// CNC rules for a ring: the limits are set by tool radius rather than by metal flow, which is why the numbers differ.
    /// </summary>
    public static ManufacturingProfile CncRing { get; } = new(
        "jj.profile.cnc.ring",
        "CNC - ring",
        1,
        ProfileAuthority.ApplicationDefault,
        ManufacturingWorkflow.Cnc,
        "ring",
        new[]
        {
            Wall(WallMinimumId, "Minimum wall thickness", 0.6d,
                "Clamping and cutting forces on a machined ring need enough section to resist deflection. A thinner wall can " +
                "be machined but will chatter; expect to need a support or a different order of operations."),
            new("cnc.tool_radius", 1, "Minimum internal radius", "cnc.minimumInternalRadius", 0.5d, null,
                ValidationSeverity.Warning, ValidationCategory.WallThickness,
                "An internal corner sharper than the smallest cutter cannot be machined as drawn. Round the corner or accept " +
                "that it will be left as a radius anyway.", source: DefaultSource, appliesTo: new[] { "ring" }),
            Clearance(StoneClearanceId, 0.12d,
                "Machining leaves a tool mark in tight corners, so the clearance a caster needs is not enough for a cutter to " +
                "reach. Increase the gap."),
            Prong(ProngDiameterId, 0.7d),
            Shank(ShankWidthId, 1.8d, ShankThicknessId, 1.2d),
            Geometry(OpenEdgeId, SelfIntersectionId, NonManifoldId)
        },
        "JJ-JEWEL-CAD",
        EffectiveFrom,
        isReadOnly: true,
        sourceNote: DefaultSource);

    /// <summary>Rules for a bangle or bracelet, where a large hollow section governs the wall requirement.</summary>
    public static ManufacturingProfile CastingBangle { get; } = new(
        "jj.profile.casting.bangle",
        "Casting - bangle or bracelet",
        1,
        ProfileAuthority.ApplicationDefault,
        ManufacturingWorkflow.Casting,
        "bangle",
        new[]
        {
            Wall(WallMinimumId, "Minimum wall thickness", 0.9d,
                "A bangle's wall carries the whole hoop load. Below 0.9 mm the piece deforms in wear even if it casts " +
                "cleanly. Thicken the section or reduce the diameter."),
            Wall(WallRunLengthId, "Minimum length of an under-thickness wall run", 0.5d,
                "Thicken the thin run along its whole length rather than at one point."),
            Clearance(StoneClearanceId, 0.15d,
                "Increase the metal behind the stone or move the stone."),
            Prong(ProngDiameterId, 0.65d),
            Seat(SeatBearingId, 0.05d, SeatCoverageId, 0.05d),
            Geometry(OpenEdgeId, SelfIntersectionId, NonManifoldId)
        },
        "JJ-JEWEL-CAD",
        EffectiveFrom,
        isReadOnly: true,
        sourceNote: DefaultSource);

    /// <summary>
    /// Rules that apply to any category.
    ///
    /// This profile exists so that a user who has not chosen a category-specific profile still gets geometry integrity checks
    /// rather than nothing. It checks only what is true of every piece.
    /// </summary>
    public static ManufacturingProfile GeneralIntegrity { get; } = new(
        "jj.profile.general.integrity",
        "General - geometry integrity",
        1,
        ProfileAuthority.ApplicationDefault,
        ManufacturingWorkflow.General,
        "any",
        new[]
        {
            Geometry(OpenEdgeId, SelfIntersectionId, NonManifoldId),
            new(WeightToleranceId, 1, "Measured weight against model estimate", "weight.measuredDeltaFraction", null, 0.05d,
                ValidationSeverity.Warning, ValidationCategory.WeightProduction,
                "A measured weight outside 5 % of the model estimate is worth investigating before the design is repeated. " +
                "A single weighing is not proof of an error either; check the material and the casting first.",
                unit: "fraction", source: DefaultSource)
        },
        "JJ-JEWEL-CAD",
        EffectiveFrom,
        isReadOnly: true,
        sourceNote: DefaultSource);

    /// <summary>Every shipped profile.</summary>
    public static IReadOnlyList<ManufacturingProfile> All { get; } = Array.AsReadOnly(new[]
    {
        CastingRing,
        CastingPendant,
        CastingSetting,
        CastingBangle,
        CncRing,
        GeneralIntegrity
    });

    /// <summary>The shipped profile written for a category and workflow, or null when there is none.</summary>
    public static ManufacturingProfile? ForCategory(string? category, ManufacturingWorkflow? workflow = null)
    {
        if (string.IsNullOrWhiteSpace(category)) return null;
        foreach (var profile in All)
        {
            if (!string.Equals(profile.Category, category.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
            if (workflow.HasValue && profile.Workflow != workflow.Value) continue;
            return profile;
        }
        return null;
    }

    // ---------------------------------------------------------------- rule builders
    // Kept private and named by subject so the tables above read as a specification rather than as constructor soup.

    private static ManufacturingRule Wall(string id, string title, double minimum, string guidance) =>
        new(id, 1, title, "wall.minimumMillimeters", minimum, null,
            ValidationSeverity.Error, ValidationCategory.WallThickness, guidance, source: DefaultSource);

    private static ManufacturingRule Clearance(string id, double minimum, string guidance) =>
        new(id, 1, "Minimum metal around a stone", "clearance.stoneMillimeters", minimum, null,
            ValidationSeverity.Error, ValidationCategory.Clearance, guidance, source: DefaultSource);

    private static ManufacturingRule Prong(string id, double minimum) =>
        new(id, 1, "Minimum prong diameter", "setting.prongDiameterMillimeters", minimum, null,
            ValidationSeverity.Warning, ValidationCategory.StoneSetting,
            "A prong thinner than this bends under normal wear and can be straightened by hand. Enlarge it, or reduce the " +
            "stone if the setting cannot carry a larger prong.", source: DefaultSource);

    private static ManufacturingRule Bezel(string id, double minimum) =>
        new(id, 1, "Minimum bezel wall thickness", "setting.bezelWallMillimeters", minimum, null,
            ValidationSeverity.Warning, ValidationCategory.StoneSetting,
            "A bezel wall thinner than this is difficult to push over the stone without cracking. Thicken it, or change to a " +
            "prong setting.", source: DefaultSource);

    private static ManufacturingRule[] Seat(string bearingId, double bearingMinimum, string coverageId, double coverageMinimum) =>
        new[]
        {
            new(bearingId, 1, "Minimum seat bearing area", "setting.seatBearingSquareMillimeters", bearingMinimum, null,
                ValidationSeverity.Warning, ValidationCategory.StoneSetting,
                "The stone rests on too little metal. Open the seat more carefully or reduce the stone; a small bearing " +
                "concentrates the load and chips the girdle.", unit: "mm\u00b2", source: DefaultSource),
            new(coverageId, 1, "Minimum seat coverage", "setting.seatCoverageFraction", coverageMinimum, null,
                ValidationSeverity.Information, ValidationCategory.StoneSetting,
                "The seat touches only a small part of the stone's girdle. A caster can still make the piece, but seating the " +
                "stone will require care.", unit: "fraction", source: DefaultSource)
        };

    private static ManufacturingRule Shank(string widthId, double widthMinimum, string thicknessId, double thicknessMinimum) =>
        new[]
        {
            new(widthId, 1, "Minimum shank width", "dimension.shankWidthMillimeters", widthMinimum, null,
                ValidationSeverity.Warning, ValidationCategory.Dimensions,
                "A shank narrower than this wears through quickly and cannot be sized reliably. Widen the shank or accept a " +
                "shorter service life.", source: DefaultSource),
            new(thicknessId, 1, "Minimum shank thickness", "dimension.shankThicknessMillimeters", thicknessMinimum, null,
                ValidationSeverity.Warning, ValidationCategory.Dimensions,
                "A shank thinner than this deforms under normal wear. Increase the radial thickness.", source: DefaultSource)
        };

    private static ManufacturingRule[] Geometry(string openEdgeId, string selfIntersectionId, string nonManifoldId) =>
        new[]
        {
            new(openEdgeId, 1, "No open edges", "geometry.openEdgeCount", null, 0d,
                ValidationSeverity.Error, ValidationCategory.GeometryIntegrity,
                "An open body cannot be cast or machined as a solid. Close the surface, or rebuild the body as a solid.",
                unit: "count", source: DefaultSource),
            new(selfIntersectionId, 1, "No self-intersections", "geometry.selfIntersectionCount", null, 0d,
                ValidationSeverity.Error, ValidationCategory.GeometryIntegrity,
                "Self-intersecting geometry cannot be offset or booleaned reliably. Split or rebuild the offending region.",
                unit: "count", source: DefaultSource),
            new(nonManifoldId, 1, "No non-manifold edges", "geometry.nonManifoldEdgeCount", null, 0d,
                ValidationSeverity.Error, ValidationCategory.GeometryIntegrity,
                "An edge shared by more than two faces has no inside and no outside. Repair the topology before manufacturing.",
                unit: "count", source: DefaultSource)
        };
}
