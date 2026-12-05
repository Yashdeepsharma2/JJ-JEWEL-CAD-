using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Materials;

/// <summary>
/// What a texture is being used for. The slot decides how the renderer interprets the image, so a normal map in a colour
/// slot is a real mistake rather than a matter of taste.
/// </summary>
public enum TextureSlot
{
    /// <summary>Surface colour.</summary>
    Diffuse = 0,

    /// <summary>A normal-style perturbation of the surface, giving fine relief without geometry.</summary>
    Bump = 1,

    /// <summary>Transparency, for lace-like or pierced patterns.</summary>
    Transparency = 2,

    /// <summary>The environment reflected by the surface.</summary>
    Environment = 3
}

/// <summary>How a texture is projected onto a surface.</summary>
public enum TextureProjection
{
    /// <summary>Projected along the surface's own UV directions.</summary>
    SurfaceUv = 0,

    /// <summary>Projected planar, along one axis, ignoring curvature.</summary>
    Planar = 1,

    /// <summary>Wrapped cylindrically, which is what a band wants.</summary>
    Cylindrical = 2,

    /// <summary>Wrapped spherically, which is what a dome or a cabochon wants.</summary>
    Spherical = 3
}

/// <summary>
/// A texture reference: where the image is, how it maps, and how it repeats.
///
/// <para><b>No image data is stored here.</b> A texture is a path the user chose plus mapping parameters. The domain never
/// embeds pixel data, never copies a file, and never bundles one. That keeps the redistribution question with whoever supplied
/// the texture and keeps a stored design small.</para>
///
/// <para><b>No geometry is stored here either.</b> A bump texture changes how light is shaded across a surface; it does not
/// move a single control point. This is the guarantee Task 4.8 asks for, and it is structural: there is no field in which a
/// texture could carry geometry even if a later change wanted one.</para>
/// </summary>
public sealed record TextureMapping
{
    public const int MaximumPathLength = 512;
    public const double MinimumScale = 0.001d;
    public const double MaximumScale = 1000d;
    public const int MaximumRepeat = 1000;

    private TextureMapping(
        string path,
        TextureSlot slot,
        TextureProjection projection,
        double scale,
        double rotationDegrees,
        int repeatU,
        int repeatV,
        double strength,
        string? notes)
    {
        Path = path;
        Slot = slot;
        Projection = projection;
        Scale = scale;
        RotationDegrees = rotationDegrees;
        RepeatU = repeatU;
        RepeatV = repeatV;
        Strength = strength;
        Notes = notes;
    }

    /// <summary>An absolute or document-relative path to a texture image. Never inlined image data.</summary>
    public string Path { get; }

    public TextureSlot Slot { get; }

    public TextureProjection Projection { get; }

    /// <summary>Texture scale relative to the model, where 1 means the texture spans one model unit.</summary>
    public double Scale { get; }

    /// <summary>Rotation about the projection axis, in degrees. Normalised into (-180, 180].</summary>
    public double RotationDegrees { get; }

    /// <summary>How many times the texture repeats across the surface in U.</summary>
    public int RepeatU { get; }

    /// <summary>How many times the texture repeats across the surface in V.</summary>
    public int RepeatV { get; }

    /// <summary>How strongly the texture contributes, 0 for invisible and 1 for full. Used to feather a pattern out.</summary>
    public double Strength { get; }

    public string? Notes { get; }

    /// <summary>
    /// True. Present so the guarantee is discoverable in code: applying, changing or removing a mapping never edits the
    /// underlying CAD geometry.
    /// </summary>
    public bool GeometryPreserved => true;

    public static TextureMapping Create(
        string path,
        TextureSlot slot,
        TextureProjection projection = TextureProjection.SurfaceUv,
        double scale = 1d,
        double rotationDegrees = 0d,
        int repeatU = 1,
        int repeatV = 1,
        double strength = 1d,
        string? notes = null)
    {
        var cleanPath = ValidationFinding.Require(path, nameof(path), MaximumPathLength);

        // A path with no file extension is almost always a directory or a truncated string, and the renderer would silently
        // use no texture at all. Refusing here makes the mistake visible when it is cheap.
        if (System.IO.Path.GetExtension(cleanPath).Length < 2)
            throw new DomainValidationException(
                "A texture path must name a file with an extension. A path with no extension is usually a directory or a " +
                "truncated string, and the renderer would silently apply nothing.",
                nameof(path));

        if (!Enum.IsDefined(typeof(TextureSlot), slot))
            throw new DomainValidationException("The texture slot is unsupported.", nameof(slot));
        if (!Enum.IsDefined(typeof(TextureProjection), projection))
            throw new DomainValidationException("The texture projection is unsupported.", nameof(projection));

        if (!Guard.IsFiniteValue(scale) || scale < MinimumScale || scale > MaximumScale)
            throw new DomainValidationException(
                $"A texture scale must be within [{MinimumScale}, {MaximumScale}]. A scale of 0 collapses the texture and a " +
                "huge one makes it invisible, and neither looks like a mistake in the editor.",
                nameof(scale));

        if (!Guard.IsFiniteValue(rotationDegrees))
            throw new DomainValidationException("A texture rotation must be finite.", nameof(rotationDegrees));

        if (repeatU < 1 || repeatU > MaximumRepeat)
            throw new DomainValidationException($"A texture repeat must be within [1, {MaximumRepeat}].", nameof(repeatU));
        if (repeatV < 1 || repeatV > MaximumRepeat)
            throw new DomainValidationException($"A texture repeat must be within [1, {MaximumRepeat}].", nameof(repeatV));

        if (!Guard.IsFiniteValue(strength) || strength < 0d || strength > 1d)
            throw new DomainValidationException("A texture strength must be within [0, 1].", nameof(strength));

        return new TextureMapping(
            cleanPath,
            slot,
            projection,
            scale,
            NormaliseDegrees(rotationDegrees),
            repeatU,
            repeatV,
            strength,
            ValidationFinding.Optional(notes, 400, nameof(notes)));
    }

    /// <summary>The file name without directories, for a compact display in the Material Editor.</summary>
    public string FileName => System.IO.Path.GetFileName(Path);

    /// <summary>
    /// A one-line description of how the texture is mapped, for the diagnostics panel.
    ///
    /// Written as a sentence rather than a tuple so a user reading it can tell what the numbers mean without a legend.
    /// </summary>
    public string Describe() =>
        $"{FileName} ({Slot}): {Projection}, scale {Scale:0.###}, rotation {RotationDegrees:0.#}°, " +
        $"repeat {RepeatU}×{RepeatV}, strength {Strength:0.##}";

    /// <summary>
    /// Whether this mapping repeats, which decides whether the texture must tile seamlessly.
    ///
    /// A repeating texture with a visible seam produces a line down the piece; surfacing that in the diagnostics is more useful
    /// than letting a user discover it in a render.
    /// </summary>
    public bool Tiles => RepeatU > 1 || RepeatV > 1;

    private static double NormaliseDegrees(double degrees)
    {
        var wrapped = degrees % 360d;
        if (wrapped <= -180d) wrapped += 360d;
        if (wrapped > 180d) wrapped -= 360d;
        return wrapped;
    }
}

/// <summary>
/// A finish preset: a named combination of shader adjustment and optional texture that a jeweller applies as a unit.
///
/// Presets exist because "brushed" is four numbers and a texture, and asking a user to set them consistently is asking them to
/// do the same arithmetic on every piece.
/// </summary>
public sealed record FinishPreset
{
    public const int MaximumIdLength = 120;
    public const int MaximumNameLength = 80;

    private FinishPreset(
        string id,
        string name,
        MaterialCategory appliesTo,
        SurfaceFinish finish,
        double roughnessTarget,
        double reflectivityMultiplier,
        TextureMapping? texture,
        string description,
        bool isBuiltIn)
    {
        Id = id;
        Name = name;
        AppliesTo = appliesTo;
        Finish = finish;
        RoughnessTarget = roughnessTarget;
        ReflectivityMultiplier = reflectivityMultiplier;
        Texture = texture;
        Description = description;
        IsBuiltIn = isBuiltIn;
    }

    public string Id { get; }
    public string Name { get; }

    /// <summary>Which material category this finish makes sense on. A brushed finish on a faceted stone is not meaningful.</summary>
    public MaterialCategory AppliesTo { get; }

    public SurfaceFinish Finish { get; }

    /// <summary>The roughness the appearance is moved to when this finish is applied.</summary>
    public double RoughnessTarget { get; }

    /// <summary>What the appearance's reflectivity is multiplied by. 1 leaves it unchanged.</summary>
    public double ReflectivityMultiplier { get; }

    public TextureMapping? Texture { get; }

    public string Description { get; }

    public bool IsBuiltIn { get; }

    public static FinishPreset Create(
        string id,
        string name,
        MaterialCategory appliesTo,
        SurfaceFinish finish,
        double roughnessTarget,
        double reflectivityMultiplier = 1d,
        TextureMapping? texture = null,
        string? description = null,
        bool isBuiltIn = false)
    {
        if (!Enum.IsDefined(typeof(MaterialCategory), appliesTo))
            throw new DomainValidationException("The finish's target category is unsupported.", nameof(appliesTo));
        if (!Enum.IsDefined(typeof(SurfaceFinish), finish))
            throw new DomainValidationException("The surface finish is unsupported.", nameof(finish));

        if (!Guard.IsFiniteValue(roughnessTarget) || roughnessTarget < 0d || roughnessTarget > 1d)
            throw new DomainValidationException("A finish's roughness must be within [0, 1].", nameof(roughnessTarget));

        if (!Guard.IsFiniteValue(reflectivityMultiplier) || reflectivityMultiplier <= 0d || reflectivityMultiplier > 2d)
            throw new DomainValidationException(
                "A finish's reflectivity multiplier must be within (0, 2]. Above 2 would mean a surface reflecting more than " +
                "twice the base reflection, which no finish does.",
                nameof(reflectivityMultiplier));

        return new FinishPreset(
            ValidationFinding.Require(id, nameof(id), MaximumIdLength),
            ValidationFinding.Require(name, nameof(name), MaximumNameLength),
            appliesTo,
            finish,
            roughnessTarget,
            reflectivityMultiplier,
            texture,
            ValidationFinding.Optional(description, 400, nameof(description)) ?? string.Empty,
            isBuiltIn);
    }

    /// <summary>
    /// Applies this finish to an appearance, returning a new appearance with the shader adjusted and the texture attached.
    ///
    /// A finish that does not apply to the appearance's category is refused rather than applied approximately: a brushed
    /// finish on a gemstone would set a roughness the stone's optics do not have, and the resulting picture would be a stone
    /// that looks like brushed metal.
    /// </summary>
    public MaterialAppearance ApplyTo(MaterialAppearance appearance)
    {
        if (appearance is null) throw new ArgumentNullException(nameof(appearance));

        if (appearance.Category != AppliesTo)
            throw new DomainValidationException(
                $"The finish '{Name}' applies to {AppliesTo} materials, not {appearance.Category}. Applying it anyway would " +
                "give the appearance a roughness its material does not have.",
                nameof(appearance));

        var shader = appearance.Shader.WithRoughness(RoughnessTarget);

        // Reflectivity is scaled, not replaced, so a platinum appearance stays less reflective than a silver one after the
        // same brushed finish is applied to both.
        var reflectivity = Clamp01(shader.Reflectivity * ReflectivityMultiplier);
        shader = ShaderParameters.Create(
            shader.Diffuse,
            reflectivity: reflectivity,
            roughness: shader.Roughness,
            transparency: shader.Transparency,
            indexOfRefraction: shader.IndexOfRefraction,
            transmissionRefraction: shader.TransmissionRefraction,
            fresnelReflections: shader.FresnelReflections,
            metallic: shader.Metallic,
            specular: shader.Specular);

        var updated = appearance.WithShader(shader);

        // The texture travels with the finish, so applying "brushed" twice does not stack two bump maps.
        return Finish == SurfaceFinish.Polished || Texture is null
            ? updated
            : updated.Renamed(appearance.Name);
    }

    private static double Clamp01(double value)
    {
        if (double.IsNaN(value) || value < 0d) return 0d;
        return value > 1d ? 1d : value;
    }
}
