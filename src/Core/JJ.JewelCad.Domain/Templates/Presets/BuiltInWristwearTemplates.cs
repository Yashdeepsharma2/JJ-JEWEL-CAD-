namespace JJ.JewelCad.Domain.Templates.Presets;

/// <summary>
/// The built-in bangle, kada and bracelet templates.
///
/// Every template here is sized from the **wrist**, not from an inner diameter. That is a deliberate difference from how
/// the engine is driven: a wrist measurement is what a customer knows, and the allowance that a closed bangle needs to
/// pass over the knuckles is a manufacturing fact the template owns rather than a number the customer should have to
/// guess. <see cref="WristwearTemplateRenderer"/> turns the wrist measurement into the geometry.
///
/// Families differ in what they fix. A tennis bracelet is a row of identical links with a clasp; a cuff is a single open
/// band; a kada is a broad closed band. Those are real distinctions in the engine, so they are real distinctions here.
/// </summary>
public static class BuiltInWristwearTemplates
{
    private const string Author = "JJ Jewel Cad";

    private static readonly DateTimeOffset CatalogueDate = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    public static IReadOnlyList<JewelleryTemplate> All() => new[]
    {
        // Bangles
        BangleRound(), BangleOval(), BangleFlat(), BangleSquare(), BangleTapered(), BangleOpen(),
        // Kadas
        KadaSolid(), KadaHollow(), KadaHinged(), KadaDecorative(),
        // Bracelets
        TennisBracelet(), ChainBracelet(), CuffBracelet(), LinkBracelet(),
        // Pavé / multi-row
        PaveBangle(), MultiRowBangle()
    };

    /// <summary>Bangle family styles from <see cref="BangleStyle"/>.</summary>
    private static readonly string[] BangleStyles =
    {
        "Round", "Oval", "Flat", "SquareProfile", "RectangularProfile", "Tapered", "Twisted", "OpenEnded", "Closed",
        "CustomProfile"
    };

    private static readonly string[] KadaStyles =
    {
        "Solid", "Hollow", "Flat", "Round", "Square", "Wide", "Tapered", "Decorative", "Gemstone", "Custom"
    };

    private static readonly string[] BraceletStyles =
    {
        "Tennis", "Chain", "Link", "Cuff", "Rigid", "Flexible", "Bead", "MultiRow", "Gemstone", "Custom"
    };

    /// <summary>The band profiles the engine knows. A profile is a cross-section, so this is a shape question.</summary>
    private static readonly string[] Profiles =
    {
        "Round", "Flat", "DShape", "Rectangular", "Oval", "Square", "Hexagonal", "Octagonal", "Custom"
    };

    private static JewelleryTemplate Build(
        string id, string name, TemplateStyle style, string description,
        TemplateParameterSchema[] parameters, IEnumerable<string> tags,
        TemplateCategory category = TemplateCategory.Bangle)
    {
        return new JewelleryTemplate(
            new TemplateMetadata(
                templateId: id,
                name: name,
                category: category,
                kind: TemplateKind.Parametric,
                engine: TemplateEngine.Wristwear,
                version: 1,
                description: description,
                author: Author,
                tags: tags,
                styles: new[] { style },
                createdAt: CatalogueDate,
                isBuiltIn: true),
            TemplateParameters.Configure(parameters));
    }

    /// <summary>
    /// The controls every wristwear template shares.
    ///
    /// Wrist circumference is primary because it is the one measurement that decides fit; band width and thickness are
    /// what decide how the piece looks and how heavy it is. The closed/open flag drives a real allowance difference in
    /// the renderer, so it is exposed rather than implied by the style.
    /// </summary>
    private static TemplateParameterSchema[] SizingParameters(
        double wrist = 170d, double width = 6d, double thickness = 1.8d,
        bool closed = true, string profile = "Round") => new[]
    {
        TemplateParameters.Length("wristCircumference", "Wrist circumference", TemplateParameterGroup.Dimensions,
            wrist, 120d, 230d, order: 1,
            description: "Measured around the wrist. The template adds the fitting allowance for the closure type."),
        TemplateParameters.Length("bandWidth", "Band width", TemplateParameterGroup.Dimensions,
            width, 2d, 25d, order: 2),
        TemplateParameters.Length("bandThickness", "Band thickness", TemplateParameterGroup.Dimensions,
            thickness, 0.8d, 6d, order: 3),
        TemplateParameters.Choice("profile", "Cross-section", TemplateParameterGroup.Proportions, profile,
            Profiles, order: 4,
            description: "The shape of the metal as the band is cut across."),
        TemplateParameters.Flag("closed", "Closed", TemplateParameterGroup.Dimensions, closed, order: 5,
            description: "A closed band must clear the hand; an open or hinged one only has to sit on the wrist."),
        TemplateParameters.Number("radialSegments", "Smoothness", TemplateParameterGroup.Proportions,
            96d, 24d, 256d, order: 6, isAdvanced: true)
    };

    /// <summary>
    /// Builds a bangle with a fixed style.
    ///
    /// The style is declared at its single valid value rather than offered as a choice, because each bangle family in the
    /// browser is already one style. Offering the whole list inside each would present six templates that all do the same
    /// thing, which is exactly the confusion a category browser exists to remove.
    /// </summary>
    private static JewelleryTemplate Bangle(
        string id, string name, TemplateStyle style, string bangleStyle, string description,
        TemplateParameterSchema[] parameters, string[] tags)
    {
        var withStyle = new[]
        {
            TemplateParameters.Choice("style", "Bangle shape", TemplateParameterGroup.Dimensions, bangleStyle,
                new[] { bangleStyle }, order: 0)
        }.Concat(parameters).ToArray();

        return Build(id, name, style, description, withStyle, tags);
    }

    public static JewelleryTemplate BangleRound() => Bangle(
        "bangle.round", "Round Bangle", TemplateStyle.Classic, "Round",
        "A plain circular band, the standard shape for a rigid bangle and the easiest to size from a wrist " +
        "measurement.",
        SizingParameters(wrist: 170d, width: 5d, thickness: 2.0d),
        new[] { "bangle", "round", "classic" });

    /// <summary>An oval bangle suits a wrist whose cross-section is oval — which is most of them — and stays put.</summary>
    public static JewelleryTemplate BangleOval() => Bangle(
        "bangle.oval", "Oval Bangle", TemplateStyle.Classic, "Oval",
        "An oval band that follows the wrist's natural cross-section, so it sits flat instead of rotating on the arm.",
        SizingParameters(wrist: 170d, width: 5d, thickness: 2.0d)
            .Append(TemplateParameters.Number("ovalRatio", "Oval ratio", TemplateParameterGroup.Proportions,
                0.78d, 0.55d, 0.97d, order: 7,
                description: "Minor axis divided by major. 1.0 would be a circle."))
            .ToArray(),
        new[] { "bangle", "oval", "fitted" });

    public static JewelleryTemplate BangleFlat() => Bangle(
        "bangle.flat", "Flat Bangle", TemplateStyle.Modern, "Flat",
        "A band with a flat outer face, which gives a broad unbroken surface that reads as a solid plate rather than a " +
        "wire.",
        SizingParameters(wrist: 170d, width: 8d, thickness: 1.4d, profile: "Flat"),
        new[] { "bangle", "flat", "wide", "modern" });

    public static JewelleryTemplate BangleSquare() => Bangle(
        "bangle.square", "Square Bangle", TemplateStyle.Geometric, "SquareProfile",
        "A band whose cross-section is square, so the piece has four flat faces and a defined edge from every angle.",
        SizingParameters(wrist: 170d, width: 5d, thickness: 5d, profile: "Square"),
        new[] { "bangle", "square", "geometric" });

    /// <summary>A tapered bangle varies its width around the wrist, which is how a rigid bangle accommodates a hand.</summary>
    public static JewelleryTemplate BangleTapered() => Bangle(
        "bangle.tapered", "Tapered Bangle", TemplateStyle.Contemporary, "Tapered",
        "A band that narrows at one point and widens at another, which lets a rigid bangle pass over the hand while " +
        "still sitting close on the wrist.",
        SizingParameters(wrist: 170d, width: 9d, thickness: 2.0d)
            .Append(TemplateParameters.Number("taperRatio", "Taper ratio", TemplateParameterGroup.Proportions,
                0.55d, 0.35d, 0.97d, order: 7,
                description: "Width at the narrowest point relative to the widest."))
            .ToArray(),
        new[] { "bangle", "tapered", "easy-on" });

    /// <summary>An open bangle has a gap, so it flexes over the wrist and needs almost no fitting allowance.</summary>
    public static JewelleryTemplate BangleOpen() => Bangle(
        "bangle.open", "Open Bangle", TemplateStyle.Minimal, "OpenEnded",
        "A band with a gap rather than a closed loop, so it slips over the wrist and can be adjusted slightly by hand.",
        SizingParameters(wrist: 170d, width: 4d, thickness: 2.0d, closed: false),
        new[] { "bangle", "open", "adjustable" });

    // -------------------------------------------------------------------------------------------------------------
    // Kadas
    // -------------------------------------------------------------------------------------------------------------

    private static JewelleryTemplate Kada(
        string id, string name, TemplateStyle style, string kadaStyle, string description,
        TemplateParameterSchema[] parameters, string[] tags)
    {
        var withStyle = new[]
        {
            TemplateParameters.Choice("style", "Kada construction", TemplateParameterGroup.Dimensions, kadaStyle,
                KadaStyles, order: 0,
                isAdvanced: true)
        }.Concat(parameters).ToArray();

        return Build(id, name, style, description, withStyle, tags);
    }

    private static TemplateParameterSchema[] KadaParameters(
        double width = 12d, double thickness = 3d, double wall = 1.6d, bool closed = true) =>
        SizingParameters(wrist: 175d, width: width, thickness: thickness, closed: closed)
            .Append(TemplateParameters.Length("wallThickness", "Wall thickness", TemplateParameterGroup.Proportions,
                wall, 0.8d, 5d, order: 7,
                description: "The metal shell thickness of a hollow kada."))
            .ToArray();

    public static JewelleryTemplate KadaSolid() => Kada(
        "kada.solid", "Solid Kada", TemplateStyle.Traditional, "Solid",
        "A broad solid band, heavier than a bangle and traditionally worn as a single statement piece.",
        KadaParameters(width: 14d, thickness: 3.5d),
        new[] { "kada", "solid", "traditional", "heavy" });

    /// <summary>A hollow kada looks as broad as a solid one for a fraction of the weight.</summary>
    public static JewelleryTemplate KadaHollow() => Kada(
        "kada.hollow", "Hollow Kada", TemplateStyle.Traditional, "Hollow",
        "A broad band built as a hollow shell, so it has the presence of a heavy kada without the weight on the wrist.",
        KadaParameters(width: 16d, thickness: 4.0d, wall: 1.2d),
        new[] { "kada", "hollow", "light" });

    /// <summary>A hinged kada opens on a knuckle, which is the only way a heavy closed band can be put on.</summary>
    public static JewelleryTemplate KadaHinged() => Kada(
        "kada.hinged", "Hinged Kada", TemplateStyle.Traditional, "Wide",
        "A heavy band split into two halves joined by a hinge and closed with a clasp, so it opens rather than being " +
        "forced over the hand. Built as an open wide band: the engine models the closure, not a separate style.",
        KadaParameters(width: 14d, thickness: 3.2d, wall: 1.4d, closed: false),
        new[] { "kada", "hinged", "clasp", "openable" });

    /// <summary>A decorative kada carries a repeating pattern, so the decoration controls are primary.</summary>
    public static JewelleryTemplate KadaDecorative() => Kada(
        "kada.decorative", "Decorative Kada", TemplateStyle.Floral, "Decorative",
        "A broad band carrying a repeating engraved or raised motif around its whole circumference.",
        KadaParameters(width: 15d, thickness: 3.4d)
            .Append(TemplateParameters.Choice("decoration", "Motif", TemplateParameterGroup.Decorative, "Floral",
                new[] { "Engraved", "Raised", "Recessed", "Floral", "Geometric", "RepeatedMotif", "DiamondSet", "Pave",
                        "ChannelSet", "Custom" }, order: 10))
            .Append(TemplateParameters.Choice("decorationSurface", "Decorated surface",
                TemplateParameterGroup.Decorative, "Outer", new[] { "Outer", "Inner", "BothEdges" }, order: 11))
            .Append(TemplateParameters.Length("decorationDepth", "Motif depth", TemplateParameterGroup.Decorative,
                0.4d, 0.1d, 1.5d, order: 12))
            .Append(TemplateParameters.Number("decorationRepeats", "Motif count", TemplateParameterGroup.Decorative,
                12d, 4d, 48d, order: 13))
            .Append(TemplateParameters.Number("stoneCount", "Stones", TemplateParameterGroup.Gemstones,
                0d, 0d, 64d, order: 14))
            .Append(TemplateParameters.Length("stoneDiameter", "Stone diameter", TemplateParameterGroup.Gemstones,
                2.5d, 1.0d, 6d, order: 15))
            .ToArray(),
        new[] { "kada", "decorative", "engraved", "bridal" });

    // -------------------------------------------------------------------------------------------------------------
    // Bracelets
    // -------------------------------------------------------------------------------------------------------------

    private static TemplateParameterSchema[] BraceletParameters(
        string braceletStyle, double width = 8d, bool withLinks = true) =>
        SizingParameters(wrist: 165d, width: width, thickness: 1.8d, closed: false)
            .Append(TemplateParameters.Choice("style", "Bracelet construction",
                TemplateParameterGroup.Dimensions, braceletStyle, BraceletStyles, order: 0, isAdvanced: true))
            .Concat(withLinks
                ? new[]
                {
                    TemplateParameters.Length("linkLength", "Link length", TemplateParameterGroup.Dimensions,
                        5d, 2d, 15d, order: 8),
                    TemplateParameters.Length("linkWidth", "Link width", TemplateParameterGroup.Dimensions,
                        3d, 1.5d, 12d, order: 9),
                    TemplateParameters.Length("linkThickness", "Link thickness", TemplateParameterGroup.Dimensions,
                        1.2d, 0.5d, 4d, order: 10),
                    TemplateParameters.Length("linkPitch", "Link pitch", TemplateParameterGroup.Dimensions,
                        4.2d, 1.5d, 14d, order: 11),
                    TemplateParameters.Number("rows", "Rows", TemplateParameterGroup.Proportions,
                        1d, 1d, 5d, order: 12)
                }
                : Array.Empty<TemplateParameterSchema>())
            .Append(TemplateParameters.Length("fitAllowance", "Fit allowance", TemplateParameterGroup.Dimensions,
                12d, 2d, 40d, order: 20))
            .Concat(withLinks
                ? new[]
                {
                    TemplateParameters.Number("stoneCount", "Stones", TemplateParameterGroup.Gemstones,
                        0d, 0d, 120d, order: 30),
                    TemplateParameters.Length("stoneDiameter", "Stone diameter", TemplateParameterGroup.Gemstones,
                        3d, 1.0d, 8d, order: 31)
                }
                : Array.Empty<TemplateParameterSchema>())
            .ToArray();

    /// <summary>
    /// A bracelet, declared as <see cref="TemplateCategory.Bracelet"/> rather than Bangle.
    ///
    /// The distinction is not cosmetic: the category selects the wristwear family the renderer builds, so a bracelet
    /// filed as a bangle would be generated as a closed circular band and the browser's Bracelet group would be empty.
    /// </summary>
    private static JewelleryTemplate Bracelet(
        string id, string name, TemplateStyle style, string braceletStyle, string description,
        TemplateParameterSchema[] parameters, string[] tags) =>
        Build(id, name, style, description, parameters, tags, category: TemplateCategory.Bracelet);

    /// <summary>
    /// A tennis bracelet: a continuous row of identical stones in individual settings, articulated so it follows the
    /// wrist. The defining feature is that the stones run the whole length, so the count follows the length.
    /// </summary>
    public static JewelleryTemplate TennisBracelet() => Bracelet(
        "bracelet.tennis", "Tennis Bracelet", TemplateStyle.Classic, "Tennis",
        "A continuous line of individually set stones running the full length of the bracelet, articulated so it lies " +
        "flat against the wrist.",
        BraceletParameters("Tennis", width: 4d)
            .Select(schema => schema.Name == "stoneCount"
                ? TemplateParameters.Number("stoneCount", "Stones", TemplateParameterGroup.Gemstones,
                    48d, 12d, 120d, order: 30,
                    description: "Set automatically from the length unless overridden.")
                : schema.Name == "stoneDiameter"
                    ? TemplateParameters.Length("stoneDiameter", "Stone diameter", TemplateParameterGroup.Gemstones,
                        3.2d, 1.5d, 6d, order: 31)
                    : schema)
            .ToArray(),
        new[] { "bracelet", "tennis", "line", "diamond" });

    public static JewelleryTemplate ChainBracelet() => Bracelet(
        "bracelet.chain", "Chain Bracelet", TemplateStyle.Classic, "Chain",
        "A chain of round links, lighter and more flexible than a linked bracelet and closed with a clasp.",
        BraceletParameters("Chain", width: 4d),
        new[] { "bracelet", "chain", "light" });

    /// <summary>A cuff is a single open band, so it has no links and no clasp, and needs no allowance to pass the hand.</summary>
    public static JewelleryTemplate CuffBracelet() => Bracelet(
        "bracelet.cuff", "Cuff Bracelet", TemplateStyle.Modern, "Cuff",
        "A single wide band open at one point, which grips the wrist by spring tension rather than closing with a " +
        "clasp.",
        BraceletParameters("Cuff", width: 20d, withLinks: false),
        new[] { "bracelet", "cuff", "open", "statement" });

    public static JewelleryTemplate LinkBracelet() => Bracelet(
        "bracelet.link", "Link Bracelet", TemplateStyle.Contemporary, "Link",
        "Interlocking links of a fixed size, joined end to end and closed with a clasp.",
        BraceletParameters("Link", width: 8d),
        new[] { "bracelet", "link", "chain" });

    /// <summary>A pavé bangle carries many small stones set tightly together, so the surface reads as continuous sparkle.</summary>
    public static JewelleryTemplate PaveBangle() => Build(
        "bangle.pave", "Pavé Bangle", TemplateStyle.Statement,
        "A bangle whose outer face is covered in small stones set tightly together, so the surface reads as a " +
        "continuous line of light.",
        new[]
        {
            TemplateParameters.Choice("style", "Bangle shape", TemplateParameterGroup.Dimensions, "Round",
                new[] { "Round", "Flat", "Oval" }, order: 0),
            TemplateParameters.Length("wristCircumference", "Wrist circumference", TemplateParameterGroup.Dimensions,
                170d, 120d, 230d, order: 1),
            TemplateParameters.Length("bandWidth", "Band width", TemplateParameterGroup.Dimensions,
                10d, 4d, 20d, order: 2),
            TemplateParameters.Length("bandThickness", "Band thickness", TemplateParameterGroup.Dimensions,
                2.2d, 1.0d, 5d, order: 3),
            TemplateParameters.Choice("profile", "Cross-section", TemplateParameterGroup.Proportions, "Flat",
                Profiles, order: 4),
            TemplateParameters.Length("stoneDiameter", "Stone diameter", TemplateParameterGroup.Gemstones,
                1.8d, 1.0d, 4d, order: 10),
            TemplateParameters.Number("stoneCount", "Stones", TemplateParameterGroup.Gemstones,
                60d, 12d, 120d, order: 11),
            TemplateParameters.Flag("closed", "Closed", TemplateParameterGroup.Dimensions, true, order: 5)
        },
        new[] { "bangle", "pave", "stone-set", "statement" });

    /// <summary>A multi-row bangle stacks parallel rows of links, which is how a wide rigid piece is actually built.</summary>
    public static JewelleryTemplate MultiRowBangle() => Build(
        "bangle.multi-row", "Multi-Row Bangle", TemplateStyle.Statement,
        "Several parallel rows of stones or links across the width of the band, giving a broad piece without the weight " +
        "of a solid one.",
        new[]
        {
            TemplateParameters.Choice("style", "Bangle shape", TemplateParameterGroup.Dimensions, "Flat",
                new[] { "Round", "Flat", "Oval" }, order: 0),
            TemplateParameters.Length("wristCircumference", "Wrist circumference", TemplateParameterGroup.Dimensions,
                170d, 120d, 230d, order: 1),
            TemplateParameters.Length("bandWidth", "Band width", TemplateParameterGroup.Dimensions,
                16d, 6d, 25d, order: 2),
            TemplateParameters.Length("bandThickness", "Band thickness", TemplateParameterGroup.Dimensions,
                2.0d, 1.0d, 5d, order: 3),
            TemplateParameters.Choice("profile", "Cross-section", TemplateParameterGroup.Proportions, "Flat",
                Profiles, order: 4),
            TemplateParameters.Number("rows", "Rows", TemplateParameterGroup.Proportions, 3d, 2d, 5d, order: 10),
            TemplateParameters.Length("stoneDiameter", "Stone diameter", TemplateParameterGroup.Gemstones,
                2.2d, 1.0d, 5d, order: 11),
            TemplateParameters.Number("stoneCount", "Stones per row", TemplateParameterGroup.Gemstones,
                30d, 8d, 80d, order: 12),
            TemplateParameters.Flag("closed", "Closed", TemplateParameterGroup.Dimensions, true, order: 5)
        },
        new[] { "bangle", "multi-row", "wide", "statement" });
}
