using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Services;

/// <summary>
/// One component the advisor recommends, with the reason in words the user can read.
///
/// <see cref="MatchedOn"/> is not a score for the UI: it is the explanation. A recommendation a user cannot understand
/// is one they cannot trust, and a library that says "3 matches" without saying why is a library the user will override
/// by hand.
/// </summary>
public sealed record ComponentRecommendation(
    JewelleryComponentDefinition Component,
    int Score,
    string Reason,
    IReadOnlyList<string> MatchedOn)
{
    public string ComponentId => Component.Metadata.ComponentId;
}

/// <summary>
/// A proposed change to a parametric component's values, ready to be shown and confirmed.
///
/// <see cref="IsApplicable"/> is false when the proposal would be refused by the component's own ranges, and
/// <see cref="BlockedReason"/> says why. A proposal that cannot be applied is worth showing as a blocked proposal rather
/// than hiding, because the user may want to know that "a 12 mm stone" is outside what their setting supports.
/// </summary>
public sealed record ComponentParameterProposal(
    JewelleryComponentDefinition Component,
    IReadOnlyDictionary<string, ParametricParameterValue> ProposedValues,
    IReadOnlyDictionary<string, ParametricParameterValue> CurrentValues,
    IReadOnlyList<string> ChangedParameters,
    bool IsApplicable,
    string? BlockedReason,
    double CurrentVolumeCubicMillimeters,
    double ProposedVolumeCubicMillimeters)
{
    public string ComponentId => Component.Metadata.ComponentId;

    public string Summary =>
        ChangedParameters.Count == 0
            ? "No parameter would change."
            : $"Change {string.Join(", ", ChangedParameters)} on {Component.Metadata.Name}.";
}

/// <summary>
/// Recommends components and proposes parameter edits, without ever changing geometry itself.
///
/// The boundary this class holds is the important part. It reads the catalogue and returns proposals; it does not
/// insert, does not mutate a component and does not touch a document. Every path from a proposal to real geometry goes
/// through <see cref="ComponentInsertionRequest"/>, which requires a one-time approval id that only a user confirmation
/// produces. That is what makes "the AI proposes, the user disposes" an architectural fact rather than a convention.
///
/// Matching is keyword and attribute based rather than a language model, on purpose: a deterministic matcher can be
/// tested, its reasons can be shown, and it cannot hallucinate a component that is not in the library.
/// </summary>
public sealed class ComponentAiAdvisor
{
    private static readonly Dictionary<string, string[]> IntentKeywords = new(StringComparer.Ordinal)
    {
        ["prong"] = new[] { "prong", "claw", "grip", "claw set", "four claw", "six claw" },
        ["bezel"] = new[] { "bezel", "rub-over", "rub over", "collet" },
        ["pave"] = new[] { "pave", "pavé", "grain", "bead set", "bead-set" },
        ["basket"] = new[] { "basket", "under gallery", "setting", "centre stone", "center stone" },
        ["channel"] = new[] { "channel", "channel set", "channel-set" },
        ["shank"] = new[] { "shank", "band", "ring", "sizing", "finger" },
        ["shoulder"] = new[] { "shoulder", "cathedral", "head support" },
        ["gallery"] = new[] { "gallery", "rail", "under-gallery" },
        ["post"] = new[] { "post", "stud", "earring" },
        ["butterfly"] = new[] { "butterfly", "push back", "push-back", "back" },
        ["hoop"] = new[] { "hoop", "creole", "creole earring" },
        ["hinge"] = new[] { "hinge", "knuckle", "barrel" },
        ["bail"] = new[] { "bail", "pendant", "suspension" },
        ["frame"] = new[] { "frame", "pendant frame", "oval frame" },
        ["loop"] = new[] { "loop", "eye", "connector" },
        ["chain"] = new[] { "chain", "link", "cable" },
        ["clasp"] = new[] { "clasp", "lobster", "fastener", "box clasp" },
        ["jump"] = new[] { "jump ring", "jump", "jumper" },
        ["safety"] = new[] { "safety chain", "safety" },
        ["bangle"] = new[] { "bangle", "section", "rod" },
        ["kada"] = new[] { "kada", "lock", "opening" },
        ["panel"] = new[] { "panel", "decoration", "rib", "ribs" },
        ["tube"] = new[] { "tube", "spacer", "sleeve" },
        ["rivet"] = new[] { "rivet", "pin", "peg" },
        ["plate"] = new[] { "plate", "mount", "backing", "blank" },
        ["ball"] = new[] { "ball", "joint", "bead" }
    };

    private readonly ComponentLibraryService _library;

    public ComponentAiAdvisor(ComponentLibraryService library) =>
        _library = library ?? throw new ArgumentNullException(nameof(library));

    /// <summary>
    /// Recommends components for a natural-language request.
    ///
    /// The request is matched against intent keywords that map to catalogue terms, then the catalogue's own scored
    /// search is run once per distinct intent so that a request mentioning both a bail and a chain returns both rather
    /// than a blend. Results are de-duplicated by component id, keeping the best score.
    /// </summary>
    public IReadOnlyList<ComponentRecommendation> Recommend(string request, int maximum = 6)
    {
        if ((request is null || string.IsNullOrWhiteSpace(request))) return Array.Empty<ComponentRecommendation>();
        if (maximum is < 1 or > 24) maximum = 6;

        var words = Tokenise(request);
        if (words.Count == 0) return Array.Empty<ComponentRecommendation>();

        // Intents are matched on whole words against a contiguous run of request words. Two measured reasons for that:
        // a phrase search cannot see a hyphenated id, so "jump ring" misses "jump-ring" entirely; and a substring match
        // lets "ring" match "earring", so a request for a jump ring came back led by an earring post.
        var matchedIntents = new List<(string Intent, string[] Phrase)>();
        foreach (var pair in IntentKeywords)
        {
            var intent = pair.Key;
            var keywords = pair.Value;
            foreach (var keyword in keywords)
            {
                var phrase = Tokenise(keyword);
                if (phrase.Count == 0) continue;
                if (!ContainsRun(words, phrase)) continue;
                matchedIntents.Add((intent, phrase.ToArray()));
            }
        }

        var byComponent = new Dictionary<string, RecommendationBuilder>(StringComparer.Ordinal);
        foreach (var (intent, phrase) in matchedIntents
                     .OrderByDescending(match => Specificity(match.Phrase))
                     .ThenBy(match => match.Intent, StringComparer.Ordinal))
        {
            // Every word of the phrase must appear in the same component, or the phrase is not really matched: a
            // "jump ring" request should prefer the component that says both words over one that says only "ring".
            List<ComponentSearchHit>? running = null;
            foreach (var word in phrase)
            {
                var hitsForWord = _library.Search(new ComponentSearchQuery(Text: word));
                if (running is null) running = hitsForWord.ToList();
                else
                {
                    var allowed = new HashSet<string>(hitsForWord.Select(hit => hit.ComponentId), StringComparer.Ordinal);
                    running = running.Where(hit => allowed.Contains(hit.ComponentId)).ToList();
                }
                if (running.Count == 0) break;
            }

            if (running is null || running.Count == 0) continue;

            // Specificity dominates. A two-word phrase beats a one-word phrase outright, so "four claw setting" is led
            // by a prong rather than by whatever component happens to score highest for the word "setting".
            var specificity = Specificity(phrase);
            foreach (var hit in running)
            {
                if (!byComponent.TryGetValue(hit.ComponentId, out var builder))
                    builder = new RecommendationBuilder(hit.Component);
                builder.AddIntent(intent, phrase, hit.Score + specificity, hit.MatchedOn);
            }
        }

        // Fall back to the catalogue's own search on the whole request when no intent matched. That keeps the advisor
        // useful for wording the keyword table does not contain, rather than returning nothing and looking broken.
        if (byComponent.Count == 0)
        {
            foreach (var hit in _library.Search(new ComponentSearchQuery(Text: request)).Take(maximum))
                byComponent[hit.ComponentId] = RecommendationBuilder.FromSearch(hit, request.Trim());
        }

        return byComponent.Values
            .Select(builder => builder.Build())
            .OrderByDescending(recommendation => recommendation.Score)
            .ThenBy(recommendation => recommendation.Component.Metadata.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(recommendation => recommendation.ComponentId, StringComparer.Ordinal)
            .Take(maximum)
            .ToArray();
    }

    /// <summary>
    /// How specific a phrase is. Word count dominates character count so that "jump ring" always outranks "ring" and
    /// "four claw" always outranks "claw", whatever the catalogue's phrase scoring happens to give each.
    /// </summary>
    private static int Specificity(IReadOnlyCollection<string> phrase) =>
        phrase.Count * 1000 + phrase.Sum(word => word.Length);

    /// <summary>Folds the request to lower-case letters and digits, split on everything else. "jump-ring" and
    /// "jump ring" therefore produce the same words, which is what lets a hyphenated id be found by a phrase.</summary>
    internal static IReadOnlyList<string> Tokenise(string text)
    {
        var folded = JewelleryComponentCatalog.Fold(text);
        var words = new List<string>();
        var current = new System.Text.StringBuilder();
        foreach (var character in folded)
        {
            if (char.IsLetterOrDigit(character))
            {
                current.Append(character);
                continue;
            }
            if (current.Length > 0)
            {
                words.Add(current.ToString());
                current.Clear();
            }
        }
        if (current.Length > 0) words.Add(current.ToString());
        return words;
    }

    /// <summary>Two words match when they are equal, or when one is the other with a trailing "s" or "es" removed.
    /// Only plurals are handled: stemming further would start matching "setting" to "set", which is a different
    /// component in this catalogue.</summary>
    private static bool Equivalent(string left, string right)
    {
        if (string.Equals(left, right, StringComparison.Ordinal)) return true;
        return Singular(left) == Singular(right);

        static string Singular(string word)
        {
            if (word.Length > 3 && word.EndsWith("es", StringComparison.Ordinal)) return word.Substring(0, word.Length - 2);
            if (word.Length > 2 && word.EndsWith("s", StringComparison.Ordinal)) return word.Substring(0, word.Length - 1);
            return word;
        }
    }

    private static bool ContainsRun(IReadOnlyList<string> words, IReadOnlyList<string> phrase)
    {
        if (phrase.Count == 0 || phrase.Count > words.Count) return false;
        for (var start = 0; start <= words.Count - phrase.Count; start++)
        {
            var ok = true;
            for (var offset = 0; offset < phrase.Count; offset++)
            {
                if (Equivalent(words[start + offset], phrase[offset])) continue;
                ok = false;
                break;
            }
            if (ok) return true;
        }
        return false;
    }

    /// <summary>Accumulates the reasons a component was recommended, so the explanation names every intent it matched
    /// rather than only the last one.</summary>
    private sealed class RecommendationBuilder
    {
        private readonly List<string> _intents = new();
        private readonly List<string> _matchedOn = new();
        private readonly List<string> _terms = new();
        private readonly JewelleryComponentDefinition _component;
        private int _score;

        public RecommendationBuilder(JewelleryComponentDefinition component) => _component = component;

        public void AddIntent(string intent, IReadOnlyCollection<string> phrase, int score,
            IReadOnlyList<string> matchedOn)
        {
            // Each distinct intent contributes its best score; repeats of the same intent do not stack, so a long
            // request that says "ring" three times does not bury the component the user actually asked for.
            if (_intents.Contains(intent)) return;
            _intents.Add(intent);
            _terms.Add(string.Join(" ", phrase));
            foreach (var field in matchedOn)
                if (!_matchedOn.Contains(field)) _matchedOn.Add(field);
            // Matching several unrelated intents is evidence of a better fit than matching one.
            _score += score + (_intents.Count > 1 ? 250 : 0);
            _matchedOn.Sort(StringComparer.Ordinal);
        }

        public static RecommendationBuilder FromSearch(ComponentSearchHit hit, string term)
        {
            var builder = new RecommendationBuilder(hit.Component) { _score = hit.Score };
            builder._terms.Add(term);
            foreach (var field in hit.MatchedOn)
                if (!builder._matchedOn.Contains(field)) builder._matchedOn.Add(field);
            builder._matchedOn.Sort(StringComparer.Ordinal);
            return builder;
        }

        public ComponentRecommendation Build()
        {
            var why = _matchedOn.Count == 0
                ? "it is in the library"
                : "it matched " + string.Join(" and ", _matchedOn);
            var requested = _terms.Count == 0 ? string.Empty : " \u201c" + string.Join("\u201d, \u201c", _terms) + "\u201d";
            var parametric = _component.IsParametric
                ? " Its parameters can be edited after insertion."
                : string.Empty;
            return new ComponentRecommendation(
                _component,
                _score,
                $"{_component.Metadata.Name} is a {Describe(_component.Metadata.Category)} component and {why}{requested}." +
                parametric,
                _matchedOn.AsReadOnly());
        }
    }

    /// <summary>
    /// Proposes parameter values for a component, given a request and an optional stone size in millimetres.
    ///
    /// Only parameters the request actually speaks to are changed; everything else keeps its current value. A proposal
    /// that modified parameters the user did not mention would be a worse kind of surprise than making no proposal, so
    /// the changed set is explicitly reported and is empty when nothing matched.
    /// </summary>
    public ComponentParameterProposal ProposeParameters(
        JewelleryComponentDefinition component,
        string request,
        double? stoneDiameterMillimeters = null,
        IReadOnlyDictionary<string, ParametricParameterValue>? currentValues = null)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));

        var current = currentValues ?? component.DefaultValues
                      ?? new Dictionary<string, ParametricParameterValue>(StringComparer.Ordinal);
        var proposed = current.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var changed = new List<string>();

        if (!component.IsParametric)
        {
            return new ComponentParameterProposal(component, proposed, current, changed, false,
                $"{component.Metadata.Name} has no editable parameters.", 0d, 0d);
        }

        if (stoneDiameterMillimeters is { } stone && stone > 0d)
        {
            // Parameters named for a stone follow the stone. The mapping is explicit rather than a guess at any
            // parameter whose name looks dimensional, because changing the wrong dimension is worse than not changing.
            foreach (var definition in component.Parameters)
            {
                if (!IsStoneDimension(definition.Name) || definition.Kind != ParametricParameterKind.Length) continue;
                var value = ParametricParameterValue.FromLength(Length.From(stone, LengthUnit.Millimeters));
                if (current.TryGetValue(definition.Name, out var existing) && existing.Equals(value)) continue;
                proposed[definition.Name] = value;
                if (!changed.Contains(definition.Name)) changed.Add(definition.Name);
            }
        }

        // Re-derive any dependent parameters before validating, so a calculated dimension is checked against the new
        // inputs rather than against the old ones.
        var applicable = true;
        string? blocked = null;
        var proposedVolume = 0d;
        try
        {
            foreach (var definition in component.Parameters)
            {
                if (!proposed.TryGetValue(definition.Name, out var value)) continue;
                var error = definition.ValidateValue(value, definition.Name);
                if (error is null) continue;
                applicable = false;
                blocked ??= error;
            }

            var mesh = component.BuildAt(proposed);
            proposedVolume = mesh.VolumeCubicMillimeters();
        }
        catch (DomainValidationException exception)
        {
            applicable = false;
            blocked ??= exception.Message;
        }
        catch (InvalidOperationException exception)
        {
            applicable = false;
            blocked ??= exception.Message;
        }

        var currentVolume = 0d;
        if (changed.Count > 0)
        {
            try
            {
                currentVolume = component.BuildAt(current).VolumeCubicMillimeters();
            }
            catch (Exception exception) when (exception is DomainValidationException or InvalidOperationException)
            {
                currentVolume = 0d;
            }
        }
        else
        {
            proposedVolume = 0d;
        }

        return new ComponentParameterProposal(component, proposed, current, changed, applicable, blocked,
            currentVolume, proposedVolume);
    }

    /// <summary>
    /// Says whether a recommendation should be inserted with an assembly or on its own, from the request.
    ///
    /// This is a hint for the UI, not a decision: the user chooses, and insertion still needs an approval.
    /// </summary>
    public bool SuggestsAssembly(string request)
    {
        if ((request is null || string.IsNullOrWhiteSpace(request))) return false;
        var folded = JewelleryComponentCatalog.Fold(request);
        return folded.Contains("assembly", StringComparison.Ordinal) ||
               folded.Contains("set of", StringComparison.Ordinal) ||
               folded.Contains("pair", StringComparison.Ordinal) ||
               folded.Contains("with", StringComparison.Ordinal) &&
               folded.Contains("and", StringComparison.Ordinal);
    }

    private static bool IsStoneDimension(string name) =>
        name is "stone" or "stone-diameter" or "seat" or "seat-diameter" || name.StartsWith("stone-",
            StringComparison.Ordinal);

    private static string BuildReason(JewelleryComponentDefinition component, string term,
        IReadOnlyList<string> matchedOn)
    {
        var why = matchedOn.Count == 0
            ? "it is in the library"
            : "it matched " + string.Join(" and ", matchedOn);
        var parametric = component.IsParametric
            ? " Its parameters can be edited after insertion."
            : string.Empty;
        return $"{component.Metadata.Name} is a {Describe(component.Metadata.Category)} component and {why} " +
               $"\u201c{term}\u201d.{parametric}";
    }

    private static string Describe(ComponentCategory category) => category switch
    {
        ComponentCategory.Ring => "ring",
        ComponentCategory.StoneSetting => "stone-setting",
        ComponentCategory.Earring => "earring",
        ComponentCategory.Pendant => "pendant",
        ComponentCategory.Necklace => "necklace",
        ComponentCategory.Bracelet => "bracelet",
        ComponentCategory.Bangle => "bangle",
        _ => "general"
    };
}
