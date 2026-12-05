namespace JJ.JewelCad.Domain.Export;

/// <summary>The three mesh densities a jeweller actually chooses between.</summary>
public enum MeshDensityPreset
{
    /// <summary>Fast, coarse. For checking the shape before committing to a long mesh.</summary>
    Draft = 0,

    /// <summary>The default: fine enough for a typical casting service at jewellery scale.</summary>
    Standard = 1,

    /// <summary>For a large casting or a service that asks for a very fine mesh. Slow.</summary>
    High = 2,

    /// <summary>The user set the numbers themselves.</summary>
    Custom = 3
}

/// <summary>
/// The mesh-generation settings, expressed in the members Rhino actually exposes.
///
/// <para><b>Why these three numbers and not chord height.</b> The brief asks for chord height, angle tolerance and maximum edge length. The published
/// <c>MeshingParameters</c> surface has <c>Tolerance</c>, <c>MinimumEdgeLength</c>, <c>RefineAngle</c>, <c>GridAmplification</c> and
/// <c>RelativeTolerance</c> — but no member named chord height, and none named maximum edge length. Rather than invent a control that sets nothing,
/// this type is built from the members that exist, and <see cref="Limitation"/> says which requested controls the SDK does not expose.</para>
///
/// <para><b>What the numbers mean for a jeweller.</b> Tolerance is how far the mesh may deviate from the true surface, in millimetres. At jewellery
/// scale a 0.01 mm tolerance is fine and a 0.1 mm tolerance will visibly facet a band. The presets are chosen against that scale rather than in the
/// abstract.</para>
/// </summary>
public sealed record MeshPreparationSettings
{
    public const double MinimumToleranceMm = 0.001d;
    public const double MaximumToleranceMm = 2d;
    public const double MinimumEdgeLengthMm = 0d;
    public const double MaximumEdgeLengthMm = 10d;
    public const double MinimumRefineAngleDegrees = 0d;
    public const double MaximumRefineAngleDegrees = 180d;
    public const double MinimumGridAmplification = 1d;
    public const double MaximumGridAmplification = 8d;

    public MeshDensityPreset Preset { get; }

    /// <summary>The maximum distance between the mesh and the true surface, in millimetres.</summary>
    public double ToleranceMm { get; }

    /// <summary>Edges shorter than this are collapsed, in millimetres. Zero leaves Rhino's own default.</summary>
    public double MinimumEdgeLengthMm { get; }

    /// <summary>How many degrees of surface curvature one mesh face may span. Lower is finer.</summary>
    public double RefineAngleDegrees { get; }

    /// <summary>Grid density multiplier. Rhino's own is 1.</summary>
    public double GridAmplification { get; }

    /// <summary>Whether Rhino should run its closed-object post-process, which improves a watertight result.</summary>
    public bool ClosedObjectPostProcess { get; }

    /// <summary>Whether to compute curvature, which improves quality at the cost of time.</summary>
    public bool ComputeCurvature { get; }

    /// <summary>What this build cannot set, stated where the numbers are so a user is not left assuming they can.</summary>
    public const string Limitation =
        "Rhino's published meshing parameters have no maximum-edge-length or chord-height member. Density is controlled by the surface " +
        "tolerance, the minimum edge length and the refine angle, which is what the presets set. A service that asks for a specific chord " +
        "height should be matched by lowering the tolerance to that value.";

    private MeshPreparationSettings(
        MeshDensityPreset preset,
        double toleranceMm,
        double minimumEdgeLengthMm,
        double refineAngleDegrees,
        double gridAmplification,
        bool closedObjectPostProcess,
        bool computeCurvature)
    {
        Preset = preset;
        ToleranceMm = toleranceMm;
        MinimumEdgeLengthMm = minimumEdgeLengthMm;
        RefineAngleDegrees = refineAngleDegrees;
        GridAmplification = gridAmplification;
        ClosedObjectPostProcess = closedObjectPostProcess;
        ComputeCurvature = computeCurvature;
    }

    public static MeshPreparationSettings Create(
        MeshDensityPreset preset,
        double toleranceMm,
        double minimumEdgeLengthMm = 0d,
        double refineAngleDegrees = 20d,
        double gridAmplification = 1d,
        bool closedObjectPostProcess = true,
        bool computeCurvature = true)
    {
        if (!Enum.IsDefined(typeof(MeshDensityPreset), preset))
            throw new DomainValidationException("The mesh density preset is unsupported.", nameof(preset));

        RequireRange(toleranceMm, MinimumToleranceMm, MaximumToleranceMm, nameof(toleranceMm), "a tolerance");
        RequireRange(minimumEdgeLengthMm, MinimumEdgeLengthMm, MaximumEdgeLengthMm, nameof(minimumEdgeLengthMm), "a minimum edge length");
        RequireRange(refineAngleDegrees, MinimumRefineAngleDegrees, MaximumRefineAngleDegrees, nameof(refineAngleDegrees), "a refine angle");
        RequireRange(gridAmplification, MinimumGridAmplification, MaximumGridAmplification, nameof(gridAmplification), "a grid amplification");

        // A minimum edge length larger than the tolerance would collapse geometry the tolerance was tightened to preserve. That is a
        // contradiction rather than a preference, so it is refused with both numbers named.
        if (minimumEdgeLengthMm > 0d && minimumEdgeLengthMm > toleranceMm * 10d)
            throw new DomainValidationException(
                $"A minimum edge length of {minimumEdgeLengthMm:0.###} mm is more than ten times the {toleranceMm:0.###} mm tolerance. " +
                "The mesh would discard exactly the detail the tolerance was set to keep.",
                nameof(minimumEdgeLengthMm));

        return new MeshPreparationSettings(
            preset, toleranceMm, minimumEdgeLengthMm, refineAngleDegrees, gridAmplification,
            closedObjectPostProcess, computeCurvature);
    }

    /// <summary>
    /// The preset's settings.
    ///
    /// <para>The tolerance values are chosen against jewellery scale. A ring band is around 0.5 mm thick at the shank and its surface curvature is
    /// tight, so 0.05 mm is already coarse enough to see on a highlight and 0.01 mm is the point where the facets stop showing. Draft exists to
    /// check shape, not to print from.</para>
    /// </summary>
    public static MeshPreparationSettings ForPreset(MeshDensityPreset preset) => preset switch
    {
        MeshDensityPreset.Draft => Create(preset, toleranceMm: 0.10d, refineAngleDegrees: 35d, computeCurvature: false),
        MeshDensityPreset.Standard => Create(preset, toleranceMm: 0.02d, refineAngleDegrees: 20d),
        MeshDensityPreset.High => Create(preset, toleranceMm: 0.005d, refineAngleDegrees: 12d, gridAmplification: 2d),
        _ => throw new DomainValidationException(
            "A custom mesh cannot be built from a preset. Set the tolerance and refine angle explicitly.",
            nameof(preset))
    };

    /// <summary>A settings object that has been edited away from its preset.</summary>
    public MeshPreparationSettings WithTolerance(double toleranceMm, double refineAngleDegrees) =>
        Create(MeshDensityPreset.Custom, toleranceMm, MinimumEdgeLengthMm, refineAngleDegrees, GridAmplification,
            ClosedObjectPostProcess, ComputeCurvature);

    /// <summary>A sentence a report or a package manifest can carry.</summary>
    public string Description =>
        $"{Preset} mesh: {ToleranceMm:0.###} mm surface tolerance, {RefineAngleDegrees:0}° refine angle" +
        (MinimumEdgeLengthMm > 0d ? $", {MinimumEdgeLengthMm:0.###} mm minimum edge" : string.Empty) +
        (GridAmplification > 1d ? $", {GridAmplification:0.#}× grid" : string.Empty) + ".";

    private static void RequireRange(double value, double minimum, double maximum, string name, string what)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value < minimum || value > maximum)
            throw new DomainValidationException(
                $"{char.ToUpperInvariant(what[0])}{what[1..]} must be within [{minimum:0.###}, {maximum:0.###}].", name);
    }
}
