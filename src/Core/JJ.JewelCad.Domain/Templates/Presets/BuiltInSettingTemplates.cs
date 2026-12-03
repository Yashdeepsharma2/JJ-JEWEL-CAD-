namespace JJ.JewelCad.Domain.Templates.Presets;

/// <summary>
/// The built-in gemstone and setting presets.
///
/// These are the building blocks the piece templates are made of, exposed on their own so a setter can ask for "a
/// six-prong round seat for a 6.5 mm stone" without picking a whole ring. They carry no band and no body: a setting
/// preset is a stone and the metal that holds it, which is exactly what makes it composable into a ring, a pendant or an
/// earring.
///
/// Every preset renders through the ornament engine as a pendant-mounted seat. That is not a compromise: the seat is the
/// same geometry wherever it is finally mounted, and rendering it standalone is what lets a jeweller check the seat
/// against a stone before committing to a piece.
///
/// The setting types here map onto the Phase 07 setting generators by name, so the browser can tell the user which
/// generator will build what they have chosen rather than implying all settings come from one place.
/// </summary>
public static class BuiltInSettingTemplates
{
    private const string Author = "JJ Jewel Cad";

    private static readonly DateTimeOffset CatalogueDate = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The stone cuts the engine models as seats, with their typical length-to-width ratios.</summary>
    private static readonly string[] Cuts =
    {
        "Round", "Oval", "Pear", "Marquise", "Cushion", "Heart"
    };

    /// <summary>
    /// Setting constructions. Each name corresponds to a real generator: Prong and Bezel have their own files, Channel and
    /// Pavé likewise, so the list is the engine's vocabulary rather than an aspiration.
    /// </summary>
    private static readonly string[] Settings =
    {
        "Prong", "Bezel", "HalfBezel", "Channel", "Pave", "MicroPave", "Flush", "Tension", "Basket"
    };

    public static IReadOnlyList<JewelleryTemplate> All() => new[]
    {
        SolitaireProng(), FourProng(), SixProng(), EightProng(), SharedProng(), ClawProng(), VProng(),
        Bezel(), HalfBezel(), Channel(), Pave(), MicroPave(), Flush(), Tension(), Basket(),
        HaloSetting(), DoubleHaloSetting(), ThreeRowHalo()
    };

    private static TemplateParameterSchema[] SettingParameters(
        string setting = "Prong", int prongs = 4, double stoneDiameter = 6.5d, string cut = "Round") => new[]
    {
        TemplateParameters.Choice("stoneSeat", "Stone cut", TemplateParameterGroup.Gemstones, cut, Cuts, order: 1),
        TemplateParameters.Length("stoneDiameter", "Stone diameter", TemplateParameterGroup.Gemstones,
            stoneDiameter, 1.0d, 20d, order: 2,
            description: "The girdle diameter. Every other seat dimension is derived from it."),
        TemplateParameters.Length("stoneDepth", "Stone depth", TemplateParameterGroup.Gemstones,
            stoneDiameter * 0.61d, 0.5d, 14d, order: 3,
            description: "Pavilion depth below the girdle. A round brilliant is about 0.61 of its diameter."),
        TemplateParameters.Choice("settingStyle", "Setting construction", TemplateParameterGroup.Settings,
            setting, Settings, order: 10),
        TemplateParameters.Number("prongCount", "Prongs", TemplateParameterGroup.Settings,
            prongs, 3d, 8d, order: 11,
            description: "Three-prong holds least securely; six- and eight-prong spread the load and show more stone."),
        TemplateParameters.Length("prongDiameter", "Prong diameter", TemplateParameterGroup.Settings,
            Math.Max(0.7d, stoneDiameter * 0.11d), 0.4d, 2.5d, order: 12),
        TemplateParameters.Length("seatThickness", "Seat wall thickness", TemplateParameterGroup.Settings,
            Math.Max(0.5d, stoneDiameter * 0.08d), 0.3d, 2.0d, order: 13),
        TemplateParameters.Length("girdleClearance", "Girdle clearance", TemplateParameterGroup.Settings,
            0.05d, 0.0d, 0.3d, order: 14,
            description: "Gap between the girdle and the metal. Too tight and the stone chips on setting."),
        TemplateParameters.Length("settingHeight", "Setting height", TemplateParameterGroup.Proportions,
            stoneDiameter * 0.42d, 0.5d, 12d, order: 20,
            description: "How far the setting stands below the girdle."),
        TemplateParameters.Flag("closedBack", "Closed back", TemplateParameterGroup.Settings, false, order: 21,
            isAdvanced: true),
        TemplateParameters.Length("paveSpacing", "Pavé stone spacing", TemplateParameterGroup.Settings,
            0.15d, 0.05d, 0.6d, order: 22, isAdvanced: true)
    };

    private static JewelleryTemplate Build(
        string id, string name, TemplateStyle style, string description,
        TemplateParameterSchema[] parameters, string[] tags)
    {
        return new JewelleryTemplate(
            new TemplateMetadata(
                templateId: id,
                name: name,
                category: TemplateCategory.GemstoneSetting,
                kind: TemplateKind.Parametric,
                engine: TemplateEngine.Ornament,
                version: 1,
                description: description,
                author: Author,
                tags: tags,
                styles: new[] { style },
                createdAt: CatalogueDate,
                isBuiltIn: true),
            TemplateParameters.Configure(parameters));
    }

    // --- Prong settings --------------------------------------------------------------------------------------------

    public static JewelleryTemplate SolitaireProng() => Build(
        "setting.solitaire-prong", "Solitaire Prong Setting", TemplateStyle.Classic,
        "One stone held by four prongs in the standard basket. The default setting for a solitaire of any kind.",
        SettingParameters("Prong", 4, 6.5d), new[] { "setting", "prong", "solitaire", "four-prong" });

    public static JewelleryTemplate FourProng() => Build(
        "setting.four-prong", "Four-Prong Setting", TemplateStyle.Classic,
        "Four prongs at the quadrant points, holding the stone securely while leaving most of it visible.",
        SettingParameters("Prong", 4, 6.0d), new[] { "setting", "prong", "four-prong" });

    /// <summary>Six prongs hold a larger stone more securely and spread the load across more of the girdle.</summary>
    public static JewelleryTemplate SixProng() => Build(
        "setting.six-prong", "Six-Prong Setting", TemplateStyle.Classic,
        "Six prongs apply even pressure around the girdle, which is why they are standard for stones above about one " +
        "carat.",
        SettingParameters("Prong", 6, 7.0d), new[] { "setting", "prong", "six-prong", "large-stone" });

    public static JewelleryTemplate EightProng() => Build(
        "setting.eight-prong", "Eight-Prong Setting", TemplateStyle.Classic,
        "Eight prongs on a large stone, spreading the retaining force across the whole girdle.",
        SettingParameters("Prong", 8, 9.0d), new[] { "setting", "prong", "eight-prong", "large-stone" });

    /// <summary>
    /// A shared-prong setting: adjacent stones share the prong between them, which is how a row of stones is set without
    /// a prong between every pair.
    /// </summary>
    public static JewelleryTemplate SharedProng() => Build(
        "setting.shared-prong", "Shared-Prong Setting", TemplateStyle.Classic,
        "Adjacent stones share the prong between them, so a row reads as stones held by a continuous line of metal " +
        "rather than a prong per side.",
        SettingParameters("Prong", 4, 5.0d)
            .Append(TemplateParameters.Number("sharedStones", "Stones in the row",
                TemplateParameterGroup.Settings, 5d, 2d, 9d, order: 15))
            .ToArray(),
        new[] { "setting", "prong", "shared-prong", "row" });

    /// <summary>A claw prong is tapered to a point, which shows more of the stone than a round prong.</summary>
    public static JewelleryTemplate ClawProng() => Build(
        "setting.claw-prong", "Claw-Prong Setting", TemplateStyle.Vintage,
        "Prongs tapered to a claw that curves over the girdle, showing more of the stone than a round prong.",
        SettingParameters("Prong", 4, 6.5d)
            .Select(schema => schema.Name == "prongDiameter"
                ? TemplateParameters.Length("prongDiameter", "Claw tip diameter",
                    TemplateParameterGroup.Settings, 0.6d, 0.3d, 1.5d, order: 12)
                : schema)
            .ToArray(),
        new[] { "setting", "prong", "claw", "vintage" });

    /// <summary>A V-prong is shaped to a point, for a pear, marquise or heart whose corners need protecting.</summary>
    public static JewelleryTemplate VProng() => Build(
        "setting.v-prong", "V-Prong Setting", TemplateStyle.Modern,
        "Prongs shaped to a V so they protect the point of a pear, marquise or heart cut, where a round prong would leave " +
        "the corner exposed.",
        SettingParameters("Prong", 4, 7.0d, cut: "Pear"),
        new[] { "setting", "prong", "v-prong", "pear", "marquise", "heart" });

    // --- Bezel and channel ----------------------------------------------------------------------------------------

    /// <summary>A bezel surrounds the whole girdle, which is the most secure setting and the most protective.</summary>
    public static JewelleryTemplate Bezel() => Build(
        "setting.bezel", "Full Bezel Setting", TemplateStyle.Modern,
        "A wall of metal surrounds the entire girdle. The most secure setting, and the one that protects the stone's " +
        "edges from knocks.",
        SettingParameters("Bezel", 0, 6.5d)
            .Select(schema => schema.Name == "prongCount" ? null : schema)
            .Where(schema => schema is not null)
            .ToArray()!,
        new[] { "setting", "bezel", "protective", "secure" });

    public static JewelleryTemplate HalfBezel() => Build(
        "setting.half-bezel", "Half-Bezel Setting", TemplateStyle.Modern,
        "A bezel that covers roughly half the girdle, protecting one side of the stone while leaving the other open to " +
        "light.",
        SettingParameters("HalfBezel", 0, 6.0d)
            .Select(schema => schema.Name == "prongCount" ? null : schema)
            .Where(schema => schema is not null)
            .ToArray()!,
        new[] { "setting", "bezel", "half-bezel" });

    /// <summary>A channel holds a row of stones between two parallel walls, with no metal between them.</summary>
    public static JewelleryTemplate Channel() => Build(
        "setting.channel", "Channel Setting", TemplateStyle.Modern,
        "A row of stones set between two parallel walls, so there is no metal between one stone and the next and the " +
        "row reads as a continuous line.",
        SettingParameters("Channel", 0, 3.0d)
            .Select(schema => schema.Name is "prongCount" or "prongDiameter" ? null : schema)
            .Where(schema => schema is not null)
            .Append(TemplateParameters.Length("channelWallThickness", "Channel wall thickness",
                TemplateParameterGroup.Settings, 1.0d, 0.4d, 3d, order: 15))
            .Append(TemplateParameters.Number("channelStones", "Stones in the channel",
                TemplateParameterGroup.Settings, 7d, 2d, 40d, order: 16))
            .ToArray()!,
        new[] { "setting", "channel", "row" });

    // --- Pavé -----------------------------------------------------------------------------------------------------

    /// <summary>Pavé sets many small stones so tightly that the surface reads as continuous sparkle.</summary>
    public static JewelleryTemplate Pave() => Build(
        "setting.pave", "Pavé Setting", TemplateStyle.Statement,
        "Many small stones set close together with minimal metal between them, so a surface reads as continuous " +
        "sparkle rather than separate stones.",
        SettingParameters("Pave", 0, 1.6d)
            .Select(schema => schema.Name is "prongCount" or "prongDiameter" or "closedBack" ? null : schema)
            .Where(schema => schema is not null)
            .Append(TemplateParameters.Number("paveStoneCount", "Stones on the surface",
                TemplateParameterGroup.Settings, 18d, 4d, 80d, order: 15))
            .ToArray()!,
        new[] { "setting", "pave", "micro-stone", "sparkle" });

    /// <summary>Micro-pavé uses stones below about 1.2 mm, which needs tighter spacing and heavier magnification to set.</summary>
    public static JewelleryTemplate MicroPave() => Build(
        "setting.micro-pave", "Micro-Pavé Setting", TemplateStyle.Statement,
        "Pavé with stones under 1.2 mm, set so densely that the metal is barely visible between them. The most " +
        "labour-intensive setting to produce.",
        SettingParameters("MicroPave", 0, 1.0d)
            .Select(schema => schema.Name is "prongCount" or "prongDiameter" or "closedBack" ? null : schema)
            .Where(schema => schema is not null)
            .Append(TemplateParameters.Number("paveStoneCount", "Stones on the surface",
                TemplateParameterGroup.Settings, 40d, 8d, 200d, order: 15))
            .ToArray()!,
        new[] { "setting", "pave", "micro-pave", "tiny-stones" });

    /// <summary>A flush setting is sunk into the metal so the stone's table is level with the surface.</summary>
    public static JewelleryTemplate Flush() => Build(
        "setting.flush", "Flush Setting", TemplateStyle.Minimal,
        "The stone is sunk into the metal until its table is level with the surface, so nothing catches on clothing.",
        SettingParameters("Flush", 0, 2.0d)
            .Select(schema => schema.Name is "prongCount" or "prongDiameter" ? null : schema)
            .Where(schema => schema is not null)
            .ToArray()!,
        new[] { "setting", "flush", "smooth", "snag-free" });

    // --- Tension and basket ---------------------------------------------------------------------------------------

    /// <summary>
    /// A tension setting holds the stone by the spring force of the band alone, with no metal over the girdle.
    ///
    /// It is the most demanding setting to build, because the band must be a spring: too soft and the stone falls out, too
    /// hard and it cracks. The template therefore surfaces the stone's depth and the seat thickness as primary controls.
    /// </summary>
    public static JewelleryTemplate Tension() => Build(
        "setting.tension", "Tension Setting", TemplateStyle.Modern,
        "The stone is held by the spring force of the band, with no metal visible over the girdle. The most demanding " +
        "setting to make, because the band must be tempered to the right hardness.",
        SettingParameters("Tension", 0, 6.0d)
            .Select(schema => schema.Name == "prongCount" ? null : schema)
            .Where(schema => schema is not null)
            .ToArray()!,
        new[] { "setting", "tension", "spring", "no-metal" });

    /// <summary>A basket is the tapered open frame under a prong setting, which lets light under the stone.</summary>
    public static JewelleryTemplate Basket() => Build(
        "setting.basket", "Basket Setting", TemplateStyle.Classic,
        "An open tapered frame under the stone, holding the pavilion clear so light enters from below.",
        SettingParameters("Basket", 4, 6.5d)
            .Select(schema => schema.Name == "closedBack"
                ? TemplateParameters.Flag("closedBack", "Closed back", TemplateParameterGroup.Settings, false,
                    order: 21)
                : schema)
            .ToArray(),
        new[] { "setting", "basket", "open-back", "light" });

    // --- Halos ----------------------------------------------------------------------------------------------------

    /// <summary>A halo arrangement: a ring of accent stones around the centre stone.</summary>
    public static JewelleryTemplate HaloSetting() => Halo(
        "setting.halo", "Halo Setting", 1, 1.4d,
        "A single ring of accent stones around the centre stone, which increases its apparent size.",
        new[] { "setting", "halo", "accent-stones" });

    public static JewelleryTemplate DoubleHaloSetting() => Halo(
        "setting.double-halo", "Double Halo Setting", 2, 2.0d,
        "Two concentric rings of accent stones around the centre stone, spreading light over a wider area than a single " +
        "halo.",
        new[] { "setting", "halo", "double-halo", "accent-stones" });

    public static JewelleryTemplate ThreeRowHalo() => Halo(
        "setting.three-row-halo", "Three-Row Halo Setting", 3, 2.6d,
        "Three concentric rows of accent stones, the widest halo arrangement and the one that most enlarges the apparent " +
        "centre stone.",
        new[] { "setting", "halo", "three-row", "statement" });

    private static JewelleryTemplate Halo(
        string id, string name, int rows, double spread, string description, string[] tags) => Build(
        id, name, TemplateStyle.Statement, description,
        SettingParameters("Prong", 4, 6.0d)
            .Append(TemplateParameters.Number("haloRows", "Halo rows", TemplateParameterGroup.Settings,
                rows, 1d, 3d, order: 16))
            .Append(TemplateParameters.Length("haloSpread", "Halo spread", TemplateParameterGroup.Proportions,
                spread, 0.6d, 3.0d, order: 17))
            .Append(TemplateParameters.Length("accentDiameter", "Accent stone diameter",
                TemplateParameterGroup.Gemstones, 1.8d, 0.8d, 4d, order: 18))
            .Append(TemplateParameters.Number("accentCount", "Accent stones per row",
                TemplateParameterGroup.Gemstones, 14d, 8d, 26d, order: 19))
            .ToArray(),
        tags);
}
