using JJ.JewelCad.Domain.Materials;

namespace JJ.JewelCad.Domain.Rendering;

/// <summary>
/// How one group of stones is lit and placed for a photograph, independent of what the stones are made of.
///
/// <para><b>Why this is separate from the appearance.</b> An appearance says a stone is a ruby with refractive index 1.765 and a red body. These
/// settings say how much of the key light falls on it, how far its own sparkle light sits from it and how hard its shadow is. The same ruby
/// appearance is used for a hero shot and a technical view; only these numbers differ. Keeping them apart is what makes a scene reusable
/// across stones and a stone reusable across scenes.</para>
///
/// <para><b>Why a throw is not offered.</b> A capture renders straight to a camera. There is no way to aim a light at a surface and exclude
/// others from a viewport capture available to this build, so a "throw" control would be a number nothing reads.</para>
///
/// <para><b>What the appearance claim means here.</b> None of these settings change a stone's identity. A sparkle light makes a stone brighter,
/// not better, and a renderer that made one look clearer would be making a quality claim it cannot support. No combination of these settings
/// establishes a stone's authenticity, its quality grade, where it came from, or whether any laboratory has certified it. A photograph is
/// evidence of what was lit, and of nothing else.</para>
/// </summary>
public sealed record GemstoneSceneSettings
{
    public const double MinimumSparkleIntensity = 0d;
    public const double MaximumSparkleIntensity = 3d;
    public const double MinimumShadowIntensity = 0d;
    public const double MaximumShadowIntensity = 1d;

    /// <summary>The component or stone group these settings apply to. Matches a scene override's component id.</summary>
    public string ComponentId { get; }

    /// <summary>The appearance id whose stones these settings light. Recorded so a setting cannot outlive the stone it was made for.</summary>
    public string AppearanceId { get; }

    /// <summary>
    /// How bright the small sparkle source placed for this stone is, as a multiplier on the rig's standard sparkle light.
    ///
    /// Zero means the stone gets no dedicated sparkle source, which is right for an opaque cabochon where a point highlight reads as a
    /// scratch.
    /// </summary>
    public double SparkleIntensity { get; }

    /// <summary>How far the stone's sparkle source sits from the piece's centre, as a multiple of the piece radius. Small for a setting.</summary>
    public double SparkleDistanceMultiplier { get; }

    /// <summary>How hard the stone's own shadow is. A transparent stone throws a caustic, not a shadow, so this stays low for clear stones.</summary>
    public double ShadowIntensity { get; }

    /// <summary>Whether the stone should appear to catch the key light's highlight on its table. Nearly always true; false for a matte bead.</summary>
    public bool ReceivesHighlight { get; }

    /// <summary>A plain explanation of what was chosen and why, shown beside the numbers.</summary>
    public string Note { get; }

    public GemstoneSceneSettings(
        string componentId,
        string appearanceId,
        double sparkleIntensity = 1d,
        double sparkleDistanceMultiplier = 0.55d,
        double shadowIntensity = 0.25d,
        bool receivesHighlight = true,
        string? note = null)
    {
        if ((componentId is null || string.IsNullOrWhiteSpace(componentId)))
            throw new DomainValidationException("Gemstone settings need a component id.", nameof(componentId));

        ComponentId = componentId.Trim();

        if ((appearanceId is null || string.IsNullOrWhiteSpace(appearanceId)))
            throw new DomainValidationException("Gemstone settings need an appearance id.", nameof(appearanceId));

        AppearanceId = appearanceId.Trim();

        if (double.IsNaN(sparkleIntensity) || sparkleIntensity < MinimumSparkleIntensity || sparkleIntensity > MaximumSparkleIntensity)
            throw new DomainValidationException(
                $"A sparkle intensity must be within [{MinimumSparkleIntensity}, {MaximumSparkleIntensity}].",
                nameof(sparkleIntensity));

        if (double.IsNaN(sparkleDistanceMultiplier) || sparkleDistanceMultiplier < 0.1d || sparkleDistanceMultiplier > 4d)
            throw new DomainValidationException(
                "A sparkle distance must be between 0.1 and 4 times the piece radius.",
                nameof(sparkleDistanceMultiplier));

        if (double.IsNaN(shadowIntensity) || shadowIntensity < MinimumShadowIntensity || shadowIntensity > MaximumShadowIntensity)
            throw new DomainValidationException(
                $"A shadow intensity must be within [{MinimumShadowIntensity}, {MaximumShadowIntensity}].",
                nameof(shadowIntensity));

        SparkleIntensity = sparkleIntensity;
        SparkleDistanceMultiplier = sparkleDistanceMultiplier;
        ShadowIntensity = shadowIntensity;
        ReceivesHighlight = receivesHighlight;
        Note = (note is null || string.IsNullOrWhiteSpace(note)) ? string.Empty : note.Trim();
    }

    /// <summary>
    /// Checks that the appearance this setting names is a gemstone.
    ///
    /// Called by the scene when it is built rather than at construction, because a scene may be constructed by a deserialiser that cannot run
    /// catalogue lookups. A setting that names a metal is refused here, with the name of the metal, rather than quietly lighting a ring band
    /// as though it were a stone.
    /// </summary>
    public void ValidateAgainstCatalogue()
    {
        var appearance = MaterialAppearanceCatalogue.CreateDefault().LatestVersionOf(AppearanceId)
            ?? throw new DomainValidationException(
                $"Gemstone settings name the appearance '{AppearanceId}', which does not exist in this installation.",
                nameof(AppearanceId));

        if (appearance.Category != MaterialCategory.Gemstone)
            throw new DomainValidationException(
                $"Gemstone settings name '{appearance.Name}', which is a {appearance.Category.ToString().ToLowerInvariant()} appearance, " +
                "not a stone. A metal does not need a sparkle source.",
                nameof(AppearanceId));
    }

    public GemstoneSceneSettings WithSparkle(double intensity) =>
        new(ComponentId, AppearanceId, intensity, SparkleDistanceMultiplier, ShadowIntensity, ReceivesHighlight, Note);

    public GemstoneSceneSettings WithShadow(double intensity) =>
        new(ComponentId, AppearanceId, SparkleIntensity, SparkleDistanceMultiplier, intensity, ReceivesHighlight, Note);
}

/// <summary>
/// The recommended stone lighting for each kind of stone the catalogue ships, worked out once so a scene does not have to guess.
///
/// <para><b>Why recommendations live in code rather than in a document.</b> A scene that says "sparkle 1.4, shadow 0.1" is only useful if the
/// reason is available where the number is. These are the starting points a jeweller's photographer uses: a brilliant needs a small hard source
/// close to it, an opaque stone needs a broad soft one, and a pearl needs neither because its lustre is not a specular highlight.</para>
///
/// <para><b>The recommendations are photographic, not grading.</b> Nothing here says a stone is good. A better-lit ruby is a better photograph
/// of a ruby.</para>
/// </summary>
public static class GemstoneSceneRecommendations
{
    /// <summary>
    /// Settings for a stone group.
    ///
    /// A stone whose appearance is not a gemstone is refused by name rather than defaulted, because a default would silently light a metal as
    /// though it were a stone and the picture would be wrong in a way nobody could see was wrong.
    /// </summary>
    public static GemstoneSceneSettings For(string componentId, string appearanceId)
    {
        var appearance = MaterialAppearanceCatalogue.CreateDefault().LatestVersionOf(appearanceId)
            ?? throw new DomainValidationException(
                $"No appearance has the id '{appearanceId}'.", nameof(appearanceId));

        if (appearance.Category != MaterialCategory.Gemstone)
            throw new DomainValidationException(
                $"'{appearance.Name}' is not a stone, so it has no stone lighting recommendation.",
                nameof(appearanceId));

        return appearance.Id switch
        {
            GemstoneAppearances.DiamondId or GemstoneAppearances.DiamondWarmId => new GemstoneSceneSettings(
                componentId, appearanceId,
                sparkleIntensity: 1.45d, sparkleDistanceMultiplier: 0.4d, shadowIntensity: 0.08d,
                receivesHighlight: true,
                note: "A brilliant is lit to show its internal image: a small, hard sparkle source close to the stone, set against a darker " +
                      "surround than the metal so the stone's contrast is higher than the band's. The shadow is kept very low because a clear " +
                      "stone throws a caustic, not a shadow, and a strong cast shadow would read as a dark stone."),

            GemstoneAppearances.RubyId or GemstoneAppearances.RubyDeepId or
            GemstoneAppearances.SapphireId or GemstoneAppearances.SapphireFancyYellowId => new GemstoneSceneSettings(
                componentId, appearanceId,
                sparkleIntensity: 1.2d, sparkleDistanceMultiplier: 0.5d, shadowIntensity: 0.3d,
                receivesHighlight: true,
                note: "Corundum reads through its body colour, so it takes a broader, slightly warmer key than a brilliant and a visible " +
                      "shadow. The sparkle light is small enough to give a crisp highlight on the table but not so close that it blows out " +
                      "the centre of the stone."),

            GemstoneAppearances.EmeraldId or GemstoneAppearances.TourmalineGreenId or GemstoneAppearances.AquamarineId => new GemstoneSceneSettings(
                componentId, appearanceId,
                sparkleIntensity: 0.95d, sparkleDistanceMultiplier: 0.65d, shadowIntensity: 0.25d,
                receivesHighlight: true,
                note: "A green or blue-green beryl is photographed softer than corundum: a lower sparkle and a more distant source keep the " +
                      "body colour readable instead of mirroring the studio. A hard highlight on an emerald is often a flaw visible in the " +
                      "stone, so a company photographing one wants it soft."),

            GemstoneAppearances.AmethystId or GemstoneAppearances.TopazBlueId or GemstoneAppearances.GarnetId => new GemstoneSceneSettings(
                componentId, appearanceId,
                sparkleIntensity: 1.0d, sparkleDistanceMultiplier: 0.6d, shadowIntensity: 0.35d,
                receivesHighlight: true,
                note: "Quartz and topaz are lit like the general case: a medium sparkle and a visible shadow. A garnet's very dark body takes " +
                      "the same lighting but reads nearly black in the shadow side, which is accurate and should not be lightened away."),

            GemstoneAppearances.OpalWhiteId or GemstoneAppearances.PearlWhiteId or GemstoneAppearances.TurquoiseId => new GemstoneSceneSettings(
                componentId, appearanceId,
                sparkleIntensity: 0d, sparkleDistanceMultiplier: 1.2d, shadowIntensity: 0.4d,
                receivesHighlight: false,
                note: "An opaque or semi-opaque stone is lit by the rig's soft sources only, with no dedicated sparkle point. A point highlight " +
                      "on a pearl or an opal reads as a scratch, and on turquoise as a glazed surface. Lit this way the stone shows its body " +
                      "colour and its mass, which is what those stones have."),

            _ => new GemstoneSceneSettings(
                componentId, appearanceId,
                sparkleIntensity: 1.1d, sparkleDistanceMultiplier: 0.55d, shadowIntensity: 0.25d,
                receivesHighlight: true,
                note: "A stone with no specific recommendation takes the general setting: enough sparkle to show its facets, a light shadow " +
                      "and a highlight. It is a starting point to adjust, not a considered choice for this material.")
        };
    }
}
