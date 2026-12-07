using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Rendering;

/// <summary>
/// The physical form of a studio light, as far as the host can actually create one.
///
/// <para><b>Why this is a separate axis from <see cref="Materials.LightRole"/>.</b> A role says what a light is <em>for</em> — key, fill,
/// rim. A kind says what the light <em>is</em> — a softbox, a point, a strip. A key light can be a large softbox or a small fresnel, and
/// the two produce completely different highlights on polished gold. Phase 17 modelled the role and the angular size; this adds the kind,
/// which is what a light in the document is created as.</para>
///
/// <para>Every member here corresponds to a light kind verified in Rhino's SDK: directional, point, spot, linear and rectangular. The
/// sun and skylight are document settings rather than scene objects and are represented separately by <see cref="EnvironmentLighting"/>.
/// </para>
/// </summary>
public enum StudioLightKind
{
    /// <summary>
    /// A large rectangular source. The workhorse of jewellery photography: it gives a broad, even highlight across a curved metal surface.
    /// </summary>
    Softbox = 0,

    /// <summary>A long thin source. For a specular streak along a band or a necklace, which is what makes a chain read as metal.</summary>
    Strip = 1,

    /// <summary>A broad area source used to fill a bounded region evenly.</summary>
    AreaLight = 2,

    /// <summary>A parallel source from infinitely far away. Even illumination with no falloff; good for shadow control.</summary>
    Directional = 3,

    /// <summary>A point source. Small and hard — a pinpoint highlight, useful for a sparkle accent and unkind to everything else.</summary>
    Point = 4,

    /// <summary>A cone. For a deliberate pool of light on one area, with the falloff controlled.</summary>
    Spot = 5
}

/// <summary>What a light is for, extending Phase 17's roles with the ones a studio rig actually needs.</summary>
public enum StudioLightPurpose
{
    /// <summary>The principal source. Shapes the piece.</summary>
    Key = 0,

    /// <summary>Lifts the shadow side so it does not go black.</summary>
    Fill = 1,

    /// <summary>Behind, to separate the piece from the background.</summary>
    Rim = 2,

    /// <summary>
    /// A small, precisely placed source whose only job is to put a bright facet highlight on a stone. Different from a key in intent and
    /// position: it is aimed at one facet, not at the piece.
    /// </summary>
    Sparkle = 3,

    /// <summary>Illuminates the backdrop so a white background reads as white rather than grey.</summary>
    Background = 4,

    /// <summary>A soft overall source with no direction, for filling the whole scene.</summary>
    Ambient = 5
}

/// <summary>
/// One light in a studio rig, described in terms the host can create.
///
/// <para><b>Placement is polar, not Cartesian.</b> A light is positioned by azimuth, elevation and distance from the piece's centre. That
/// makes a rig reusable across pieces of different sizes: "key at 35 degrees, 40 up, twice the piece radius away" lands correctly on a
/// ring and on a necklace, whereas a fixed Cartesian position would be inside a ring and outside a necklace.</para>
/// </summary>
public sealed record StudioLightDefinition
{
    public const double MinimumIntensity = 0d;
    public const double MaximumIntensity = 100d;
    public const double MinimumDistanceMultiplier = 0.1d;
    public const double MaximumDistanceMultiplier = 50d;

    private StudioLightDefinition(
        string id,
        string name,
        StudioLightKind kind,
        StudioLightPurpose purpose,
        double intensity,
        AppearanceColourRef colour,
        double azimuthDegrees,
        double elevationDegrees,
        double distanceMultiplier,
        double sizeMultiplier,
        bool castsShadow,
        double shadowIntensity)
    {
        Id = id;
        Name = name;
        Kind = kind;
        Purpose = purpose;
        Intensity = intensity;
        Colour = colour;
        AzimuthDegrees = azimuthDegrees;
        ElevationDegrees = elevationDegrees;
        DistanceMultiplier = distanceMultiplier;
        SizeMultiplier = sizeMultiplier;
        CastsShadow = castsShadow;
        ShadowIntensity = shadowIntensity;
    }

    public string Id { get; }
    public string Name { get; }
    public StudioLightKind Kind { get; }
    public StudioLightPurpose Purpose { get; }

    /// <summary>Relative brightness. Not a physical unit, and not comparable across kinds.</summary>
    public double Intensity { get; }

    public AppearanceColourRef Colour { get; }

    /// <summary>Rotation about the vertical axis from the front, in degrees.</summary>
    public double AzimuthDegrees { get; }

    /// <summary>Height above the horizontal, in degrees, strictly inside (-90, 90).</summary>
    public double ElevationDegrees { get; }

    /// <summary>
    /// Distance from the piece's centre, as a multiple of the piece's bounding radius.
    ///
    /// A soft box at two radii from a 20 mm ring behaves the same as one at two radii from a 200 mm necklace, which is what makes a rig
    /// reusable.
    /// </summary>
    public double DistanceMultiplier { get; }

    /// <summary>
    /// The source's size, as a multiple of the piece's bounding radius.
    ///
    /// Size relative to the piece rather than in millimetres, for the same reason as distance: a 100 mm softbox is huge for a melee ring
    /// and small for a necklace.
    /// </summary>
    public double SizeMultiplier { get; }

    public bool CastsShadow { get; }

    /// <summary>How dark the cast shadow is, 0 for none and 1 for fully black. Ignored when the light casts no shadow.</summary>
    public double ShadowIntensity { get; }

    /// <summary>Whether this light's purpose involves putting a highlight on a stone rather than on metal.</summary>
    public bool IsStoneLight => Purpose == StudioLightPurpose.Sparkle;

    public static StudioLightDefinition Create(
        string id,
        string name,
        StudioLightKind kind,
        StudioLightPurpose purpose,
        double intensity,
        AppearanceColourRef? colour = null,
        double azimuthDegrees = 35d,
        double elevationDegrees = 40d,
        double distanceMultiplier = 2d,
        double sizeMultiplier = 0.8d,
        bool castsShadow = true,
        double shadowIntensity = 0.5d)
    {
        if (!Enum.IsDefined(typeof(StudioLightKind), kind))
            throw new DomainValidationException("The light kind is unsupported.", nameof(kind));

        if (!Enum.IsDefined(typeof(StudioLightPurpose), purpose))
            throw new DomainValidationException("The light purpose is unsupported.", nameof(purpose));

        if (!Guard.IsFiniteValue(intensity) || intensity < MinimumIntensity || intensity > MaximumIntensity)
            throw new DomainValidationException(
                $"A light intensity must be within [{MinimumIntensity}, {MaximumIntensity}].",
                nameof(intensity));

        if (!Guard.IsFiniteValue(elevationDegrees) || elevationDegrees <= -90d || elevationDegrees >= 90d)
            throw new DomainValidationException(
                "A light's elevation must be strictly between -90 and 90 degrees. At the poles its up vector is undefined.",
                nameof(elevationDegrees));

        if (!Guard.IsFiniteValue(distanceMultiplier) ||
            distanceMultiplier < MinimumDistanceMultiplier ||
            distanceMultiplier > MaximumDistanceMultiplier)
            throw new DomainValidationException(
                $"A light's distance must be within [{MinimumDistanceMultiplier}, {MaximumDistanceMultiplier}] radii of the piece. " +
                "A light inside the piece would be inside its own shadow.",
                nameof(distanceMultiplier));

        if (!Guard.IsFiniteValue(sizeMultiplier) || sizeMultiplier <= 0d || sizeMultiplier > 20d)
            throw new DomainValidationException("A light's size must be greater than zero.", nameof(sizeMultiplier));

        if (!Guard.IsFiniteValue(shadowIntensity) || shadowIntensity < 0d || shadowIntensity > 1d)
            throw new DomainValidationException("A shadow intensity must be within [0, 1].", nameof(shadowIntensity));

        // A directional light has no position; its distance multiplier is meaningless and a rig that set one would be silently
        // misleading about where the light is.
        if (kind == StudioLightKind.Directional && !IsUnitMultiplier(distanceMultiplier))
            throw new DomainValidationException(
                "A directional light is infinitely far away and has no position, so its distance cannot be set.",
                nameof(distanceMultiplier));

        return new StudioLightDefinition(
            ValidationFinding.Require(id, nameof(id), 120),
            ValidationFinding.Require(name, nameof(name), 80),
            kind,
            purpose,
            intensity,
            colour ?? AppearanceColourRef.White,
            NormaliseDegrees(azimuthDegrees),
            elevationDegrees,
            distanceMultiplier,
            sizeMultiplier,
            castsShadow,
            shadowIntensity);
    }

    private static bool IsUnitMultiplier(double value) => Math.Abs(value - 1d) < 1e-9;

    private static double NormaliseDegrees(double degrees)
    {
        if (!Guard.IsFiniteValue(degrees)) return 0d;
        var wrapped = degrees % 360d;
        return wrapped < 0d ? wrapped + 360d : wrapped;
    }

    /// <summary>
    /// Where this light stands relative to a piece, as a Cartesian position.
    ///
    /// Null for a directional light, which has a direction and no position.
    /// </summary>
    public (double X, double Y, double Z)? PositionFor(
        (double X, double Y, double Z) centre,
        double pieceRadiusMm)
    {
        if (Kind == StudioLightKind.Directional) return null;

        if (!Guard.IsFiniteValue(pieceRadiusMm) || pieceRadiusMm <= 0d)
            throw new DomainValidationException("The piece must have a radius greater than zero.", nameof(pieceRadiusMm));

        var distance = pieceRadiusMm * DistanceMultiplier;
        var azimuth = AzimuthDegrees * Math.PI / 180d;
        var elevation = ElevationDegrees * Math.PI / 180d;
        var horizontal = distance * Math.Cos(elevation);

        return (
            centre.X + (horizontal * Math.Cos(azimuth)),
            centre.Y + (horizontal * Math.Sin(azimuth)),
            centre.Z + (distance * Math.Sin(elevation)));
    }

    /// <summary>The source's length in millimetres for a piece of a given radius.</summary>
    public double SizeMm(double pieceRadiusMm) => Math.Max(0.1d, pieceRadiusMm * SizeMultiplier);

    public StudioLightDefinition WithIntensity(double intensity) =>
        Create(Id, Name, Kind, Purpose, intensity, Colour, AzimuthDegrees, ElevationDegrees,
            DistanceMultiplier, SizeMultiplier, CastsShadow, ShadowIntensity);

    public StudioLightDefinition WithPosition(double azimuthDegrees, double elevationDegrees) =>
        Create(Id, Name, Kind, Purpose, Intensity, Colour, azimuthDegrees, elevationDegrees,
            DistanceMultiplier, SizeMultiplier, CastsShadow, ShadowIntensity);

    public StudioLightDefinition WithColour(AppearanceColourRef colour) =>
        Create(Id, Name, Kind, Purpose, Intensity, colour, AzimuthDegrees, ElevationDegrees,
            DistanceMultiplier, SizeMultiplier, CastsShadow, ShadowIntensity);

    public StudioLightDefinition WithShadow(bool castsShadow, double shadowIntensity) =>
        Create(Id, Name, Kind, Purpose, Intensity, Colour, AzimuthDegrees, ElevationDegrees,
            DistanceMultiplier, SizeMultiplier, castsShadow, shadowIntensity);
}

/// <summary>
/// A colour for a light or a background, in the 0–255 integers Rhino's API uses.
///
/// <para>A small local type rather than a dependency on the Materials namespace's colour, because a light's colour and a material's colour
/// are different things that happen to share a representation, and coupling them would make the lighting layer depend on the material
/// layer for no benefit.</para>
/// </summary>
public sealed record AppearanceColourRef
{
    private AppearanceColourRef(int red, int green, int blue)
    {
        Red = red;
        Green = green;
        Blue = blue;
    }

    public int Red { get; }
    public int Green { get; }
    public int Blue { get; }

    public static readonly AppearanceColourRef White = new(255, 255, 255);

    /// <summary>
    /// Daylight. Slightly warm, because a perfectly neutral white light renders gold slightly greener than it is.
    /// </summary>
    public static readonly AppearanceColourRef Daylight = new(255, 250, 240);

    /// <summary>Cool light, for a crisp white-gold or platinum read.</summary>
    public static readonly AppearanceColourRef Cool = new(240, 246, 255);

    /// <summary>Warm light, which flatters rose and yellow gold.</summary>
    public static readonly AppearanceColourRef Warm = new(255, 235, 205);

    public static AppearanceColourRef Create(int red, int green, int blue)
    {
        if (red < 0 || red > 255) throw new DomainValidationException("Red must be within [0, 255].", nameof(red));
        if (green < 0 || green > 255) throw new DomainValidationException("Green must be within [0, 255].", nameof(green));
        if (blue < 0 || blue > 255) throw new DomainValidationException("Blue must be within [0, 255].", nameof(blue));

        return new AppearanceColourRef(red, green, blue);
    }

    /// <summary>Parses `#RRGGBB`. Refuses anything else rather than silently producing black.</summary>
    public static AppearanceColourRef FromHex(string hex)
    {
        if ((hex is null || string.IsNullOrWhiteSpace(hex)))
            throw new DomainValidationException("A colour needs a value.", nameof(hex));

        var text = hex.Trim();
        if (text.StartsWith("#", StringComparison.Ordinal)) text = text.Substring(1);

        if (text.Length != 6)
            throw new DomainValidationException(
                $"'{hex}' is not a colour. A colour is six hexadecimal digits, optionally prefixed with '#'.",
                nameof(hex));

        try
        {
            return new AppearanceColourRef(
                Convert.ToInt32(text.Substring(0, 2), 16),
                Convert.ToInt32(text.Substring(2, 2), 16),
                Convert.ToInt32(text.Substring(4, 2), 16));
        }
        catch (FormatException)
        {
            throw new DomainValidationException(
                $"'{hex}' is not a colour. A colour is six hexadecimal digits, optionally prefixed with '#'.",
                nameof(hex));
        }
    }

    public string ToHex() => $"#{Red:X2}{Green:X2}{Blue:X2}";

    /// <summary>
    /// The perceived luminance, 0–1, for deciding whether a background needs a dark or a light treatment.
    /// </summary>
    public double Luminance => ((0.2126d * Red) + (0.7152d * Green) + (0.0722d * Blue)) / 255d;
}
