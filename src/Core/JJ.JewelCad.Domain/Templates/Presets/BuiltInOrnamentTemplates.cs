namespace JJ.JewelCad.Domain.Templates.Presets;

/// <summary>
/// The built-in earring, pendant and necklace templates.
///
/// These families already have a mature engine, so the templates here are thin: they choose a style, a size and a stone,
/// and let <see cref="OrnamentEngine"/> do the construction. The value they add is coherence — a "Jhumka" template knows
/// its own default drop and stone count in the way a blank style picker does not, and every number in it has been chosen
/// so the result is a wearable piece rather than a shape.
///
/// Parameter names match exactly what <see cref="OrnamentTemplateRenderer"/> reads. The coverage check in the Phase 13
/// validator asserts that, because a template offering a control the renderer ignores is a broken promise to the user.
/// </summary>
public static class BuiltInOrnamentTemplates
{
    private const string Author = "JJ Jewel Cad";

    /// <summary>Stone seat shapes offered wherever a stone is set. This is the engine's own vocabulary, not a copy.</summary>
    private static readonly string[] SeatShapes = { "Round", "Oval", "Pear", "Marquise", "Cushion", "Heart" };

    private static readonly DateTimeOffset CatalogueDate = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    public static IReadOnlyList<JewelleryTemplate> All() => new[]
    {
        // Earrings
        Stud(), Hoop(), Huggie(), Drop(), Dangle(), Chandelier(), Jhumka(), EarCuff(),
        // Pendants
        PendantSolitaire(), PendantHalo(), PendantHeart(), PendantLocket(), PendantInitial(),
        // Necklaces
        ChainCable(), ChainBox(), ChainRope(), ChainCurb(), ChainFigaro(), ChainBead()
    };

    private static JewelleryTemplate Build(
        string id, string name, TemplateCategory category, TemplateStyle style, string description,
        TemplateParameterSchema[] parameters, TemplateEngine engine, IEnumerable<string> tags)
    {
        return new JewelleryTemplate(
            new TemplateMetadata(
                templateId: id,
                name: name,
                category: category,
                kind: TemplateKind.Parametric,
                engine: engine,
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
    /// The earring controls every earring shares.
    ///
    /// The side parameter is present on a template even though a pair is usually wanted: the engine generates one
    /// component per call, so the host renders the pair by running the template twice with Left and Right. Making the
    /// side an explicit value rather than a hidden assumption is what lets a user buy a single earring, which is a real
    /// and frequently requested option.
    /// </summary>
    private static TemplateParameterSchema[] EarringParameters(
        string style, double stoneDiameter = 5d, double hoopDiameter = 14d, int stoneCount = 1) => new[]
    {
        TemplateParameters.Choice("style", "Construction", TemplateParameterGroup.Dimensions, style,
            new[] { "Stud", "Hoop", "Huggie", "Drop", "Dangle", "Chandelier", "Jhumka", "Cluster", "EarCuff" }, order: 1),
        TemplateParameters.Choice("side", "Side", TemplateParameterGroup.Dimensions, "Right",
            new[] { "Left", "Right", "Centre" }, order: 2,
            description: "Render the pair by generating Left and Right separately."),
        TemplateParameters.Length("size", "Nominal size", TemplateParameterGroup.Dimensions, 10d, 3d, 40d, order: 3),
        TemplateParameters.Length("width", "Width", TemplateParameterGroup.Dimensions, 10d, 2d, 40d, order: 4),
        TemplateParameters.Length("height", "Height", TemplateParameterGroup.Dimensions, 14d, 2d, 60d, order: 5),
        TemplateParameters.Length("thickness", "Metal thickness", TemplateParameterGroup.Dimensions,
            1.2d, 0.5d, 4d, order: 6),
        TemplateParameters.Choice("stoneSeat", "Stone shape", TemplateParameterGroup.Gemstones, "Round",
            SeatShapes, order: 10),
        TemplateParameters.Length("stoneDiameter", "Stone diameter", TemplateParameterGroup.Gemstones,
            stoneDiameter, 1.0d, 12d, order: 11),
        TemplateParameters.Number("stoneCount", "Stones", TemplateParameterGroup.Gemstones,
            stoneCount, 0d, 24d, order: 12),
        TemplateParameters.Choice("backStyle", "Fitting", TemplateParameterGroup.Settings, "PushBack",
            new[] { "PushBack", "Butterfly", "ScrewBack", "LeverBack", "HoopHinge", "PaddleBack", "None" }, order: 20),
        TemplateParameters.Length("postLength", "Post length", TemplateParameterGroup.Settings,
            10d, 6d, 16d, order: 21),
        TemplateParameters.Length("hoopDiameter", "Hoop diameter", TemplateParameterGroup.Dimensions,
            hoopDiameter, 6d, 40d, order: 22),
        TemplateParameters.Flag("addDropConnector", "Add a drop connector",
            TemplateParameterGroup.Decorative, false, order: 30),
        TemplateParameters.Flag("addDecorativeFrame", "Add a decorative frame",
            TemplateParameterGroup.Decorative, false, order: 31)
    };

    public static JewelleryTemplate Stud() => Build(
        "earring.stud", "Stud Earrings", TemplateCategory.Earring, TemplateStyle.Minimal,
        "A single stone in a minimal head, sitting flat against the lobe. The default earring: small, light, and " +
        "comfortable enough to sleep in.",
        EarringParameters("Stud", stoneDiameter: 5d, stoneCount: 1),
        TemplateEngine.Ornament, new[] { "stud", "everyday", "single-stone" });

    public static JewelleryTemplate Hoop() => Build(
        "earring.hoop", "Hoop Earrings", TemplateCategory.Earring, TemplateStyle.Classic,
        "An open circular hoop passing through the lobe, sized by its diameter. The most universal earring shape.",
        EarringParameters("Hoop", hoopDiameter: 20d, stoneCount: 0),
        TemplateEngine.Ornament, new[] { "hoop", "everyday", "no-stone" });

    /// <summary>A huggie: a hoop small enough to sit against the lobe, usually hinged rather than posted.</summary>
    public static JewelleryTemplate Huggie() => Build(
        "earring.huggie", "Huggie Hoops", TemplateCategory.Earring, TemplateStyle.Minimal,
        "A small hoop that hugs the lobe, hinged so it opens and closes without a separate back.",
        EarringParameters("Huggie", hoopDiameter: 11d, stoneCount: 0)
            .Select(schema => schema.Name == "backStyle"
                ? TemplateParameters.Choice("backStyle", "Fitting", TemplateParameterGroup.Settings, "HoopHinge",
                    new[] { "HoopHinge", "PushBack", "ScrewBack", "LeverBack" }, order: 20)
                : schema)
            .ToArray(),
        TemplateEngine.Ornament, new[] { "huggie", "small-hoop", "hinged" });

    public static JewelleryTemplate Drop() => Build(
        "earring.drop", "Drop Earrings", TemplateCategory.Earring, TemplateStyle.Classic,
        "A stone or form suspended below the lobe on a short connector, so it moves independently of the ear.",
        EarringParameters("Drop", stoneDiameter: 6d, stoneCount: 1)
            .Select(schema => schema.Name == "addDropConnector"
                ? TemplateParameters.Flag("addDropConnector", "Add a drop connector",
                    TemplateParameterGroup.Decorative, true, order: 30)
                : schema)
            .ToArray(),
        TemplateEngine.Ornament, new[] { "drop", "dangle", "moving" });

    public static JewelleryTemplate Dangle() => Build(
        "earring.dangle", "Dangle Earrings", TemplateCategory.Earring, TemplateStyle.Statement,
        "A longer suspended earring with a decorative body below the drop, reading as movement along the jawline.",
        EarringParameters("Dangle", stoneDiameter: 4.5d, stoneCount: 3)
            .Select(schema => schema.Name == "addDropConnector"
                ? TemplateParameters.Flag("addDropConnector", "Add a drop connector",
                    TemplateParameterGroup.Decorative, true, order: 30)
                : schema.Name == "addDecorativeFrame"
                    ? TemplateParameters.Flag("addDecorativeFrame", "Add a decorative frame",
                        TemplateParameterGroup.Decorative, true, order: 31)
                    : schema)
            .ToArray(),
        TemplateEngine.Ornament, new[] { "dangle", "long", "statement" });

    /// <summary>A chandelier: tiers of stones hanging from a frame, the widest of the suspended families.</summary>
    public static JewelleryTemplate Chandelier() => Build(
        "earring.chandelier", "Chandelier Earrings", TemplateCategory.Earring, TemplateStyle.Statement,
        "Tiered stones suspended from a decorative frame, spreading light across the whole ear rather than a single " +
        "point.",
        EarringParameters("Chandelier", stoneDiameter: 3.2d, stoneCount: 9)
            .Select(schema => schema.Name == "addDecorativeFrame"
                ? TemplateParameters.Flag("addDecorativeFrame", "Add a decorative frame",
                    TemplateParameterGroup.Decorative, true, order: 31)
                : schema)
            .ToArray(),
        TemplateEngine.Ornament, new[] { "chandelier", "tiered", "evening" });

    /// <summary>
    /// A jhumka: the traditional bell-shaped Indian earring, with a domed body and hanging beads.
    ///
    /// Given its own template because the shape is a specific cultural form with its own proportions — a bell of roughly
    /// equal width and height, not a generic drop — and a customer looking for one searches by that name.
    /// </summary>
    public static JewelleryTemplate Jhumka() => Build(
        "earring.jhumka", "Jhumka", TemplateCategory.Earring, TemplateStyle.Traditional,
        "A bell-shaped traditional earring with a domed body and a fringe of hanging beads, worn across South Asia for " +
        "festive and bridal wear.",
        EarringParameters("Jhumka", stoneDiameter: 2.8d, stoneCount: 7)
            .Select(schema => schema.Name == "addDecorativeFrame"
                ? TemplateParameters.Flag("addDecorativeFrame", "Add a decorative frame",
                    TemplateParameterGroup.Decorative, true, order: 31)
                : schema.Name == "height"
                    ? TemplateParameters.Length("height", "Height", TemplateParameterGroup.Dimensions,
                        22d, 8d, 60d, order: 5)
                    : schema)
            .ToArray(),
        TemplateEngine.Ornament, new[] { "jhumka", "traditional", "bridal", "indian" });

    /// <summary>An ear cuff: grips the cartilage instead of passing through a piercing, so it needs no post.</summary>
    public static JewelleryTemplate EarCuff() => Build(
        "earring.ear-cuff", "Ear Cuff", TemplateCategory.Earring, TemplateStyle.Modern,
        "An open cuff that grips the cartilage without a piercing, so it can be worn on any part of the ear.",
        EarringParameters("EarCuff", stoneDiameter: 2.5d, stoneCount: 3)
            .Select(schema => schema.Name is "postLength" or "backStyle" ? null : schema)
            .Where(schema => schema is not null)
            .ToArray()!,
        TemplateEngine.Ornament, new[] { "ear-cuff", "no-piercing", "modern" });

    // -------------------------------------------------------------------------------------------------------------
    // Pendants
    // -------------------------------------------------------------------------------------------------------------

    private static TemplateParameterSchema[] PendantParameters(
        string style, double stoneDiameter = 6d, int stoneCount = 1) => new[]
    {
        TemplateParameters.Choice("style", "Construction", TemplateParameterGroup.Dimensions, style,
            new[] { "Solitaire", "Halo", "Initial", "Name", "ReligiousSymbol", "Geometric", "Floral", "PhotoLocket",
                    "HeartLocket", "Custom" }, order: 1),
        TemplateParameters.Length("size", "Nominal size", TemplateParameterGroup.Dimensions, 12d, 4d, 40d, order: 3),
        TemplateParameters.Length("width", "Width", TemplateParameterGroup.Dimensions, 12d, 4d, 40d, order: 4),
        TemplateParameters.Length("height", "Height", TemplateParameterGroup.Dimensions, 16d, 4d, 50d, order: 5),
        TemplateParameters.Length("thickness", "Metal thickness", TemplateParameterGroup.Dimensions,
            1.4d, 0.6d, 4d, order: 6),
        TemplateParameters.Choice("stoneSeat", "Stone shape", TemplateParameterGroup.Gemstones, "Round",
            SeatShapes, order: 10),
        TemplateParameters.Length("stoneDiameter", "Stone diameter", TemplateParameterGroup.Gemstones,
            stoneDiameter, 1.5d, 16d, order: 11),
        TemplateParameters.Number("stoneCount", "Stones", TemplateParameterGroup.Gemstones,
            stoneCount, 0d, 24d, order: 12),
        // The bail is what the chain passes through, so its inner diameter is a real constraint: too small and no chain
        // fits, too large and the pendant flops forward.
        TemplateParameters.Length("bailInnerDiameter", "Bail inner diameter", TemplateParameterGroup.Settings,
            3.2d, 1.5d, 8d, order: 20),
        TemplateParameters.Length("bailWire", "Bail wire thickness", TemplateParameterGroup.Settings,
            1.1d, 0.5d, 3d, order: 21),
        TemplateParameters.Flag("raisedBezel", "Raised bezel", TemplateParameterGroup.Settings, false, order: 22),
        TemplateParameters.Flag("recessedCentre", "Recessed centre", TemplateParameterGroup.Decorative,
            false, order: 30),
        TemplateParameters.Flag("hollowConstruction", "Hollow construction", TemplateParameterGroup.Proportions,
            false, order: 31),
        TemplateParameters.Length("cavityDepth", "Cavity depth", TemplateParameterGroup.Proportions,
            1.2d, 0.3d, 6d, order: 32, isAdvanced: true)
    };

    private static JewelleryTemplate Pendant(
        string id, string name, TemplateStyle style, string description,
        TemplateParameterSchema[] parameters, string[] tags) =>
        Build(id, name, TemplateCategory.Pendant, style, description, parameters,
            TemplateEngine.Ornament, tags);

    public static JewelleryTemplate PendantSolitaire() => Pendant(
        "pendant.solitaire", "Solitaire Pendant", TemplateStyle.Classic,
        "A single stone in a simple head, hung from a bail. The pendant equivalent of a solitaire ring.",
        PendantParameters("Solitaire", 6d), new[] { "pendant", "solitaire", "single-stone" });

    public static JewelleryTemplate PendantHalo() => Pendant(
        "pendant.halo", "Halo Pendant", TemplateStyle.Classic,
        "A centre stone ringed by accent stones, spreading light over a wider area than the centre stone alone.",
        PendantParameters("Halo", 6d, 12), new[] { "pendant", "halo", "accent-stones" });

    public static JewelleryTemplate PendantHeart() => Pendant(
        "pendant.heart", "Heart Pendant", TemplateStyle.Classic,
        "A heart-shaped pendant body, either as a metal form or as a frame around a heart-cut stone.",
        PendantParameters("HeartLocket", 0d, 0), new[] { "pendant", "heart", "romantic" });

    /// <summary>
    /// A locket: a pendant that opens, with a defined cavity to hold a photograph or keepsake.
    ///
    /// The cavity depth and hollow construction are promoted to the primary controls here, because a locket that cannot
    /// hold anything is a locket in name only. The hinge and opening mechanism the engine models are what make the
    /// object functional rather than decorative.
    /// </summary>
    public static JewelleryTemplate PendantLocket() => Pendant(
        "pendant.locket", "Locket", TemplateStyle.Vintage,
        "A pendant that opens on a hinge to hold a photograph and a keepsake, with a defined cavity depth and a " +
        "closing catch.",
        PendantParameters("PhotoLocket", 0d, 0)
            .Select(schema => schema.Name switch
            {
                "hollowConstruction" => TemplateParameters.Flag("hollowConstruction", "Hollow construction",
                    TemplateParameterGroup.Proportions, true, order: 31),
                "cavityDepth" => TemplateParameters.Length("cavityDepth", "Cavity depth",
                    TemplateParameterGroup.Proportions, 2.0d, 0.8d, 6d, order: 32,
                    description: "How deep the keepsake cavity is. A photograph needs about 1.5 mm."),
                "raisedBezel" => null,
                _ => schema
            })
            .Where(schema => schema is not null)
            .ToArray()!,
        new[] { "locket", "opens", "keepsake", "vintage" });

    /// <summary>A monogram pendant: the initial is the design, so the text control is primary rather than advanced.</summary>
    public static JewelleryTemplate PendantInitial() => Pendant(
        "pendant.initial", "Initial Pendant", TemplateStyle.Minimal,
        "A single letter cut as the pendant body, worn on its own or added to a chain with other initials.",
        PendantParameters("Initial", 0d, 0)
            .Select(schema => schema.Name == "stoneDiameter" ? null : schema)
            .Where(schema => schema is not null)
            .Append(TemplateParameters.Text("initialText", "Initial", TemplateParameterGroup.Decorative, "A",
                order: 1, description: "The letter worn."))
            .ToArray()!,
        new[] { "initial", "monogram", "letter", "personalised" });

    // -------------------------------------------------------------------------------------------------------------
    // Necklaces
    // -------------------------------------------------------------------------------------------------------------

    private static TemplateParameterSchema[] ChainParameters(
        string style, double linkLength = 6d, double linkWidth = 4d, int beadCount = 0) => new[]
    {
        TemplateParameters.Choice("style", "Link style", TemplateParameterGroup.Dimensions, style,
            new[] { "Cable", "Box", "Rope", "Snake", "Curb", "Figaro", "Ball", "LinkChain", "BeadNecklace", "Custom" }, order: 1),
        TemplateParameters.Length("length", "Chain length", TemplateParameterGroup.Dimensions,
            450d, 200d, 1000d, order: 2,
            description: "450 mm is a standard princess length; 600 mm hangs below the collarbone."),
        TemplateParameters.Length("linkLength", "Link length", TemplateParameterGroup.Dimensions,
            linkLength, 1.5d, 20d, order: 3),
        TemplateParameters.Length("linkWidth", "Link width", TemplateParameterGroup.Dimensions,
            linkWidth, 1.0d, 16d, order: 4),
        TemplateParameters.Length("linkThickness", "Link thickness", TemplateParameterGroup.Dimensions,
            1.2d, 0.4d, 4d, order: 5),
        TemplateParameters.Length("linkPitch", "Link pitch", TemplateParameterGroup.Dimensions,
            linkLength * 0.9d, 1.0d, 18d, order: 6,
            description: "Distance between link centres. Below the link length the links overlap."),
        TemplateParameters.Number("beadCount", "Beads", TemplateParameterGroup.Gemstones, beadCount, 0d, 200d, order: 10),
        TemplateParameters.Length("beadDiameter", "Bead diameter", TemplateParameterGroup.Gemstones,
            4d, 0d, 12d, order: 11),
        TemplateParameters.Flag("addClasp", "Add a clasp", TemplateParameterGroup.Settings, true, order: 20),
        TemplateParameters.Choice("clasp", "Clasp type", TemplateParameterGroup.Settings, "Lobster",
            new[] { "Lobster", "SpringRing", "Box", "Toggle", "Magnetic", "Hook", "JumpRing", "Bail", "EndCap", "Custom" },
            order: 21),
        TemplateParameters.Flag("hollowLinks", "Hollow links", TemplateParameterGroup.Proportions, false, order: 30),
        TemplateParameters.Number("figureEightRepeat", "Figure-eight repeat", TemplateParameterGroup.Proportions,
            1d, 1d, 8d, order: 31, isAdvanced: true)
    };

    private static JewelleryTemplate Chain(
        string id, string name, TemplateStyle style, string description,
        TemplateParameterSchema[] parameters, string[] tags) =>
        Build(id, name, TemplateCategory.Necklace, style, description, parameters,
            TemplateEngine.Ornament, tags);

    public static JewelleryTemplate ChainCable() => Chain(
        "necklace.cable", "Cable Chain", TemplateStyle.Classic,
        "Round links alternating in orientation, each one identical. The most common and most repairable chain.",
        ChainParameters("Cable", 6d, 4d), new[] { "chain", "cable", "classic" });

    public static JewelleryTemplate ChainBox() => Chain(
        "necklace.box", "Box Chain", TemplateStyle.Modern,
        "Square links with flat faces, which sit square against the skin and give a clean, even line.",
        ChainParameters("Box", 3d, 3d), new[] { "chain", "box", "geometric" });

    public static JewelleryTemplate ChainRope() => Chain(
        "necklace.rope", "Rope Chain", TemplateStyle.Classic,
        "Links twisted around each other into a spiral, so the chain reads as a rope from any angle.",
        ChainParameters("Rope", 5d, 4d) .Select(schema => schema.Name == "figureEightRepeat"
            ? TemplateParameters.Number("figureEightRepeat", "Rope twists per link",
                TemplateParameterGroup.Proportions, 2d, 1d, 8d, order: 31)
            : schema)
            .ToArray(),
        new[] { "chain", "rope", "twisted" });

    public static JewelleryTemplate ChainCurb() => Chain(
        "necklace.curb", "Curb Chain", TemplateStyle.Modern,
        "Flattened links twisted so each lies flat, giving a smooth continuous line wider than a cable chain.",
        ChainParameters("Curb", 6d, 5d), new[] { "chain", "curb", "flat" });

    public static JewelleryTemplate ChainFigaro() => Chain(
        "necklace.figaro", "Figaro Chain", TemplateStyle.Contemporary,
        "A repeating pattern of three short links and one long link, which gives a chain a rhythm rather than an even " +
        "texture.",
        ChainParameters("Figaro", 6d, 4d), new[] { "chain", "figaro", "patterned" });

    public static JewelleryTemplate ChainBead() => Chain(
        "necklace.bead-chain", "Bead Chain", TemplateStyle.Traditional,
        "Metal beads strung on a hidden wire, with the beads themselves forming the visible line of the necklace.",
        ChainParameters("BeadNecklace", 4d, 4d, beadCount: 60), new[] { "chain", "bead", "traditional" });
}
