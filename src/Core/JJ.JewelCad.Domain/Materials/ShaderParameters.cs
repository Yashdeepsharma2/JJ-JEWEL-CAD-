using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Materials;

/// <summary>
/// What kind of thing a material appearance is for.
///
/// The categories are not decoration. A gemstone and a metal have genuinely different appearance controls — a stone has
/// refraction and transmission, a metal has reflectivity and no meaningful refraction — and putting a gemstone preset on a
/// shank because both are "materials" is the sort of mistake a picker arranged by category prevents.
/// </summary>
public enum MaterialCategory
{
    Metal = 0,
    Gemstone = 1,
    Enamel = 2,
    Ceramic = 3,
    Coating = 4,

    /// <summary>Rubber, wood, leather, thread and anything a jeweller models but this installation does not classify.</summary>
    Other = 5
}

/// <summary>
/// The surface finish of a metal, which is an appearance property and never a manufacturing claim.
///
/// A "brushed" appearance does not assert that the piece was brushed by any particular process, and a "matte" appearance does
/// not assert a measured surface roughness in micrometres. It is a picture. The manufacturing properties that a workshop
/// actually needs are in <see cref="JewelleryMaterial"/> and the Phase 15 rules, and this type deliberately does not touch
/// them.
/// </summary>
public enum SurfaceFinish
{
    Polished = 0,
    Brushed = 1,
    Satin = 2,
    Matte = 3,
    Hammered = 4,
    Textured = 5
}

/// <summary>
/// How a gemstone appearance behaves with light, in the coarse terms a real-time viewport can actually honour.
///
/// These are three buckets, not a radiometric model. A transparent stone shows what is behind it; a translucent one glows
/// with transmitted light but does not resolve an image; an opaque one transmits nothing. Labeling a preset with one of
/// these is a description of the shader, not an identification of a stone.
/// </summary>
public enum GemstoneTransmission
{
    Transparent = 0,
    Translucent = 1,
    Opaque = 2
}

/// <summary>
/// An appearance parameter that carries its own provenance.
///
/// A number with no source is a number a jeweller cannot check. Where an appearance value corresponds to something real —
/// a refractive index from a reference table, a colour from a supplier's swatch — the source travels with it so the Material
/// Editor can show where it came from and a reviewer can disagree with it.
///
/// Values with no external referent (a stylistic roughness choice, for instance) are marked
/// <see cref="AppearanceProvenance.Stylistic"/> rather than being given a fake citation.
/// </summary>
public enum AppearanceProvenance
{
    /// <summary>A rendering preference chosen for appearance. Not a measurement of anything.</summary>
    Stylistic = 0,

    /// <summary>From a published reference table; the source names which.</summary>
    Reference = 1,

    /// <summary>From a supplier's swatch or data sheet naming the specific supplier.</summary>
    Supplier = 2,

    /// <summary>Entered by the user from their own measurement or specification.</summary>
    UserEntered = 3
}

/// <summary>
/// A colour a viewport can display, stored as sRGB components rather than a packed integer.
///
/// The components are kept separate because every operation this phase performs on a colour — tinting a gemstone, comparing
/// two metals, compositing an enamel over a surface — is per-channel, and unpacking an integer for each is how a colour ends
/// up one byte wrong.
///
/// <para><b>This is a display colour.</b> It is an 8-bit sRGB value chosen to look like the material on screen. It is not a
/// spectral measurement, it is not colour-managed, and it must never be compared against a real object to "verify" a
/// material. See <see cref="MaterialAppearance.ColourIsIllustrative"/>.</para>
/// </summary>
public sealed record AppearanceColour
{
    public AppearanceColour(byte red, byte green, byte blue)
    {
        Red = red;
        Green = green;
        Blue = blue;
    }

    public byte Red { get; private init; }
    public byte Green { get; private init; }
    public byte Blue { get; private init; }

    /// <summary>Parses <c>#RRGGBB</c>. The leading hash is optional; the six digits are not.</summary>
    public static AppearanceColour FromHex(string? hex)
    {
        if ((hex is null || string.IsNullOrWhiteSpace(hex)))
            throw new DomainValidationException("A colour is required.", nameof(hex));

        var trimmed = hex.Trim();
        if (trimmed.Length > 0 && trimmed[0] == '#') trimmed = trimmed.Substring(1);

        if (trimmed.Length != 6 || !trimmed.All(Uri.IsHexDigit))
            throw new DomainValidationException(
                "A colour must be six hexadecimal digits, optionally prefixed with '#'. A three-digit shorthand or a named " +
                "colour is ambiguous and is refused rather than guessed.",
                nameof(hex));

        return new AppearanceColour(
            Convert.ToByte(trimmed.Substring(0, 2), 16),
            Convert.ToByte(trimmed.Substring(2, 2), 16),
            Convert.ToByte(trimmed.Substring(4, 2), 16));
    }

    /// <summary>Returns the colour as <c>#RRGGBB</c>, upper case.</summary>
    public string ToHex() => $"#{Red:X2}{Green:X2}{Blue:X2}";

    /// <summary>
    /// The perceptual lightness on a 0–1 scale, using the sRGB luma weights.
    ///
    /// Used to decide whether label text on a material swatch must be light or dark. It is a display decision, not a
    /// colour-space conversion, and the weights are the standard sRGB ones rather than a linear-light approximation that
    /// would make mid-tones wrong.
    /// </summary>
    public double Luma => (0.299d * Red + 0.587d * Green + 0.114d * Blue) / 255d;

    /// <summary>True when a dark colour would read poorly on this one.</summary>
    public bool NeedsDarkText => Luma > 0.55d;

    /// <summary>
    /// A copy lightened by a fraction of the distance to white.
    ///
    /// <paramref name="amount"/> of 0 returns the same colour and 1 returns white. Used to build a highlight tint from a
    /// base colour without needing a second hand-picked constant per preset.
    /// </summary>
    public AppearanceColour Lighten(double amount)
    {
        if (!Guard.IsFiniteValue(amount) || amount < 0d || amount > 1d)
            throw new DomainValidationException("A lightening amount must be within [0, 1].", nameof(amount));

        return new AppearanceColour(
            MixToByte(Red, 255, amount),
            MixToByte(Green, 255, amount),
            MixToByte(Blue, 255, amount));
    }

    /// <summary>A copy darkened by a fraction of the distance to black.</summary>
    public AppearanceColour Darken(double amount)
    {
        if (!Guard.IsFiniteValue(amount) || amount < 0d || amount > 1d)
            throw new DomainValidationException("A darkening amount must be within [0, 1].", nameof(amount));

        return new AppearanceColour(
            MixToByte(Red, 0, amount),
            MixToByte(Green, 0, amount),
            MixToByte(Blue, 0, amount));
    }

    public override string ToString() => ToHex();

    private static byte MixToByte(byte from, byte toward, double amount)
    {
        var value = from + (toward - from) * amount;
        if (value <= 0d) return 0;
        if (value >= 255d) return 255;
        return (byte)Math.Round(value, MidpointRounding.AwayFromZero);
    }
}

/// <summary>
/// The shader parameters a viewport can display: colour, reflectivity, roughness and the rest.
///
/// Everything here is a <b>visual</b> property. None of it is measured, none of it is a manufacturing specification, and none
/// of it may be used to infer what a piece is made of. A gold-coloured appearance is a gold-coloured appearance; it is not
/// gold, and this type contains no density, no karat and no alloy whatsoever.
///
/// The physical record is <see cref="JewelleryMaterial"/>, and the only link between them is an
/// <see cref="MaterialAppearance.PhysicalMaterialId"/> — an identifier, not an inference from the colour.
/// </summary>
public sealed record ShaderParameters
{
    private ShaderParameters(
        AppearanceColour diffuse,
        AppearanceColour? specular,
        double reflectivity,
        double roughness,
        double glossiness,
        double transparency,
        double indexOfRefraction,
        double transmissionRefraction,
        bool fresnelReflections,
        double metallic)
    {
        Diffuse = diffuse;
        Specular = specular;
        Reflectivity = reflectivity;
        Roughness = roughness;
        Glossiness = glossiness;
        Transparency = transparency;
        IndexOfRefraction = indexOfRefraction;
        TransmissionRefraction = transmissionRefraction;
        FresnelReflections = fresnelReflections;
        Metallic = metallic;
    }

    /// <summary>The base body colour.</summary>
    public AppearanceColour Diffuse { get; private init; }

    /// <summary>The colour of the specular highlight, when a preset wants it tinted separately. Null means "use the diffuse".</summary>
    public AppearanceColour? Specular { get; private init; }

    /// <summary>How much light the surface reflects, 0–1.</summary>
    public double Reflectivity { get; private init; }

    /// <summary>
    /// Surface roughness, 0 for mirror-smooth and 1 for fully diffuse.
    ///
    /// This is the parameter a Material Editor exposes directly because it is the one a jeweller reasons about: polished,
    /// satin, matte. It is deliberately the complement of glossiness rather than a duplicate of it — see <see cref="Glossiness"/>.
    /// </summary>
    public double Roughness { get; private init; }

    /// <summary>
    /// How sharp reflections and transmitted images are, 0–1.
    ///
    /// Derived as <c>1 - Roughness</c> and stored rather than recomputed, because Rhino's material model has separate
    /// reflection-glossiness and refraction-glossiness slots and a gemstone needs them set from one authoring choice.
    /// </summary>
    public double Glossiness { get; private init; }

    /// <summary>Body transparency, 0 for opaque and 1 for fully clear.</summary>
    public double Transparency { get; private init; }

    /// <summary>
    /// Refractive index, or 1 for a surface that does not refract.
    ///
    /// A metal has no meaningful refractive index and is given 1.0 rather than a plausible-looking 1.5, so that nothing
    /// downstream can mistake it for a transparent material.
    /// </summary>
    public double IndexOfRefraction { get; private init; }

    /// <summary>Sharpness of the transmitted image through a transparent material, 0–1.</summary>
    public double TransmissionRefraction { get; private init; }

    public bool FresnelReflections { get; private init; }

    /// <summary>
    /// The metallic response, 0 for dielectric and 1 for metal.
    ///
    /// Kept because a PBR viewport uses it to decide whether the specular tint comes from the base colour, which is what makes
    /// gold look like gold rather than like yellow plastic.
    /// </summary>
    public double Metallic { get; private init; }

    /// <summary>
    /// Builds a set of parameters, refusing any value outside its range.
    ///
    /// Every number is range-checked here rather than at the call site. A roughness of 3 would silently clamp inside the
    /// viewport and the editor would show a value the renderer never used.
    /// </summary>
    public static ShaderParameters Create(
        AppearanceColour diffuse,
        double reflectivity = 0.5d,
        double roughness = 0.3d,
        double transparency = 0d,
        double indexOfRefraction = 1d,
        double transmissionRefraction = 0.5d,
        bool fresnelReflections = true,
        double metallic = 0d,
        AppearanceColour? specular = null)
    {
        if (diffuse is null) throw new ArgumentNullException(nameof(diffuse));

        RequireUnit(reflectivity, nameof(reflectivity));
        RequireUnit(roughness, nameof(roughness));
        RequireUnit(transparency, nameof(transparency));
        RequireUnit(transmissionRefraction, nameof(transmissionRefraction));
        RequireUnit(metallic, nameof(metallic));

        // An IOR of 1 is "no refraction". Below 1 would mean a material in which light travels faster than in vacuum, which
        // is not a thing, and is the signature of a value entered as a reciprocal.
        if (!Guard.IsFiniteValue(indexOfRefraction) || indexOfRefraction < 1d || indexOfRefraction > 4d)
            throw new DomainValidationException(
                "A refractive index must be within [1, 4]. An opaque surface uses exactly 1; a value below 1 is impossible " +
                "and is usually a reciprocal entered by mistake.",
                nameof(indexOfRefraction));

        return new ShaderParameters(
            diffuse,
            specular,
            reflectivity,
            roughness,
            1d - roughness,
            transparency,
            indexOfRefraction,
            transmissionRefraction,
            fresnelReflections,
            metallic);
    }

    /// <summary>A copy with new roughness, keeping glossiness consistent.</summary>
    public ShaderParameters WithRoughness(double roughness)
    {
        RequireUnit(roughness, nameof(roughness));
        return this with { Roughness = roughness, Glossiness = 1d - roughness };
    }

    /// <summary>A copy with a new diffuse colour.</summary>
    public ShaderParameters WithDiffuse(AppearanceColour diffuse)
    {
        if (diffuse is null) throw new ArgumentNullException(nameof(diffuse));
        return this with { Diffuse = diffuse };
    }

    /// <summary>
    /// A copy with a new specular tint.
    ///
    /// Exists as a method because <c>with</c> cannot reach a get-only property from another type, and a tinted highlight is
    /// what makes a coloured stone read as a stone rather than as tinted glass. Null restores "use the diffuse colour".
    /// </summary>
    public ShaderParameters WithSpecular(AppearanceColour? specular) => this with { Specular = specular };

    private static void RequireUnit(double value, string parameter)
    {
        if (!Guard.IsFiniteValue(value) || value < 0d || value > 1d)
            throw new DomainValidationException("A shader value must be within [0, 1].", parameter);
    }
}
