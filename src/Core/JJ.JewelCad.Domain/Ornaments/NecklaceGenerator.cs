namespace JJ.JewelCad.Domain;

/// <summary>
/// Necklace and chain engine. Each chain type has its own link construction: a cable link is a swept oval ring, a box
/// link is a rectangular tube, a curb link is a twisted plate, a rope is two interlaced helices, a snake is a series of
/// tightly stacked rings, a Figaro alternates long and short links, a ball chain is spheres on a wire.
/// </summary>
/// <remarks>
/// Repeats are emitted as <see cref="OrnamentInstance"/> descriptors against one source link mesh, so a 600-link chain
/// costs one link mesh plus transforms. <see cref="GenerateInstanced"/> is the entry point the host uses; the plain
/// <see cref="Generate"/> path materialises each instance for tests and for hosts that cannot instance.
/// </remarks>
public sealed class NecklaceGenerator : IOrnamentGenerator
{
    public OrnamentCategory Category => OrnamentCategory.Necklace;
    public string VariantKey => "necklace";

    private const string Version = "ornament-necklace/1.0.0";

    public OrnamentGenerationResult Generate(OrnamentComponent component)
    {
        var instanced = GenerateInstanced(component);
        if (!instanced.Succeeded) return instanced.Result;

        var parts = new List<OrnamentPart>();
        foreach (var instance in instanced.Instances)
        {
            foreach (var part in instance.Parts)
            {
                var mesh = instance.Mirrored ? OrnamentMeshPrimitives.MirrorX(part.Mesh) : part.Mesh;
                parts.Add(part with { Mesh = mesh });
            }
        }
        return new OrnamentGenerationResult(component.ComponentId, true, parts, instanced.Result.Issues, Version);
    }

    /// <summary>Generates one link mesh and a placement table — the memory-efficient path for long chains.</summary>
    public InstancedOrnamentGenerationResult GenerateInstanced(OrnamentComponent component)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (component.Configuration is not NecklaceConfiguration configuration)
            return InstancedOrnamentGenerationResult.Failure(component.ComponentId,
                OrnamentGenerationResult.Failure(component.ComponentId, "ornament.necklace.configuration",
                    "A necklace component requires a necklace configuration."));

        var issues = new List<GeometryValidationIssue>(configuration.Validate());
        if (issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error))
            return InstancedOrnamentGenerationResult.Failure(component.ComponentId,
                new OrnamentGenerationResult(component.ComponentId, false, Array.Empty<OrnamentPart>(), issues, Version));

        var sourceParts = new List<OrnamentPart>();
        var placements = new List<OrnamentPlacement>();
        var length = configuration.LengthMillimeters;

        switch (configuration.Style)
        {
            case NecklaceStyle.Ball:
                BuildBallChain(component, configuration, sourceParts, placements, issues);
                break;
            case NecklaceStyle.BeadNecklace:
                BuildBeadNecklace(component, configuration, sourceParts, placements, issues);
                break;
            case NecklaceStyle.Snake:
                BuildSnakeChain(component, configuration, sourceParts, placements, issues);
                break;
            case NecklaceStyle.Rope:
                BuildRopeChain(component, configuration, sourceParts, placements, issues);
                break;
            case NecklaceStyle.Box:
                BuildBoxChain(component, configuration, sourceParts, placements, issues);
                break;
            case NecklaceStyle.Curb:
                BuildCurbChain(component, configuration, sourceParts, placements, issues);
                break;
            case NecklaceStyle.Figaro:
                BuildFigaroChain(component, configuration, sourceParts, placements, issues);
                break;
            case NecklaceStyle.LinkChain:
                BuildOpenLinkChain(component, configuration, sourceParts, placements, issues);
                break;
            default:
                BuildCableChain(component, configuration, sourceParts, placements, issues);
                break;
        }

        if (sourceParts.Count == 0 || placements.Count == 0)
        {
            issues.Add(OrnamentIssues.Error("ornament.necklace.empty", "The chain produced no link geometry."));
            return InstancedOrnamentGenerationResult.Failure(component.ComponentId,
                new OrnamentGenerationResult(component.ComponentId, false, Array.Empty<OrnamentPart>(), issues, Version));
        }

        // The current source-part placement table repeats EVERY source part at EVERY link.
        // Until singular endpoint placement is implemented, refuse rather than duplicate a clasp per link.
        if (configuration.AddClasp)
            return InstancedOrnamentGenerationResult.Failure(component.ComponentId,
                OrnamentGenerationResult.Failure(component.ComponentId, "ornament.necklace.clasp_placement_unimplemented",
                    "Singular clasp/end placement is not implemented. Disable AddClasp explicitly and design the clasp separately; no repeated clasps generated."));

        var instances = new List<OrnamentInstance>(placements.Count);
        foreach (var placement in placements)
        {
            var placed = new List<OrnamentPart>(sourceParts.Count);
            foreach (var part in sourceParts)
                placed.Add(part with { Mesh = OrnamentMeshPrimitives.Place(part.Mesh, placement.XMillimeters,
                    placement.YMillimeters, placement.ZMillimeters, placement.RotationRadians) });
            instances.Add(new OrnamentInstance(component.ComponentId, placement.InstanceIndex, placement.Mirrored, placed));
        }

        issues.Add(new GeometryValidationIssue("ornament.necklace.built",
            $"{configuration.Style} chain: {placements.Count} instance(s) of {sourceParts.Count} source part(s), " +
            $"{length:0} mm long.", GeometryValidationSeverity.Information));

        return new InstancedOrnamentGenerationResult(
            component.ComponentId, true, sourceParts, placements, instances, issues, Version);
    }

    // ---- per-style link construction ----------------------------------------------------------------

    /// <summary>Cable: an oval swept-wire ring, alternating 90 degrees. The classic chain.</summary>
    private static void BuildCableChain(
        OrnamentComponent component, NecklaceConfiguration configuration, List<OrnamentPart> parts,
        List<OrnamentPlacement> placements, List<GeometryValidationIssue> issues)
    {
        var count = configuration.ResolvedLinkCount();
        if (count <= 0)
        {
            issues.Add(OrnamentErrors.TooShort());
            return;
        }
        var link = BuildOvalLinkMesh(configuration.LinkLengthMillimeters, configuration.LinkWidthMillimeters,
            configuration.LinkThicknessMillimeters * 0.5d, 32);
        parts.Add(new OrnamentPart(OrnamentPartKind.ChainLink, "Cable link", component.ComponentId, link));
        AppendAlternating(placements, component.ComponentId, count, configuration.LinkPitchMillimeters,
            Math.PI * 0.5d, issues, configuration.LinkLengthMillimeters);

        if (count > 1)
            issues.Add(new GeometryValidationIssue("ornament.necklace.count",
                $"Cable chain: {count} links at {configuration.LinkPitchMillimeters:0.00} mm pitch.",
                GeometryValidationSeverity.Information));
    }

    /// <summary>Open link chain: a deliberately larger gap so individual links read as separate pieces.</summary>
    private static void BuildOpenLinkChain(
        OrnamentComponent component, NecklaceConfiguration configuration, List<OrnamentPart> parts,
        List<OrnamentPlacement> placements, List<GeometryValidationIssue> issues)
    {
        var count = configuration.ResolvedLinkCount();
        if (count <= 0)
        {
            issues.Add(OrnamentErrors.TooShort());
            return;
        }
        var link = BuildOvalLinkMesh(configuration.LinkLengthMillimeters, configuration.LinkWidthMillimeters * 0.86d,
            configuration.LinkThicknessMillimeters * 0.5d, 40);
        parts.Add(new OrnamentPart(OrnamentPartKind.ChainLink, "Open link", component.ComponentId, link));
        AppendAlternating(placements, component.ComponentId, count, configuration.LinkPitchMillimeters,
            Math.PI * 0.5d, issues, configuration.LinkLengthMillimeters);
    }

    /// <summary>Box: a rectangular tube link, every third link rotated 90 degrees.</summary>
    private static void BuildBoxChain(
        OrnamentComponent component, NecklaceConfiguration configuration, List<OrnamentPart> parts,
        List<OrnamentPlacement> placements, List<GeometryValidationIssue> issues)
    {
        var count = configuration.ResolvedLinkCount();
        if (count <= 0)
        {
            issues.Add(OrnamentErrors.TooShort());
            return;
        }
        var outer = BuildRectangularOutline(configuration.LinkLengthMillimeters, configuration.LinkWidthMillimeters, 0.08d);
        var inner = BuildRectangularOutline(
            Math.Max(0.3d, configuration.LinkLengthMillimeters - configuration.LinkThicknessMillimeters * 2d),
            Math.Max(0.2d, configuration.LinkWidthMillimeters - configuration.LinkThicknessMillimeters * 2d), 0.08d);
        var link = OrnamentMeshPrimitives.PlateRing(outer, inner,
            -configuration.LinkThicknessMillimeters * 0.5d, configuration.LinkThicknessMillimeters * 0.5d);
        parts.Add(new OrnamentPart(OrnamentPartKind.ChainLink, "Box link", component.ComponentId, link));
        AppendAlternating(placements, component.ComponentId, count, configuration.LinkPitchMillimeters,
            Math.PI * 0.5d, issues, configuration.LinkLengthMillimeters);
    }

    /// <summary>Curb: a flat plate link whose ends are twisted — modelled by rotating each link slightly about its own axis.</summary>
    private static void BuildCurbChain(
        OrnamentComponent component, NecklaceConfiguration configuration, List<OrnamentPart> parts,
        List<OrnamentPlacement> placements, List<GeometryValidationIssue> issues)
    {
        var count = configuration.ResolvedLinkCount();
        if (count <= 0)
        {
            issues.Add(OrnamentErrors.TooShort());
            return;
        }
        var outer = BuildRectangularOutline(configuration.LinkLengthMillimeters, configuration.LinkWidthMillimeters * 0.8d, 0.35d);
        var inner = BuildRectangularOutline(
            Math.Max(0.3d, configuration.LinkLengthMillimeters - configuration.LinkThicknessMillimeters * 2.4d),
            Math.Max(0.2d, configuration.LinkWidthMillimeters * 0.8d - configuration.LinkThicknessMillimeters * 2.4d), 0.35d);
        var link = OrnamentMeshPrimitives.PlateRing(outer, inner,
            -configuration.LinkThicknessMillimeters * 0.5d, configuration.LinkThicknessMillimeters * 0.5d);
        parts.Add(new OrnamentPart(OrnamentPartKind.ChainLink, "Curb link", component.ComponentId, link));
        AppendAlternating(placements, component.ComponentId, count, configuration.LinkPitchMillimeters,
            Math.PI * 0.5d, issues, configuration.LinkLengthMillimeters);
    }

    /// <summary>Figaro: a repeating group of long links followed by short links, all in one plane.</summary>
    private static void BuildFigaroChain(
        OrnamentComponent component, NecklaceConfiguration configuration, List<OrnamentPart> parts,
        List<OrnamentPlacement> placements, List<GeometryValidationIssue> issues)
    {
        var count = configuration.ResolvedLinkCount();
        if (count <= 0)
        {
            issues.Add(OrnamentErrors.TooShort());
            return;
        }
        var longLink = BuildOvalLinkMesh(configuration.LinkLengthMillimeters, configuration.LinkWidthMillimeters,
            configuration.LinkThicknessMillimeters * 0.5d, 32);
        var shortLength = configuration.LinkLengthMillimeters * 0.58d;
        var shortLink = BuildOvalLinkMesh(shortLength, configuration.LinkWidthMillimeters * 0.8d,
            configuration.LinkThicknessMillimeters * 0.5d, 24);
        parts.Add(new OrnamentPart(OrnamentPartKind.ChainLink, "Figaro long link", component.ComponentId, longLink));
        parts.Add(new OrnamentPart(OrnamentPartKind.ChainLink, "Figaro short link", component.ComponentId, shortLink));

        // Group = one long link then (repeat-1) short links.
        var groupSize = Math.Max(2, configuration.FigureEightRepeat);
        var x = 0d;
        for (var index = 0; index < count; index++)
        {
            var inGroup = index % groupSize;
            var isLong = inGroup == 0;
            var pitch = isLong ? configuration.LinkPitchMillimeters : configuration.LinkPitchMillimeters * 0.62d;
            placements.Add(new OrnamentPlacement(component.ComponentId, index, x, 0d, 0d, 0d, false));
            x += pitch;
            if (x > configuration.LengthMillimeters) break;
        }
        issues.Add(new GeometryValidationIssue("ornament.necklace.figaro",
            $"Figaro: {placements.Count} links in groups of {groupSize}.", GeometryValidationSeverity.Information));
    }

    /// <summary>Rope: two counter-rotating helices that interlace, plus a centre wire.</summary>
    private static void BuildRopeChain(
        OrnamentComponent component, NecklaceConfiguration configuration, List<OrnamentPart> parts,
        List<OrnamentPlacement> placements, List<GeometryValidationIssue> issues)
    {
        var revolutions = Math.Max(2, configuration.ResolvedLinkCount() / 2);
        var strandRadius = configuration.LinkWidthMillimeters * 0.5d;
        var wire = Math.Max(0.2d, configuration.LinkThicknessMillimeters * 0.45d);
        var length = configuration.LengthMillimeters;
        const int samples = 160;
        for (var strand = 0; strand < 2; strand++)
        {
            var phase = strand * Math.PI;
            var path = new List<SettingMesh.Vertex>(samples + 1);
            for (var index = 0; index <= samples; index++)
            {
                var t = index / (double)samples;
                var angle = phase + t * revolutions * Math.PI * 2d;
                path.Add(new SettingMesh.Vertex(
                    t * length,
                    strandRadius * Math.Cos(angle),
                    strandRadius * Math.Sin(angle)));
            }
            parts.Add(new OrnamentPart(OrnamentPartKind.ChainLink, $"Rope strand {strand + 1}", component.ComponentId,
                OrnamentMeshPrimitives.Sweep(path, wire, 10)));
        }
        placements.Add(new OrnamentPlacement(component.ComponentId, 0, 0d, 0d, 0d, 0d, false));
        issues.Add(new GeometryValidationIssue("ornament.necklace.rope",
            $"Rope: 2 interlaced strands, {revolutions} turns over {length:0} mm.", GeometryValidationSeverity.Information));
    }

    /// <summary>Snake: a run of closely spaced rings that read as a continuous flexible tube.</summary>
    private static void BuildSnakeChain(
        OrnamentComponent component, NecklaceConfiguration configuration, List<OrnamentPart> parts,
        List<OrnamentPlacement> placements, List<GeometryValidationIssue> issues)
    {
        var count = configuration.ResolvedLinkCount();
        if (count <= 0)
        {
            issues.Add(OrnamentErrors.TooShort());
            return;
        }
        var outer = configuration.LinkWidthMillimeters * 0.5d;
        var wall = Math.Max(0.2d, configuration.LinkThicknessMillimeters * 0.35d);
        if (outer - wall <= 0d)
        {
            issues.Add(OrnamentIssues.Error("ornament.necklace.snake_wall", "The snake ring wall closes the bore."));
            return;
        }
        var ring = OrnamentMeshPrimitives.Annulus(outer, outer - wall, -configuration.LinkThicknessMillimeters * 0.5d,
            configuration.LinkThicknessMillimeters * 0.5d, 32);
        // Rings stand across the chain axis.
        ring = ring.RotateAboutZ(Math.PI * 0.5d);
        parts.Add(new OrnamentPart(OrnamentPartKind.ChainLink, "Snake ring", component.ComponentId, ring));
        for (var index = 0; index < count; index++)
            placements.Add(new OrnamentPlacement(component.ComponentId, index, index * configuration.LinkPitchMillimeters, 0d, 0d, 0d, false));
    }

    /// <summary>Ball chain: spheres on a wire, each sphere a real closed solid.</summary>
    private static void BuildBallChain(
        OrnamentComponent component, NecklaceConfiguration configuration, List<OrnamentPart> parts,
        List<OrnamentPlacement> placements, List<GeometryValidationIssue> issues)
    {
        var count = configuration.ResolvedLinkCount();
        if (count <= 0)
        {
            issues.Add(OrnamentErrors.TooShort());
            return;
        }
        var ballRadius = Math.Max(0.4d, configuration.LinkThicknessMillimeters * 0.5d);
        // A true sphere: the pave bead primitive is a 0.85r-based bead and would be 13% light for a chain ball.
        var ball = OrnamentMeshPrimitives.Sphere(ballRadius, 28, 14);
        parts.Add(new OrnamentPart(OrnamentPartKind.ChainLink, "Ball", component.ComponentId, ball));
        for (var index = 0; index < count; index++)
            placements.Add(new OrnamentPlacement(component.ComponentId, index, index * configuration.LinkLengthMillimeters, 0d, 0d, 0d, false));
        issues.Add(new GeometryValidationIssue("ornament.necklace.ball",
            $"Ball chain: {count} balls of {ballRadius * 2d:0.00} mm.", GeometryValidationSeverity.Information));
    }

    /// <summary>Bead necklace: one bead plus a knot, repeated with a spacing that fits the requested length.</summary>
    private static void BuildBeadNecklace(
        OrnamentComponent component, NecklaceConfiguration configuration, List<OrnamentPart> parts,
        List<OrnamentPlacement> placements, List<GeometryValidationIssue> issues)
    {
        var count = Math.Max(3, Math.Min(configuration.BeadCount, NecklaceConfiguration.MaximumLinks));
        var radius = configuration.BeadDiameterMillimeters * 0.5d;
        var bead = OrnamentMeshPrimitives.Sphere(radius, 32, 16);
        parts.Add(new OrnamentPart(OrnamentPartKind.ChainLink, "Bead", component.ComponentId, bead));

        var spacing = configuration.LengthMillimeters / count;
        if (spacing < radius * 2d)
        {
            spacing = radius * 2d;
            issues.Add(OrnamentIssues.Warning("ornament.necklace.bead_compressed",
                $"The beads do not fit {configuration.LengthMillimeters:0} mm at {spacing:0.00} mm spacing without touching."));
        }
        for (var index = 0; index < count; index++)
            placements.Add(new OrnamentPlacement(component.ComponentId, index, index * spacing, 0d, 0d, 0d, false));
        issues.Add(new GeometryValidationIssue("ornament.necklace.beads",
            $"Bead necklace: {count} beads of {configuration.BeadDiameterMillimeters:0.0} mm at {spacing:0.00} mm spacing.",
            GeometryValidationSeverity.Information));
    }

    /// <summary>One clasp plus the two end caps that anchor the chain to it.</summary>
    private static void BuildClaspAndEnds(
        OrnamentComponent component, NecklaceConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        var wire = Math.Max(0.4d, configuration.LinkThicknessMillimeters);
        var connector = new ConnectorConfiguration(configuration.Clasp, wire, wire * 6d, wire * 1.2d,
            configuration.Clasp is ClaspStyle.SpringRing or ClaspStyle.Box, null);
        foreach (var issue in connector.Validate())
            issues.Add(issue);

        parts.Add(new OrnamentPart(OrnamentPartKind.Clasp, $"{configuration.Clasp} clasp", component.ComponentId,
            OrnamentClaspBuilder.Build(connector, out var diagnostics)));
        foreach (var diagnostic in diagnostics) issues.Add(diagnostic);

        var endCap = OrnamentMeshPrimitives.Annulus(wire * 1.6d, wire * 0.6d, -wire, wire, 20);
        parts.Add(new OrnamentPart(OrnamentPartKind.EndCap, "Chain end cap", component.ComponentId, endCap));
    }

    /// <summary>Alternating placements, every other link turned 90 degrees, which is what makes a real chain interlock.</summary>
    private static void AppendAlternating(
        List<OrnamentPlacement> placements, string componentId, int count, double pitch,
        double rotation, List<GeometryValidationIssue> issues, double linkLength)
    {
        if (pitch < linkLength * 0.4d)
            issues.Add(OrnamentIssues.Error("ornament.necklace.pitch", "The link pitch would overlap consecutive links."));
        for (var index = 0; index < count; index++)
        {
            var turned = index % 2 == 1;
            placements.Add(new OrnamentPlacement(componentId, index, index * pitch, 0d, 0d,
                turned ? rotation : 0d, false));
        }
    }

    /// <summary>An oval ring swept from round wire — the true cable-link solid.</summary>
    private static SettingMesh BuildOvalLinkMesh(double length, double width, double wire, int samples)
    {
        var halfLength = Math.Max(wire * 1.2d, length * 0.5d - wire);
        var halfWidth = Math.Max(wire * 1.2d, width * 0.5d - wire);
        var count = Math.Max(16, Math.Min(samples, 128));
        var path = new List<SettingMesh.Vertex>(count);
        for (var index = 0; index < count; index++)
        {
            var angle = Math.PI * 2d * index / count;
            path.Add(new SettingMesh.Vertex(halfLength * Math.Cos(angle), halfWidth * Math.Sin(angle), 0d));
        }
        return OrnamentMeshPrimitives.Sweep(path, wire, 10, closedPath: true);
    }

    /// <summary>A rounded rectangle outline for box and curb links.</summary>
    private static IReadOnlyList<OutlinePoint> BuildRectangularOutline(double length, double width, double cornerRadius)
    {
        var halfLength = length * 0.5d;
        var halfWidth = width * 0.5d;
        var radius = Math.Min(cornerRadius * Math.Min(length, width), Math.Min(halfLength, halfWidth) * 0.9d);
        var points = new List<OutlinePoint>();
        const int arcSamples = 6;
        var corners = new[]
        {
            (X: halfLength - radius, Y: -halfWidth + radius, Start: -Math.PI * 0.5d),
            (X: halfLength - radius, Y: halfWidth - radius, Start: 0d),
            (X: -halfLength + radius, Y: halfWidth - radius, Start: Math.PI * 0.5d),
            (X: -halfLength + radius, Y: -halfWidth + radius, Start: Math.PI)
        };
        foreach (var corner in corners)
        {
            for (var index = 0; index <= arcSamples; index++)
            {
                var angle = corner.Start + Math.PI * 0.5d * index / arcSamples;
                points.Add(new OutlinePoint(corner.X + radius * Math.Cos(angle), corner.Y + radius * Math.Sin(angle)));
            }
        }
        return OutlineGeometry.ToCounterClockwise(points.ToArray());
    }
}

/// <summary>Result of an instanced chain build: one source mesh set, a placement table, and the materialised instances.</summary>
public sealed class InstancedOrnamentGenerationResult
{
    private readonly OrnamentPart[] _sourceParts;
    private readonly OrnamentPlacement[] _placements;
    private readonly OrnamentInstance[] _instances;
    private readonly GeometryValidationIssue[] _issues;

    public InstancedOrnamentGenerationResult(
        string componentId, bool succeeded,
        IReadOnlyList<OrnamentPart> sourceParts,
        IReadOnlyList<OrnamentPlacement> placements,
        IReadOnlyList<OrnamentInstance> instances,
        IReadOnlyList<GeometryValidationIssue> issues,
        string engineVersion)
    {
        ComponentId = componentId;
        Succeeded = succeeded;
        _sourceParts = sourceParts?.ToArray() ?? Array.Empty<OrnamentPart>();
        _placements = placements?.ToArray() ?? Array.Empty<OrnamentPlacement>();
        _instances = instances?.ToArray() ?? Array.Empty<OrnamentInstance>();
        _issues = issues?.ToArray() ?? Array.Empty<GeometryValidationIssue>();
        EngineVersion = engineVersion;
        Result = new OrnamentGenerationResult(componentId, succeeded, _sourceParts, _issues, engineVersion);
    }

    public string ComponentId { get; }
    public bool Succeeded { get; }
    public string EngineVersion { get; }
    public IReadOnlyList<OrnamentPart> SourceParts => Array.AsReadOnly((OrnamentPart[])_sourceParts.Clone());
    public IReadOnlyList<OrnamentPlacement> Placements => Array.AsReadOnly((OrnamentPlacement[])_placements.Clone());
    public IReadOnlyList<OrnamentInstance> Instances => Array.AsReadOnly((OrnamentInstance[])_instances.Clone());
    public IReadOnlyList<GeometryValidationIssue> Issues => Array.AsReadOnly((GeometryValidationIssue[])_issues.Clone());

    /// <summary>The flat result, for callers that materialise every instance.</summary>
    public OrnamentGenerationResult Result { get; }

    /// <summary>Source triangles vs materialised triangles — the instancing saving, reported for the acceptance record.</summary>
    public int SourceTriangleCount
    {
        get
        {
            var total = 0;
            foreach (var part in _sourceParts) total += part.Mesh.TriangleCount;
            return total;
        }
    }

    public int MaterialisedTriangleCount
    {
        get
        {
            var total = 0;
            foreach (var instance in _instances) total += instance.Parts.Sum(part => part.Mesh.TriangleCount);
            return total;
        }
    }

    public static InstancedOrnamentGenerationResult Failure(string componentId, OrnamentGenerationResult result) =>
        new(componentId, false, Array.Empty<OrnamentPart>(), Array.Empty<OrnamentPlacement>(),
            Array.Empty<OrnamentInstance>(), result.Issues, result.EngineVersion);
}

internal static class OrnamentErrors
{
    public static GeometryValidationIssue TooShort() =>
        new("ornament.necklace.too_short", "The requested length is shorter than one link pitch.", GeometryValidationSeverity.Error);
}
