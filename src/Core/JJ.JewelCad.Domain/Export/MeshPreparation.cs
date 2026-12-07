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
/// The mesh-generation settings, in the three terms a casting or print service actually specifies.
///
/// <para><b>A correction worth recording.</b> An earlier pass of this work concluded from Rhino's <i>Python</i> binding documentation that the SDK had
/// no chord-height and no maximum-edge-length control. That was wrong, and wrong in the direction that matters: it would have shipped a UI telling a
/// jeweller their service's requirement could not be met. Reading the C# source settled it. <c>MeshingParameters</c> exposes</para>
///
/// <list type="bullet">
/// <item><c>Tolerance</c> — documented as "the maximum allowed edge deviation, measured between the center of the mesh edge and the surface". That
/// <i>is</i> chord height.</item>
/// <item><c>RefineAngleInDegrees</c> — the angle tolerance, in the unit a service quotes it in, alongside a radians version.</item>
/// <item><c>MaximumEdgeLength</c> — the maximum edge length, directly.</item>
/// </list>
///
/// <para>So all three requirements the brief names are settable, and the presets set them by those names. The Python-style documentation is a partial
/// surface and should not be read as the whole of RhinoCommon.</para>
///
/// <para><b>What the numbers mean for a jeweller.</b> At jewellery scale a 0.01 mm chord height is fine and 0.1 mm will visibly facet a band, because
/// a band is only around half a millimetre thick at the shank. The presets are chosen against that scale rather than in the abstract.</para>
/// </summary>
public sealed record MeshPreparationSettings
{
    public const double MinimumChordHeightMm = 0.001d;
    public const double MaximumChordHeightMm = 2d;
    public const double MinimumAllowedEdgeLengthMm = 0d;
    public const double MaximumAllowedEdgeLengthMm = 100d;
    public const double MinimumAngleToleranceDegrees = 1d;
    public const double MaximumAngleToleranceDegrees = 180d;
    public const double MinimumGridAmplification = 1d;
    public const double MaximumGridAmplification = 8d;

    public MeshDensityPreset Preset { get; }

    /// <summary>
    /// The chord height: how far the mesh may sit from the true surface, in millimetres.
    ///
    /// This is Rhino's <c>MeshingParameters.Tolerance</c>, which measures the gap at the middle of a mesh edge. It is the number a casting service
    /// means when it asks for a surface deviation.
    /// </summary>
    public double ChordHeightMm { get; }

    /// <summary>
    /// The angle tolerance: how much surface curvature one mesh face may span, in degrees. Lower is finer. Rhino's default is 20°.
    /// </summary>
    public double AngleToleranceDegrees { get; }

    /// <summary>
    /// The longest a mesh edge may be, in millimetres. Zero leaves Rhino's own default.
    ///
    /// Worth setting for a flat plane, where chord height alone would let a single enormous triangle cover the whole face — fine geometrically, and
    /// awkward for a printer whose tessellation then has to cope with an edge longer than the part.
    /// </summary>
    public double MaximumEdgeLengthMm { get; }

    /// <summary>Edges shorter than this are collapsed, in millimetres. Zero leaves Rhino's own default.</summary>
    public double MinimumEdgeLengthMm { get; }

    /// <summary>Grid density multiplier. Rhino's own is 1.</summary>
    public double GridAmplification { get; }

    /// <summary>Whether Rhino should run its closed-object post-process, which improves a watertight result.</summary>
    public bool ClosedObjectPostProcess { get; }

    /// <summary>Whether to compute curvature, which improves quality at the cost of time.</summary>
    public bool ComputeCurvature { get; }

    /// <summary>
    /// The honest limits of these settings.
    ///
    /// <para>They control tessellation. They do not make a model printable, and no combination of them will close a hole in the source solid or fix a
    /// self-intersection — those are properties of the geometry, and the validation report says so separately.</para>
    /// </summary>
    public const string Limitation =
        "These settings control how finely Rhino tessellates a surface. A finer mesh does not make a design printable: it cannot close a hole, " +
        "remove a self-intersection or make a thin wall thicker. Those are checked separately and reported as they are found.";

    private MeshPreparationSettings(
        MeshDensityPreset preset,
        double chordHeightMm,
        double angleToleranceDegrees,
        double maximumEdgeLengthMm,
        double minimumEdgeLengthMm,
        double gridAmplification,
        bool closedObjectPostProcess,
        bool computeCurvature)
    {
        Preset = preset;
        ChordHeightMm = chordHeightMm;
        AngleToleranceDegrees = angleToleranceDegrees;
        MaximumEdgeLengthMm = maximumEdgeLengthMm;
        MinimumEdgeLengthMm = minimumEdgeLengthMm;
        GridAmplification = gridAmplification;
        ClosedObjectPostProcess = closedObjectPostProcess;
        ComputeCurvature = computeCurvature;
    }

    public static MeshPreparationSettings Create(
        MeshDensityPreset preset,
        double chordHeightMm,
        double angleToleranceDegrees = 20d,
        double maximumEdgeLengthMm = 0d,
        double minimumEdgeLengthMm = 0d,
        double gridAmplification = 1d,
        bool closedObjectPostProcess = true,
        bool computeCurvature = true)
    {
        if (!Enum.IsDefined(typeof(MeshDensityPreset), preset))
            throw new DomainValidationException("The mesh density preset is unsupported.", nameof(preset));

        RequireRange(chordHeightMm, MinimumChordHeightMm, MaximumChordHeightMm, nameof(chordHeightMm), "a chord height");
        RequireRange(angleToleranceDegrees, MinimumAngleToleranceDegrees, MaximumAngleToleranceDegrees,
            nameof(angleToleranceDegrees), "an angle tolerance");
        RequireRange(maximumEdgeLengthMm, MinimumAllowedEdgeLengthMm, MaximumAllowedEdgeLengthMm, nameof(maximumEdgeLengthMm), "a maximum edge length");
        RequireRange(minimumEdgeLengthMm, MinimumAllowedEdgeLengthMm, MaximumAllowedEdgeLengthMm, nameof(minimumEdgeLengthMm), "a minimum edge length");
        RequireRange(gridAmplification, MinimumGridAmplification, MaximumGridAmplification,
            nameof(gridAmplification), "a grid amplification");

        // A minimum above the maximum would tell Rhino to collapse edges it was also told to preserve. That is a contradiction rather than a
        // preference, and it is refused with both numbers named so the user can see which one to change.
        if (maximumEdgeLengthMm > 0d && minimumEdgeLengthMm > maximumEdgeLengthMm)
            throw new DomainValidationException(
                $"The minimum edge length ({minimumEdgeLengthMm:0.###} mm) is above the maximum ({maximumEdgeLengthMm:0.###} mm). " +
                "No edge could satisfy both.",
                nameof(minimumEdgeLengthMm));

        return new MeshPreparationSettings(
            preset, chordHeightMm, angleToleranceDegrees, maximumEdgeLengthMm, minimumEdgeLengthMm, gridAmplification,
            closedObjectPostProcess, computeCurvature);
    }

    /// <summary>
    /// The preset's settings.
    ///
    /// <para>The chord heights are chosen against jewellery scale. A ring band is around 0.5 mm thick at the shank and its surface curvature is tight,
    /// so 0.05 mm is already coarse enough to see on a highlight and 0.01 mm is where the facets stop showing. Draft exists to check shape — it is not
    /// a print setting, and the report says so.</para>
    /// </summary>
    public static MeshPreparationSettings ForPreset(MeshDensityPreset preset) => preset switch
    {
        MeshDensityPreset.Draft => Create(preset, chordHeightMm: 0.10d, angleToleranceDegrees: 35d, computeCurvature: false),

        MeshDensityPreset.Standard => Create(preset, chordHeightMm: 0.02d, angleToleranceDegrees: 20d),

        // High also caps the edge length. At 0.005 mm chord height a flat face would otherwise be one triangle, and some services reject a
        // tessellation with edges longer than the part.
        MeshDensityPreset.High => Create(preset, chordHeightMm: 0.005d, angleToleranceDegrees: 12d,
            maximumEdgeLengthMm: 1.0d, gridAmplification: 2d),

        _ => throw new DomainValidationException(
            "A custom mesh cannot be built from a preset. Set the chord height and angle tolerance explicitly.",
            nameof(preset))
    };

    /// <summary>A settings object that has been edited away from its preset.</summary>
    public MeshPreparationSettings WithChordHeight(double chordHeightMm, double angleToleranceDegrees) =>
        Create(MeshDensityPreset.Custom, chordHeightMm, angleToleranceDegrees, MaximumEdgeLengthMm, MinimumEdgeLengthMm,
            GridAmplification, ClosedObjectPostProcess, ComputeCurvature);

    /// <summary>Whether these numbers are fine enough to be offered as a print setting rather than a preview.</summary>
    public bool IsSuitableForPrinting => Preset != MeshDensityPreset.Draft && ChordHeightMm <= 0.05d;

    /// <summary>A sentence a report or a package manifest can carry.</summary>
    public string Description =>
        $"{Preset} mesh: {ChordHeightMm:0.####} mm chord height, {AngleToleranceDegrees:0.#}° angle tolerance" +
        (MaximumEdgeLengthMm > 0d ? $", {MaximumEdgeLengthMm:0.###} mm maximum edge" : string.Empty) +
        (MinimumEdgeLengthMm > 0d ? $", {MinimumEdgeLengthMm:0.####} mm minimum edge" : string.Empty) +
        (GridAmplification > 1d ? $", {GridAmplification:0.#}× grid" : string.Empty) + ".";

    private static void RequireRange(double value, double minimum, double maximum, string name, string what)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value < minimum || value > maximum)
            throw new DomainValidationException(
                $"{char.ToUpperInvariant(what[0])}{what.Substring(1)} must be within [{minimum:0.####}, {maximum:0.###}].", name);
    }
}
