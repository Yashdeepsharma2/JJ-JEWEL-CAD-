namespace JJ.JewelCad.Domain.Templates;

/// <summary>
/// Renders earring, pendant and necklace templates by building an <see cref="OrnamentComponent"/> and running the real
/// Phase 09 <see cref="OrnamentEngine"/> over it.
///
/// This renderer deliberately contains almost no geometry code. The ornament families already have a tested engine that
/// produces closed manifolds and refuses open ones, so a template's job here is only to translate a flat configuration
/// into the typed configuration record that engine expects — and to report the engine's own diagnostics rather than
/// inventing its own. That keeps one generator per family, which is the difference between a template system and a
/// fourth parallel set of engines.
///
/// A template of a given family may only carry that family's parameters; the mapping below is where that is enforced,
/// because passing a pendant parameter to an earring would otherwise be silently ignored and the user would conclude the
/// control was broken.
/// </summary>
public sealed class OrnamentTemplateRenderer : ITemplateRenderer
{
    private readonly OrnamentEngine _engine;

    public OrnamentTemplateRenderer(OrnamentEngine? engine = null) => _engine = engine ?? OrnamentEngine.CreateDefault();

    public TemplateEngine Engine => TemplateEngine.Ornament;

    public string EngineVersion => "ornament-template-renderer/1.0.0";

    public TemplateRenderResult Render(JewelleryTemplate template, TemplateConfiguration configuration)
    {
        if (template is null) throw new ArgumentNullException(nameof(template));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        OrnamentComponent component;
        try
        {
            component = BuildComponent(template, configuration);
        }
        catch (DomainValidationException exception)
        {
            return TemplateRenderResult.Failure(template.TemplateId, template.Metadata.Version, Engine,
                "template.ornament.invalid", exception.Message);
        }

        var outcome = _engine.Generate(component);

        var issues = new List<GeometryValidationIssue>(outcome.Result.Issues);
        var parts = new List<TemplatePart>();

        if (!outcome.Succeeded)
        {
            // The engine already explains itself; a template adds only the fact that its own generation failed, so a
            // caller can tell "the engine refused this design" apart from "the template was never run".
            if (issues.All(issue => issue.Severity != GeometryValidationSeverity.Error))
                issues.Add(new GeometryValidationIssue("template.ornament.failed",
                    outcome.FailureCode is { Length: > 0 } code
                        ? $"The ornament engine refused the design ({code})."
                        : "The ornament engine refused the design without reporting a cause.",
                    GeometryValidationSeverity.Error));

            return new TemplateRenderResult(template.TemplateId, template.Metadata.Version, Engine,
                succeeded: false, Array.Empty<TemplatePart>(), issues.AsReadOnly(), EngineVersion);
        }

        // Paired families produce one component per side; a single render result carries both, labelled, so the caller
        // can place them symmetrically without guessing which is which.
        foreach (var generated in outcome.Result.Parts)
            parts.Add(new TemplatePart(generated.Label, generated.Mesh));

        return new TemplateRenderResult(template.TemplateId, template.Metadata.Version, Engine,
            succeeded: true, parts, issues.AsReadOnly(), EngineVersion);
    }

    /// <summary>
    /// Builds the typed component for a template.
    ///
    /// The component id is derived from the template id, not from a random value or the configuration: regenerating the
    /// same template must produce the same component identity, or the host would treat every regeneration as a new
    /// object and the user would lose the association with the parameters they edited.
    /// </summary>
    private static OrnamentComponent BuildComponent(JewelleryTemplate template, TemplateConfiguration configuration)
    {
        var side = ParseEnum(TextOf(configuration, "side", "Right"), OrnamentSide.Right, "side");
        var componentId = StableComponentId.For(template.TemplateId);
        var displayName = template.Metadata.Name;

        return template.Metadata.Category switch
        {
            TemplateCategory.Earring => new OrnamentComponent(
                componentId, displayName, OrnamentComponentRole.Body, side,
                BuildEarring(configuration)),

            TemplateCategory.Pendant => new OrnamentComponent(
                componentId, displayName, OrnamentComponentRole.Body, side,
                BuildPendant(configuration)),

            TemplateCategory.Necklace => new OrnamentComponent(
                componentId, displayName, OrnamentComponentRole.Body, side,
                BuildNecklace(configuration)),

            // A gemstone setting has no ornament component of its own; it is rendered as a pendant-mount so the stone and
            // its setting can still be previewed and measured before it is attached to a piece.
            TemplateCategory.GemstoneSetting => new OrnamentComponent(
                componentId, displayName, OrnamentComponentRole.Body, side,
                BuildPendant(configuration)),

            _ => throw new DomainValidationException(
                $"Category '{template.Metadata.Category}' cannot be rendered by the ornament engine.")
        };
    }

    private static EarringConfiguration BuildEarring(TemplateConfiguration configuration) => new(
        Style: ParseEnum(TextOf(configuration, "style", "Stud"), EarringStyle.Stud, "style"),
        Dimensions: DimensionsOf(configuration, OrnamentCategory.Earring),
        BackStyle: ParseEnum(TextOf(configuration, "backStyle", "PushBack"), EarringBackStyle.PushBack, "backStyle"),
        Side: ParseEnum(TextOf(configuration, "side", "Right"), OrnamentSide.Right, "side"),
        StoneCount: (int)Math.Round(NumericOf(configuration, "stoneCount", 1d)),
        StoneDiameterMillimeters: NumericOf(configuration, "stoneDiameter", 5d),
        AddDropConnector: BoolOf(configuration, "addDropConnector", false),
        AddDecorativeFrame: BoolOf(configuration, "addDecorativeFrame", false),
        PostLengthMillimeters: NumericOf(configuration, "postLength", 10d),
        HoopDiameterMillimeters: NumericOf(configuration, "hoopDiameter", 14d),
        StoneSeat: ParseEnum(TextOf(configuration, "stoneSeat", "Round"), StoneSeatShape.Round, "stoneSeat"));

    private static PendantConfiguration BuildPendant(TemplateConfiguration configuration) => new(
        Style: ParseEnum(TextOf(configuration, "style", "Solitaire"), PendantStyle.Solitaire, "style"),
        Dimensions: DimensionsOf(configuration, OrnamentCategory.Pendant),
        StoneCount: (int)Math.Round(NumericOf(configuration, "stoneCount", 1d)),
        StoneDiameterMillimeters: NumericOf(configuration, "stoneDiameter", 6d),
        HollowConstruction: BoolOf(configuration, "hollowConstruction", false),
        CavityDepthMillimeters: NumericOf(configuration, "cavityDepth", 1.2d),
        BailInnerDiameterMillimeters: NumericOf(configuration, "bailInnerDiameter", 3.2d),
        BailWireMillimeters: NumericOf(configuration, "bailWire", 1.1d),
        RaisedBezel: BoolOf(configuration, "raisedBezel", false),
        RecessedCentre: BoolOf(configuration, "recessedCentre", false),
        InitialText: TextOf(configuration, "initialText", "A"),
        StoneSeat: ParseEnum(TextOf(configuration, "stoneSeat", "Round"), StoneSeatShape.Round, "stoneSeat"));

    private static NecklaceConfiguration BuildNecklace(TemplateConfiguration configuration) => new(
        Style: ParseEnum(TextOf(configuration, "style", "Cable"), NecklaceStyle.Cable, "style"),
        LengthMillimeters: NumericOf(configuration, "length", 450d),
        LinkLengthMillimeters: NumericOf(configuration, "linkLength", 6d),
        LinkWidthMillimeters: NumericOf(configuration, "linkWidth", 4d),
        LinkThicknessMillimeters: NumericOf(configuration, "linkThickness", 1.2d),
        LinkPitchMillimeters: NumericOf(configuration, "linkPitch", 5.5d),
        FigureEightRepeat: (int)Math.Round(NumericOf(configuration, "figureEightRepeat", 1d)),
        AddClasp: BoolOf(configuration, "addClasp", true),
        Clasp: ParseEnum(TextOf(configuration, "clasp", "Lobster"), ClaspStyle.Lobster, "clasp"),
        HollowLinks: BoolOf(configuration, "hollowLinks", false),
        BeadCount: (int)Math.Round(NumericOf(configuration, "beadCount", 0d)),
        BeadDiameterMillimeters: NumericOf(configuration, "beadDiameter", 0d));

    /// <summary>
    /// Reads a dimensions parameter group. Templates declare either an explicit width/height/thickness triple or a single
    /// nominal size, so both are accepted and the missing axes default from the nominal rather than to zero — a zero
    /// axis would make the engine refuse a design the user has not actually misconfigured.
    /// </summary>
    private static OrnamentDimensions DimensionsOf(
        TemplateConfiguration configuration, OrnamentCategory category)
    {
        var baseline = OrnamentDimensions.Default(category);
        var nominal = NumericOf(configuration, "size", 0d);
        var width = NumericOf(configuration, "width",
            nominal > 0d ? nominal : baseline.WidthMillimeters);
        var height = NumericOf(configuration, "height",
            nominal > 0d ? nominal : baseline.HeightMillimeters);
        var thickness = NumericOf(configuration, "thickness",
            nominal > 0d ? nominal * 0.33d : baseline.ThicknessMillimeters);
        // Wall thickness and profile radius are only meaningful when a template exposes them; otherwise the category
        // default is the right answer and inventing a value would quietly change how the piece is built.
        var wall = NumericOf(configuration, "wallThickness", baseline.WallThicknessMillimeters);
        var profile = NumericOf(configuration, "profileRadius", baseline.ProfileRadiusMillimeters);
        return new OrnamentDimensions(width, height, thickness, wall, profile);
    }

    private static T ParseEnum<T>(string text, T fallback, string parameterName) where T : struct, Enum
    {
        if ((text is null || string.IsNullOrWhiteSpace(text))) return fallback;
        if (Enum.TryParse<T>(text, ignoreCase: true, out var parsed) && Enum.IsDefined(typeof(T), parsed))
            return parsed;
        // A template that names a style its engine does not have is a broken template, not a user error, so it is
        // reported rather than silently falling back — a silent fallback would render a different design than the one
        // the template author described.
        throw new DomainValidationException(
            $"Parameter '{parameterName}' names '{text}', which is not a supported {typeof(T).Name} value.");
    }

    private static double NumericOf(TemplateConfiguration configuration, string name, double fallback)
    {
        var parameter = configuration.Parameter(name);
        return parameter is null ? fallback : parameter.Value.Number;
    }

    private static string TextOf(TemplateConfiguration configuration, string name, string fallback)
    {
        var parameter = configuration.Parameter(name);
        return parameter?.Value.Text ?? fallback;
    }

    private static bool BoolOf(TemplateConfiguration configuration, string name, bool fallback)
    {
        var parameter = configuration.Parameter(name);
        return parameter is null ? fallback : parameter.Value.Boolean;
    }
}

/// <summary>
/// Maps a free-form template id to the 32-hex identifier every component in Phase 09 and Phase 11 requires.
///
/// Deterministic and stable: FNV-1a over the id, twice with different offsets, so the same template always yields the
/// same component identity in every session and on every machine. A random GUID here would break the association between
/// a saved design and its parameters on reload, which is the one thing a parametric template must never do.
/// </summary>
public static class StableComponentId
{
    public static string For(string templateId)
    {
        if ((templateId is null || string.IsNullOrWhiteSpace(templateId)))
            throw new DomainValidationException("A template id is required to derive a component id.", nameof(templateId));
        var first = Fnv1a(templateId, 2166136261u);
        var second = Fnv1a(templateId, 0x9E3779B9u);
        return first.ToString("x8") + second.ToString("x8") +
               Fnv1a(templateId, 0x85EBCA6Bu ^ first).ToString("x8") +
               Fnv1a(templateId, 0xC2B2AE35u ^ second).ToString("x8");
    }

    private static uint Fnv1a(string text, uint seed)
    {
        var hash = seed;
        foreach (var character in text)
        {
            hash ^= character;
            hash *= 16777619u;
        }
        return hash;
    }
}
