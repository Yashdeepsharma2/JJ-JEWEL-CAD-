using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Materials;

/// <summary>
/// A material appearance: what a surface looks like, with the identity of what it <em>is</em> carried alongside rather than
/// folded in.
///
/// <para><b>The central rule of Phase 17.</b> Appearance and composition are two records, linked by an identifier and never
/// by an inference. A yellow appearance is not "18 kt gold"; it is a yellow appearance whose
/// <see cref="PhysicalMaterialId"/> may point at a gold record — or may point at nothing at all, which is the honest state of
/// a piece somebody has not decided the metal for yet. Nothing in this type may be used to conclude what a piece is made
/// of.</para>
///
/// <para>This is why <see cref="ShaderParameters"/> contains no density, no karat and no alloy, and why this record refers to
/// <see cref="JewelleryMaterial"/> by id rather than embedding it. A record that held both would let a rendering change alter
/// a weight estimate, and a weight estimate is money.</para>
/// </summary>
public sealed record MaterialAppearance
{
    public const int MaximumIdLength = 120;
    public const int MaximumNameLength = 80;
    public const int MaximumDescriptionLength = 400;
    public const int MaximumNotesLength = 600;

    private MaterialAppearance(
        string id,
        int version,
        string name,
        MaterialCategory category,
        ShaderParameters shader,
        SurfaceFinish finish,
        string? physicalMaterialId,
        int? physicalMaterialVersion,
        GemstoneTransmission? transmission,
        TextureMapping? texture,
        string? description,
        string? notes,
        bool isBuiltIn,
        AppearanceProvenance colourProvenance,
        string? colourSource)
    {
        Id = id;
        Version = version;
        Name = name;
        Category = category;
        Shader = shader;
        Finish = finish;
        PhysicalMaterialId = physicalMaterialId;
        PhysicalMaterialVersion = physicalMaterialVersion;
        Transmission = transmission;
        Texture = texture;
        Description = description;
        Notes = notes;
        IsBuiltIn = isBuiltIn;
        ColourProvenance = colourProvenance;
        ColourSource = colourSource;
    }

    /// <summary>A stable identifier such as <c>jj.appearance.metal.gold.yellow.polished</c>.</summary>
    public string Id { get; }

    /// <summary>
    /// The appearance's version, incremented when a built-in preset's numbers change.
    ///
    /// A design records the version it was made with, so a workshop reopening a six-month-old file sees the appearance that
    /// was approved, not whatever the preset has since become.
    /// </summary>
    public int Version { get; }

    public string Name { get; }

    public MaterialCategory Category { get; }

    public ShaderParameters Shader { get; }

    /// <summary>The nominal surface finish. A rendering descriptor, never a manufacturing specification.</summary>
    public SurfaceFinish Finish { get; }

    /// <summary>
    /// The id of the <see cref="JewelleryMaterial"/> this appearance is intended to accompany, or null when none has been
    /// chosen.
    ///
    /// <para><b>This is a link, not a proof.</b> It records an intention: "this is the appearance for the metal we selected".
    /// Nothing validates that the appearance's colour matches the metal's nominal colour, because a jeweller may well want a
    /// white-looking appearance on a yellow alloy for a contrast effect, and because no colour can prove a composition.</para>
    /// </summary>
    public string? PhysicalMaterialId { get; }

    /// <summary>The version of the linked physical material, so a catalogue update does not silently change a stored design.</summary>
    public int? PhysicalMaterialVersion { get; }

    /// <summary>
    /// For gemstones, how the appearance transmits light. Null for everything that is not a gemstone.
    ///
    /// This describes the shader, not the stone. A preset marked <see cref="GemstoneTransmission.Transparent"/> has a
    /// transparent shader; it says nothing about whether any particular object is a real, treated or synthetic stone.
    /// </summary>
    public GemstoneTransmission? Transmission { get; }

    /// <summary>
    /// An optional surface texture: an image path plus mapping, or null for an untextured surface.
    ///
    /// <para>A texture is a <b>reference</b> — a path the user chose and a set of mapping parameters. No image data is held here
    /// and no geometry is affected: a bump map changes how light is shaded across a surface, never where a control point sits.
    /// That is the structural guarantee Task 4.8 requires, and it holds because there is no field here that could contain
    /// geometry.</para>
    /// </summary>
    public TextureMapping? Texture { get; }

    public string? Description { get; }

    /// <summary>Free notes, including any caveat the preset's author wants carried with it.</summary>
    public string? Notes { get; }

    /// <summary>True for the presets shipped with the application, which cannot be deleted but can be copied and edited.</summary>
    public bool IsBuiltIn { get; }

    public AppearanceProvenance ColourProvenance { get; }

    /// <summary>Where the colour came from, when it came from anywhere.</summary>
    public string? ColourSource { get; }

    /// <summary>
    /// Always true, and stated in code so no caller can forget it.
    ///
    /// The colour is an 8-bit sRGB value chosen to look right on a display. It is not a spectral measurement, it is not
    /// colour-managed against a physical sample, and a screen-pixel comparison to a real ring proves nothing. This property
    /// exists to be read by anyone tempted to use the colour as evidence.
    /// </summary>
    public bool ColourIsIllustrative => true;

    /// <summary>Whether this appearance is intended for a transparent or semi-transparent surface.</summary>
    public bool IsTransmissive => Shader.Transparency > 0d || (Transmission is not null and not GemstoneTransmission.Opaque);

    /// <summary>
    /// Whether this appearance claims a physical composition. True only when a physical material is actually linked; a gold
    /// colour with no link deliberately returns false.
    /// </summary>
    public bool HasPhysicalLink => !(PhysicalMaterialId is null || string.IsNullOrWhiteSpace(PhysicalMaterialId));

    /// <summary>
    /// A sentence stating exactly what this appearance does and does not assert, for display in the Material Editor.
    ///
    /// This is shown rather than hidden because the difference between "looks like gold" and "is 18 kt gold" is the difference
    /// between a render and an invoice, and a user is entitled to see which one they are looking at.
    /// </summary>
    public string ProvenanceStatement
    {
        get
        {
            var tail = Category switch
            {
                MaterialCategory.Gemstone =>
                    " The gemstone appearance is illustrative: it does not identify a species, certify a stone, or simulate " +
                    "dispersion.",
                MaterialCategory.Metal when !HasPhysicalLink =>
                    " No physical metal is linked, so this appearance makes no claim about composition.",
                MaterialCategory.Metal =>
                    $" The linked physical material ({PhysicalMaterialId}) supplies density and alloy for mass estimates; this " +
                    "appearance does not verify it.",
                _ => string.Empty
            };

            return $"'{Name}' is a visual appearance only. Its colour is an illustrative 8-bit display value, not a measured or " +
                   "colour-managed specification." + tail;
        }
    }

    public static MaterialAppearance Create(
        string id,
        string name,
        MaterialCategory category,
        ShaderParameters shader,
        SurfaceFinish finish = SurfaceFinish.Polished,
        string? physicalMaterialId = null,
        int? physicalMaterialVersion = null,
        GemstoneTransmission? transmission = null,
        TextureMapping? texture = null,
        string? description = null,
        string? notes = null,
        bool isBuiltIn = false,
        int version = 1,
        AppearanceProvenance colourProvenance = AppearanceProvenance.Stylistic,
        string? colourSource = null)
    {
        if (shader is null) throw new ArgumentNullException(nameof(shader));

        var cleanId = ValidationFinding.Require(id, nameof(id), MaximumIdLength);
        var cleanName = ValidationFinding.Require(name, nameof(name), MaximumNameLength);

        if (!Enum.IsDefined(typeof(MaterialCategory), category))
            throw new DomainValidationException("The material category is unsupported.", nameof(category));
        if (!Enum.IsDefined(typeof(SurfaceFinish), finish))
            throw new DomainValidationException("The surface finish is unsupported.", nameof(finish));
        if (!Enum.IsDefined(typeof(AppearanceProvenance), colourProvenance))
            throw new DomainValidationException("The colour provenance is unsupported.", nameof(colourProvenance));

        if (version < 1)
            throw new DomainValidationException("An appearance version must be at least 1.", nameof(version));

        if (physicalMaterialVersion is < 1)
            throw new DomainValidationException("A physical material version must be at least 1.", nameof(physicalMaterialVersion));

        // A version without an id, or an id without a version, is half a reference: it cannot be resolved and it cannot be
        // detected as stale. Both or neither.
        if (!(physicalMaterialId is null || string.IsNullOrWhiteSpace(physicalMaterialId)) != (physicalMaterialVersion is not null))
            throw new DomainValidationException(
                "A physical material link needs both an id and a version. Half a reference cannot be resolved and is exactly " +
                "what a stale link looks like.",
                nameof(physicalMaterialVersion));

        var cleanPhysicalId = ValidationFinding.Optional(physicalMaterialId, MaximumIdLength, nameof(physicalMaterialId));

        // Transmission only means anything for a stone, and a gemstone appearance must state which of the three it is, because
        // "no transmission specified" and "opaque" look identical in a renderer and mean different things to a user.
        if (category == MaterialCategory.Gemstone && transmission is null)
            throw new DomainValidationException(
                "A gemstone appearance must state how it transmits light, even when the answer is opaque.",
                nameof(transmission));

        if (category != MaterialCategory.Gemstone && transmission is not null)
            throw new DomainValidationException(
                "Only a gemstone appearance has a transmission mode. A metal does not transmit light.",
                nameof(transmission));

        if (transmission is { } mode && !Enum.IsDefined(typeof(GemstoneTransmission), mode))
            throw new DomainValidationException("The gemstone transmission mode is unsupported.", nameof(transmission));

        // An opaque stone with transparency is a contradiction the renderer would resolve arbitrarily.
        if (transmission == GemstoneTransmission.Opaque && shader.Transparency > 0d)
            throw new DomainValidationException(
                "An opaque gemstone appearance cannot have body transparency. The renderer would show one of the two and a " +
                "user would see the other in the editor.",
                nameof(shader));

        // A coloured source with no provenance, or a claim of a reference with no source, is an unsourced assertion.
        if (colourProvenance != AppearanceProvenance.Stylistic && (colourSource is null || string.IsNullOrWhiteSpace(colourSource)))
            throw new DomainValidationException(
                "A colour described as referenced, supplier-supplied or user-measured must name its source. An unsourced " +
                "citation is not evidence.",
                nameof(colourSource));

        return new MaterialAppearance(
            cleanId,
            version,
            cleanName,
            category,
            shader,
            finish,
            cleanPhysicalId,
            cleanPhysicalId is null ? null : physicalMaterialVersion,
            transmission,
            texture,
            ValidationFinding.Optional(description, MaximumDescriptionLength, nameof(description)),
            ValidationFinding.Optional(notes, MaximumNotesLength, nameof(notes)),
            isBuiltIn,
            colourProvenance,
            ValidationFinding.Optional(colourSource, 300, nameof(colourSource)));
    }

    /// <summary>
    /// A copy with new shader parameters, keeping identity and version.
    ///
    /// Editing an appearance in place changes what every object using it looks like. The Material Editor calls this to build
    /// a preview, and the save action is where a new version is created — separating the two so a user can try a colour
    /// without changing the metal on a design they are showing a customer.
    /// </summary>
    public MaterialAppearance WithShader(ShaderParameters shader)
    {
        if (shader is null) throw new ArgumentNullException(nameof(shader));

        // A shader edit must not create an opaque stone with transparency; re-use the constructor's checks.
        return Create(
            Id,
            Name,
            Category,
            shader,
            Finish,
            PhysicalMaterialId,
            PhysicalMaterialVersion,
            Transmission,
            Texture,
            Description,
            Notes,
            IsBuiltIn,
            Version,
            ColourProvenance,
            ColourSource);
    }

    /// <summary>
    /// A copy with a surface texture attached, or with it removed when <paramref name="texture"/> is null.
    ///
    /// Applying a finish that carries a bump map goes through here. Null removes the texture rather than leaving the previous
    /// one in place, so switching from brushed to polished genuinely stops the grain instead of stacking a second map on it.
    /// </summary>
    public MaterialAppearance WithTexture(TextureMapping? texture) => Create(
        Id, Name, Category, Shader, Finish, PhysicalMaterialId, PhysicalMaterialVersion, Transmission, texture, Description,
        Notes, IsBuiltIn, Version, ColourProvenance, ColourSource);

    /// <summary>A copy renamed, for a user's own duplicate.</summary>
    public MaterialAppearance Renamed(string name) => Create(
        Id, name, Category, Shader, Finish, PhysicalMaterialId, PhysicalMaterialVersion, Transmission, Texture, Description,
        Notes, IsBuiltIn, Version, ColourProvenance, ColourSource);

    /// <summary>
    /// A copy as a new user-owned appearance at version 1 with a new id.
    ///
    /// Duplication resets the version because a copy is a new appearance with its own history; carrying the source's version
    /// forward would claim an edit lineage the copy does not have.
    /// </summary>
    public MaterialAppearance DuplicatedAs(string newId, string newName) => Create(
        newId, newName, Category, Shader, Finish, PhysicalMaterialId, PhysicalMaterialVersion, Transmission, Texture,
        Description, Notes, isBuiltIn: false, version: 1, ColourProvenance, ColourSource);

    /// <summary>
    /// The same appearance at the next version.
    ///
    /// Used when a built-in preset's numbers are corrected: the new record keeps the id and increments, and any design still
    /// pointing at the old version keeps the old appearance.
    /// </summary>
    public MaterialAppearance AtNextVersion(ShaderParameters? shader = null) => Create(
        Id, Name, Category, shader ?? Shader, Finish, PhysicalMaterialId, PhysicalMaterialVersion, Transmission, Texture,
        Description, Notes, IsBuiltIn, Version + 1, ColourProvenance, ColourSource);

    /// <summary>Links this appearance to a physical material record, refusing a record of a different kind.</summary>
    public MaterialAppearance LinkedTo(JewelleryMaterial material)
    {
        if (material is null) throw new ArgumentNullException(nameof(material));

        // Linking an enamel appearance to a gold record is a category confusion that would let a mass estimate be computed
        // for something that is not metal.
        if (Category is MaterialCategory.Enamel or MaterialCategory.Ceramic or MaterialCategory.Gemstone
            && material.Family != PreciousMetalFamily.Other)
            throw new DomainValidationException(
                $"An appearance in the {Category} category cannot be linked to a {material.Family} physical material. The link " +
                "records what the piece is made of, and enamel is not gold.",
                nameof(material));

        return Create(
            Id, Name, Category, Shader, Finish, material.Id, material.Version, Transmission, Texture, Description, Notes,
            IsBuiltIn, Version, ColourProvenance, ColourSource);
    }

    public override string ToString() => $"{Name} [{Category}, v{Version}] {Shader.Diffuse.ToHex()}";
}
