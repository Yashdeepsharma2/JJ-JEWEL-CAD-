namespace JJ.JewelCad.Domain.Templates;

/// <summary>
/// Which jewellery engine a template drives.
///
/// This exists because the engines are not interchangeable, and a template system that pretended they were would
/// eventually generate the wrong geometry for the right-looking parameters:
///
///  * <see cref="RingDesign"/> generates natively inside Rhino. Its geometry engine lives in the plugin and works in
///    Brep directly, because a ring is a swept profile with boolean cuts and is far better built as a solid than as a
///    triangle soup.
///  * <see cref="Ornament"/> (earrings, pendants, necklaces) and <see cref="Wristwear"/> (bangles, kadas, bracelets)
///    generate <c>SettingMesh</c> in the domain, host-independent, and the plugin converts the mesh to a Brep.
///  * <see cref="ComponentAssembly"/> drives the Phase 12 component library, which resolves recipes by id and version.
///
/// Naming the engine in the template means the same parameter can never be sent to two different builders, and the
/// plugin's dispatcher can route without guessing from the template id.
/// </summary>
public enum TemplateEngine
{
    /// <summary>Ring studio: shank, shoulders, head and stone arrangement, generated natively in Rhino.</summary>
    RingDesign = 0,

    /// <summary>Earring, pendant and necklace engine, generating host-independent meshes in the domain.</summary>
    Ornament = 1,

    /// <summary>Bangle, kada and bracelet engine, generating host-independent meshes in the domain.</summary>
    Wristwear = 2,

    /// <summary>Component library assembly; resolves Phase 12 recipes rather than driving a single engine.</summary>
    ComponentAssembly = 3
}

/// <summary>
/// What kind of thing a template is, which decides what a user can do with it.
///
/// The distinction is not cosmetic: a <see cref="Geometry"/> template cannot be re-parameterised, a
/// <see cref="Workflow"/> template produces no geometry at all, and only a <see cref="UserCreated"/> template may be
/// edited or deleted by the customer who owns it.
/// </summary>
public enum TemplateKind
{
    /// <summary>Fully parametric; every dimension can be edited and regenerated.</summary>
    Parametric = 0,

    /// <summary>A fixed shape with bounded variation. Some parameters are locked.</summary>
    Geometry = 1,

    /// <summary>Several components placed relative to each other; edits move parts rather than resizing one.</summary>
    Assembly = 2,

    /// <summary>A guided sequence of steps that produces a design. Generates no geometry itself.</summary>
    Workflow = 3,

    /// <summary>Saved by a customer from their own design. Owned and editable by them.</summary>
    UserCreated = 4
}

/// <summary>The jewellery family a template belongs to. Mirrors the eight component families for a consistent browser.</summary>
public enum TemplateCategory
{
    Ring = 0,
    Earring = 1,
    Pendant = 2,
    Necklace = 3,
    Bracelet = 4,
    Bangle = 5,
    /// <summary>Gemstone and setting presets: a stone with its seat, not a finished piece.</summary>
    GemstoneSetting = 6,
    /// <summary>Custom or cross-family designs that do not fit one family.</summary>
    Custom = 7
}

/// <summary>Design style, used for browsing and filtering. A template may carry several.</summary>
public enum TemplateStyle
{
    Classic = 0,
    Vintage = 1,
    Modern = 2,
    Floral = 3,
    Geometric = 4,
    Minimal = 5,
    Contemporary = 6,
    Bridal = 7,
    Statement = 8,
    Traditional = 9
}

/// <summary>Where a parameter belongs in the editor, so a 40-parameter template is still navigable.</summary>
public enum TemplateParameterGroup
{
    /// <summary>Size and fit: inner diameter, length, width, thickness.</summary>
    Dimensions = 0,

    /// <summary>Ratios that shape the piece without changing its size: taper, shoulder drop, head height.</summary>
    Proportions = 1,

    /// <summary>Stone shape, size, count, seat and arrangement.</summary>
    Gemstones = 2,

    /// <summary>Setting family and its seat geometry.</summary>
    Settings = 3,

    /// <summary>Metal choice and finish. Does not change geometry.</summary>
    Materials = 4,

    /// <summary>Decorative options: milgrain, engraving, pavé on shoulders.</summary>
    Decorative = 5
}

/// <summary>
/// How far a template can satisfy the requirements a document imposes before it is started.
///
/// A template that needs a component the installation does not have must be stopped before the user spends five minutes
/// configuring it, not after they press Generate. That is why compatibility is a first-class type rather than a boolean.
/// </summary>
public enum TemplateCompatibility
{
    /// <summary>Every dependency resolved; the template will generate.</summary>
    Compatible = 0,

    /// <summary>Generates, but something is worth telling the user first: a newer app version, an unusual unit.</summary>
    CompatibleWithWarnings = 1,

    /// <summary>Cannot run against this document or installation. The reason is always specific.</summary>
    Incompatible = 2,

    /// <summary>The template's own metadata is unreadable or it failed validation.</summary>
    Invalid = 3
}
