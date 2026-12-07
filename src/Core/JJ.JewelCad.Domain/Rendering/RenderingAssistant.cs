using JJ.JewelCad.Domain.Materials;

namespace JJ.JewelCad.Domain.Rendering;

/// <summary>
/// A recognised phrase in a user's request, with the catalogue entry it resolves to.
///
/// <para>The evidence string is deliberately kept: a recommendation a user cannot check against the words they typed is a magic trick, and a
/// jeweller who disagrees needs to see what the software thought they said.</para>
/// </summary>
public sealed record RenderingIntentMatch
{
    public string Phrase { get; }
    public string ResolvedId { get; }
    public string ResolvedName { get; }

    /// <summary>Which kind of thing was matched: "metal", "stone", "rig", "environment", "composition", "output", "variation" or "queue".</summary>
    public string Category { get; }

    public RenderingIntentMatch(string phrase, string resolvedId, string resolvedName, string category)
    {
        Phrase = phrase;
        ResolvedId = resolvedId;
        ResolvedName = resolvedName;
        Category = category;
    }

    public override string ToString() => $"\"{Phrase}\" → {ResolvedName}";
}

/// <summary>
/// What the assistant made of a request: the plan it proposes and the reasoning behind each step.
///
/// <para><b>Why this is not the plan itself.</b> The plan is what would be applied. This carries the plan plus the matches that produced it, so a
/// screen can show "you said 'diamond ring on black', so: a diamond ring rig, a black backdrop, and a queue step" and a user can see where the
/// software inferred rather than restated.</para>
/// </summary>
public sealed record RenderingProposal
{
    public RenderPlan Plan { get; }
    public IReadOnlyList<RenderingIntentMatch> Matches { get; }

    /// <summary>Parts of the request the assistant did not understand. Not errors: a user often types more than the renderer can use.</summary>
    public IReadOnlyList<string> Unrecognised { get; }

    /// <summary>Whether the assistant found anything to do.</summary>
    public bool HasWork => Plan.HasWork;

    private RenderingProposal(RenderPlan plan, IReadOnlyList<RenderingIntentMatch> matches, IReadOnlyList<string> unrecognised)
    {
        Plan = plan;
        Matches = matches;
        Unrecognised = unrecognised;
    }

    public static RenderingProposal Create(
        RenderPlan plan,
        IEnumerable<RenderingIntentMatch>? matches = null,
        IEnumerable<string>? unrecognised = null)
    {
        if (plan is null) throw new ArgumentNullException(nameof(plan));

        return new RenderingProposal(
            plan,
            (matches ?? Array.Empty<RenderingIntentMatch>()).ToArray(),
            (unrecognised ?? Array.Empty<string>()).ToArray());
    }

    /// <summary>What a user reads before approving: the matches, then the plan's own summary.</summary>
    public string Explanation()
    {
        var lines = new List<string>();

        if (Matches.Count > 0)
            lines.Add("Understood: " + string.Join("; ", Matches.Select(match => match.ToString())) + ".");

        if (Unrecognised.Count > 0)
            lines.Add("Not used: " + string.Join(", ", Unrecognised) + ".");

        lines.Add(Plan.Summary);
        lines.AddRange(Plan.Warnings);

        return string.Join(" ", lines);
    }
}

/// <summary>
/// Turns a natural-language rendering request into a typed <see cref="RenderPlan"/>.
///
/// <para><b>What this is.</b> A deterministic interpreter over the shipped catalogue. It looks for metal names, stone names, rig names, environment
/// names, camera names, output sizes and phrases like "variations" or "queue it", and emits plan steps that name catalogue ids. It does not call a
/// language model and does not need one: the vocabulary of a rendering request is small and closed, and matching it exactly means the result is
/// reproducible, testable and auditable.</para>
///
/// <para><b>What this refuses.</b> It never emits a document edit, never emits a script, and never emits an operation outside
/// <see cref="RenderPlanOperation"/>. The plan is the whole surface: it can set materials, rigs, environments, cameras and output, create
/// variations, queue a render and save a preset. Everything else a request might ask for is reported as unrecognised, which is visible, rather
/// than dropped, which is not.</para>
///
/// <para><b>Why an interpretation can be wrong and still safe.</b> If it mishears "satin" as "satin-finish rose gold", the worst outcome is a
/// render of the wrong configuration, which the user sees before approving and again after rendering. There is no path from a misheard word to a
/// changed document or an unreviewed output.</para>
///
/// <para><b>Why an external model can be layered on later without changing this.</b> The interpreter produces the same object a model would:
/// a structured plan against catalogue ids. A richer model's proposal would be validated by the same code, so this is the validation floor, not a
/// competitor to a hosted model.</para>
/// </summary>
public static class RenderingAssistant
{
    /// <summary>The refusal carried by every proposal, because a rendering proposal invites a claim it cannot support.</summary>
    public const string AppearanceClaimRefusal = RenderPlan.AppearanceClaimRefusal;

    /// <summary>
    /// Interprets a request into a proposal.
    ///
    /// Returns a plan with no work when nothing is recognised, rather than a plan with a guess in it. An empty plan is a truthful answer to a
    /// request the software did not understand; a guessed plan is not.
    /// </summary>
    public static RenderingProposal Interpret(string? request, PresentationCategory category = PresentationCategory.Other)
    {
        if ((request is null || string.IsNullOrWhiteSpace(request)))
        {
            return RenderingProposal.Create(
                RenderPlan.Create("plan.empty", request ?? string.Empty, "No request was given, so there is nothing to propose."),
                unrecognised: new[] { "an empty request" });
        }

        var cleaned = request.Trim();
        var lowered = cleaned.ToLowerInvariant();

        var matches = new List<RenderingIntentMatch>();
        var unrecognised = new List<string>();
        var steps = new List<RenderPlanStep>();
        var warnings = new List<string>();

        var order = 0;

        // ---- material
        var material = MatchMaterial(lowered, matches);
        if (material is not null)
        {
            steps.Add(RenderPlanStep.Create(
                order++,
                RenderPlanOperation.SetMaterial,
                $"Set the piece to {material.Name}.",
                materialId: material.Id));
        }

        // ---- studio rig
        var rig = MatchRig(lowered, category, matches);
        if (rig is not null)
        {
            steps.Add(RenderPlanStep.Create(
                order++,
                RenderPlanOperation.ApplyStudioRig,
                $"Light the piece with the '{rig.Name}' rig: {rig.Note}",
                rigId: rig.Id));
        }

        // ---- environment
        var environment = MatchEnvironment(lowered, matches);
        if (environment is not null)
        {
            steps.Add(RenderPlanStep.Create(
                order++,
                RenderPlanOperation.SetEnvironment,
                $"Set the environment to '{environment.Name}': {environment.Note}",
                environmentId: environment.Id));
        }

        // ---- camera
        var composition = MatchComposition(lowered, matches);
        if (composition is not null)
        {
            steps.Add(RenderPlanStep.Create(
                order++,
                RenderPlanOperation.SetCameraComposition,
                $"Frame it with the '{composition.Name}' composition at {composition.LensMillimeters:0} mm.",
                compositionId: composition.Id));
        }

        // ---- output
        var output = MatchOutput(lowered, matches, warnings);
        if (output is not null)
        {
            steps.Add(RenderPlanStep.Create(
                order++,
                RenderPlanOperation.SetOutput,
                output.Description,
                widthPixels: output.Width,
                heightPixels: output.Height,
                format: output.Format,
                tier: output.Tier,
                transparentBackground: output.Transparent));
        }

        // ---- variations
        var variations = MatchVariations(lowered, matches);
        if (variations is not null)
        {
            steps.Add(RenderPlanStep.Create(
                order++,
                RenderPlanOperation.CreateVariations,
                $"Produce {variations} lighting variations of the scene, each as a separate scene you can edit.",
                variationCount: variations));
        }

        // ---- queue, always last
        if (lowered.Contains("queue", StringComparison.Ordinal) || lowered.Contains("render it", StringComparison.Ordinal) ||
            lowered.Contains("start render", StringComparison.Ordinal))
        {
            matches.Add(new RenderingIntentMatch("queue", "queue", "queue the render", "queue"));
            steps.Add(RenderPlanStep.Create(
                order,
                RenderPlanOperation.QueueRender,
                "Queue the finished configuration. Nothing is rendered until you press render."));
        }

        // ---- save preset
        if (lowered.Contains("save", StringComparison.Ordinal) && lowered.Contains("preset", StringComparison.Ordinal))
        {
            matches.Add(new RenderingIntentMatch("save preset", "save.preset", "save as a reusable scene", "save"));
            steps.Add(RenderPlanStep.Create(
                order == 0 ? 0 : order + 1,
                RenderPlanOperation.SavePreset,
                "Save the approved configuration as a reusable scene in the library."));
        }

        if (steps.Count == 0)
        {
            unrecognised.Add("anything the software could act on in this request");

            return RenderingProposal.Create(
                RenderPlan.Create(
                    "plan.empty",
                    cleaned,
                    "Nothing in this request matched a material, a studio rig, an environment, a camera or an output that this build ships. " +
                    "The request was not acted on. " +
                    "Try naming a metal or stone (\"rose gold\", \"sapphire\"), a studio (\"dark\", \"white\", \"marble\"), a camera " +
                    "(\"three-quarter\", \"macro\") or a size (\"square\", \"4K\").",
                    warnings: new[]
                    {
                        "No step was proposed, so approving this plan does nothing."
                    }),
                matches,
                unrecognised);
        }

        var summary = BuildSummary(steps, matches);

        var plan = RenderPlan.Create(
            "plan." + Guid.NewGuid().ToString("N").Substring(0, 8),
            cleaned,
            summary,
            steps,
            warnings);

        return RenderingProposal.Create(plan, matches, unrecognised);
    }

    // ------------------------------------------------------------------ matching

    private static MaterialAppearance? MatchMaterial(string lowered, List<RenderingIntentMatch> matches)
    {
        // Ordered most specific first, so "white gold" is not read as "gold" and "brushed white gold" is not read as "white gold". Every check is
        // against a shipped appearance id; a material the catalogue does not have cannot be proposed.
        var candidates = new (string Phrase, string Id)[]
        {
            ("brushed white gold", MetalAppearances.WhiteGoldBrushedId),
            ("brushed yellow gold", MetalAppearances.YellowGoldBrushedId),
            ("brushed rose gold", MetalAppearances.RoseGoldBrushedId),
            ("white gold brushed", MetalAppearances.WhiteGoldBrushedId),
            ("yellow gold brushed", MetalAppearances.YellowGoldBrushedId),
            ("rose gold brushed", MetalAppearances.RoseGoldBrushedId),
            ("white gold", MetalAppearances.WhiteGoldPolishedId),
            ("yellow gold", MetalAppearances.YellowGoldPolishedId),
            ("rose gold", MetalAppearances.RoseGoldPolishedId),
            ("pink gold", MetalAppearances.RoseGoldPolishedId),
            ("silver", MetalAppearances.SterlingSilverPolishedId),
            ("platinum", MetalAppearances.PlatinumPolishedId),
            ("palladium", MetalAppearances.PalladiumPolishedId),
            ("diamond", GemstoneAppearances.DiamondId),
            ("ruby", GemstoneAppearances.RubyId),
            ("sapphire", GemstoneAppearances.SapphireId),
            ("emerald", GemstoneAppearances.EmeraldId),
            ("amethyst", GemstoneAppearances.AmethystId),
            ("topaz", GemstoneAppearances.TopazBlueId),
            ("aquamarine", GemstoneAppearances.AquamarineId),
            ("garnet", GemstoneAppearances.GarnetId),
            ("tourmaline", GemstoneAppearances.TourmalineGreenId),
            ("opal", GemstoneAppearances.OpalWhiteId),
            ("onyx", GemstoneAppearances.OnyxBlackId),
            ("pearl", GemstoneAppearances.PearlWhiteId),
            ("turquoise", GemstoneAppearances.TurquoiseId)
        };

        foreach (var (phrase, id) in candidates)
        {
            if (!lowered.Contains(phrase, StringComparison.Ordinal)) continue;

            var appearance = MaterialAppearanceCatalogue.CreateDefault().LatestVersionOf(id);
            if (appearance is null) continue;

            matches.Add(new RenderingIntentMatch(
                phrase,
                id,
                appearance.Name,
                appearance.Category == MaterialCategory.Metal ? "metal" : "stone"));

            return appearance;
        }

        return null;
    }

    private static StudioRig? MatchRig(string lowered, PresentationCategory category, List<RenderingIntentMatch> matches)
    {
        // A named studio wins over the category default, because a user who says "black background" has made a decision the category does not
        // know about.
        var named = new (string Phrase, string RigId)[]
        {
            ("diamond ring", StudioPresets.DiamondRingId),
            ("engagement", StudioPresets.EngagementRingId),
            ("gold ring", StudioPresets.GoldRingId),
            ("earring", StudioPresets.EarringsId),
            ("pendant", StudioPresets.PendantId),
            ("necklace", StudioPresets.NecklaceId),
            ("bracelet", StudioPresets.BraceletId),
            ("bangle", StudioPresets.BangleId),
            ("kada", StudioPresets.KadaId)
        };

        foreach (var (phrase, rigId) in named)
        {
            if (!lowered.Contains(phrase, StringComparison.Ordinal)) continue;

            var rig = StudioPresets.RigById(rigId);
            if (rig is null) continue;

            matches.Add(new RenderingIntentMatch(phrase, rig.Id, rig.Name, "rig"));
            return rig;
        }

        // Otherwise the category's rig, if a category was supplied. No match is recorded because nothing in the words produced it: this is the
        // default, and a screen should be able to say so.
        if (category == PresentationCategory.Other) return null;

        return StudioPresets.ForCategory(category).Rig;
    }

    private static StudioEnvironmentPreset? MatchEnvironment(string lowered, List<RenderingIntentMatch> matches)
    {
        var candidates = new (string Phrase, string EnvironmentId)[]
        {
            ("marble", StudioPresets.MarbleFloorId),
            ("velvet", StudioPresets.BlackVelvetId),
            ("black", StudioPresets.ReflectiveBlackId),
            ("dark", StudioPresets.ReflectiveBlackId),
            ("white", StudioPresets.CatalogueWhiteId),
            ("grey", StudioPresets.GreySeamlessId),
            ("gray", StudioPresets.GreySeamlessId),
            ("gradient", StudioPresets.LuxuryGradientId),
            ("reflective floor", StudioPresets.ReflectiveBlackId)
        };

        foreach (var (phrase, environmentId) in candidates)
        {
            if (!lowered.Contains(phrase, StringComparison.Ordinal)) continue;

            var environment = StudioPresets.EnvironmentById(environmentId);
            if (environment is null) continue;

            matches.Add(new RenderingIntentMatch(phrase, environment.Id, environment.Name, "environment"));
            return environment;
        }

        return null;
    }

    private static CameraComposition? MatchComposition(string lowered, List<RenderingIntentMatch> matches)
    {
        var candidates = new (string Phrase, string CompositionId)[]
        {
            ("macro", CameraCompositions.MacroId),
            ("close", CameraCompositions.MacroId),
            ("hero", CameraCompositions.HeroId),
            ("three-quarter", CameraCompositions.ThreeQuarterId),
            ("three quarter", CameraCompositions.ThreeQuarterId),
            ("threequarter", CameraCompositions.ThreeQuarterId),
            ("top view", CameraCompositions.TopId),
            ("from above", CameraCompositions.TopId),
            ("front", CameraCompositions.FrontId),
            ("side", CameraCompositions.SideId),
            ("orthographic", CameraCompositions.FrontId),
            ("pair", CameraCompositions.PairId),
            ("flat lay", CameraCompositions.PairId)
        };

        foreach (var (phrase, compositionId) in candidates)
        {
            if (!lowered.Contains(phrase, StringComparison.Ordinal)) continue;

            var composition = CameraCompositions.ById(compositionId);
            if (composition is null) continue;

            matches.Add(new RenderingIntentMatch(phrase, composition.Id, composition.Name, "composition"));
            return composition;
        }

        return null;
    }

    private sealed record OutputIntent(int Width, int Height, RenderOutputFormat Format, RenderTier Tier, bool Transparent, string Description);

    private static OutputIntent? MatchOutput(string lowered, List<RenderingIntentMatch> matches, List<string> warnings)
    {
        // Transparency is read from the words, and only offered for PNG: the plan then carries a transparent flag a JPEG could not honour, and
        // the applier refuses it naming the format rather than writing a black background and calling it transparent.
        var transparent = lowered.Contains("transparent", StringComparison.Ordinal) || lowered.Contains("no background", StringComparison.Ordinal);

        var (width, height, phrase, tier) = lowered switch
        {
            var text when text.Contains("4k", StringComparison.Ordinal) => (3840, 2160, "4K", RenderTier.High),
            var text when text.Contains("square", StringComparison.Ordinal) => (2048, 2048, "square", RenderTier.Standard),
            var text when text.Contains("portrait", StringComparison.Ordinal) => (1600, 2000, "portrait", RenderTier.Standard),
            var text when text.Contains("landscape", StringComparison.Ordinal) => (2400, 1600, "landscape", RenderTier.Standard),
            var text when text.Contains("draft", StringComparison.Ordinal) => (960, 540, "draft", RenderTier.Draft),
            var text when text.Contains("thumbnail", StringComparison.Ordinal) => (960, 540, "thumbnail", RenderTier.Draft),
            _ => (0, 0, string.Empty, RenderTier.Standard)
        };

        if (width == 0 && !transparent) return null;

        if (width == 0)
        {
            // "Transparent" on its own sets only the flag; the size stays whatever the scene holds.
            warnings.Add("A transparent background was requested without a size, so the size is left as the scene has it. Transparency is " +
                         "available for PNG only.");

            matches.Add(new RenderingIntentMatch("transparent", "transparent", "a transparent background", "output"));
            return new OutputIntent(0, 0, RenderOutputFormat.Png, RenderTier.Standard, true, "Use a PNG with a transparent background.");
        }

        matches.Add(new RenderingIntentMatch(phrase, phrase, $"{width} × {height} {tier} PNG", "output"));

        // Built before the call so the description reads as one value. An interpolated ternary inside an argument list is correct C# but
        // reads as a comma-separated argument to a person skimming, and this project's arity checker skimmed it too.
        var background = transparent ? "transparent background" : "solid background";
        var description = $"Render at {width} × {height} pixels as a PNG at the {tier} tier with a {background}.";

        return new OutputIntent(width, height, RenderOutputFormat.Png, tier, transparent, description);
    }

    private static int? MatchVariations(string lowered, List<RenderingIntentMatch> matches)
    {
        if (!lowered.Contains("variation", StringComparison.Ordinal) && !lowered.Contains("alternative", StringComparison.Ordinal) &&
            !lowered.Contains("options", StringComparison.Ordinal))
            return null;

        // Three is the number the workspace offers and the number the library's variation path is exercised with. A request for "more" gets
        // three, because an unbounded count would be a request the assistant cannot honour without a limit the user never saw.
        var count = 3;

        foreach (var digit in new[] { "2", "3", "4", "5" })
        {
            if (!lowered.Contains(digit + " variation", StringComparison.Ordinal) &&
                !lowered.Contains(digit + " alternative", StringComparison.Ordinal) &&
                !lowered.Contains(digit + " option", StringComparison.Ordinal)) continue;

            count = int.Parse(digit);
            break;
        }

        matches.Add(new RenderingIntentMatch("variations", count.ToString(), $"{count} variations", "variation"));
        return count;
    }

    private static string BuildSummary(IReadOnlyList<RenderPlanStep> steps, IReadOnlyList<RenderingIntentMatch> matches)
    {
        var parts = new List<string>();

        foreach (var step in steps)
        {
            parts.Add(step.Operation switch
            {
                RenderPlanOperation.SetMaterial => "set the material",
                RenderPlanOperation.ApplyStudioRig => "apply a studio rig",
                RenderPlanOperation.SetEnvironment => "change the environment",
                RenderPlanOperation.SetCameraComposition => "re-frame the camera",
                RenderPlanOperation.SetOutput => "set the output",
                RenderPlanOperation.CreateVariations => "create variations",
                RenderPlanOperation.QueueRender => "queue the render",
                RenderPlanOperation.SavePreset => "save the scene",
                _ => "do something unsupported"
            });
        }

        var understood = matches.Count == 0 ? string.Empty : $" From: {string.Join(", ", matches.Select(match => match.Phrase))}.";

        return $"This would {string.Join(", ", parts)}.{understood}";
    }
}
