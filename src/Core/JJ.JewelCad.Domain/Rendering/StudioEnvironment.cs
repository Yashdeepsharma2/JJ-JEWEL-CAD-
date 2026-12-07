using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Rendering;

/// <summary>What a studio's backdrop is.</summary>
public enum StudioBackdropKind
{
    /// <summary>One flat colour. A catalogue white or a black velvet stand-in.</summary>
    SolidColour = 0,

    /// <summary>A two-colour vertical gradient. Reads as a lit cyclorama wall.</summary>
    Gradient = 1,

    /// <summary>A procedural surface: velvet, marble, paper. Described by a named material, not an image.</summary>
    Surface = 2,

    /// <summary>A user-supplied image. The only kind that needs a file.</summary>
    Image = 3,

    /// <summary>No backdrop at all, for an alpha-channel export that will be composited elsewhere.</summary>
    None = 4
}

/// <summary>The named procedural surfaces a studio can build without an image file.</summary>
public enum StudioSurface
{
    /// <summary>A deep matte fabric with a soft sheen. Swallows light, so the piece reads as the only lit object.</summary>
    Velvet = 0,

    /// <summary>Cool polished stone with veins. A hard surface, so it reflects and grounds the piece.</summary>
    Marble = 1,

    /// <summary>Matte studio paper. Neutral and unremarkable, which is what a catalogue wants.</summary>
    Paper = 2,

    /// <summary>Brushed metal. Reflects broadly and softly, for a technical look.</summary>
    BrushedMetal = 3,

    /// <summary>Clear acrylic with a visible edge. Modern and clinical.</summary>
    Acrylic = 4
}

/// <summary>How the floor under the piece behaves.</summary>
public enum FloorKind
{
    /// <summary>No floor. The piece floats against the backdrop. Right for a technical view, wrong for a product shot.</summary>
    None = 0,

    /// <summary>A floor that catches a shadow but is not itself seen. The illusion of a surface without a visible seam.</summary>
    ShadowCatching = 1,

    /// <summary>A visible matte floor. Soft shadows, no reflection.</summary>
    Matte = 2,

    /// <summary>A polished floor that reflects the piece. The classic jewellery presentation.</summary>
    Reflective = 3,

    /// <summary>A polished floor with a controlled reflection strength, between matte and mirror.</summary>
    Glossy = 4
}

/// <summary>
/// The backdrop of a studio scene.
///
/// <para><b>Independent of the design, by construction.</b> Nothing here references a component, an object id or a Brep. A backdrop is a
/// property of how a piece is photographed, and moving a scene to a different design must not move a background with it.</para>
/// </summary>
public sealed record StudioBackdrop
{
    private StudioBackdrop(
        StudioBackdropKind kind,
        AppearanceColourRef topColour,
        AppearanceColourRef bottomColour,
        StudioSurface? surface,
        string? imagePath)
    {
        Kind = kind;
        TopColour = topColour;
        BottomColour = bottomColour;
        Surface = surface;
        ImagePath = imagePath;
    }

    public StudioBackdropKind Kind { get; }

    /// <summary>The upper colour of a gradient, or the single colour of a solid.</summary>
    public AppearanceColourRef TopColour { get; }

    /// <summary>The lower colour of a gradient. Equal to the top colour for a solid.</summary>
    public AppearanceColourRef BottomColour { get; }

    /// <summary>The procedural surface, when the kind is <see cref="StudioBackdropKind.Surface"/>.</summary>
    public StudioSurface? Surface { get; }

    /// <summary>The image file, when the kind is <see cref="StudioBackdropKind.Image"/>.</summary>
    public string? ImagePath { get; }

    /// <summary>Whether this backdrop needs an image file that must exist on disk before a render can use it.</summary>
    public bool NeedsImageFile => Kind == StudioBackdropKind.Image;

    /// <summary>Whether this backdrop lets the render's own alpha through, which an export must then preserve.</summary>
    public bool IsTransparent => Kind == StudioBackdropKind.None;

    /// <summary>
    /// The mean luminance of the backdrop, for choosing a piece-side lighting adjustment.
    ///
    /// A white backdrop bounces light onto the piece and lifts its shadows; a black one absorbs. A rig that ignores this renders a gold
    /// ring too dark on white and too flat on black, which is why the studio auto-adjusts and says that it did.
    /// </summary>
    public double MeanLuminance => (TopColour.Luminance + BottomColour.Luminance) / 2d;

    public static StudioBackdrop Solid(AppearanceColourRef colour) =>
        new(StudioBackdropKind.SolidColour, colour, colour, null, null);

    public static StudioBackdrop Gradient(AppearanceColourRef top, AppearanceColourRef bottom) =>
        new(StudioBackdropKind.Gradient, top, bottom, null, null);

    public static StudioBackdrop Procedural(StudioSurface surface) =>
        new(StudioBackdropKind.Surface, AppearanceColourRef.White, AppearanceColourRef.White, surface, null);

    public static StudioBackdrop Image(string path)
    {
        var clean = ValidationFinding.Require(path, nameof(path), 600);

        // The extension is checked here rather than at render time so an unsupported file is refused when the scene is built, not after
        // a user has assembled a whole scene around it.
        var extension = System.IO.Path.GetExtension(clean).ToLowerInvariant();
        if (extension is not (".png" or ".jpg" or ".jpeg" or ".exr" or ".hdr" or ".tif" or ".tiff"))
            throw new DomainValidationException(
                $"'{extension}' is not an image format this host can read as a backdrop. Use PNG, JPEG, EXR, HDR or TIFF.",
                nameof(path));

        return new StudioBackdrop(StudioBackdropKind.Image, AppearanceColourRef.White, AppearanceColourRef.White, null, clean);
    }

    public static StudioBackdrop Transparent { get; } =
        new(StudioBackdropKind.None, AppearanceColourRef.White, AppearanceColourRef.White, null, null);
}

/// <summary>
/// The floor of a studio scene.
///
/// <para><b>Why the floor is separate from the backdrop.</b> They are different things that fail differently. A scene can have a good
/// backdrop and a floor that reflects the piece into a strip of nonsense at the bottom of the frame, and the fix is to change the floor,
/// not the wall. Phase 17's lighting rig had no floor at all, which is why every presentation had a floating piece.</para>
/// </summary>
public sealed record StudioFloor
{
    public const double MaximumReflectionStrength = 1d;

    private StudioFloor(
        FloorKind kind,
        AppearanceColourRef colour,
        double reflectionStrength,
        double roughness,
        double shadowSoftness,
        double heightBelowPieceMm)
    {
        Kind = kind;
        Colour = colour;
        ReflectionStrength = reflectionStrength;
        Roughness = roughness;
        ShadowSoftness = shadowSoftness;
        HeightBelowPieceMm = heightBelowPieceMm;
    }

    public FloorKind Kind { get; }
    public AppearanceColourRef Colour { get; }

    /// <summary>How much of the piece the floor reflects, 0 to 1. Zero for any kind that does not reflect.</summary>
    public double ReflectionStrength { get; }

    /// <summary>How blurry the reflection is, 0 for a mirror and 1 for a completely diffused one.</summary>
    public double Roughness { get; }

    /// <summary>How soft the contact shadow is, 0 for a hard edge and 1 for a broad falloff.</summary>
    public double ShadowSoftness { get; }

    /// <summary>
    /// How far below the piece's lowest point the floor sits, in millimetres.
    ///
    /// A floor exactly at the piece's base has the piece intersecting it; a fraction of a millimetre below gives a contact shadow with no
    /// visible gap.
    /// </summary>
    public double HeightBelowPieceMm { get; }

    public bool IsVisible => Kind is FloorKind.Matte or FloorKind.Reflective or FloorKind.Glossy;

    public bool CatchesShadow => Kind != FloorKind.None;

    public static StudioFloor Create(
        FloorKind kind,
        AppearanceColourRef? colour = null,
        double reflectionStrength = 0.35d,
        double roughness = 0.2d,
        double shadowSoftness = 0.5d,
        double heightBelowPieceMm = 0.05d)
    {
        if (!Enum.IsDefined(typeof(FloorKind), kind))
            throw new DomainValidationException("The floor kind is unsupported.", nameof(kind));

        if (!Guard.IsFiniteValue(reflectionStrength) ||
            reflectionStrength < 0d ||
            reflectionStrength > MaximumReflectionStrength)
            throw new DomainValidationException(
                $"A reflection strength must be within [0, {MaximumReflectionStrength}].",
                nameof(reflectionStrength));

        if (!Guard.IsFiniteValue(roughness) || roughness < 0d || roughness > 1d)
            throw new DomainValidationException("Floor roughness must be within [0, 1].", nameof(roughness));

        if (!Guard.IsFiniteValue(shadowSoftness) || shadowSoftness < 0d || shadowSoftness > 1d)
            throw new DomainValidationException("Shadow softness must be within [0, 1].", nameof(shadowSoftness));

        if (!Guard.IsFiniteValue(heightBelowPieceMm) || heightBelowPieceMm < 0d || heightBelowPieceMm > 50d)
            throw new DomainValidationException(
                "The floor must sit within [0, 50] mm below the piece. A floor above the piece's base intersects it.",
                nameof(heightBelowPieceMm));

        // A floor that does not reflect cannot have a reflection strength. Silently ignoring the value would let a scene carry a setting
        // that does nothing, and a user would keep turning it up.
        if (KindReflects(kind) is false && reflectionStrength > 0d)
            throw new DomainValidationException(
                $"A {kind} floor does not reflect, so a reflection strength would have no effect. Set it to zero, or choose a " +
                "reflective or glossy floor.",
                nameof(reflectionStrength));

        return new StudioFloor(
            kind,
            colour ?? AppearanceColourRef.Create(240, 240, 240),
            kind is FloorKind.None or FloorKind.ShadowCatching or FloorKind.Matte ? 0d : reflectionStrength,
            roughness,
            shadowSoftness,
            heightBelowPieceMm);
    }

    /// <summary>Whether a floor kind reflects, so a reflection strength is meaningful for it.</summary>
    private static bool KindReflects(FloorKind kind) => kind is FloorKind.Reflective or FloorKind.Glossy;

    public static StudioFloor None { get; } = Create(FloorKind.None, reflectionStrength: 0d);

    public static StudioFloor ShadowCatching { get; } = Create(FloorKind.ShadowCatching, reflectionStrength: 0d);

    public static StudioFloor Matte { get; } = Create(FloorKind.Matte, reflectionStrength: 0d, shadowSoftness: 0.6d);

    /// <summary>The classic jewellery floor: a soft mirror below the piece with a visible, controlled reflection.</summary>
    public static StudioFloor Polished { get; } =
        Create(FloorKind.Reflective, reflectionStrength: 0.45d, roughness: 0.08d, shadowSoftness: 0.4d);

    public StudioFloor WithReflection(double reflectionStrength, double roughness) =>
        KindReflects(Kind)
            ? Create(Kind, Colour, reflectionStrength, roughness, ShadowSoftness, HeightBelowPieceMm)
            : this;

    public StudioFloor WithShadowSoftness(double shadowSoftness) =>
        Create(Kind, Colour, ReflectionStrength, Roughness, shadowSoftness, HeightBelowPieceMm);
}

/// <summary>The ambient environment: what lights the scene that no placed light accounts for.</summary>
public sealed record EnvironmentLighting
{
    public const double MinimumIntensity = 0d;
    public const double MaximumIntensity = 5d;

    private EnvironmentLighting(
        double intensity,
        AppearanceColourRef tint,
        bool useSkylight,
        string? environmentImagePath)
    {
        Intensity = intensity;
        Tint = tint;
        UseSkylight = useSkylight;
        EnvironmentImagePath = environmentImagePath;
    }

    /// <summary>
    /// The ambient level, 0 to 5. Above roughly 1.5 a metal loses its form: a reflective surface in an even environment shows nothing
    /// but the environment, so a high ambient flattens a ring into a silhouette.
    /// </summary>
    public double Intensity { get; }

    public AppearanceColourRef Tint { get; }

    /// <summary>Whether to use Rhino's skylight, which is a document setting rather than a scene light.</summary>
    public bool UseSkylight { get; }

    /// <summary>
    /// An image used as the environment, or null.
    ///
    /// <para><b>A verified dependency, stated honestly.</b> Rhino reads EXR and HDR environment maps through its own texture and environment
    /// system. That system is not published in the SDK this environment can inspect, so a path recorded here is passed to the host and
    /// the host reports whether it could use it. The scene does not claim an image is in effect until the host says so.</para>
    /// </summary>
    public string? EnvironmentImagePath { get; }

    public bool UsesImage => !(EnvironmentImagePath is null || string.IsNullOrWhiteSpace(EnvironmentImagePath));

    public static EnvironmentLighting Create(
        double intensity = 0.4d,
        AppearanceColourRef? tint = null,
        bool useSkylight = true,
        string? environmentImagePath = null)
    {
        if (!Guard.IsFiniteValue(intensity) || intensity < MinimumIntensity || intensity > MaximumIntensity)
            throw new DomainValidationException(
                $"An environment intensity must be within [{MinimumIntensity}, {MaximumIntensity}].",
                nameof(intensity));

        if (environmentImagePath is { } path)
        {
            var extension = System.IO.Path.GetExtension(path).ToLowerInvariant();
            if (extension is not (".exr" or ".hdr" or ".png" or ".jpg" or ".jpeg"))
                throw new DomainValidationException(
                    $"'{extension}' is not an environment image format this host can read. Use EXR, HDR, PNG or JPEG.",
                    nameof(environmentImagePath));
        }

        return new EnvironmentLighting(intensity, tint ?? AppearanceColourRef.Daylight, useSkylight,
            ValidationFinding.Optional(environmentImagePath, 600, nameof(environmentImagePath)));
    }

    public static EnvironmentLighting Neutral { get; } = Create();

    public EnvironmentLighting WithIntensity(double intensity) =>
        Create(intensity, Tint, UseSkylight, EnvironmentImagePath);

    public EnvironmentLighting WithImage(string? path) =>
        Create(Intensity, Tint, UseSkylight, path);
}
