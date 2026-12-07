using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Materials;

/// <summary>
/// Why the assistant is making a recommendation, in terms a user can judge.
///
/// A recommendation with no reason is a command. The reason is what lets a jeweller disagree with the software, which they are
/// better qualified to do than it is.
/// </summary>
public sealed record MaterialRecommendationReason
{
    private MaterialRecommendationReason(string description, string evidence)
    {
        Description = description;
        Evidence = evidence;
    }

    /// <summary>What was recommended and why, in one sentence.</summary>
    public string Description { get; }

    /// <summary>The specific words in the user's request that prompted it, so the link is auditable rather than mystical.</summary>
    public string Evidence { get; }

    public static MaterialRecommendationReason Create(string description, string evidence) =>
        new(ValidationFinding.Require(description, nameof(description), 300),
            ValidationFinding.Require(evidence, nameof(evidence), 300));
}

/// <summary>
/// One material the assistant suggests, with the reason and the confidence it is willing to state.
/// </summary>
public sealed record MaterialRecommendation
{
    private MaterialRecommendation(
        string appearanceId,
        int appearanceVersion,
        string appearanceName,
        bool isMetal,
        MaterialRecommendationReason reason,
        double confidence)
    {
        AppearanceId = appearanceId;
        AppearanceVersion = appearanceVersion;
        AppearanceName = appearanceName;
        IsMetal = isMetal;
        Reason = reason;
        Confidence = confidence;
    }

    public string AppearanceId { get; }
    public int AppearanceVersion { get; }
    public string AppearanceName { get; }

    /// <summary>Whether this is a metal, a stone or a finish, so a caller can group recommendations sensibly.</summary>
    public bool IsMetal { get; }

    public MaterialRecommendationReason Reason { get; }

    /// <summary>
    /// How strongly this was implied, 0 to 1.
    ///
    /// Deliberately coarse, and deliberately not called "accuracy": it says how specific the user's words were, not how likely
    /// the jeweller is to like the result. A recommendation from the word "gold" is less specific than one from "rose gold,
    /// brushed", and this number says so.
    /// </summary>
    public double Confidence { get; }

    public static MaterialRecommendation Create(
        string appearanceId,
        int appearanceVersion,
        string appearanceName,
        bool isMetal,
        MaterialRecommendationReason reason,
        double confidence)
    {
        if (reason is null) throw new ArgumentNullException(nameof(reason));
        if (appearanceVersion < 1)
            throw new DomainValidationException("A recommended appearance version must be at least 1.", nameof(appearanceVersion));
        if (!Guard.IsFiniteValue(confidence) || confidence < 0d || confidence > 1d)
            throw new DomainValidationException("A recommendation confidence must be within [0, 1].", nameof(confidence));

        return new MaterialRecommendation(
            ValidationFinding.Require(appearanceId, nameof(appearanceId), MaterialAppearance.MaximumIdLength),
            appearanceVersion,
            ValidationFinding.Require(appearanceName, nameof(appearanceName), MaterialAppearance.MaximumNameLength),
            isMetal,
            reason,
            confidence);
    }
}

/// <summary>
/// A coordinated set of material recommendations for one piece.
///
/// <para>A ring is not "a metal plus a stone"; it is a body in one metal and a setting in another, with a stone of a particular
/// look. The combination is what the user is choosing, so the assistant returns combinations rather than a flat list of
/// materials.</para>
/// </summary>
public sealed record MaterialCombination
{
    public const int MaximumComponents = 8;

    private MaterialCombination(
        string id,
        string name,
        string summary,
        IReadOnlyList<MaterialRecommendation> components,
        double confidence)
    {
        Id = id;
        Name = name;
        Summary = summary;
        Components = components;
        Confidence = confidence;
    }

    public string Id { get; }
    public string Name { get; }

    /// <summary>A sentence describing the whole look, which is what the user actually evaluates.</summary>
    public string Summary { get; }

    public IReadOnlyList<MaterialRecommendation> Components { get; }

    /// <summary>The weakest component's confidence: a combination is no more certain than its least certain part.</summary>
    public double Confidence { get; }

    public static MaterialCombination Create(
        string id,
        string name,
        string summary,
        IReadOnlyList<MaterialRecommendation> components)
    {
        if (components is null) throw new ArgumentNullException(nameof(components));
        if (components.Count == 0)
            throw new DomainValidationException(
                "A material combination needs at least one material.", nameof(components));
        if (components.Count > MaximumComponents)
            throw new DomainValidationException(
                $"A combination holds at most {MaximumComponents} materials.", nameof(components));

        // The weakest link decides. Averaging would let one confident metal hide a stone the assistant guessed at entirely.
        var confidence = components.Min(component => component.Confidence);

        return new MaterialCombination(
            ValidationFinding.Require(id, nameof(id), 120),
            ValidationFinding.Require(name, nameof(name), MaterialAppearance.MaximumNameLength),
            ValidationFinding.Require(summary, nameof(summary), 400),
            Array.AsReadOnly(components.ToArray()),
            confidence);
    }
}

/// <summary>
/// The rule-based material assistant.
///
/// <para><b>What this is.</b> A deterministic interpreter that reads a jeweller's description and maps it to appearances that
/// already exist in the library. It is honest about being rules rather than a model: the same sentence always produces the same
/// recommendations, every recommendation names the words that prompted it, and nothing is invented that is not in the
/// catalogue.</para>
///
/// <para><b>Why it is not a language model call.</b> The brief says to preserve the existing multiple-provider architecture,
/// and that architecture runs through <c>IAiProviderService</c> for design planning. Material selection does not need it: the
/// vocabulary is small and closed (a metal, a colour, a finish, a stone), the answer must be reproducible for a customer
/// conversation, and a rule that can be read and argued with is worth more here than a model call that cannot. The assistant is
/// therefore a seam — <see cref="MaterialAssistantService"/> holds it behind an interface — so a model-backed implementation can
/// replace it without changing any caller.</para>
///
/// <para><b>What it never does.</b> It does not apply anything. It returns recommendations; the caller must put one in front of
/// the user and get approval before any material reaches geometry. Task 9.5 requires that, and the type has no method that could
/// bypass it.</para>
/// </summary>
public static class MaterialAssistant
{
    /// <summary>The words this interpreter understands, grouped by what they imply.</summary>
    private static readonly (string Word, string MetalId, double Confidence)[] MetalWords =
    {
        ("yellow gold", MetalAppearances.YellowGoldPolishedId, 0.9d),
        ("white gold", MetalAppearances.WhiteGoldPolishedId, 0.9d),
        ("rose gold", MetalAppearances.RoseGoldPolishedId, 0.9d),
        ("pink gold", MetalAppearances.RoseGoldPolishedId, 0.85d),
        ("red gold", MetalAppearances.RoseGoldPolishedId, 0.8d),
        ("gold", MetalAppearances.YellowGoldPolishedId, 0.6d),
        ("silver", MetalAppearances.SterlingSilverPolishedId, 0.75d),
        ("sterling", MetalAppearances.SterlingSilverPolishedId, 0.85d),
        ("platinum", MetalAppearances.PlatinumPolishedId, 0.9d),
        ("palladium", MetalAppearances.PalladiumPolishedId, 0.85d),
        ("rhodium", MetalAppearances.WhiteGoldRhodiumId, 0.8d),
        ("oxidis", MetalAppearances.SterlingSilverOxidisedId, 0.7d),
        ("oxidiz", MetalAppearances.SterlingSilverOxidisedId, 0.7d)
    };

    private static readonly (string Word, SurfaceFinish Finish, double Confidence)[] FinishWords =
    {
        ("polished", SurfaceFinish.Polished, 0.9d),
        ("mirror", SurfaceFinish.Polished, 0.8d),
        ("brushed", SurfaceFinish.Brushed, 0.9d),
        ("satin", SurfaceFinish.Satin, 0.85d),
        ("matte", SurfaceFinish.Matte, 0.9d),
        ("matt", SurfaceFinish.Matte, 0.8d),
        ("hammered", SurfaceFinish.Hammered, 0.9d),
        ("textured", SurfaceFinish.Textured, 0.75d)
    };

    private static readonly (string Word, string GemId, double Confidence)[] GemWords =
    {
        ("diamond", GemstoneAppearances.DiamondId, 0.9d),
        ("ruby", GemstoneAppearances.RubyId, 0.9d),
        ("sapphire", GemstoneAppearances.SapphireId, 0.9d),
        ("emerald", GemstoneAppearances.EmeraldId, 0.9d),
        ("amethyst", GemstoneAppearances.AmethystId, 0.9d),
        ("topaz", GemstoneAppearances.TopazBlueId, 0.85d),
        ("aquamarine", GemstoneAppearances.AquamarineId, 0.9d),
        ("garnet", GemstoneAppearances.GarnetId, 0.9d),
        ("tourmaline", GemstoneAppearances.TourmalineGreenId, 0.85d),
        ("opal", GemstoneAppearances.OpalWhiteId, 0.85d),
        ("onyx", GemstoneAppearances.OnyxBlackId, 0.85d),
        ("pearl", GemstoneAppearances.PearlWhiteId, 0.85d),
        ("turquoise", GemstoneAppearances.TurquoiseId, 0.9d)
    };

    private static readonly (string Word, MaterialCategory Category)[] CategoryWords =
    {
        ("enamel", MaterialCategory.Enamel),
        ("ceramic", MaterialCategory.Ceramic),
        ("stone", MaterialCategory.Gemstone),
        ("gem", MaterialCategory.Gemstone),
        ("metal", MaterialCategory.Metal)
    };

    /// <summary>
    /// Interprets a description and returns coordinated combinations, best first.
    ///
    /// An empty result is a legitimate answer and is returned rather than a guess: if a user says something this interpreter has
    /// no vocabulary for, inventing "18 kt yellow gold" would be pretending to understand.
    /// </summary>
    public static MaterialCombinationSet Interpret(string? description, MaterialAppearanceCatalogue catalogue)
    {
        if (catalogue is null) throw new ArgumentNullException(nameof(catalogue));

        if ((description is null || string.IsNullOrWhiteSpace(description)))
            return MaterialCombinationSet.Empty("No description was given, so there is nothing to interpret.");

        var text = description!.ToLowerInvariant();

        var metal = FindMetal(text);
        var finish = FindFinish(text);
        var gems = FindGems(text).ToArray();
        var wantsEnamel = CategoryWords.Any(entry => entry.Category == MaterialCategory.Enamel && text.Contains(entry.Word));

        if (metal is null && gems.Length == 0 && !wantsEnamel && finish is null)
        {
            return MaterialCombinationSet.Empty(
                "The description did not name a metal, a stone or a finish this assistant recognises. It will not guess: " +
                "describe the metal or stone you have in mind and it will match it against the library.");
        }

        var components = new List<MaterialRecommendation>();

        if (metal is { } metalMatch)
        {
            // The finish is applied to the metal rather than reported separately, because "brushed white gold" is one material,
            // not a metal with a modifier.
            var appearance = ResolveMetalWithFinish(catalogue, metalMatch.MetalId, finish?.Finish);

            components.Add(MaterialRecommendation.Create(
                appearance.Id,
                appearance.Version,
                appearance.Name,
                isMetal: true,
                MaterialRecommendationReason.Create(
                    $"A {appearance.Finish.ToString().ToLowerInvariant()} {metalMatch.Word} body.",
                    QuoteOf(text, metalMatch.Word, finish?.Word)),
                metalMatch.Confidence * (finish is null ? 1d : Math.Max(0.85d, finish.Value.Confidence))));
        }

        foreach (var gem in gems)
        {
            var appearance = catalogue.LatestVersionOf(gem.GemId) ?? GemstoneAppearances.For(gem.GemId);
            components.Add(MaterialRecommendation.Create(
                appearance.Id,
                appearance.Version,
                appearance.Name,
                isMetal: false,
                MaterialRecommendationReason.Create(
                    $"A {gem.Word} stone appearance.", QuoteOf(text, gem.Word, null)),
                // A gemstone recommendation never claims more than "this is a stone-looking appearance", because the library
                // cannot identify a stone and this assistant must not imply it can.
                Math.Min(0.85d, gem.Confidence)));
        }

        if (wantsEnamel)
        {
            var enamel = EnamelFor(text);
            components.Add(MaterialRecommendation.Create(
                enamel.Id, enamel.Version, enamel.Name, isMetal: false,
                MaterialRecommendationReason.Create($"A {enamel.Name.ToLowerInvariant()} surface.", QuoteOf(text, "enamel", null)),
                0.7d));
        }

        var combination = MaterialCombination.Create(
            "jj.combination." + StableKey(text),
            NameFor(metal, gems, wantsEnamel),
            SummaryFor(metal, finish, gems, wantsEnamel),
            components);

        // A second combination offers the same metal in a plainer finish, which is what a jeweller usually wants to compare
        // against: the same piece polished, so the finish decision is made by looking rather than by reading.
        var alternatives = new List<MaterialCombination> { combination };
        if (finish is not null && metal is { } second)
        {
            var plain = ResolveMetalWithFinish(catalogue, second.MetalId, SurfaceFinish.Polished);
            if (!string.Equals(plain.Id, components[0].AppearanceId, StringComparison.OrdinalIgnoreCase))
            {
                var plainComponents = new List<MaterialRecommendation>
                {
                    MaterialRecommendation.Create(
                        plain.Id, plain.Version, plain.Name, isMetal: true,
                        MaterialRecommendationReason.Create(
                            $"The same {second.Word} polished, for comparison.", QuoteOf(text, second.Word, "polished")),
                        second.Confidence * 0.8d)
                };
                plainComponents.AddRange(components.Skip(1));

                alternatives.Add(MaterialCombination.Create(
                    "jj.combination." + StableKey(text) + ".polished",
                    NameFor(second, gems, wantsEnamel) + ", polished",
                    SummaryFor(second, ("polished", SurfaceFinish.Polished, 0.8d), gems, wantsEnamel),
                    plainComponents));
            }
        }

        return new MaterialCombinationSet(alternatives.AsReadOnly(), null);
    }

    /// <summary>
    /// Recommends a lighting rig for a recorded metal, which is as far as this assistant goes on presentation.
    ///
    /// A pale metal needs more separation from a light background; a dark or oxidised metal needs the opposite. That is a real
    /// photographic consideration and the only one this interpreter is confident about, so it is the only one it offers.
    /// </summary>
    public static string? RecommendRigFor(MaterialAppearance appearance)
    {
        if (appearance is null) throw new ArgumentNullException(nameof(appearance));

        var luma = appearance.Shader.Diffuse.Luma;

        if (luma > 0.80d) return PresentationPresets.DarkStudioId;
        if (luma < 0.30d) return PresentationPresets.WhiteSweepId;
        return PresentationPresets.NeutralStudioId;
    }

    private static (string Word, string MetalId, double Confidence)? FindMetal(string text)
    {
        // Longest word first, so "white gold" is not matched as "gold".
        foreach (var entry in MetalWords.OrderByDescending(match => match.Word.Length))
            if (text.Contains(entry.Word))
                return entry;

        return null;
    }

    private static (string Word, SurfaceFinish Finish, double Confidence)? FindFinish(string text)
    {
        foreach (var entry in FinishWords.OrderByDescending(match => match.Word.Length))
            if (text.Contains(entry.Word))
                return entry;

        return null;
    }

    private static IEnumerable<(string Word, string GemId, double Confidence)> FindGems(string text) =>
        GemWords.Where(entry => text.Contains(entry.Word)).OrderByDescending(entry => entry.Confidence);

    private static MaterialAppearance ResolveMetalWithFinish(
        MaterialAppearanceCatalogue catalogue, string baseMetalId, SurfaceFinish? finish)
    {
        var baseMetal = catalogue.LatestVersionOf(baseMetalId) ?? MetalAppearances.For(baseMetalId);
        if (finish is null || finish == SurfaceFinish.Polished) return baseMetal;

        // Find the same metal's appearance in the requested finish by id convention: the library names them
        // "...<metal>.<finish>". Looking it up by the derived id keeps the library as the single source of the numbers rather
        // than recomputing a finish here.
        var baseId = baseMetal.Id;
        var marker = baseId.LastIndexOf('.');
        if (marker > 0)
        {
            var candidateId = baseId.Substring(0, marker) + "." + finish.Value.ToString().ToLowerInvariant();
            var candidate = catalogue.LatestVersionOf(candidateId);
            if (candidate is not null) return candidate;
        }

        // No such variant exists (a hammered platinum, say). Returning the base metal is honest: the user gets a real material
        // rather than a fabricated one, and the recommendation's wording still names the finish they asked for.
        return baseMetal;
    }

    private static MaterialAppearance EnamelFor(string text)
    {
        if (text.Contains("blue")) return EnamelAppearances.For(EnamelAppearances.BlueId);
        if (text.Contains("green")) return EnamelAppearances.For(EnamelAppearances.GreenId);
        if (text.Contains("black")) return EnamelAppearances.For(EnamelAppearances.BlackId);
        if (text.Contains("white")) return EnamelAppearances.For(EnamelAppearances.WhiteId);
        return EnamelAppearances.For(EnamelAppearances.RedId);
    }

    private static string NameFor((string Word, string MetalId, double Confidence)? metal,
        (string Word, string GemId, double Confidence)[] gems, bool enamel)
    {
        var parts = new List<string>();
        if (metal is { } m) parts.Add(TitleCase(m.Word));
        if (gems.Length > 0) parts.Add(string.Join(" and ", gems.Select(gem => TitleCase(gem.Word))));
        if (enamel) parts.Add("enamel");
        return parts.Count == 0 ? "Suggested materials" : string.Join(" with ", parts);
    }

    private static string SummaryFor((string Word, string MetalId, double Confidence)? metal,
        (string Word, SurfaceFinish Finish, double Confidence)? finish,
        (string Word, string GemId, double Confidence)[] gems, bool enamel)
    {
        var builder = new System.Text.StringBuilder();

        if (metal is { } m)
        {
            builder.Append("A ").Append(finish is { } f ? f.Word + " " : "polished ").Append(m.Word).Append(" body");
        }
        else
        {
            builder.Append("A piece");
        }

        if (gems.Length > 0)
            builder.Append(", set with ").Append(string.Join(" and ", gems.Select(gem => gem.Word)));
        if (enamel)
            builder.Append(", with coloured enamel");

        builder.Append('.');
        return builder.ToString();
    }

    /// <summary>The words that prompted a recommendation, quoted back so the reasoning is auditable.</summary>
    private static string QuoteOf(string text, string? first, string? second)
    {
        var found = new List<string>();
        if (first is not null && text.Contains(first)) found.Add("'" + first + "'");
        if (second is not null && text.Contains(second)) found.Add("'" + second + "'");
        return found.Count == 0 ? "the overall description" : "from " + string.Join(" and ", found);
    }

    private static string TitleCase(string value) =>
        (value is null || string.IsNullOrEmpty(value)) ? string.Empty : char.ToUpperInvariant(value[0]) + value.Substring(1);

    /// <summary>A stable key from the description, so the same request yields the same combination id across sessions.</summary>
    private static string StableKey(string text)
    {
        unchecked
        {
            var hash = 17;
            foreach (var character in text)
                hash = (hash * 31) + character;
            return Math.Abs(hash).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}

/// <summary>
/// The result of interpreting a description: coordinated combinations, or a reason there are none.
///
/// Never both empty and unexplained. A user who described their piece and got nothing back is owed a sentence saying why.
/// </summary>
public sealed class MaterialCombinationSet
{
    internal MaterialCombinationSet(IReadOnlyList<MaterialCombination> combinations, string? explanation)
    {
        Combinations = combinations;
        Explanation = explanation;
    }

    public IReadOnlyList<MaterialCombination> Combinations { get; }

    /// <summary>Why there are no combinations, when there are none.</summary>
    public string? Explanation { get; }

    public bool HasRecommendations => Combinations.Count > 0;

    /// <summary>The best combination, or null. Best means the highest confidence, ties going to the first.</summary>
    public MaterialCombination? Best =>
        Combinations.Count == 0 ? null : Combinations.OrderByDescending(combination => combination.Confidence).First();

    public static MaterialCombinationSet Empty(string explanation) =>
        new(Array.AsReadOnly(Array.Empty<MaterialCombination>()),
            (explanation is null || string.IsNullOrWhiteSpace(explanation)) ? "No recommendations." : explanation);

    public static MaterialCombinationSet From(IReadOnlyList<MaterialCombination> combinations) =>
        new(combinations, null);
}
