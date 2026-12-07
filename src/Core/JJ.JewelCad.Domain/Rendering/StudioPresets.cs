using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Rendering;

/// <summary>
/// The shipped studio rigs and environments.
///
/// <para><b>Why a preset library rather than a blank rig.</b> Lighting jewellery well is a craft with a small number of reliable answers.
/// A polished gold band needs a broad soft key and a strip to draw a highlight along the shank; a diamond needs a dark surround so the
/// facets have contrast against something, plus a small sparkle source. These are the answers, encoded, with the reasoning beside each so a
/// user can change one deliberately rather than by trial.</para>
///
/// <para><b>What a preset is not.</b> A preset is not a physical measurement. The intensity numbers are relative and the colours are
/// chosen for how the metal will read, not computed from a light meter. Every preset says so in its own note, which is what keeps a
/// visual choice from being mistaken for a specification.</para>
/// </summary>
public static class StudioPresets
{
    public const string GoldRingId = "jj.studio.gold.ring";
    public const string DiamondRingId = "jj.studio.diamond.ring";
    public const string EngagementRingId = "jj.studio.engagement";
    public const string EarringsId = "jj.studio.earrings";
    public const string PendantId = "jj.studio.pendant";
    public const string NecklaceId = "jj.studio.necklace";
    public const string BraceletId = "jj.studio.bracelet";
    public const string BangleId = "jj.studio.bangle";
    public const string KadaId = "jj.studio.kada";

    public const string CatalogueWhiteId = "jj.env.catalogue.white";
    public const string BlackVelvetId = "jj.env.black.velvet";
    public const string GreySeamlessId = "jj.env.grey.seamless";
    public const string LuxuryGradientId = "jj.env.luxury.gradient";
    public const string MarbleFloorId = "jj.env.marble";
    public const string ReflectiveBlackId = "jj.env.reflective.black";

    /// <summary>Every shipped rig, in the order a scene browser should list them.</summary>
    public static IReadOnlyList<StudioRig> AllRigs { get; } = Array.AsReadOnly(new[]
    {
        // ---- gold rings: the shank is a long curved mirror, so a strip light along its axis is what makes it read as metal rather than
        // as a yellow tube. The key is broad and slightly above so the top of the band catches light and the sides fall away.
        StudioRig.Create(
            GoldRingId, "Gold ring", PresentationCategory.Ring,
            new[]
            {
                StudioLightDefinition.Create("key", "Key softbox", StudioLightKind.Softbox, StudioLightPurpose.Key,
                    intensity: 1.6d, colour: AppearanceColourRef.Warm, azimuthDegrees: 30d, elevationDegrees: 45d,
                    distanceMultiplier: 2.2d, sizeMultiplier: 1.1d, castsShadow: true, shadowIntensity: 0.45d),
                StudioLightDefinition.Create("strip", "Shank strip", StudioLightKind.Strip, StudioLightPurpose.Rim,
                    intensity: 1.1d, colour: AppearanceColourRef.Warm, azimuthDegrees: 200d, elevationDegrees: 15d,
                    distanceMultiplier: 2.5d, sizeMultiplier: 1.6d, castsShadow: false),
                StudioLightDefinition.Create("fill", "Fill", StudioLightKind.AreaLight, StudioLightPurpose.Fill,
                    intensity: 0.45d, colour: AppearanceColourRef.Daylight, azimuthDegrees: 120d, elevationDegrees: 25d,
                    distanceMultiplier: 3d, sizeMultiplier: 1.4d, castsShadow: false),
                StudioLightDefinition.Create("sparkle", "Gem sparkle", StudioLightKind.Point, StudioLightPurpose.Sparkle,
                    intensity: 1.2d, colour: AppearanceColourRef.White, azimuthDegrees: 45d, elevationDegrees: 70d,
                    distanceMultiplier: 2.5d, sizeMultiplier: 0.2d, castsShadow: false)
            },
            CatalogueWhiteId,
            "A broad warm key with a strip light along the shank and a small sparkle source. The strip is what draws the long highlight " +
            "that makes polished gold read as polished gold rather than as a flat colour."),

        // ---- diamond rings: the facets need contrast. A dark surround with a narrow bright source gives each facet an edge; an even rig
        // makes a brilliant look like a piece of glass.
        StudioRig.Create(
            DiamondRingId, "Diamond ring", PresentationCategory.Ring,
            new[]
            {
                StudioLightDefinition.Create("key", "Key softbox", StudioLightKind.Softbox, StudioLightPurpose.Key,
                    intensity: 1.2d, colour: AppearanceColourRef.Cool, azimuthDegrees: 20d, elevationDegrees: 50d,
                    distanceMultiplier: 2d, sizeMultiplier: 0.9d, castsShadow: true, shadowIntensity: 0.4d),
                StudioLightDefinition.Create("sparkle-a", "Sparkle A", StudioLightKind.Point, StudioLightPurpose.Sparkle,
                    intensity: 1.8d, colour: AppearanceColourRef.White, azimuthDegrees: 70d, elevationDegrees: 60d,
                    distanceMultiplier: 2.2d, sizeMultiplier: 0.15d, castsShadow: false),
                StudioLightDefinition.Create("sparkle-b", "Sparkle B", StudioLightKind.Point, StudioLightPurpose.Sparkle,
                    intensity: 1.4d, colour: AppearanceColourRef.White, azimuthDegrees: 300d, elevationDegrees: 45d,
                    distanceMultiplier: 2.2d, sizeMultiplier: 0.15d, castsShadow: false),
                StudioLightDefinition.Create("fill", "Cool fill", StudioLightKind.AreaLight, StudioLightPurpose.Fill,
                    intensity: 0.3d, colour: AppearanceColourRef.Cool, azimuthDegrees: 150d, elevationDegrees: 20d,
                    distanceMultiplier: 3d, sizeMultiplier: 1.2d, castsShadow: false)
            },
            BlackVelvetId,
            "Two small sparkle sources against a dark surround. A brilliant stone shows its fire through contrast; an evenly lit stone shows " +
            "none, which is why a diamond photographed under a flat rig looks like cut glass."),

        // ---- engagement rings: the diamond rig with a wider, softer key so the band sells alongside the stone.
        StudioRig.Create(
            EngagementRingId, "Engagement ring", PresentationCategory.EngagementRing,
            new[]
            {
                StudioLightDefinition.Create("key", "Broad key", StudioLightKind.Softbox, StudioLightPurpose.Key,
                    intensity: 1.3d, colour: AppearanceColourRef.Daylight, azimuthDegrees: 25d, elevationDegrees: 48d,
                    distanceMultiplier: 2.2d, sizeMultiplier: 1.3d, castsShadow: true, shadowIntensity: 0.42d),
                StudioLightDefinition.Create("sparkle", "Stone sparkle", StudioLightKind.Point, StudioLightPurpose.Sparkle,
                    intensity: 1.6d, colour: AppearanceColourRef.White, azimuthDegrees: 60d, elevationDegrees: 55d,
                    distanceMultiplier: 2.2d, sizeMultiplier: 0.15d, castsShadow: false),
                StudioLightDefinition.Create("strip", "Band strip", StudioLightKind.Strip, StudioLightPurpose.Rim,
                    intensity: 0.9d, colour: AppearanceColourRef.Daylight, azimuthDegrees: 210d, elevationDegrees: 12d,
                    distanceMultiplier: 2.6d, sizeMultiplier: 1.5d, castsShadow: false),
                StudioLightDefinition.Create("fill", "Fill", StudioLightKind.AreaLight, StudioLightPurpose.Fill,
                    intensity: 0.5d, colour: AppearanceColourRef.Cool, azimuthDegrees: 130d, elevationDegrees: 22d,
                    distanceMultiplier: 3d, sizeMultiplier: 1.4d, castsShadow: false)
            },
            LuxuryGradientId,
            "A broad key so the band is not sacrificed to the stone, one sparkle source for the centre, and a strip along the band. The " +
            "wider key is the difference between a hero stone shot and a ring shot."),

        // ---- earrings are a pair, so the rig has to light both without one falling into the other's shadow.
        StudioRig.Create(
            EarringsId, "Earring pair", PresentationCategory.Earrings,
            new[]
            {
                StudioLightDefinition.Create("key", "Paired key", StudioLightKind.Softbox, StudioLightPurpose.Key,
                    intensity: 1.4d, colour: AppearanceColourRef.Daylight, azimuthDegrees: 0d, elevationDegrees: 40d,
                    distanceMultiplier: 2.4d, sizeMultiplier: 1.6d, castsShadow: true, shadowIntensity: 0.35d),
                StudioLightDefinition.Create("rim", "Twin rim", StudioLightKind.Strip, StudioLightPurpose.Rim,
                    intensity: 0.9d, colour: AppearanceColourRef.Warm, azimuthDegrees: 180d, elevationDegrees: 20d,
                    distanceMultiplier: 2.6d, sizeMultiplier: 1.8d, castsShadow: false),
                StudioLightDefinition.Create("fill", "Even fill", StudioLightKind.AreaLight, StudioLightPurpose.Fill,
                    intensity: 0.6d, colour: AppearanceColourRef.Daylight, azimuthDegrees: 90d, elevationDegrees: 30d,
                    distanceMultiplier: 3d, sizeMultiplier: 1.5d, castsShadow: false),
                StudioLightDefinition.Create("sparkle", "Sparkle", StudioLightKind.Point, StudioLightPurpose.Sparkle,
                    intensity: 1.1d, colour: AppearanceColourRef.White, azimuthDegrees: 320d, elevationDegrees: 60d,
                    distanceMultiplier: 2.3d, sizeMultiplier: 0.18d, castsShadow: false)
            },
            CatalogueWhiteId,
            "A wide frontal key and an even fill, because a pair has to be lit as a pair. Two narrow keys would leave one earring in the " +
            "other's shadow, which is the classic error in a pair shot."),

        // ---- pendants hang, so a light from below is what separates the drop from the background.
        StudioRig.Create(
            PendantId, "Pendant", PresentationCategory.Pendant,
            new[]
            {
                StudioLightDefinition.Create("key", "Key softbox", StudioLightKind.Softbox, StudioLightPurpose.Key,
                    intensity: 1.5d, colour: AppearanceColourRef.Daylight, azimuthDegrees: 30d, elevationDegrees: 40d,
                    distanceMultiplier: 2.2d, sizeMultiplier: 1.2d, castsShadow: true, shadowIntensity: 0.4d),
                StudioLightDefinition.Create("under", "Underside bounce", StudioLightKind.AreaLight, StudioLightPurpose.Fill,
                    intensity: 0.55d, colour: AppearanceColourRef.Warm, azimuthDegrees: 30d, elevationDegrees: -35d,
                    distanceMultiplier: 2.8d, sizeMultiplier: 1.3d, castsShadow: false),
                StudioLightDefinition.Create("background", "Backdrop wash", StudioLightKind.Softbox, StudioLightPurpose.Background,
                    intensity: 0.8d, colour: AppearanceColourRef.White, azimuthDegrees: 180d, elevationDegrees: 30d,
                    distanceMultiplier: 3.5d, sizeMultiplier: 2d, castsShadow: false),
                StudioLightDefinition.Create("sparkle", "Stone sparkle", StudioLightKind.Point, StudioLightPurpose.Sparkle,
                    intensity: 1.3d, colour: AppearanceColourRef.White, azimuthDegrees: 50d, elevationDegrees: 65d,
                    distanceMultiplier: 2.4d, sizeMultiplier: 0.16d, castsShadow: false)
            },
            GreySeamlessId,
            "A key from above and a bounce from below, so the drop separates from the backdrop, plus a backdrop wash. Lighting a pendant " +
            "only from above leaves its underside black and it reads as a hole in the background."),

        // ---- necklaces are long, so a strip light along the chain is the whole trick.
        StudioRig.Create(
            NecklaceId, "Necklace", PresentationCategory.Necklace,
            new[]
            {
                StudioLightDefinition.Create("key", "Long key", StudioLightKind.Softbox, StudioLightPurpose.Key,
                    intensity: 1.4d, colour: AppearanceColourRef.Daylight, azimuthDegrees: 15d, elevationDegrees: 45d,
                    distanceMultiplier: 2.6d, sizeMultiplier: 2.2d, castsShadow: true, shadowIntensity: 0.3d),
                StudioLightDefinition.Create("strip", "Chain strip", StudioLightKind.Strip, StudioLightPurpose.Rim,
                    intensity: 1.2d, colour: AppearanceColourRef.Warm, azimuthDegrees: 190d, elevationDegrees: 10d,
                    distanceMultiplier: 3d, sizeMultiplier: 3d, castsShadow: false),
                StudioLightDefinition.Create("fill", "Fill", StudioLightKind.AreaLight, StudioLightPurpose.Fill,
                    intensity: 0.5d, colour: AppearanceColourRef.Cool, azimuthDegrees: 100d, elevationDegrees: 25d,
                    distanceMultiplier: 3.2d, sizeMultiplier: 2d, castsShadow: false)
            },
            GreySeamlessId,
            "A very large, very long strip along the chain. A necklace is mostly links, and links need a long specular line to read as " +
            "metal; a softbox alone leaves a chain looking like grey beads."),

        // ---- bracelets and bangles are a curved band: the ring rig, scaled up.
        StudioRig.Create(
            BraceletId, "Bracelet", PresentationCategory.Bracelet,
            new[]
            {
                StudioLightDefinition.Create("key", "Key softbox", StudioLightKind.Softbox, StudioLightPurpose.Key,
                    intensity: 1.5d, colour: AppearanceColourRef.Daylight, azimuthDegrees: 35d, elevationDegrees: 42d,
                    distanceMultiplier: 2.3d, sizeMultiplier: 1.5d, castsShadow: true, shadowIntensity: 0.4d),
                StudioLightDefinition.Create("strip", "Band strip", StudioLightKind.Strip, StudioLightPurpose.Rim,
                    intensity: 1.1d, colour: AppearanceColourRef.Warm, azimuthDegrees: 205d, elevationDegrees: 18d,
                    distanceMultiplier: 2.6d, sizeMultiplier: 2d, castsShadow: false),
                StudioLightDefinition.Create("fill", "Fill", StudioLightKind.AreaLight, StudioLightPurpose.Fill,
                    intensity: 0.5d, colour: AppearanceColourRef.Daylight, azimuthDegrees: 120d, elevationDegrees: 25d,
                    distanceMultiplier: 3d, sizeMultiplier: 1.6d, castsShadow: false)
            },
            CatalogueWhiteId,
            "A scaled ring rig with a longer strip. A bracelet's curvature spans a wider angle than a ring's, so its highlight needs a " +
            "source long enough to wrap it."),

        StudioRig.Create(
            BangleId, "Bangle", PresentationCategory.Bangle,
            new[]
            {
                StudioLightDefinition.Create("key", "Key softbox", StudioLightKind.Softbox, StudioLightPurpose.Key,
                    intensity: 1.5d, colour: AppearanceColourRef.Daylight, azimuthDegrees: 30d, elevationDegrees: 50d,
                    distanceMultiplier: 2.4d, sizeMultiplier: 1.6d, castsShadow: true, shadowIntensity: 0.42d),
                StudioLightDefinition.Create("strip", "Inner strip", StudioLightKind.Strip, StudioLightPurpose.Rim,
                    intensity: 1d, colour: AppearanceColourRef.Warm, azimuthDegrees: 200d, elevationDegrees: 22d,
                    distanceMultiplier: 2.8d, sizeMultiplier: 2.2d, castsShadow: false),
                StudioLightDefinition.Create("fill", "Fill", StudioLightKind.AreaLight, StudioLightPurpose.Fill,
                    intensity: 0.55d, colour: AppearanceColourRef.Daylight, azimuthDegrees: 110d, elevationDegrees: 30d,
                    distanceMultiplier: 3d, sizeMultiplier: 1.7d, castsShadow: false)
            },
            CatalogueWhiteId,
            "A high broad key and a long inner strip. A bangle's inner surface is visible from most angles and a rig that ignores it " +
            "leaves the inside black."),

        // ---- kadas are wide cuffs: they need the most light and the softest shadows.
        StudioRig.Create(
            KadaId, "Kada", PresentationCategory.Kada,
            new[]
            {
                StudioLightDefinition.Create("key", "Broad key", StudioLightKind.Softbox, StudioLightPurpose.Key,
                    intensity: 1.7d, colour: AppearanceColourRef.Warm, azimuthDegrees: 32d, elevationDegrees: 45d,
                    distanceMultiplier: 2.5d, sizeMultiplier: 2d, castsShadow: true, shadowIntensity: 0.5d),
                StudioLightDefinition.Create("strip-a", "Cuff strip A", StudioLightKind.Strip, StudioLightPurpose.Rim,
                    intensity: 1.2d, colour: AppearanceColourRef.Warm, azimuthDegrees: 195d, elevationDegrees: 15d,
                    distanceMultiplier: 2.8d, sizeMultiplier: 2.4d, castsShadow: false),
                StudioLightDefinition.Create("strip-b", "Cuff strip B", StudioLightKind.Strip, StudioLightPurpose.Rim,
                    intensity: 0.9d, colour: AppearanceColourRef.Warm, azimuthDegrees: 160d, elevationDegrees: -10d,
                    distanceMultiplier: 2.8d, sizeMultiplier: 2d, castsShadow: false),
                StudioLightDefinition.Create("fill", "Fill", StudioLightKind.AreaLight, StudioLightPurpose.Fill,
                    intensity: 0.6d, colour: AppearanceColourRef.Daylight, azimuthDegrees: 110d, elevationDegrees: 28d,
                    distanceMultiplier: 3.2d, sizeMultiplier: 1.8d, castsShadow: false)
            },
            LuxuryGradientId,
            "The largest rig in the library: two strips because a kada is wide enough that one cannot wrap it, and a broad key because a " +
            "narrow one on a large surface looks like a spotlight instead of like daylight.")
    });

    /// <summary>Every shipped environment, as a backdrop and floor pair.</summary>
    public static IReadOnlyList<StudioEnvironmentPreset> AllEnvironments { get; } = Array.AsReadOnly(new[]
    {
        StudioEnvironmentPreset.Create(
            CatalogueWhiteId, "Catalogue white", PresentationCategory.Other,
            StudioBackdrop.Solid(AppearanceColourRef.Create(250, 250, 250)),
            StudioFloor.Create(FloorKind.Matte, AppearanceColourRef.Create(245, 245, 245),
                reflectionStrength: 0d, shadowSoftness: 0.75d),
            environmentIntensity: 0.6d,
            "The standard e-commerce white. A bright surround bounces into the piece, so the environment is raised to keep the shadows " +
            "open — the same reason a photographer's white cyclorama has to be lit."),

        StudioEnvironmentPreset.Create(
            BlackVelvetId, "Black velvet", PresentationCategory.Other,
            StudioBackdrop.Procedural(StudioSurface.Velvet),
            StudioFloor.Create(FloorKind.ShadowCatching, AppearanceColourRef.Create(18, 18, 20),
                reflectionStrength: 0d, shadowSoftness: 0.6d),
            environmentIntensity: 0.12d,
            "Velvet swallows light, so a dark surround makes a polished piece the only bright thing in frame. The environment is dropped " +
            "almost to nothing: velvet with a high ambient is grey felt."),

        StudioEnvironmentPreset.Create(
            GreySeamlessId, "Grey seamless", PresentationCategory.Other,
            StudioBackdrop.Gradient(AppearanceColourRef.Create(190, 190, 192), AppearanceColourRef.Create(120, 120, 124)),
            StudioFloor.Create(FloorKind.Matte, AppearanceColourRef.Create(150, 150, 152),
                reflectionStrength: 0d, shadowSoftness: 0.65d),
            environmentIntensity: 0.45d,
            "A mid-grey sweep. Neutral enough that neither a white metal nor a yellow one is flattered or hurt, which is why it is the " +
            "safe choice when a piece has several metals."),

        StudioEnvironmentPreset.Create(
            LuxuryGradientId, "Luxury gradient", PresentationCategory.Other,
            StudioBackdrop.Gradient(AppearanceColourRef.Create(58, 44, 38), AppearanceColourRef.Create(12, 10, 9)),
            StudioFloor.Create(FloorKind.Glossy, AppearanceColourRef.Create(30, 26, 24),
                reflectionStrength: 0.4d, roughness: 0.12d, shadowSoftness: 0.5d),
            environmentIntensity: 0.2d,
            "A warm dark gradient with a soft reflective floor. The floor reflection is what makes a piece look like it is standing on " +
            "something expensive rather than floating."),

        StudioEnvironmentPreset.Create(
            MarbleFloorId, "Marble", PresentationCategory.Other,
            StudioBackdrop.Procedural(StudioSurface.Marble),
            StudioFloor.Create(FloorKind.Glossy, AppearanceColourRef.Create(238, 234, 228),
                reflectionStrength: 0.22d, roughness: 0.3d, shadowSoftness: 0.7d),
            environmentIntensity: 0.5d,
            "Polished stone. A cool, faintly veined surround with a low reflection, so the piece is grounded without the floor competing " +
            "with it."),

        StudioEnvironmentPreset.Create(
            ReflectiveBlackId, "Reflective black", PresentationCategory.Other,
            StudioBackdrop.Solid(AppearanceColourRef.Create(8, 8, 10)),
            StudioFloor.Create(FloorKind.Reflective, AppearanceColourRef.Create(14, 14, 16),
                reflectionStrength: 0.55d, roughness: 0.05d, shadowSoftness: 0.35d),
            environmentIntensity: 0.15d,
            "A near-mirror floor on black. The strongest presentation in the library and the least forgiving: the reflection doubles every " +
            "light in the scene, including any light that is badly placed.")
    });

    public static StudioRig? RigById(string id) =>
        AllRigs.FirstOrDefault(rig => string.Equals(rig.Id, id, StringComparison.Ordinal));

    public static StudioEnvironmentPreset? EnvironmentById(string id) =>
        AllEnvironments.FirstOrDefault(env => string.Equals(env.Id, id, StringComparison.Ordinal));

    /// <summary>The rig and environment best suited to a category, which is what "create a studio scene for this ring" resolves to.</summary>
    public static (StudioRig Rig, StudioEnvironmentPreset Environment) ForCategory(PresentationCategory category)
    {
        var rig = AllRigs.FirstOrDefault(item => item.Category == category) ?? AllRigs[0];

        var environment = category switch
        {
            PresentationCategory.EngagementRing => EnvironmentById(LuxuryGradientId)!,
            PresentationCategory.Kada => EnvironmentById(LuxuryGradientId)!,
            PresentationCategory.Ring => EnvironmentById(CatalogueWhiteId)!,
            PresentationCategory.Earrings => EnvironmentById(CatalogueWhiteId)!,
            PresentationCategory.Necklace => EnvironmentById(GreySeamlessId)!,
            _ => EnvironmentById(CatalogueWhiteId)!
        };

        return (rig, environment);
    }

    /// <summary>
    /// Builds a complete scene for a category.
    ///
    /// <para>The result is a <see cref="SceneOrigin.Generated"/> scene whose notes record which rig and environment produced it, so a user
    /// can see its provenance and a scene browser can offer "reset to the preset" rather than leaving an edited scene indistinguishable
    /// from a shipped one.</para>
    /// </summary>
    public static RenderScene BuildScene(
        string id,
        string name,
        PresentationCategory category,
        string? designId = null,
        string? compositionId = null)
    {
        var (rig, environment) = ForCategory(category);
        var composition = compositionId is null
            ? CameraCompositions.ForCategory(category)
            : CameraCompositions.ById(compositionId) ?? CameraCompositions.ForCategory(category);

        return RenderScene.Create(
            id,
            name,
            composition,
            rig.Lights,
            environment.Backdrop,
            environment.Floor,
            EnvironmentLighting.Create(environment.EnvironmentIntensity),
            category,
            SceneOrigin.Generated,
            designId,
            notes: $"Generated from the '{rig.Name}' rig and the '{environment.Name}' environment. {rig.Note} {environment.Note}");
    }
}

/// <summary>A named lighting rig: a set of lights with the reasoning that produced them.</summary>
public sealed record StudioRig
{
    private StudioRig(
        string id,
        string name,
        PresentationCategory category,
        IReadOnlyList<StudioLightDefinition> lights,
        string environmentPresetId,
        string note)
    {
        Id = id;
        Name = name;
        Category = category;
        Lights = lights;
        EnvironmentPresetId = environmentPresetId;
        Note = note;
    }

    public string Id { get; }
    public string Name { get; }
    public PresentationCategory Category { get; }
    public IReadOnlyList<StudioLightDefinition> Lights { get; }

    /// <summary>The environment this rig is normally paired with.</summary>
    public string EnvironmentPresetId { get; }

    /// <summary>Why the rig is arranged this way. Shown in the scene browser so the reasoning is not lost.</summary>
    public string Note { get; }

    public static StudioRig Create(
        string id,
        string name,
        PresentationCategory category,
        IEnumerable<StudioLightDefinition> lights,
        string environmentPresetId,
        string note)
    {
        var clean = (lights ?? Array.Empty<StudioLightDefinition>()).Where(item => item is not null).ToArray();

        if (clean.Length == 0)
            throw new DomainValidationException(
                "A rig needs at least one light. A rig with no lights would render the piece black.",
                nameof(lights));

        return new StudioRig(
            ValidationFinding.Require(id, nameof(id), 120),
            ValidationFinding.Require(name, nameof(name), 80),
            category,
            Array.AsReadOnly(clean),
            ValidationFinding.Require(environmentPresetId, nameof(environmentPresetId), 120),
            ValidationFinding.Require(note, nameof(note), 1200));
    }
}

/// <summary>A named environment: a backdrop, a floor and an ambient level.</summary>
public sealed record StudioEnvironmentPreset
{
    private StudioEnvironmentPreset(
        string id,
        string name,
        PresentationCategory category,
        StudioBackdrop backdrop,
        StudioFloor floor,
        double environmentIntensity,
        string note)
    {
        Id = id;
        Name = name;
        Category = category;
        Backdrop = backdrop;
        Floor = floor;
        EnvironmentIntensity = environmentIntensity;
        Note = note;
    }

    public string Id { get; }
    public string Name { get; }
    public PresentationCategory Category { get; }
    public StudioBackdrop Backdrop { get; }
    public StudioFloor Floor { get; }

    /// <summary>The ambient level this environment needs for the backdrop to read as intended.</summary>
    public double EnvironmentIntensity { get; }

    public string Note { get; }

    public static StudioEnvironmentPreset Create(
        string id,
        string name,
        PresentationCategory category,
        StudioBackdrop backdrop,
        StudioFloor floor,
        double environmentIntensity,
        string note)
    {
        if (backdrop is null) throw new ArgumentNullException(nameof(backdrop));
        if (floor is null) throw new ArgumentNullException(nameof(floor));

        if (!Guard.IsFiniteValue(environmentIntensity) ||
            environmentIntensity < EnvironmentLighting.MinimumIntensity ||
            environmentIntensity > EnvironmentLighting.MaximumIntensity)
            throw new DomainValidationException(
                $"An environment intensity must be within [{EnvironmentLighting.MinimumIntensity}, " +
                $"{EnvironmentLighting.MaximumIntensity}].",
                nameof(environmentIntensity));

        return new StudioEnvironmentPreset(
            ValidationFinding.Require(id, nameof(id), 120),
            ValidationFinding.Require(name, nameof(name), 80),
            category,
            backdrop,
            floor,
            environmentIntensity,
            ValidationFinding.Require(note, nameof(note), 1200));
    }
}
