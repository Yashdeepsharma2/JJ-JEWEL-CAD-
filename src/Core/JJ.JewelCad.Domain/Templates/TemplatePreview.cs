namespace JJ.JewelCad.Domain.Templates;

/// <summary>
/// The complete built-in template set, assembled from the four families.
///
/// Kept separate from <see cref="JewelleryTemplateCatalog"/> so the catalogue stays a plain registry that a user's own
/// templates and imports also go into. This class is what "ships with the application" means, in one place, so the
/// validator can assert the exact count and the browser can guarantee a first-start experience without any store.
/// </summary>
public static class BuiltInTemplates
{
    /// <summary>
    /// Every built-in template. Ordered by family then name, which is the order the browser shows before the user has
    /// chosen anything.
    /// </summary>
    public static IReadOnlyList<JewelleryTemplate> All() => Presets.BuiltInRingTemplates.All()
        .Concat(Presets.BuiltInOrnamentTemplates.All())
        .Concat(Presets.BuiltInWristwearTemplates.All())
        .Concat(Presets.BuiltInSettingTemplates.All())
        .ToArray();

    /// <summary>
    /// Loads every built-in template into a catalogue.
    ///
    /// Registration is all-or-nothing here, unlike an import: a built-in template that fails to register means the
    /// application itself is broken, so the failure is thrown rather than collected. An application that starts with 40 of
    /// its 44 templates and a warning would be much harder to diagnose than one that refuses to start.
    /// </summary>
    public static JewelleryTemplateCatalog LoadCatalogue()
    {
        var catalogue = new JewelleryTemplateCatalog();
        foreach (var template in All()) catalogue.Register(template);
        return catalogue;
    }

    /// <summary>
    /// The exact ids the built-in catalogue ships, in browser order.
    ///
    /// Declared here rather than derived at runtime because three separate parties need the same answer and must not
    /// disagree: the browser needs a stable order, a saved project needs an id it can rely on surviving an upgrade, and
    /// the validator needs to check the set without executing any code. <see cref="VerifyManifest"/> is what keeps this
    /// list honest — it is asserted against the real catalogue rather than trusted.
    /// </summary>
    public static IReadOnlyList<string> Manifest { get; } = new[]
    {
        "ring.solitaire", "ring.halo", "ring.halo.double", "ring.three-stone", "ring.five-stone",
        "ring.seven-stone", "ring.eternity", "ring.half-eternity", "ring.wedding-band", "ring.cathedral",
        "ring.knife-edge", "ring.twisted", "ring.split-shank", "ring.bypass", "ring.tapered",
        "earring.stud", "earring.hoop", "earring.huggie", "earring.drop", "earring.dangle",
        "earring.chandelier", "earring.jhumka", "earring.ear-cuff",
        "pendant.solitaire", "pendant.halo", "pendant.heart", "pendant.locket", "pendant.initial",
        "necklace.cable", "necklace.box", "necklace.rope", "necklace.curb", "necklace.figaro",
        "necklace.bead-chain",
        "bangle.round", "bangle.oval", "bangle.flat", "bangle.square", "bangle.tapered", "bangle.open",
        "bangle.pave", "bangle.multi-row",
        "kada.solid", "kada.hollow", "kada.hinged", "kada.decorative",
        "bracelet.tennis", "bracelet.chain", "bracelet.cuff", "bracelet.link",
        "setting.solitaire-prong", "setting.four-prong", "setting.six-prong", "setting.eight-prong",
        "setting.shared-prong", "setting.claw-prong", "setting.v-prong",
        "setting.bezel", "setting.half-bezel", "setting.channel", "setting.pave", "setting.micro-pave",
        "setting.flush", "setting.tension", "setting.basket",
        "setting.halo", "setting.double-halo", "setting.three-row-halo"
    };

    /// <summary>
    /// Checks the manifest against the catalogue that was actually built.
    ///
    /// Returns the differences rather than throwing, so a caller can report them alongside everything else that is wrong,
    /// and so a test can assert an empty list. The manifest is only useful if something proves it every run.
    /// </summary>
    public static IReadOnlyList<string> VerifyManifest(IEnumerable<JewelleryTemplate> built)
    {
        var actual = built.Select(template => template.TemplateId).OrderBy(id => id, StringComparer.Ordinal).ToArray();
        var declared = Manifest.OrderBy(id => id, StringComparer.Ordinal).ToArray();
        var problems = new List<string>();

        var missing = actual.Except(declared, StringComparer.Ordinal).ToArray();
        if (missing.Length > 0)
            problems.Add($"Built but not in the manifest: {string.Join(", ", missing)}.");

        var absent = declared.Except(actual, StringComparer.Ordinal).ToArray();
        if (absent.Length > 0)
            problems.Add($"In the manifest but not built: {string.Join(", ", absent)}.");

        return problems.AsReadOnly();
    }

    /// <summary>Counts per family, for the validator and the browser's category badges.</summary>
    public static IReadOnlyDictionary<TemplateCategory, int> CountsByCategory()
    {
        return All()
            .GroupBy(template => template.Metadata.Category)
            .ToDictionary(group => group.Key, group => group.Count());
    }
}

/// <summary>
/// Resolves the renderer for a template, refusing rather than guessing when one is missing.
///
/// The registry is the single place that knows a setting template goes to the setting engine and a ring template to the
/// ring renderer. Putting that decision in one map — rather than in a switch inside the browser, another inside the
/// preview and a third inside the modelling panel — is what stops the three from drifting apart, which is how a template
/// can preview correctly and then generate something else.
/// </summary>
public sealed class TemplateRendererRegistry
{
    private readonly Dictionary<TemplateEngine, ITemplateRenderer> _renderers = new();
    private readonly Dictionary<TemplateCategory, ITemplateRenderer> _byCategory = new();

    /// <summary>
    /// The default registry: every engine the domain can build.
    ///
    /// The component-assembly engine is deliberately absent. It cannot be rendered without the Phase 12 library and a
    /// Rhino document, so its absence produces an explicit "unavailable" refusal from <see cref="For"/> rather than a
    /// renderer that would silently produce nothing.
    /// </summary>
    public static TemplateRendererRegistry CreateDefault()
    {
        var registry = new TemplateRendererRegistry();
        var ring = new RingTemplateRenderer();
        var ornament = new OrnamentTemplateRenderer();
        var wristwear = new WristwearTemplateRenderer();
        var setting = new SettingTemplateRenderer();

        registry.Register(ring);
        registry.Register(ornament);
        registry.Register(wristwear);
        // Setting templates share the Ornament engine enum (they are not a Rhino-family engine of their own), so the
        // category map is what disambiguates them. That is why both maps exist.
        registry.RegisterForCategory(TemplateCategory.GemstoneSetting, setting);
        return registry;
    }

    public void Register(ITemplateRenderer renderer)
    {
        if (renderer is null) throw new ArgumentNullException(nameof(renderer));
        _renderers[renderer.Engine] = renderer;
    }

    public void RegisterForCategory(TemplateCategory category, ITemplateRenderer renderer)
    {
        if (renderer is null) throw new ArgumentNullException(nameof(renderer));
        _byCategory[category] = renderer;
    }

    /// <summary>
    /// The renderer for a template: a category-specific override wins, then the engine.
    ///
    /// Returns an <see cref="UnavailableTemplateRenderer"/> rather than null, so a caller that forgets to check is given a
    /// refusal it will surface instead of a null reference it will swallow.
    /// </summary>
    public ITemplateRenderer For(JewelleryTemplate template)
    {
        if (template is null) throw new ArgumentNullException(nameof(template));
        if (_byCategory.TryGetValue(template.Metadata.Category, out var byCategory)) return byCategory;
        if (_renderers.TryGetValue(template.Metadata.Engine, out var byEngine)) return byEngine;

        return new UnavailableTemplateRenderer(template.Metadata.Engine,
            $"No renderer is registered for the {template.Metadata.Engine} engine. The template cannot be previewed or " +
            "generated until that engine is available.");
    }

    public bool Supports(TemplateEngine engine) => _renderers.ContainsKey(engine);

    public IReadOnlyList<TemplateEngine> Engines => _renderers.Keys.OrderBy(engine => engine).ToArray();
}

/// <summary>
/// Where a template's preview comes from.
///
/// A preview is always the geometry the renderer just built — never an image, never a stored thumbnail, never a
/// description of what the template would look like. That is the rule this whole phase turns on, so the type makes it
/// impossible to hold anything else: the only way to construct a preview is from a render result.
/// </summary>
public sealed class TemplatePreview
{
    public TemplatePreview(TemplateRenderResult render)
    {
        Render = render ?? throw new ArgumentNullException(nameof(render));
    }

    public TemplateRenderResult Render { get; }

    public bool IsRenderable => Render.Succeeded;

    /// <summary>Total metal volume, measured from the mesh rather than estimated from the parameters.</summary>
    public double MetalVolumeCubicMillimeters => Render.TotalVolumeCubicMillimeters;

    public int TriangleCount => Render.TriangleCount;

    public int PartCount => Render.Parts.Count;

    /// <summary>Bounding box of the generated geometry: the size the piece will actually be, in millimetres.</summary>
    public (double Width, double Height, double Depth) BoundsMillimeters()
    {
        var vertices = Render.Parts.SelectMany(part => part.Mesh.Vertices).ToArray();
        if (vertices.Length == 0) return (0d, 0d, 0d);
        return (
            vertices.Max(vertex => vertex.X) - vertices.Min(vertex => vertex.X),
            vertices.Max(vertex => vertex.Y) - vertices.Min(vertex => vertex.Y),
            vertices.Max(vertex => vertex.Z) - vertices.Min(vertex => vertex.Z));
    }

    /// <summary>
    /// A one-line summary for the details pane. Reports what was measured, and says outright when nothing was built —
    /// the alternative, a friendly sentence over a failed render, is how a broken template looks fine in a catalogue.
    /// </summary>
    public string Summary
    {
        get
        {
            if (!Render.Succeeded)
                return Render.Issues.FirstOrDefault()?.Message ?? "This template could not be generated.";

            var bounds = BoundsMillimeters();
            return $"{bounds.Item1:0.#} x {bounds.Item2:0.#} x {bounds.Item3:0.#} mm, " +
                   $"{Render.TotalVolumeCubicMillimeters:0.##} mm³ of metal, " +
                   $"{Render.Parts.Count} part{(Render.Parts.Count == 1 ? string.Empty : "s")}.";
        }
    }
}

/// <summary>
/// Generates previews on demand from the registry.
///
/// Deliberately has no cache. A cached preview would be a stored picture of geometry, which is exactly what the
/// requirement forbids — and a stale one would show a design the user has already changed. Rendering is fast enough
/// (a ring is a few thousand triangles) that correctness beats caching here.
/// </summary>
public sealed class TemplatePreviewService
{
    private readonly TemplateRendererRegistry _registry;

    public TemplatePreviewService(TemplateRendererRegistry? registry = null) =>
        _registry = registry ?? TemplateRendererRegistry.CreateDefault();

    public TemplatePreview Render(JewelleryTemplate template) => Render(template, template.Configuration);

    public TemplatePreview Render(JewelleryTemplate template, TemplateConfiguration configuration)
    {
        if (template is null) throw new ArgumentNullException(nameof(template));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        var renderer = _registry.For(template);
        TemplateRenderResult result;
        try
        {
            result = renderer.Render(template, configuration);
        }
        catch (Exception exception) when (exception is DomainValidationException or InvalidOperationException)
        {
            // A renderer that throws has still told us why. Catching here means the browser shows a failed preview with a
            // reason instead of a stack trace, and a single broken template cannot take down the catalogue.
            result = TemplateRenderResult.Failure(template.TemplateId, template.Metadata.Version,
                template.Metadata.Engine, "template.render.failed",
                $"{renderer.EngineVersion} could not build this design: {exception.Message}");
        }

        return new TemplatePreview(result);
    }
}
