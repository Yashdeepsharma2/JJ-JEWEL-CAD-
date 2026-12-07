using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Materials;

/// <summary>The role a light plays in a studio rig, which decides how a rig is balanced and how a user reasons about it.</summary>
public enum LightRole
{
    /// <summary>The main light: brightest, establishes the form and the shadow direction.</summary>
    Key = 0,

    /// <summary>Fills the shadow side so the piece is not lost in darkness.</summary>
    Fill = 1,

    /// <summary>Separates the piece from the background at its edge.</summary>
    Rim = 2,

    /// <summary>A broad, even source, typical of a product tent.</summary>
    Ambient = 3
}

/// <summary>What fills the background behind the piece.</summary>
public enum BackgroundKind
{
    /// <summary>A flat colour. The most predictable and the most common for catalogue work.</summary>
    SolidColour = 0,

    /// <summary>A vertical gradient, which reads as a soft studio sweep.</summary>
    Gradient = 1,

    /// <summary>A studio environment image supplied by the user.</summary>
    EnvironmentImage = 2,

    /// <summary>No background, so the render has a transparent alpha where nothing is drawn.</summary>
    Transparent = 3
}

/// <summary>
/// One light in a studio rig.
///
/// <para><b>Intensity is relative, not radiometric.</b> A value of 1 is "the authored default for this role", and the ratio
/// between key and fill is what matters. It is not watts, not lumens, and not comparable to a photograph. That is stated here
/// because a jeweller reasonably expects a number called "intensity" to mean something physical, and it does not.</para>
/// </summary>
public sealed record StudioLight
{
    public const double MinimumIntensity = 0d;
    public const double MaximumIntensity = 10d;

    private StudioLight(
        LightRole role,
        double intensity,
        AppearanceColour colour,
        double azimuthDegrees,
        double elevationDegrees,
        double sizeDegrees,
        bool castsShadow)
    {
        Role = role;
        Intensity = intensity;
        Colour = colour;
        AzimuthDegrees = azimuthDegrees;
        ElevationDegrees = elevationDegrees;
        SizeDegrees = sizeDegrees;
        CastsShadow = castsShadow;
    }

    public LightRole Role { get; }

    /// <summary>Relative brightness; 1 is the role's default. Not a physical unit.</summary>
    public double Intensity { get; }

    public AppearanceColour Colour { get; }

    /// <summary>Rotation about the vertical axis, in degrees from the front, normalised into [0, 360).</summary>
    public double AzimuthDegrees { get; }

    /// <summary>Height above the horizon, in degrees, clamped to [-90, 90].</summary>
    public double ElevationDegrees { get; }

    /// <summary>
    /// Angular size of the source in degrees. Small is a hard light with sharp highlights; large is a soft box. A jeweller's
    /// metal needs a large source to show a broad highlight rather than a pinpoint.
    /// </summary>
    public double SizeDegrees { get; }

    public bool CastsShadow { get; }

    public static StudioLight Create(
        LightRole role,
        double intensity,
        AppearanceColour? colour = null,
        double azimuthDegrees = 0d,
        double elevationDegrees = 45d,
        double sizeDegrees = 20d,
        bool castsShadow = true)
    {
        if (!Enum.IsDefined(typeof(LightRole), role))
            throw new DomainValidationException("The light role is unsupported.", nameof(role));

        if (!Guard.IsFiniteValue(intensity) || intensity < MinimumIntensity || intensity > MaximumIntensity)
            throw new DomainValidationException(
                $"A light intensity must be within [{MinimumIntensity}, {MaximumIntensity}] relative units. A negative " +
                "intensity would subtract light, which no studio does.",
                nameof(intensity));

        if (!Guard.IsFiniteValue(azimuthDegrees))
            throw new DomainValidationException("A light azimuth must be finite.", nameof(azimuthDegrees));

        if (!Guard.IsFiniteValue(elevationDegrees) || elevationDegrees < -90d || elevationDegrees > 90d)
            throw new DomainValidationException(
                "A light elevation must be within [-90, 90] degrees; beyond that it is below the floor or behind the camera.",
                nameof(elevationDegrees));

        if (!Guard.IsFiniteValue(sizeDegrees) || sizeDegrees <= 0d || sizeDegrees > 180d)
            throw new DomainValidationException(
                "A light's angular size must be within (0, 180] degrees.", nameof(sizeDegrees));

        return new StudioLight(
            role,
            intensity,
            colour ?? AppearanceColour.FromHex("#FFFFFF"),
            NormaliseAzimuth(azimuthDegrees),
            elevationDegrees,
            sizeDegrees,
            castsShadow);
    }

    /// <summary>A copy adjusted so a rig can be tweaked without rebuilding every light.</summary>
    public StudioLight With(double? intensity = null, double? azimuthDegrees = null, double? elevationDegrees = null,
        double? sizeDegrees = null, AppearanceColour? colour = null, bool? castsShadow = null) =>
        Create(
            Role,
            intensity ?? Intensity,
            colour ?? Colour,
            azimuthDegrees ?? AzimuthDegrees,
            elevationDegrees ?? ElevationDegrees,
            sizeDegrees ?? SizeDegrees,
            castsShadow ?? CastsShadow);

    public string Describe() => $"{Role}: intensity {Intensity:0.##}, az {AzimuthDegrees:0.#}°, el {ElevationDegrees:0.#}°, " +
                                $"size {SizeDegrees:0.#}°";

    private static double NormaliseAzimuth(double degrees)
    {
        var wrapped = degrees % 360d;
        return wrapped < 0d ? wrapped + 360d : wrapped;
    }
}

/// <summary>
/// A complete lighting and background setup: the studio a piece is photographed in.
///
/// <para><b>What a rig is.</b> A list of lights, a background, and whether the floor receives shadows. Whether a particular
/// renderer honours soft sizes, shadows or environment images is a property of the <i>engine</i>, not of this record; a rig
/// declares the intent and <see cref="Capabilities"/> records what the current engine can actually do with it.</para>
/// </summary>
public sealed record LightingRig
{
    public const int MaximumLights = 24;
    public const int MaximumIdLength = 120;
    public const int MaximumNameLength = 80;

    private LightingRig(
        string id,
        int version,
        string name,
        IReadOnlyList<StudioLight> lights,
        BackgroundKind background,
        AppearanceColour? backgroundColour,
        AppearanceColour? backgroundGradientBottom,
        string? environmentPath,
        bool useGroundPlane,
        double groundPlaneHeightMillimeters,
        bool isBuiltIn,
        string? description)
    {
        Id = id;
        Version = version;
        Name = name;
        Lights = lights;
        Background = background;
        BackgroundColour = backgroundColour;
        BackgroundGradientBottom = backgroundGradientBottom;
        EnvironmentPath = environmentPath;
        UseGroundPlane = useGroundPlane;
        GroundPlaneHeightMillimeters = groundPlaneHeightMillimeters;
        IsBuiltIn = isBuiltIn;
        Description = description;
    }

    public string Id { get; }
    public int Version { get; }
    public string Name { get; }
    public IReadOnlyList<StudioLight> Lights { get; }
    public BackgroundKind Background { get; }

    /// <summary>The background colour, or the top of the gradient.</summary>
    public AppearanceColour? BackgroundColour { get; }

    /// <summary>The bottom of a gradient background, when <see cref="Background"/> is a gradient.</summary>
    public AppearanceColour? BackgroundGradientBottom { get; }

    /// <summary>A user-supplied environment image path, when <see cref="Background"/> is an environment image.</summary>
    public string? EnvironmentPath { get; }

    public bool UseGroundPlane { get; }

    /// <summary>Where the floor sits, in model millimetres below the origin. Used for shadow catcher placement.</summary>
    public double GroundPlaneHeightMillimeters { get; }

    public bool IsBuiltIn { get; }
    public string? Description { get; }

    /// <summary>
    /// Whether this rig needs an environment image, which only some engines can use.
    ///
    /// A user choosing an HDR rig on an engine that ignores it would get a flat render and no explanation; surfacing this
    /// before the render is why it exists.
    /// </summary>
    public bool RequiresEnvironmentImage => Background == BackgroundKind.EnvironmentImage || Lights.Count == 0;

    /// <summary>Rigs whose lights include one of each role, which is what makes them a complete setup rather than a single lamp.</summary>
    public bool HasKeyAndFill =>
        Lights.Any(light => light.Role == LightRole.Key) && Lights.Any(light => light.Role == LightRole.Fill);

    /// <summary>
    /// The brightest light's intensity, which is the natural normalisation for a rig comparison.
    ///
    /// Comparing two rigs by their per-light numbers is meaningless because the numbers are relative; comparing the key-to-fill
    /// ratio is what a photographer actually reasons about.
    /// </summary>
    public double KeyToFillRatio()
    {
        var key = Lights.Where(light => light.Role == LightRole.Key).Select(light => light.Intensity).DefaultIfEmpty(0d).Max();
        var fill = Lights.Where(light => light.Role == LightRole.Fill).Select(light => light.Intensity).DefaultIfEmpty(0d).Max();

        if (fill <= 0d) return double.PositiveInfinity;
        return key / fill;
    }

    public static LightingRig Create(
        string id,
        string name,
        IReadOnlyList<StudioLight> lights,
        BackgroundKind background = BackgroundKind.Gradient,
        AppearanceColour? backgroundColour = null,
        AppearanceColour? backgroundGradientBottom = null,
        string? environmentPath = null,
        bool useGroundPlane = true,
        double groundPlaneHeightMillimeters = 0d,
        bool isBuiltIn = false,
        int version = 1,
        string? description = null)
    {
        if (lights is null) throw new ArgumentNullException(nameof(lights));
        if (!Enum.IsDefined(typeof(BackgroundKind), background))
            throw new DomainValidationException("The background kind is unsupported.", nameof(background));

        var cleanLights = lights.Where(light => light is not null).ToArray();

        // An empty rig is not a dim rig, it is a black frame. Refused because a user who picks it gets nothing and would
        // reasonably think the renderer had failed.
        if (cleanLights.Length == 0)
            throw new DomainValidationException(
                "A lighting rig needs at least one light. An empty rig renders a black frame, which looks like a failure.",
                nameof(lights));

        if (cleanLights.Length > MaximumLights)
            throw new DomainValidationException($"A rig holds at most {MaximumLights} lights.", nameof(lights));

        if (version < 1)
            throw new DomainValidationException("A rig version must be at least 1.", nameof(version));

        if (!Guard.IsFiniteValue(groundPlaneHeightMillimeters))
            throw new DomainValidationException("The ground plane height must be finite.", nameof(groundPlaneHeightMillimeters));

        if (background == BackgroundKind.EnvironmentImage && (environmentPath is null || string.IsNullOrWhiteSpace(environmentPath)))
            throw new DomainValidationException(
                "An environment background needs an image path. Without one the render falls back to black, which is not " +
                "what the user chose.",
                nameof(environmentPath));

        if (background == BackgroundKind.SolidColour && backgroundColour is null)
            throw new DomainValidationException(
                "A solid-colour background needs a colour.", nameof(backgroundColour));

        if (background == BackgroundKind.Gradient && (backgroundColour is null || backgroundGradientBottom is null))
            throw new DomainValidationException(
                "A gradient background needs both a top and a bottom colour.", nameof(backgroundGradientBottom));

        return new LightingRig(
            ValidationFinding.Require(id, nameof(id), MaximumIdLength),
            version,
            ValidationFinding.Require(name, nameof(name), MaximumNameLength),
            Array.AsReadOnly(cleanLights),
            background,
            backgroundColour,
            backgroundGradientBottom,
            ValidationFinding.Optional(environmentPath, TextureMapping.MaximumPathLength, nameof(environmentPath)),
            useGroundPlane,
            groundPlaneHeightMillimeters,
            isBuiltIn,
            ValidationFinding.Optional(description, 400, nameof(description)));
    }

    /// <summary>A copy with a changed background, for the presentation panel.</summary>
    public LightingRig WithBackground(
        BackgroundKind background,
        AppearanceColour? top = null,
        AppearanceColour? bottom = null,
        string? environmentPath = null) =>
        Create(Id, Name, Lights, background, top, bottom, environmentPath, UseGroundPlane,
            GroundPlaneHeightMillimeters, IsBuiltIn, Version, Description);

    /// <summary>A copy with one light replaced, matched by role.</summary>
    public LightingRig WithLight(LightRole role, Func<StudioLight, StudioLight> change)
    {
        if (change is null) throw new ArgumentNullException(nameof(change));

        var lights = Lights.Select(light => light.Role == role ? change(light) : light).ToArray();
        if (!lights.Any(light => light.Role == role))
            throw new DomainValidationException($"This rig has no {role} light to adjust.", nameof(role));

        return Create(Id, Name, lights, Background, BackgroundColour, BackgroundGradientBottom, EnvironmentPath,
            UseGroundPlane, GroundPlaneHeightMillimeters, IsBuiltIn, Version, Description);
    }
}

/// <summary>
/// What a rendering engine can actually do, recorded so the UI can disable rather than lie.
///
/// <para>This type exists because the alternative is worse. A "transparent background" checkbox on an engine that ignores
/// transparency produces a white rectangle and a user who believes the setting works. Recording capability and refusing the
/// unavailable option is the honest design, and it is what Task 6's "where supported" and Task 8's "where the engine allows"
/// require.</para>
/// </summary>
public sealed record RenderingCapabilities
{
    private RenderingCapabilities(
        string engineId,
        string engineName,
        bool supportsSoftLights,
        bool supportsShadows,
        bool supportsEnvironmentImages,
        bool supportsTransparentBackground,
        bool supportsBumpTextures,
        bool supportsPhysicallyBased,
        bool canCancel,
        bool reportsProgress,
        int maximumResolutionPixels,
        string? limitation)
    {
        EngineId = engineId;
        EngineName = engineName;
        SupportsSoftLights = supportsSoftLights;
        SupportsShadows = supportsShadows;
        SupportsEnvironmentImages = supportsEnvironmentImages;
        SupportsTransparentBackground = supportsTransparentBackground;
        SupportsBumpTextures = supportsBumpTextures;
        SupportsPhysicallyBased = supportsPhysicallyBased;
        CanCancel = canCancel;
        ReportsProgress = reportsProgress;
        MaximumResolutionPixels = maximumResolutionPixels;
        Limitation = limitation;
    }

    public string EngineId { get; }
    public string EngineName { get; }

    public bool SupportsSoftLights { get; }
    public bool SupportsShadows { get; }
    public bool SupportsEnvironmentImages { get; }
    public bool SupportsTransparentBackground { get; }
    public bool SupportsBumpTextures { get; }
    public bool SupportsPhysicallyBased { get; }

    /// <summary>Whether a render in progress can be cancelled. If not, the UI must warn before starting.</summary>
    public bool CanCancel { get; }

    public bool ReportsProgress { get; }

    /// <summary>The largest single-dimension resolution, in pixels.</summary>
    public int MaximumResolutionPixels { get; }

    /// <summary>A sentence naming what this engine cannot do, or null when nothing is known to be missing.</summary>
    public string? Limitation { get; }

    public static RenderingCapabilities Create(
        string engineId,
        string engineName,
        bool supportsSoftLights = true,
        bool supportsShadows = true,
        bool supportsEnvironmentImages = true,
        bool supportsTransparentBackground = true,
        bool supportsBumpTextures = true,
        bool supportsPhysicallyBased = true,
        bool canCancel = true,
        bool reportsProgress = true,
        int maximumResolutionPixels = 8192,
        string? limitation = null)
    {
        if (maximumResolutionPixels < 16 || maximumResolutionPixels > 65536)
            throw new DomainValidationException(
                "A maximum render resolution must be within [16, 65536] pixels.", nameof(maximumResolutionPixels));

        return new RenderingCapabilities(
            ValidationFinding.Require(engineId, nameof(engineId), 80),
            ValidationFinding.Require(engineName, nameof(engineName), 120),
            supportsSoftLights,
            supportsShadows,
            supportsEnvironmentImages,
            supportsTransparentBackground,
            supportsBumpTextures,
            supportsPhysicallyBased,
            canCancel,
            reportsProgress,
            maximumResolutionPixels,
            ValidationFinding.Optional(limitation, 500, nameof(limitation)));
    }

    /// <summary>
    /// The capability this installation reports when no render engine could be inspected.
    ///
    /// Every optional feature is false and a limitation sentence says exactly why. This is the honest default, and it is what
    /// the application uses until a host reports real capabilities — rather than optimistically claiming features that then
    /// silently fail.
    /// </summary>
    public static RenderingCapabilities Unverified(string reason) => Create(
        "jj.engine.unverified",
        "No verified render engine",
        supportsSoftLights: false,
        supportsShadows: false,
        supportsEnvironmentImages: false,
        supportsTransparentBackground: false,
        supportsBumpTextures: false,
        supportsPhysicallyBased: false,
        canCancel: false,
        reportsProgress: false,
        maximumResolutionPixels: 4096,
        limitation: reason);
}
