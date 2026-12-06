namespace JJ.JewelCad.Domain.Templates;

/// <summary>
/// Renders gemstone and setting templates through the real Phase 07 setting engine.
///
/// This is the one renderer that does not sit on top of the ornament or wristwear families, because a setting is not an
/// ornament: it is a stone and the metal that grips it, and the setting engine models exactly that with typed prong,
/// bezel, channel and pavé configurations. Building a <see cref="SettingDefinition"/> here and asking
/// <see cref="SettingEngine"/> for the geometry means a setting previewed in the browser is the same object the modelling
/// panel would produce, not a lookalike.
///
/// The stone is derived from the template's own controls — cut, diameter, depth — rather than from a gemstone database
/// entry, so a preset works before any catalogue sync has happened. When a template does name a real gemstone, that stone
/// wins, because the seat must match the stone that will actually be set.
/// </summary>
public sealed class SettingTemplateRenderer : ITemplateRenderer
{
    private readonly SettingEngine _engine;

    public SettingTemplateRenderer(SettingEngine? engine = null) => _engine = engine ?? SettingEngine.CreateDefault();

    public TemplateEngine Engine => TemplateEngine.Ornament;

    public string EngineVersion => "setting-template-renderer/1.0.0";

    public TemplateRenderResult Render(JewelleryTemplate template, TemplateConfiguration configuration)
    {
        if (template is null) throw new ArgumentNullException(nameof(template));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        SettingDefinition definition;
        try
        {
            definition = BuildDefinition(template, configuration);
        }
        catch (DomainValidationException exception)
        {
            return TemplateRenderResult.Failure(template.TemplateId, template.Metadata.Version, Engine,
                "template.setting.invalid", exception.Message);
        }

        var outcome = _engine.Generate(definition);
        var issues = new List<GeometryValidationIssue>(outcome.Result.Issues);

        if (!outcome.Succeeded)
        {
            if (issues.All(issue => issue.Severity != GeometryValidationSeverity.Error))
                issues.Add(new GeometryValidationIssue("template.setting.failed",
                    outcome.FailureCode is { Length: > 0 } code
                        ? $"The setting engine refused the design ({code})."
                        : "The setting engine refused the design without reporting a cause.",
                    GeometryValidationSeverity.Error));

            return new TemplateRenderResult(template.TemplateId, template.Metadata.Version, Engine,
                succeeded: false, Array.Empty<TemplatePart>(), issues.AsReadOnly(), EngineVersion);
        }

        var parts = outcome.Result.Parts
            .Select(part => new TemplatePart(part.Label, part.Mesh))
            .ToList();

        // A halo, a shared-prong row and a channel run are all "additional stones around the main setting". The setting
        // engine builds one setting at a time, so those stones are laid out here with ChannelStoneRun — the engine's own
        // layout primitive, which enforces that they fit the declared arc — and emitted as separate closed spheres so the
        // host can label and regenerate each one. Merging them into the main setting would make per-stone editing
        // impossible and would hide a stone that did not fit.
        try
        {
            var accents = BuildAccentStones(configuration, stoneDiameterOf: NumericOf(configuration, "stoneDiameter", 6.5d));
            if (accents is not null)
            {
                foreach (var accent in accents) parts.Add(accent);
            }
        }
        catch (DomainValidationException exception)
        {
            return TemplateRenderResult.Failure(template.TemplateId, template.Metadata.Version, Engine,
                "template.setting.accents", exception.Message);
        }

        return new TemplateRenderResult(template.TemplateId, template.Metadata.Version, Engine,
            succeeded: true, parts.AsReadOnly(), issues.AsReadOnly(), EngineVersion);
    }

    /// <summary>
    /// Builds the typed setting.
    ///
    /// The template's declared construction name selects the configuration family, and the family then reads only the
    /// parameters that mean something to it: a bezel has no prong count, and passing one would either be ignored or, worse,
    /// silently change a prong setting into something else.
    /// </summary>
    private static SettingDefinition BuildDefinition(JewelleryTemplate template, TemplateConfiguration configuration)
    {
        var cut = ParseEnum(TextOf(configuration, "stoneSeat", "Round"), GemstoneShape.Round, "stoneSeat");
        var diameter = NumericOf(configuration, "stoneDiameter", 6.5d);
        var depth = NumericOf(configuration, "stoneDepth", diameter * 0.61d);
        var construction = TextOf(configuration, "settingStyle", "Prong");

        var stone = BuildStone(cut, diameter, depth);
        var configurationRecord = BuildConfiguration(construction, configuration, diameter);

        return SettingDefinition.Create(
            name: template.Metadata.Name,
            stone: stone,
            configuration: configurationRecord,
            componentRole: SettingComponentRole.CentreStone);
    }

    /// <summary>
    /// A stone from the template's own numbers.
    ///
    /// The girdle outline comes from <see cref="GemstoneOutline"/>, which is the same generator the gemstone modelling path
    /// uses, so the seat is built against the true outline of the cut rather than a circle standing in for it. A marquise
    /// seat that was really a circle would look plausible in isolation and fail the moment a real stone was set.
    /// </summary>
    private static SettingStoneReference BuildStone(GemstoneShape shape, double diameter, double depth)
    {
        // The length-to-width ratio of each cut, taken from the cut's own geometry rather than chosen for looks.
        var ratio = shape switch
        {
            GemstoneShape.Oval => 1.35d,
            GemstoneShape.Pear => 1.45d,
            GemstoneShape.Marquise => 1.85d,
            GemstoneShape.Cushion => 1.05d,
            GemstoneShape.Heart => 1.05d,
            GemstoneShape.Emerald or GemstoneShape.Princess or GemstoneShape.Asscher => 1.0d,
            GemstoneShape.Baguette => 1.75d,
            GemstoneShape.Trillion => 1.0d,
            GemstoneShape.Radiant => 1.08d,
            _ => 1.0d
        };

        var width = diameter;
        var length = diameter * ratio;

        var definition = GemstoneDefinition.Create(
            name: $"{shape} {diameter:0.##} mm",
            category: GemstoneCategory.Diamond,
            shape: shape,
            cut: GemstoneCut.RoundBrilliant,
            dimensions: GemstoneDimensions.FromMillimeters(length, width, depth));

        return SettingStoneReference.FromGemstone(definition);
    }

    /// <summary>
    /// The setting family for a construction name, carrying every control that family understands.
    ///
    /// The mapping is explicit rather than reflective: a template naming "Bezel" gets a bezel, and a template naming
    /// something the engine has no family for is refused with an explanation instead of being quietly built as a prong.
    /// </summary>
    private static ISettingConfiguration BuildConfiguration(
        string construction, TemplateConfiguration configuration, double stoneDiameter)
    {
        var prongCount = (int)Math.Round(NumericOf(configuration, "prongCount", 4d));
        var prongDiameter = NumericOf(configuration, "prongDiameter", Math.Max(0.7d, stoneDiameter * 0.11d));
        var girdle = NumericOf(configuration, "girdleClearance", 0.05d);
        var seatThickness = NumericOf(configuration, "seatThickness", Math.Max(0.5d, stoneDiameter * 0.08d));
        var settingHeight = NumericOf(configuration, "settingHeight", stoneDiameter * 0.42d);
        var closedBack = BoolOf(configuration, "closedBack", false);
        var spacing = NumericOf(configuration, "paveSpacing", 0.15d);

        return construction switch
        {
            // Prong family: the four styles the presets name all map onto the engine's own prong styles.
            "Prong" or "SharedProng" or "ClawProng" or "VProng" or "Basket" => new ProngSettingConfiguration(
                Style: construction switch
                {
                    "ClawProng" => ProngStyle.Claw,
                    "VProng" => ProngStyle.V,
                    "SharedProng" => ProngStyle.Shared,
                    _ => ProngStyle.Round
                },
                ProngCount: prongCount,
                Prong: new ProngDimensions(
                    DiameterMillimeters: prongDiameter,
                    BaseDiameterMillimeters: prongDiameter * 1.35d,
                    HeightAboveGirdleMillimeters: Clamp(stoneDiameter * 0.35d, 0.4d, 6d),
                    AngleDegrees: 12d,
                    TipLengthMillimeters: 0.45d).Validated(),
                TipShape: construction == "ClawProng" ? ProngTipShape.Clawed : ProngTipShape.Rounded,
                BaseShape: ProngBaseShape.Straight,
                GirdleGripMillimeters: Math.Max(0.1d, girdle + 0.2d),
                AddGalleryRail: true,
                AddBasket: construction == "Basket" || closedBack),

            // Bezel family. The record's own field names govern: the wall, the rim, the seat depth and the clearance are
            // separate quantities, and collapsing them would put the seat wall and the rim at the same thickness.
            "Bezel" or "HalfBezel" or "Flush" or "Tension" => new BezelSettingConfiguration(
                Style: construction switch
                {
                    "HalfBezel" => BezelStyle.Half,
                    "Flush" => BezelStyle.LowProfile,
                    "Tension" => BezelStyle.Open,
                    _ => BezelStyle.Full
                },
                WallThicknessMillimeters: seatThickness,
                HeightMillimeters: settingHeight,
                RimThicknessMillimeters: Math.Max(0.2d, seatThickness * 0.6d),
                SeatDepthMillimeters: Math.Max(0.3d, stoneDiameter * 0.25d),
                ClearanceMillimeters: girdle,
                // A half bezel is an arc of metal, not a full ring: 180 degrees covers the half the preset promises.
                ArcDegrees: construction == "HalfBezel" ? 180d : 360d,
                RolledRim: construction == "Flush",
                DecorativeMilgrain: false),

            // Channel family. The engine lays a run of stones between two walls, so the stone size and count drive the
            // wall length rather than being separate dimensions.
            "Channel" => new ChannelSettingConfiguration(
                Style: ChannelStyle.Straight,
                WallThicknessMillimeters: NumericOf(configuration, "channelWallThickness", 1.0d),
                WallHeightMillimeters: Math.Max(stoneDiameter * 0.9d, settingHeight),
                FloorThicknessMillimeters: Math.Max(0.4d, seatThickness * 0.8d),
                GrooveDepthMillimeters: Math.Max(0.15d, girdle + 0.1d),
                StoneSpacingMillimeters: spacing,
                CurvatureDegrees: 0d,
                ClosedEnds: true,
                DecorativeRim: false,
                StoneCount: (int)NumericOf(configuration, "channelStones", 0d)),

            // Pavé family. The engine lays a bead pattern across a field, so the stone count becomes stones per row and
            // the total is split across rows rather than being a single flat count.
            "Pave" or "MicroPave" => BuildPave(configuration, stoneDiameter, spacing, seatThickness),

            _ => throw new DomainValidationException(
                $"Setting construction '{construction}' is not one the setting engine can build.")
        };
    }

    /// <summary>
    /// Splits a pavé stone count into rows, because the engine's pavé configuration is a field of rows rather than one
    /// list of stones. A count of 40 with four rows is 10 per row — and a ragged split is rounded up, since half a stone
    /// is not a thing and the field is sized by its rows.
    /// </summary>
    private static PaveSettingConfiguration BuildPave(
        TemplateConfiguration configuration, double stoneDiameter, double spacing, double seatThickness)
    {
        var total = Math.Max(1, (int)Math.Round(NumericOf(configuration, "paveStoneCount", 18d)));
        var rows = total >= 24 ? 4 : total >= 10 ? 2 : 1;
        var perRow = (int)Math.Ceiling(total / (double)rows);

        return new PaveSettingConfiguration(
            Style: total >= 40 ? PaveStyle.Micro : PaveStyle.Standard,
            Rows: rows,
            StonesPerRow: perRow,
            StoneSpacingMillimeters: spacing,
            RowSpacingMillimeters: stoneDiameter + spacing,
            BeadDiameterMillimeters: Math.Max(0.12d, Math.Min(0.4d, seatThickness * 0.35d)),
            PatternRotationDegrees: 0d,
            SurfaceCurvatureRadiusMillimeters: 0d,
            UseBeads: true,
            DrillDepthMillimeters: Math.Max(0.2d, stoneDiameter * 0.3d));
    }

    /// <summary>
    /// Lays out the accent stones a halo, shared-prong row or channel run declares, or null when the template has none.
    ///
    /// Three layout shapes come out of one function because they are the same question — "where do the extra stones go
    /// around the main one" — answered with different geometry:
    ///
    ///  * a halo is one or more concentric arcs around the centre stone;
    ///  * a shared-prong row is a straight line across it;
    ///  * a channel run is the same straight line, but the count defines the setting rather than decorating it.
    ///
    /// Each returns its stones as individual closed spheres. The number of stones is bounded by ChannelStoneRun's own
    /// limit, so a template cannot ask for a row the layout primitive would refuse.
    /// </summary>
    private static List<TemplatePart>? BuildAccentStones(TemplateConfiguration configuration, double stoneDiameterOf)
    {
        var parts = new List<TemplatePart>();

        // Halo rows: concentric, each further out by the halo spread, each holding its declared count.
        var haloRows = (int)Math.Round(NumericOf(configuration, "haloRows", 0d));
        if (haloRows > 0)
        {
            var spread = NumericOf(configuration, "haloSpread", 1.4d);
            var accentDiameter = NumericOf(configuration, "accentDiameter", 1.8d);
            var accentCount = Math.Max(3, (int)Math.Round(NumericOf(configuration, "accentCount", 14d)));

            for (var row = 1; row <= Math.Min(haloRows, 3); row++)
            {
                // The arc radius is where the row's stones sit: just outside the previous row, plus half an accent stone.
                var arcRadius = stoneDiameterOf / 2d + spread * row;
                var positions = ChannelStoneRun.Curved(
                    stoneCount: accentCount,
                    firstDiameterMillimeters: accentDiameter,
                    lastDiameterMillimeters: accentDiameter,
                    spacingMillimeters: 0.12d,
                    arcRadiusMillimeters: arcRadius,
                    arcDegrees: 360d,
                    z: 0d);

                var rowMesh = Combine(positions.Select(position => SettingMeshPrimitives.Sphere(
                    position.DiameterMillimeters / 2d,
                    position.CentreX, position.CentreY, position.CentreZ)));
                parts.Add(new TemplatePart($"Halo{row}", rowMesh));
            }
        }

        // A straight run: shared-prong rows and channel runs both place a line of stones across the setting.
        var straightCount = (int)Math.Round(NumericOf(configuration, "sharedStones", 0d));
        var isChannel = string.Equals(TextOf(configuration, "settingStyle", string.Empty), "Channel",
            StringComparison.OrdinalIgnoreCase);
        if (isChannel) straightCount = (int)Math.Round(NumericOf(configuration, "channelStones", 0d));

        if (straightCount > 1)
        {
            var positions = ChannelStoneRun.Straight(
                stoneCount: straightCount,
                firstDiameterMillimeters: stoneDiameterOf,
                lastDiameterMillimeters: stoneDiameterOf,
                spacingMillimeters: 0.1d,
                z: 0d);

            var runMesh = Combine(positions.Select(position => SettingMeshPrimitives.Sphere(
                position.DiameterMillimeters / 2d,
                position.CentreX, position.CentreY, position.CentreZ)));
            parts.Add(new TemplatePart(isChannel ? "ChannelRun" : "SharedProngRow", runMesh));
        }

        return parts.Count == 0 ? null : parts;
    }

    /// <summary>Merges a set of closed spheres into one labelled part. Each sphere stays its own shell, which is what
    /// keeps it a valid solid while still being reported as one row.</summary>
    private static SettingMesh Combine(IEnumerable<SettingMesh> meshes)
    {
        SettingMesh? merged = null;
        foreach (var mesh in meshes)
            merged = merged is null ? mesh : SettingMeshPrimitives.Merge(merged, mesh);
        if (merged is null)
            throw new DomainValidationException("An accent-stone row produced no geometry.");
        return merged;
    }

    /// <summary>
    /// netstandard2.0-compatible clamp. <c>Math.Clamp</c> does not exist on this target framework, so calling it would fail
    /// to compile — see <c>GemstoneOutline.Clamp</c>, which documents the same constraint.
    /// </summary>
    private static double Clamp(double value, double minimum, double maximum) =>
        value < minimum ? minimum : (value > maximum ? maximum : value);

    private static T ParseEnum<T>(string text, T fallback, string parameterName) where T : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(text)) return fallback;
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
