namespace JJ.JewelCad.Domain.Materials;

/// <summary>Which part of a piece a tone applies to.</summary>
public enum ToneRegion
{
    /// <summary>The main body: a band, a shank, a bangle's circumference.</summary>
    Body = 0,

    /// <summary>The setting that holds the stones: claws, a bezel, a halo.</summary>
    Setting = 1,

    /// <summary>A decorative inlay, a groove, an engraved panel.</summary>
    Accent = 2,

    /// <summary>An applied detail such as a contrasting rim or a milled edge.</summary>
    Trim = 3
}

/// <summary>
/// One region of a piece and the appearance it wears.
///
/// <para><b>Why the region is named rather than numbered.</b> The contract between a designer and a renderer is "the setting is white gold and
/// the body is yellow"; a scheme that said "component 0 and component 1" would leave that meaning in the document, where a renderer cannot
/// read it and a customer cannot check it.</para>
/// </summary>
public sealed record ToneAssignment
{
    public ToneRegion Region { get; }

    /// <summary>The appearance id from the existing catalogue. Never a colour: the shader is looked up, not restated.</summary>
    public string AppearanceId { get; }

    /// <summary>A name a customer reads, such as "yellow gold body with white gold setting".</summary>
    public string Name { get; }

    public ToneAssignment(ToneRegion region, string appearanceId, string name)
    {
        if (!Enum.IsDefined(typeof(ToneRegion), region))
            throw new DomainValidationException("A tone region is not recognised.", nameof(region));

        Region = region;

        if ((appearanceId is null || string.IsNullOrWhiteSpace(appearanceId)))
            throw new DomainValidationException("A tone assignment needs an appearance id.", nameof(appearanceId));

        AppearanceId = appearanceId.Trim();
        Name = (name is null || string.IsNullOrWhiteSpace(name)) ? AppearanceId.Trim() : name.Trim();
    }

    /// <summary>
    /// The appearance, looked up from the catalogue.
    ///
    /// A missing id is refused here rather than rendered black, because an unassigned material in a product shot is a bug a customer would
    /// read as a design choice.
    /// </summary>
    public MaterialAppearance ResolveAppearance()
    {
        var appearance = MaterialAppearanceCatalogue.CreateDefault().LatestVersionOf(AppearanceId)
            ?? throw new DomainValidationException(
                $"No appearance has the id '{AppearanceId}', so the tone scheme cannot be applied.",
                nameof(AppearanceId));

        if (appearance.Category != MaterialCategory.Metal)
            throw new DomainValidationException(
                $"'{appearance.Name}' is a {appearance.Category.ToString().ToLowerInvariant()} appearance, not a metal tone.",
                nameof(AppearanceId));

        return appearance;
    }
}

/// <summary>
/// A two-tone or three-tone metal scheme: which region of a piece wears which metal.
///
/// <para><b>What this is not.</b> It is not a single shader that blends two metals across a surface, because a real two-tone ring is not that:
/// the band is one alloy throughout and the setting is another, joined mechanically. Rendering it as one surface with a gradient would
/// produce a picture of a ring that could not be made. Each region resolves to its own catalogue appearance, and the renderer applies them
/// per component.</para>
///
/// <para><b>Why the physical metal stays per-region too.</b> A two-tone scheme names each region's physical record as well as its appearance,
/// so a manufacturing list can say "18 kt yellow gold band, 18 kt white gold setting" and mean it. That separation is the whole point of
/// keeping shader properties apart from material specifications: the render cannot be used to infer the alloy, and the alloy is not used to
/// pick a colour.</para>
/// </summary>
public sealed record MetalToneScheme
{
    public const int MinimumAssignments = 1;
    public const int MaximumAssignments = 4;

    private readonly IReadOnlyList<ToneAssignment> _assignments;

    public string Id { get; }
    public string Name { get; }

    /// <summary>How many metals the scheme uses. Two-tone and three-tone are named by this, not by id.</summary>
    public int ToneCount => _assignments.Select(item => item.AppearanceId).Distinct(StringComparer.Ordinal).Count();

    /// <summary>The scheme's tone count in words: "Two-tone", "Three-tone".</summary>
    public string ToneDescription => ToneCount switch
    {
        1 => "Single-tone",
        2 => "Two-tone",
        3 => "Three-tone",
        _ => $"{ToneCount}-tone"
    };

    public IReadOnlyList<ToneAssignment> Assignments => _assignments;

    /// <summary>What a customer reads: "Yellow gold body, white gold setting".</summary>
    public string Summary => string.Join(", ", _assignments.Select(item => $"{ShortRegion(item.Region)} in {AppearanceName(item.AppearanceId)}"));

    /// <summary>A note that travels with the scheme, because a two-tone picture invites an alloy question it cannot answer.</summary>
    public string Notes { get; }

    private MetalToneScheme(string id, string name, IReadOnlyList<ToneAssignment> assignments, string? notes)
    {
        if ((id is null || string.IsNullOrWhiteSpace(id)))
            throw new DomainValidationException("A tone scheme needs an id.", nameof(id));

        Id = id.Trim();
        Name = (name is null || string.IsNullOrWhiteSpace(name)) ? Id : name.Trim();

        if (assignments.Count < MinimumAssignments || assignments.Count > MaximumAssignments)
            throw new DomainValidationException(
                $"A tone scheme assigns between {MinimumAssignments} and {MaximumAssignments} regions.",
                nameof(assignments));

        var duplicate = assignments.GroupBy(item => item.Region).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            throw new DomainValidationException(
                $"Two assignments claim the {duplicate.Key} region. One region wears one metal.",
                nameof(assignments));

        _assignments = Array.AsReadOnly(assignments.ToArray());

        Notes = (notes is null || string.IsNullOrWhiteSpace(notes))
            ? "Tone assignments describe which metal each region is made from and how it is shaded. The rendering is not a specification of " +
              "alloy, plating thickness or finish, and a two-tone picture does not establish that a piece can be manufactured in that combination."
            : notes.Trim();
    }

    public static MetalToneScheme Create(
        string id,
        string name,
        IEnumerable<ToneAssignment> assignments,
        string? notes = null) =>
        new(id, name, assignments?.ToArray() ?? throw new ArgumentNullException(nameof(assignments)), notes);

    /// <summary>The assignment for a region, or null when the scheme does not touch it.</summary>
    public ToneAssignment? ForRegion(ToneRegion region) =>
        _assignments.FirstOrDefault(item => item.Region == region);

    /// <summary>
    /// The appearance ids this scheme resolves to, so a renderer knows which shaders to look up before it starts.
    ///
    /// Resolving up front means a missing id fails before a render begins rather than half way through it.
    /// </summary>
    public IReadOnlyList<MaterialAppearance> ResolveAppearances() => _assignments.Select(item => item.ResolveAppearance()).ToArray();

    /// <summary>Every physical material id the scheme names, for a manufacturing list. Distinct, because two regions may share an alloy.</summary>
    public IReadOnlyList<string> PhysicalMaterialIds =>
        _assignments.Select(item => item.ResolveAppearance().PhysicalMaterialId).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();

    public MetalToneScheme WithAssignment(ToneAssignment assignment)
    {
        if (assignment is null) throw new ArgumentNullException(nameof(assignment));

        var assignments = _assignments.Where(item => item.Region != assignment.Region).ToList();
        assignments.Add(assignment);
        assignments.Sort((left, right) => left.Region.CompareTo(right.Region));

        return new MetalToneScheme(Id, Name, assignments, Notes);
    }

    private static string ShortRegion(ToneRegion region) => region switch
    {
        ToneRegion.Body => "body",
        ToneRegion.Setting => "setting",
        ToneRegion.Accent => "accent",
        _ => "trim"
    };

    private static string AppearanceName(string appearanceId) =>
        MaterialAppearanceCatalogue.CreateDefault().LatestVersionOf(appearanceId)?.Name ?? appearanceId;
}

/// <summary>
/// The shipped two-tone and three-tone schemes.
///
/// <para>Every scheme is built from appearances that already exist in the catalogue. None of them invents a colour, because a two-tone scheme
/// is a statement about which existing metals a piece uses, and a new colour would be a statement about what an alloy looks like that no source
/// here supports.</para>
/// </summary>
public static class MetalToneSchemes
{
    public const string YellowBodyWhiteSettingId = "jj.tone.gold.yellow-body.white-setting";
    public const string WhiteBodyYellowSettingId = "jj.tone.gold.white-body.yellow-setting";
    public const string RoseBodyWhiteSettingId = "jj.tone.gold.rose-body.white-setting";
    public const string PlatinumBodyYellowTrimId = "jj.tone.platinum.body.yellow-trim";
    public const string ThreeToneClassicId = "jj.tone.three.yellow-white-rose";
    public const string ThreeToneBrushedId = "jj.tone.three.yellow-white-rose.brushed";

    private static readonly IReadOnlyList<MetalToneScheme> _all = Array.AsReadOnly(Build().ToArray());

    public static IReadOnlyList<MetalToneScheme> All => _all;

    public static MetalToneScheme? For(string id) =>
        _all.FirstOrDefault(scheme => string.Equals(scheme.Id, id, StringComparison.Ordinal));

    /// <summary>The schemes that use exactly this many metals: two for a two-tone piece, three for a three-tone.</summary>
    public static IReadOnlyList<MetalToneScheme> WithToneCount(int toneCount) =>
        _all.Where(scheme => scheme.ToneCount == toneCount).ToArray();

    /// <summary>The two-tone schemes, which is the set a designer most often reaches for: a white setting in a coloured band.</summary>
    public static IReadOnlyList<MetalToneScheme> TwoTone => WithToneCount(2);

    /// <summary>The three-tone schemes.</summary>
    public static IReadOnlyList<MetalToneScheme> ThreeTone => WithToneCount(3);

    private static IEnumerable<MetalToneScheme> Build()
    {
        // ------------------------------------------------------------------ yellow body, white setting
        // The classic engagement-ring convention in the US and much of Europe: the band is yellow gold and the claws are white, so the
        // stone is not tinted by a yellow reflection from the metal touching it. The white setting is rhodium-finished for the same reason.
        yield return MetalToneScheme.Create(
            YellowBodyWhiteSettingId,
            "Yellow gold body, white gold setting",
            new[]
            {
                new ToneAssignment(ToneRegion.Body, MetalAppearances.YellowGoldPolishedId, "yellow gold body"),
                new ToneAssignment(ToneRegion.Setting, MetalAppearances.WhiteGoldRhodiumId, "white gold setting")
            },
            "The most common two-tone arrangement for a solitaire: a yellow band with a rhodium-finished white setting, so the claws do not " +
            "cast a yellow tint into the stone. Two alloys, joined at the setting; the rendering shows the join but cannot establish how it " +
            "would be made.");

        // The inverse, which is the more formal arrangement: a white band with a yellow setting used to warm a coloured stone.
        yield return MetalToneScheme.Create(
            WhiteBodyYellowSettingId,
            "White gold body, yellow gold setting",
            new[]
            {
                new ToneAssignment(ToneRegion.Body, MetalAppearances.WhiteGoldPolishedId, "white gold body"),
                new ToneAssignment(ToneRegion.Setting, MetalAppearances.YellowGoldPolishedId, "yellow gold setting")
            },
            "A white band with a yellow setting. The warm setting throws a little yellow into the stone, which flatters a sapphire or a yellow " +
            "diamond and is the wrong choice for a colourless one.");

        // Rose with white. The contrast is warmer and lower than the yellow pair, so the picture reads softer.
        yield return MetalToneScheme.Create(
            RoseBodyWhiteSettingId,
            "Rose gold body, white gold setting",
            new[]
            {
                new ToneAssignment(ToneRegion.Body, MetalAppearances.RoseGoldPolishedId, "rose gold body"),
                new ToneAssignment(ToneRegion.Setting, MetalAppearances.WhiteGoldRhodiumId, "white gold setting")
            },
            "A rose band under a white setting: the warm-cool contrast is gentler than the yellow-and-white pair, which suits a stone with a " +
            "pink or peach body colour.");

        // Platinum with a yellow trim. Here the platinum is the bulk of the piece and the yellow is a thin applied detail.
        yield return MetalToneScheme.Create(
            PlatinumBodyYellowTrimId,
            "Platinum body, yellow gold trim",
            new[]
            {
                new ToneAssignment(ToneRegion.Body, MetalAppearances.PlatinumPolishedId, "platinum body"),
                new ToneAssignment(ToneRegion.Setting, MetalAppearances.PlatinumPolishedId, "platinum setting"),
                new ToneAssignment(ToneRegion.Trim, MetalAppearances.YellowGoldPolishedId, "yellow gold trim")
            },
            "Platinum throughout with a thin yellow trim. A platinum setting is the usual choice for an important colourless stone because the " +
            "metal is whiter than rhodium-plated white gold and does not wear through to a yellower alloy beneath. The trim is a small applied " +
            "detail, and a two-metal piece like this needs a jeweller's judgement about how the parts join.");

        // ------------------------------------------------------------------ three-tone
        // The three-tone band alternates yellow, white and rose in sections around the shank. It is a real product category, and it exists for
        // the same reason as two-tone: the sections can be sold as a set with any of the three.
        yield return MetalToneScheme.Create(
            ThreeToneClassicId,
            "Three-tone: yellow, white and rose gold",
            new[]
            {
                new ToneAssignment(ToneRegion.Body, MetalAppearances.YellowGoldPolishedId, "yellow gold body"),
                new ToneAssignment(ToneRegion.Setting, MetalAppearances.WhiteGoldRhodiumId, "white gold setting"),
                new ToneAssignment(ToneRegion.Accent, MetalAppearances.RoseGoldPolishedId, "rose gold accent")
            },
            "Three metals in one piece: a yellow body, a white setting and rose accents. All three are polished, so the picture is a study in " +
            "three colours at the same finish. It is the hardest of these schemes to make, and nothing about the rendering establishes that a " +
            "particular band construction would work.");

        // The brushed variant exists because a finish change is often what makes a three-tone piece legible: three mirror-polished metals
        // side by side compete for highlights and can read as one mottled surface.
        yield return MetalToneScheme.Create(
            ThreeToneBrushedId,
            "Three-tone: yellow, white and rose, brushed",
            new[]
            {
                new ToneAssignment(ToneRegion.Body, MetalAppearances.YellowGoldBrushedId, "brushed yellow gold body"),
                new ToneAssignment(ToneRegion.Setting, MetalAppearances.WhiteGoldBrushedId, "brushed white gold setting"),
                new ToneAssignment(ToneRegion.Accent, MetalAppearances.RoseGoldBrushedId, "brushed rose gold accent")
            },
            "The same three metals, all brushed. A brushed surface scatters the highlight, so the three colours separate into flat regions " +
            "instead of competing specular streaks. Use it when the three-tone picture reads as one colour and you want to know why.");
    }
}
