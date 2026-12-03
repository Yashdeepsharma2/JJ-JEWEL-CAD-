namespace JJ.JewelCad.Domain.Templates.Presets;

/// <summary>
/// The built-in ring templates.
///
/// Every ring here is the same parametric band-plus-head construction, differing only in the values its parameters
/// default to and in the vocabulary it offers. That is the honest structure of the ring engine: a solitaire and a
/// seven-stone ring are not different programs, they are different numbers fed to the same sweep. Writing them as one
/// family means a fix to the band improves every ring in the catalogue, and a customer who learns the solitaire's
/// controls already understands the halo's.
///
/// The parameters offered are a deliberate subset of everything <see cref="RingDesignParameters"/> accepts. A template
/// exposes what a customer can meaningfully choose — finger size, band width, stone size, head height — and keeps the
/// rest at engine defaults, because a template with forty controls is a CAD tool, not a starting point.
/// </summary>
public static class BuiltInRingTemplates
{
    /// <summary>Ring sizes in the catalogue are inner diameters, which is what the engine takes and what a mandrel reads.</summary>
    private const double DefaultInnerDiameter = 17.3d;

    private const string Author = "JJ Jewel Cad";

    public static IReadOnlyList<JewelleryTemplate> All() => new[]
    {
        Solitaire(),
        Halo(doubled: false),
        Halo(doubled: true),
        ThreeStone(),
        FiveStone(),
        SevenStone(),
        Eternity(),
        HalfEternity(),
        WeddingBand(),
        Cathedral(),
        KnifeEdge(),
        Twisted(),
        SplitShank(),
        Bypass(),
        Tapered()
    };

    private static readonly string[] ShankProfiles = { "round", "flat" };

    /// <summary>
    /// The common shank controls, in the order a customer adjusts them: size first, then how wide and how thick the band
    /// is, then the taper that shapes the shoulders. Every ring template shares this block, which is why it is a method
    /// rather than a copy in fifteen places.
    /// </summary>
    private static TemplateParameterSchema[] ShankParameters(
        double width = 2.2d, double thickness = 1.7d, double maximumWidth = 6d)
    {
        var group = TemplateParameterGroup.Dimensions;
        return new[]
        {
            TemplateParameters.Length("innerDiameter", "Ring size (inner diameter)", group,
                DefaultInnerDiameter, RingDesignParameters.MinimumInnerDiameterMillimeters,
                RingDesignParameters.MaximumInnerDiameterMillimeters, order: 1,
                description: "The inside diameter of the finished ring, which is how ring sizes are specified."),
            TemplateParameters.Length("shankWidth", "Band width", group, width, 1.0d, maximumWidth, order: 2),
            TemplateParameters.Length("shankThickness", "Band thickness", group, thickness, 0.8d, 3.5d, order: 3),
            TemplateParameters.Choice("shankProfile", "Band profile", TemplateParameterGroup.Proportions,
                "round", ShankProfiles, order: 4,
                description: "Round is a comfort-fit band; flat is a squared-off band with a flatter outer face."),
            TemplateParameters.Number("shoulderTaper", "Shoulder taper", TemplateParameterGroup.Proportions,
                1.0d, 0.4d, 3.0d, order: 5,
                description: "1.0 keeps the band an even width. Below 1 narrows it at the palm; above 1 widens the shoulders.")
        };
    }

    private static TemplateParameterSchema[] CentreStone(
        string seat = "Round", double diameter = 6.5d, double headHeight = 2.4d)
    {
        var group = TemplateParameterGroup.Gemstones;
        return new[]
        {
            TemplateParameters.Choice("stoneSeat", "Centre stone shape", group, seat,
                new[] { "Round", "Oval", "Pear", "Marquise", "Cushion", "Heart" }, order: 10),
            TemplateParameters.Length("centerStoneDiameter", "Centre stone diameter", group, diameter,
                2.0d, 14.0d, order: 11),
            TemplateParameters.Length("headHeight", "Head height above the band", TemplateParameterGroup.Settings,
                headHeight, 0d, 12.0d, order: 12,
                description: "How far the setting stands proud of the band. Zero sits the stone in the band."),
            TemplateParameters.Number("stoneCount", "Number of stones", TemplateParameterGroup.Gemstones,
                1d, 1d, 9d, order: 13, isAdvanced: true)
        };
    }

    private static JewelleryTemplate Build(
        string id, string name, TemplateStyle style, string description,
        TemplateParameterSchema[] parameters, IEnumerable<string> tags, DateTimeOffset created)
    {
        var schemas = parameters;
        var configuration = TemplateParameters.Configure(schemas);
        return new JewelleryTemplate(
            new TemplateMetadata(
                templateId: id,
                name: name,
                category: TemplateCategory.Ring,
                kind: TemplateKind.Parametric,
                engine: TemplateEngine.RingDesign,
                version: 1,
                description: description,
                author: Author,
                tags: tags,
                styles: new[] { style },
                createdAt: created,
                isBuiltIn: true),
            configuration,
            notes: "Rendered by RingTemplateRenderer as a swept band with the head and stone seat placed at 12 o'clock.");
    }

    private static readonly DateTimeOffset CatalogueDate = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The canonical starting point: one stone in a four-prong head on a plain band.</summary>
    public static JewelleryTemplate Solitaire() => Build(
        "ring.solitaire", "Solitaire", TemplateStyle.Classic,
        "A single centre stone in a raised head on an unadorned band. The plainest setting to build and the one that " +
        "shows the stone most completely.",
        ShankParameters().Concat(CentreStone("Round", 6.5d, 2.4d)).ToArray(),
        new[] { "solitaire", "engagement", "single-stone" }, CatalogueDate);

    /// <summary>
    /// A halo: the centre stone is ringed by accent stones. The doubled variant is a second, larger ring of them.
    ///
    /// Both share the solitaire's parameters, because a halo is a solitaire with extra stones around it — not a
    /// different construction. The accent count is what differs, so that is the only value that changes.
    /// </summary>
    public static JewelleryTemplate Halo(bool doubled)
    {
        var id = doubled ? "ring.halo.double" : "ring.halo";
        var name = doubled ? "Double Halo" : "Halo";
        var accent = doubled ? 16 : 12;
        var description = doubled
            ? "A centre stone surrounded by two concentric rows of accent stones, giving a wider spread than a single " +
              "halo across the same centre stone."
            : "A centre stone surrounded by one row of accent stones, which enlarges the apparent size of the centre " +
              "without a larger stone.";

        var parameters = ShankParameters(2.6d, 1.9d)
            .Concat(CentreStone("Round", 6.5d, 2.2d))
            .Append(TemplateParameters.Number("accentStoneCount", "Accent stones around the halo",
                TemplateParameterGroup.Gemstones, accent, 8d, 26d, order: 14))
            .Append(TemplateParameters.Length("haloSpread", "Halo spread", TemplateParameterGroup.Proportions,
                doubled ? 2.1d : 1.4d, 0.6d, 3.0d, order: 15,
                description: "How far the halo extends beyond the centre stone's girdle."))
            .ToArray();

        return Build(id, name, doubled ? TemplateStyle.Statement : TemplateStyle.Classic, description,
            parameters, new[] { doubled ? "double-halo" : "halo", "engagement", "accent-stones" }, CatalogueDate);
    }

    private static JewelleryTemplate MultiStone(string id, string name, int count, TemplateStyle style,
        string description, double stoneDiameter, double width, string[] tags) => Build(
        id, name, style, description,
        ShankParameters(width, 1.8d)
            .Concat(CentreStone("Round", stoneDiameter, 1.6d))
            // The count is fixed by the family, so it is declared at its only valid value rather than offered as a
            // choice that would silently turn a five-stone ring into a three-stone one.
            .Select(schema => schema.Name == "stoneCount"
                ? TemplateParameters.Number("stoneCount", "Number of stones", TemplateParameterGroup.Gemstones,
                    count, count, count, order: 13)
                : schema)
            .ToArray(),
        tags, CatalogueDate);

    public static JewelleryTemplate ThreeStone() => MultiStone(
        "ring.three-stone", "Three-Stone", 3, TemplateStyle.Classic,
        "Three stones in a row across the top of the band, with the centre stone set larger than its two neighbours.",
        5.5d, 3.2d, new[] { "three-stone", "anniversary", "accent-stones" });

    public static JewelleryTemplate FiveStone() => MultiStone(
        "ring.five-stone", "Five-Stone", 5, TemplateStyle.Classic,
        "Five stones of equal size set in a continuous row, spreading the sparkle across the whole top of the hand.",
        4.2d, 4.0d, new[] { "five-stone", "anniversary", "half-eternity" });

    public static JewelleryTemplate SevenStone() => MultiStone(
        "ring.seven-stone", "Seven-Stone", 7, TemplateStyle.Statement,
        "Seven stones in a wide row, covering most of the top of the band and reading as a continuous line of light.",
        3.6d, 5.0d, new[] { "seven-stone", "anniversary", "wide" });

    /// <summary>A full eternity: stones all the way round, so the band is as wide as a stone at every angle.</summary>
    public static JewelleryTemplate Eternity() => Build(
        "ring.eternity", "Eternity Band", TemplateStyle.Classic,
        "Stones set continuously around the whole band. The ring cannot be resized, because every point on it carries " +
        "a setting.",
        new[]
        {
            TemplateParameters.Length("innerDiameter", "Ring size (inner diameter)",
                TemplateParameterGroup.Dimensions, DefaultInnerDiameter,
                RingDesignParameters.MinimumInnerDiameterMillimeters,
                RingDesignParameters.MaximumInnerDiameterMillimeters, order: 1),
            TemplateParameters.Length("shankWidth", "Band width", TemplateParameterGroup.Dimensions,
                3.0d, 2.0d, 6.0d, order: 2),
            TemplateParameters.Length("shankThickness", "Band thickness", TemplateParameterGroup.Dimensions,
                2.0d, 1.2d, 3.5d, order: 3),
            TemplateParameters.Choice("stoneSeat", "Stone shape", TemplateParameterGroup.Gemstones, "Round",
                new[] { "Round", "Oval", "Cushion" }, order: 10),
            TemplateParameters.Length("centerStoneDiameter", "Stone diameter", TemplateParameterGroup.Gemstones,
                3.0d, 1.5d, 5.0d, order: 11),
            TemplateParameters.Number("stoneCount", "Stones around the band", TemplateParameterGroup.Gemstones,
                21d, 12d, 34d, order: 12,
                description: "Set automatically from the circumference unless you override it.")
        },
        new[] { "eternity", "full-eternity", "anniversary" }, CatalogueDate);

    /// <summary>Half eternity: stones across the top only, which keeps the band resizable and halves the cost.</summary>
    public static JewelleryTemplate HalfEternity() => Build(
        "ring.half-eternity", "Half-Eternity Band", TemplateStyle.Classic,
        "Stones across the top half of the band only, leaving the palm side plain so the ring can be resized and worn " +
        "comfortably.",
        ShankParameters(2.8d, 1.8d)
            .Concat(CentreStone("Round", 3.2d, 1.2d))
            .Select(schema => schema.Name == "stoneCount"
                ? TemplateParameters.Number("stoneCount", "Stones across the top",
                    TemplateParameterGroup.Gemstones, 9d, 5d, 15d, order: 13)
                : schema)
            .ToArray(),
        new[] { "half-eternity", "anniversary", "resizable" }, CatalogueDate);

    public static JewelleryTemplate WeddingBand() => Build(
        "ring.wedding-band", "Wedding Band", TemplateStyle.Classic,
        "A plain band with no stone setting. Comfort-fit inside, with a choice of round or flat outer face and a " +
        "shoulder taper for a shaped fit against an engagement ring.",
        ShankParameters(2.5d, 1.8d, maximumWidth: 8d),
        new[] { "wedding", "plain", "band", "men's" }, CatalogueDate);

    /// <summary>A cathedral setting: the shoulders rise to meet the head, so the stone sits in a raised arch.</summary>
    public static JewelleryTemplate Cathedral() => Build(
        "ring.cathedral", "Cathedral Solitaire", TemplateStyle.Bridal,
        "The band's shoulders sweep upward to meet the head, lifting the stone clear of the finger and giving the " +
        "profile an arch.",
        ShankParameters(2.4d, 1.9d)
            .Select(schema => schema.Name == "shoulderTaper"
                ? TemplateParameters.Number("shoulderTaper", "Shoulder rise", TemplateParameterGroup.Proportions,
                    1.6d, 1.0d, 3.0d, order: 5,
                    description: "How strongly the shoulders widen as they rise toward the head.")
                : schema)
            .Concat(CentreStone("Round", 6.5d, 4.2d))
            .ToArray(),
        new[] { "cathedral", "engagement", "bridal" }, CatalogueDate);

    /// <summary>A knife edge: the outer face carries a crest, so the band reads as two facets meeting.</summary>
    public static JewelleryTemplate KnifeEdge() => Build(
        "ring.knife-edge", "Knife-Edge", TemplateStyle.Modern,
        "A band whose outer face rises to a central crest, catching light along its length as two angled facets " +
        "meeting in a line.",
        ShankParameters(2.6d, 2.0d)
            .Concat(CentreStone("Round", 6.0d, 2.6d))
            .ToArray(),
        new[] { "knife-edge", "faceted", "modern" }, CatalogueDate);

    /// <summary>A twisted band: two strands crossing continuously around the finger.</summary>
    public static JewelleryTemplate Twisted() => Build(
        "ring.twisted", "Twisted Band", TemplateStyle.Contemporary,
        "Two strands crossing continuously around the finger, giving the band a rope-like line that shifts as the " +
        "hand moves.",
        ShankParameters(2.8d, 1.9d)
            .Concat(CentreStone("Round", 5.5d, 2.2d))
            .ToArray(),
        new[] { "twisted", "rope", "contemporary" }, CatalogueDate);

    /// <summary>A split shank: the band divides before it meets the head, framing the stone from both sides.</summary>
    public static JewelleryTemplate SplitShank() => Build(
        "ring.split-shank", "Split-Shank Solitaire", TemplateStyle.Modern,
        "The band divides into two arms before it reaches the head, so the stone is framed from both sides and the " +
        "ring reads wider than it is.",
        ShankParameters(2.4d, 1.9d)
            .Append(TemplateParameters.Length("splitDistance", "Gap at the split",
                TemplateParameterGroup.Proportions, 2.0d, 0.8d, 6.0d, order: 6))
            .Concat(CentreStone("Round", 6.5d, 2.8d))
            .ToArray(),
        new[] { "split-shank", "engagement", "two-arm" }, CatalogueDate);

    /// <summary>A bypass: the two ends of the band pass each other instead of meeting, wrapping the stone.</summary>
    public static JewelleryTemplate Bypass() => Build(
        "ring.bypass", "Bypass", TemplateStyle.Contemporary,
        "The two ends of the band pass each other rather than meeting, so the ring wraps around the stone instead of " +
        "sitting squarely beneath it.",
        ShankParameters(2.3d, 1.8d)
            .Concat(CentreStone("Pear", 6.0d, 2.4d))
            .ToArray(),
        new[] { "bypass", "wrap", "contemporary" }, CatalogueDate);

    /// <summary>A tapered band: deliberately narrow at the palm and wide at the shoulders.</summary>
    public static JewelleryTemplate Tapered() => Build(
        "ring.tapered", "Tapered Band", TemplateStyle.Classic,
        "A band that narrows toward the palm and widens at the shoulders, which makes the top of the ring read wider " +
        "than its base.",
        ShankParameters(3.4d, 1.8d, maximumWidth: 8d)
            .Select(schema => schema.Name == "shoulderTaper"
                ? TemplateParameters.Number("shoulderTaper", "Shoulder taper", TemplateParameterGroup.Proportions,
                    0.55d, 0.4d, 1.0d, order: 5,
                    description: "Values below 1 narrow the band at the palm.")
                : schema)
            .Concat(CentreStone("Round", 6.0d, 2.2d))
            .ToArray(),
        new[] { "tapered", "wide-shoulder" }, CatalogueDate);
}
