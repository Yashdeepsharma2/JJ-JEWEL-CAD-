namespace JJ.JewelCad.Domain.Templates;

/// <summary>
/// Renders bangle, kada and bracelet templates by building the Phase 11 typed configuration and running the real
/// <see cref="WristwearEngine"/>.
///
/// As with the ornament renderer, the geometry work stays in the engine that already owns it. A template supplies sizing
/// intent — a wrist measurement, a band width, a profile, a closure — and this renderer turns that into the configuration
/// the engine validates and builds. The engine's own refusals (a closure that cannot seat, a band wider than the wrist it
/// encircles) are passed through unchanged, so a template can never be more permissive than the engine underneath it.
///
/// Templates are the natural home for wrist sizing because a fit is a relationship, not a dimension: the same 58 mm inner
/// diameter is right for one wrist and wrong for another, so the catalogue stores the *wrist* size and this renderer
/// computes the band from it with an explicit allowance.
/// </summary>
public sealed class WristwearTemplateRenderer : ITemplateRenderer
{
    /// <summary>
    /// How much larger than the wrist a closed band must be to pass over the hand. A closed bangle has to clear the
    /// knuckles, not just sit on the wrist, so it needs more than the wrist circumference; 8 mm of extra circumference is
    /// the middle of the normal 6-12 mm fitting range.
    /// </summary>
    private const double ClosedBandAllowanceMillimeters = 8d;

    /// <summary>An open or hinged piece only has to sit on the wrist, so it needs a slimmer allowance.</summary>
    private const double OpenBandAllowanceMillimeters = 2d;

    private readonly WristwearEngine _engine;

    public WristwearTemplateRenderer(WristwearEngine? engine = null) => _engine = engine ?? new WristwearEngine();

    public TemplateEngine Engine => TemplateEngine.Wristwear;

    public string EngineVersion => "wristwear-template-renderer/1.0.0";

    public TemplateRenderResult Render(JewelleryTemplate template, TemplateConfiguration configuration)
    {
        if (template is null) throw new ArgumentNullException(nameof(template));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        WristwearDesign design;
        try
        {
            design = BuildDesign(template, configuration);
        }
        catch (DomainValidationException exception)
        {
            return TemplateRenderResult.Failure(template.TemplateId, template.Metadata.Version, Engine,
                "template.wristwear.invalid", exception.Message);
        }

        var result = _engine.Generate(design);
        var issues = new List<GeometryValidationIssue>(result.Issues);

        if (!result.Succeeded || result.IsShowingPreviousGeometry)
        {
            if (issues.All(issue => issue.Severity != GeometryValidationSeverity.Error))
                issues.Add(new GeometryValidationIssue("template.wristwear.failed",
                    result.IsShowingPreviousGeometry
                        ? "The wristwear engine kept the previous geometry because the new configuration failed."
                        : "The wristwear engine refused the design.",
                    GeometryValidationSeverity.Error));

            return new TemplateRenderResult(template.TemplateId, template.Metadata.Version, Engine,
                succeeded: false, Array.Empty<TemplatePart>(), issues.AsReadOnly(), EngineVersion);
        }

        var parts = new List<TemplatePart>();
        foreach (var component in result.Components.Where(component => component.Succeeded))
            foreach (var part in component.Parts)
                parts.Add(new TemplatePart(part.Label, part.Mesh));

        return new TemplateRenderResult(template.TemplateId, template.Metadata.Version, Engine,
            succeeded: true, parts, issues.AsReadOnly(), EngineVersion);
    }

    private static WristwearDesign BuildDesign(JewelleryTemplate template, TemplateConfiguration configuration)
    {
        var category = CategoryFor(template.Metadata.Category);
        var componentId = StableComponentId.For(template.TemplateId);

        var wristCircumference = NumericOf(configuration, "wristCircumference", 170d);
        var isClosed = BoolOf(configuration, "closed", true);
        var allowance = isClosed ? ClosedBandAllowanceMillimeters : OpenBandAllowanceMillimeters;
        var innerDiameter = (wristCircumference + allowance) / Math.PI;

        var width = NumericOf(configuration, "bandWidth", 6d);
        var thickness = NumericOf(configuration, "bandThickness", 1.8d);
        var profile = ParseEnum(TextOf(configuration, "profile", "Round"), BandProfile.Round, "profile");

        IWristwearConfiguration config = category switch
        {
            WristwearCategory.Bangle => new BangleConfiguration(
                ParseEnum(TextOf(configuration, "style", "Round"), BangleStyle.Round, "style"),
                new BandDimensions(innerDiameter, width, thickness,
                    ovalRatio: NumericOf(configuration, "ovalRatio", 1d),
                    taperRatio: NumericOf(configuration, "taperRatio", 1d)),
                profile,
                RadialSegments: (int)Math.Round(NumericOf(configuration, "radialSegments", 96d)),
                Closed: isClosed),

            WristwearCategory.Kada => new KadaConfiguration(
                ParseEnum(TextOf(configuration, "style", "Solid"), KadaStyle.Solid, "style"),
                new BandDimensions(innerDiameter, width, thickness),
                profile,
                WallThicknessMillimeters: NumericOf(configuration, "wallThickness", 1.2d),
                Closed: isClosed,
                // Decoration is absent rather than "None": DecorationPattern has no None member, and null is the
                // engine's own way of saying "an undecorated band". A template therefore only carries a pattern when
                // the user asked for one.
                Decoration: DecorationOf(configuration),
                StoneCount: (int)Math.Round(NumericOf(configuration, "stoneCount", 0d)),
                StoneDiameterMillimeters: NumericOf(configuration, "stoneDiameter", 0d)),

            _ => new BraceletConfiguration(
                ParseEnum(TextOf(configuration, "style", "Link"), BraceletStyle.Link, "style"),
                new BraceletSizing(
                    lengthMillimeters: wristCircumference + allowance,
                    fitAllowanceMillimeters: NumericOf(configuration, "fitAllowance", 12d),
                    widthMillimeters: width),
                LinkLengthMillimeters: NumericOf(configuration, "linkLength", 5d),
                LinkWidthMillimeters: NumericOf(configuration, "linkWidth", 3d),
                LinkThicknessMillimeters: NumericOf(configuration, "linkThickness", 1.2d),
                LinkPitchMillimeters: NumericOf(configuration, "linkPitch", 4.2d),
                Rows: (int)Math.Round(NumericOf(configuration, "rows", 1d)),
                StoneCount: (int)Math.Round(NumericOf(configuration, "stoneCount", 0d)),
                StoneDiameterMillimeters: NumericOf(configuration, "stoneDiameter", 0d))
        };

        var design = WristwearDesign.Create(
            template.Metadata.Name,
            category,
            // The design id is derived from the template so regenerating the same template replaces the same design
            // rather than accumulating a new one on every parameter change.
            designId: StableComponentId.For("design:" + template.TemplateId),
            notes: $"Generated from template '{template.TemplateId}' v{template.Metadata.Version}.");

        design.Add(new WristwearComponent(
            componentId,
            template.Metadata.Name,
            WristwearComponentRole.Band,
            config));

        return design;
    }

    /// <summary>
    /// Builds the kada's decoration, or null when the template carries none.
    ///
    /// Returning null for "no decoration" rather than a pattern is deliberate: every <see cref="DecorationPattern"/>
    /// value describes a motif the engine would actually cut, so a "None" sentinel would either need a new enum member
    /// the engine does not know or would silently pick a real pattern.
    /// </summary>
    private static DecorationParameters? DecorationOf(TemplateConfiguration configuration)
    {
        var patternText = TextOf(configuration, "decoration", string.Empty);
        if ((patternText is null || string.IsNullOrWhiteSpace(patternText))) return null;

        return new DecorationParameters(
            ParseEnum(patternText, DecorationPattern.Engraved, "decoration"),
            ParseEnum(TextOf(configuration, "decorationSurface", "Outer"), BandSurface.Outer, "decorationSurface"),
            NumericOf(configuration, "decorationDepth", 0.4d),
            (int)Math.Round(NumericOf(configuration, "decorationRepeats", 12d)));
    }

    private static WristwearCategory CategoryFor(TemplateCategory category) => category switch
    {
        TemplateCategory.Bangle => WristwearCategory.Bangle,
        TemplateCategory.Bracelet => WristwearCategory.Bracelet,
        // A kada is a wristwear family in its own right with its own styles, but it lives under the bangle category in
        // the browser because that is where a customer looks for one.
        _ => WristwearCategory.Bangle
    };

    private static T ParseEnum<T>(string text, T fallback, string parameterName) where T : struct, Enum
    {
        if ((text is null || string.IsNullOrWhiteSpace(text))) return fallback;
        if (Enum.TryParse<T>(text, ignoreCase: true, out var parsed) && Enum.IsDefined(typeof(T), parsed))
            return parsed;
        throw new DomainValidationException(
            $"Parameter '{parameterName}' names '{text}', which is not a supported {typeof(T).Name} value.");
    }

    private static double NumericOf(TemplateConfiguration configuration, string name, double fallback)
    {
        var parameter = configuration.Parameter(name);
        return parameter is null ? fallback : parameter.Value.Number;
    }

    private static string TextOf(TemplateConfiguration configuration, string name, string fallback) =>
        configuration.Parameter(name)?.Value.Text ?? fallback;

    private static bool BoolOf(TemplateConfiguration configuration, string name, bool fallback)
    {
        var parameter = configuration.Parameter(name);
        return parameter is null ? fallback : parameter.Value.Boolean;
    }
}
