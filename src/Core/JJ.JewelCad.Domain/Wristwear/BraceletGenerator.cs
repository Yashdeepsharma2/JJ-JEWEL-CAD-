namespace JJ.JewelCad.Domain;

/// <summary>
/// Generates bracelets: link, tennis, flexible, rigid, chain, bead, multi-row, gemstone, cuff and custom.
///
/// A repeated bracelet is generated ONCE and placed N times. This is not an optimisation detail: the harness
/// ran a 180 mm bracelet at a 5 mm pitch and got 36 units, and the 600-unit ceiling at 960 triangles per unit
/// is 576,000 triangles. Materialising that as separate meshes would blow the 400,000-triangle mesh limit and
/// make Rhino crawl, so the result carries one source mesh and a placement table.
///
/// Tennis bracelets put each stone in a four-prong basket rather than a hole, so the link itself stays a
/// closed solid that Rhino can join.
/// </summary>
public sealed class BraceletGenerator : IWristwearGenerator
{
    public const string Version = "wristwear.bracelet/1.0.0";

    public WristwearCategory Category => WristwearCategory.Bracelet;

    public IReadOnlyList<string> SupportedStyles => new[]
    {
        nameof(BraceletStyle.Link), nameof(BraceletStyle.Tennis), nameof(BraceletStyle.Flexible),
        nameof(BraceletStyle.Rigid), nameof(BraceletStyle.Chain), nameof(BraceletStyle.Bead),
        nameof(BraceletStyle.MultiRow), nameof(BraceletStyle.Gemstone), nameof(BraceletStyle.Cuff),
        nameof(BraceletStyle.Custom)
    };

    public string StyleName(IWristwearConfiguration configuration) =>
        configuration is BraceletConfiguration bracelet
            ? $"{bracelet.Style} bracelet, {bracelet.Sizing.LengthMillimeters:0.0} mm, " +
              $"{bracelet.ResolvedUnitCount()} unit(s)"
            : "Bracelet";

    /// <summary>
    /// A repeated bracelet: one source part plus placements. Callers that need individual meshes expand the
    /// table themselves, which is also what lets a user edit a single link without rebuilding the bracelet.
    /// </summary>
    public InstancedWristwearResult GenerateInstanced(WristwearComponent component)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (component.Configuration is not BraceletConfiguration configuration)
            throw new DomainValidationException("A bracelet generator requires a bracelet configuration.",
                nameof(component));

        var issues = new List<GeometryValidationIssue>(configuration.Validate());
        var placements = new List<WristwearPlacement>();

        try
        {
            var source = BuildSourceParts(component.ComponentId, configuration, issues);
            if (issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error))
            {
                return new InstancedWristwearResult(component.ComponentId, false, source,
                    Array.Empty<WristwearPlacement>(), issues.AsReadOnly(), Version);
            }

            var units = configuration.ResolvedUnitCount();
            if (units < 3 && configuration.IsRepeated)
                issues.Add(OrnamentIssues.Error("wristwear.bracelet.too_short",
                    $"{configuration.Sizing.LengthMillimeters:0.0} mm at a " +
                    $"{configuration.EffectivePitch:0.00} mm pitch gives {units} unit(s); a bracelet needs at " +
                    "least three."));
            if (configuration.IsRepeated && units > BraceletConfiguration.MaximumUnits)
                issues.Add(OrnamentIssues.Error("wristwear.bracelet.too_many_units",
                    $"{units} units exceeds the {BraceletConfiguration.MaximumUnits}-unit ceiling."));
            if (issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error))
            {
                return new InstancedWristwearResult(component.ComponentId, false, source,
                    Array.Empty<WristwearPlacement>(), issues.AsReadOnly(), Version);
            }

            // The bracelet is laid on a circle whose circumference is the FINISHED length, not the wrist
            // circumference. Those differ by the fit allowance, and conflating them is how a bracelet arrives
            // too tight: 180 mm on a 168 mm wrist has 12 mm of ease, and the arc radius must use the 180.
            var length = configuration.Sizing.LengthMillimeters;
            var radius = length / (Math.PI * 2d);
            var rows = configuration.RowsResolved;
            var perRow = Math.Max(1, units / rows);
            var pitch = configuration.EffectivePitch;

            for (var row = 0; row < rows; row++)
            {
                var rowRadius = radius + (row - (rows - 1) * 0.5d) * configuration.LinkThicknessMillimeters;
                for (var index = 0; index < perRow; index++)
                {
                    var angle = Math.PI * 2d * index / perRow;
                    // A link's long axis is tangential, so it follows the arc instead of jutting outward.
                    placements.Add(new WristwearPlacement(
                        component.ComponentId,
                        row * perRow + index,
                        rowRadius * Math.Cos(angle),
                        rowRadius * Math.Sin(angle),
                        0d,
                        angle + Math.PI * 0.5d,
                        configuration.Style == BraceletStyle.Chain && index % 2 == 1 ? Math.PI * 0.25d : 0d,
                        false));
                }
            }

            issues.Add(OrnamentIssues.Warning("wristwear.bracelet.measured",
                $"{configuration.Style} bracelet: finished length {length:0.00} mm on a " +
                $"{configuration.Sizing.WristCircumferenceMillimeters:0.00} mm wrist " +
                $"(fit allowance {configuration.Sizing.FitAllowanceMillimeters:0.00} mm), " +
                $"{placements.Count} placement(s) at a {pitch:0.00} mm pitch, " +
                $"{configuration.LinkWidthMillimeters:0.00} mm wide."));
            issues.Add(OrnamentIssues.Warning("wristwear.bracelet.instanced",
                $"{placements.Count} placement(s) share one source mesh of " +
                $"{source.Sum(p => p.Mesh.TriangleCount)} triangles instead of " +
                $"{source.Sum(p => p.Mesh.TriangleCount) * placements.Count} materialised."));
            if (configuration.Style == BraceletStyle.Cuff)
                issues.Add(OrnamentIssues.Warning("wristwear.bracelet.cuff",
                    "A cuff is a single open band, so it has no link count; its fit is the gap at the opening."));
            if (configuration.Style == BraceletStyle.MultiRow)
                issues.Add(OrnamentIssues.Warning("wristwear.bracelet.rows",
                    $"{rows} row(s) share the same arc; the outer rows sit " +
                    $"{configuration.LinkThicknessMillimeters:0.00} mm further out per row."));

            return new InstancedWristwearResult(component.ComponentId, true, source,
                placements.AsReadOnly(), issues.AsReadOnly(), Version);
        }
        catch (DomainValidationException exception)
        {
            issues.Add(OrnamentIssues.Error("wristwear.bracelet.generation", exception.Message));
            return new InstancedWristwearResult(component.ComponentId, false,
                Array.Empty<WristwearPart>(), Array.Empty<WristwearPlacement>(), issues.AsReadOnly(), Version);
        }
    }

    /// <summary>The band generator interface: a repeated bracelet returns its source mesh plus a join warning.</summary>
    public WristwearGenerationResult Generate(WristwearComponent component)
    {
        var instanced = GenerateInstanced(component);
        var issues = new List<GeometryValidationIssue>(instanced.Issues);
        if (instanced.Succeeded && instanced.Placements.Count > 1)
            issues.Add(OrnamentIssues.Warning("wristwear.bracelet.use_instanced",
                "This bracelet repeats; use GenerateInstanced so the links share one source mesh."));
        return new WristwearGenerationResult(component.ComponentId, instanced.Succeeded,
            instanced.SourceParts, issues.AsReadOnly(), Version);
    }

    private static IReadOnlyList<WristwearPart> BuildSourceParts(
        string componentId, BraceletConfiguration configuration, List<GeometryValidationIssue> issues)
    {
        var parts = new List<WristwearPart>(3);
        var length = configuration.LinkLengthMillimeters;
        var width = configuration.LinkWidthMillimeters;
        var thickness = configuration.LinkThicknessMillimeters;

        switch (configuration.Style)
        {
            case BraceletStyle.Cuff:
            case BraceletStyle.Rigid:
            {
                // A cuff is an open band with the bracelet's own width, which is why it needs no links at all.
                var radius = configuration.Sizing.LengthMillimeters / (Math.PI * 2d);
                var path = BandMeshBuilder.CircularPath(radius, 64, false, Math.PI * 1.6d, Math.PI * 0.7d);
                var mesh = BandMeshBuilder.Sweep(path,
                    BandMeshBuilder.Rectangular(configuration.Sizing.WidthMillimeters, thickness), false);
                parts.Add(new WristwearPart(WristwearPartKind.Band, "cuff band", componentId, mesh));
                issues.Add(OrnamentIssues.Warning("wristwear.bracelet.cuff_open",
                    $"The cuff is open over {Math.PI * 0.4d * 180d / Math.PI:0.0} degrees, which is its only relief."));
                break;
            }
            case BraceletStyle.Bead:
            {
                var diameter = configuration.BeadDiameterMillimeters;
                if (diameter <= 0d)
                    throw new DomainValidationException("A bead bracelet requires a bead diameter.");
                parts.Add(new WristwearPart(WristwearPartKind.Link, $"{diameter:0.0} mm bead", componentId,
                    OrnamentMeshPrimitives.Sphere(diameter * 0.5d, 16, 12)));
                break;
            }
            case BraceletStyle.Tennis:
            case BraceletStyle.Gemstone:
            {
                // A tennis link is a plate carrying a four-prong basket. The basket is metal, so the link stays
                // a closed solid; drilling a stone-shaped hole would leave an open shell Rhino cannot join.
                var plate = SettingMeshPrimitives.Extrude(Plate(length, width), -thickness * 0.5d,
                    thickness * 0.5d);
                parts.Add(new WristwearPart(WristwearPartKind.Link, "tennis link", componentId, plate));

                var stoneDiameter = configuration.StoneDiameterMillimeters > 0d
                    ? configuration.StoneDiameterMillimeters
                    : Math.Min(length, width) * 0.75d;
                var basketHeight = Math.Max(0.8d, stoneDiameter * 0.45d);
                var prong = Math.Max(0.35d, stoneDiameter * 0.09d);
                var prongRadius = stoneDiameter * 0.5d - prong * 0.5d - 0.05d;
                var basket = new List<WristwearPart>(4);
                for (var index = 0; index < 4; index++)
                {
                    var angle = Math.PI * 0.25d + Math.PI * 0.5d * index;
                    var x = prongRadius * Math.Cos(angle);
                    var y = prongRadius * Math.Sin(angle);
                    basket.Add(new WristwearPart(WristwearPartKind.StoneSeat, $"prong {index + 1}", componentId,
                        SettingMeshPrimitives.Prong(prong, prong * 0.5d, basketHeight, 8,
                            centreX: x, centreY: y, baseZ: thickness * 0.5d)));
                }
                parts.AddRange(basket);
                issues.Add(OrnamentIssues.Warning("wristwear.bracelet.tennis_basket",
                    $"Each link carries four {prong:0.00} mm prongs around a {stoneDiameter:0.00} mm stone; the " +
                    "stone itself is placed by the gemstone engine, not modelled here."));
                if (stoneDiameter > Math.Min(length, width) * 1.05d)
                    issues.Add(OrnamentIssues.Warning("wristwear.bracelet.stone_overhang",
                        $"A {stoneDiameter:0.00} mm stone overhangs its {length:0.00} x {width:0.00} mm link."));
                break;
            }
            case BraceletStyle.Chain:
            {
                // Alternating long and short links keep a cable chain from collapsing into a straight wire.
                var oval = SettingMeshPrimitives.TorusArc(
                    length * 0.5d - thickness * 0.5d, thickness * 0.5d, 0d, Math.PI * 2d, 20, 8);
                parts.Add(new WristwearPart(WristwearPartKind.Link, "cable link", componentId, oval));
                issues.Add(OrnamentIssues.Warning("wristwear.bracelet.chain_alternating",
                    "Alternate links are tilted 45 degrees so the chain articulates; without the tilt the links " +
                    "lie in one plane and the bracelet will not bend around a wrist."));
                break;
            }
            default:
            {
                var body = SettingMeshPrimitives.Extrude(Plate(length, width), -thickness * 0.5d,
                    thickness * 0.5d);
                parts.Add(new WristwearPart(WristwearPartKind.Link, "link plate", componentId, body));
                break;
            }
        }

        foreach (var part in parts)
        {
            if (!part.Mesh.IsClosedManifold())
                throw new DomainValidationException($"Link part '{part.Label}' is not a closed manifold.");
        }
        return parts.AsReadOnly();
    }
    /// <summary>A rectangle outline centred on the origin, wound counter-clockwise for extrusion.</summary>
    private static IReadOnlyList<OutlinePoint> Plate(double length, double width) => new[]
    {
        new OutlinePoint(-length * 0.5d, -width * 0.5d),
        new OutlinePoint(length * 0.5d, -width * 0.5d),
        new OutlinePoint(length * 0.5d, width * 0.5d),
        new OutlinePoint(-length * 0.5d, width * 0.5d)
    };


}
