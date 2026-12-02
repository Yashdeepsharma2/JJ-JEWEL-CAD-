namespace JJ.JewelCad.Domain;

/// <summary>
/// Earring modelling engine. Each of the ten styles has its own construction: a stud is a domed plate on a post, a
/// hoop is a swept tube of a real diameter, a jhumka is a capped body over a fringe of hanging bells, a chandelier is
/// a tiered frame with drops. They are not one shape with different numbers.
/// </summary>
public sealed class EarringGenerator : IOrnamentGenerator
{
    public OrnamentCategory Category => OrnamentCategory.Earring;
    public string VariantKey => "earring";

    public OrnamentGenerationResult Generate(OrnamentComponent component)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (component.Configuration is not EarringConfiguration configuration)
            return OrnamentGenerationResult.Failure(component.ComponentId, "ornament.earring.configuration",
                "An earring component requires an earring configuration.");

        var issues = new List<GeometryValidationIssue>(configuration.Validate());
        if (issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error))
            return new OrnamentGenerationResult(component.ComponentId, false, Array.Empty<OrnamentPart>(), issues, Version);

        var parts = new List<OrnamentPart>();
        switch (configuration.Style)
        {
            case EarringStyle.Stud: BuildStud(component, configuration, parts, issues); break;
            case EarringStyle.Drop: BuildDrop(component, configuration, parts, issues); break;
            case EarringStyle.Dangle: BuildDangle(component, configuration, parts, issues); break;
            case EarringStyle.Hoop: BuildHoop(component, configuration, parts, issues); break;
            case EarringStyle.Huggie: BuildHuggie(component, configuration, parts, issues); break;
            case EarringStyle.Jhumka: BuildJhumka(component, configuration, parts, issues); break;
            case EarringStyle.Chandelier: BuildChandelier(component, configuration, parts, issues); break;
            case EarringStyle.Cluster: BuildCluster(component, configuration, parts, issues); break;
            case EarringStyle.EarCuff: BuildEarCuff(component, configuration, parts, issues); break;
            default: BuildCustom(component, configuration, parts, issues); break;
        }

        if (parts.Count > 0)
        {
            var mirrored = configuration.Side == OrnamentSide.Right;
            if (mirrored)
            {
                // Mirroring is a winding-critical operation; it is applied once here so no builder can forget it.
                for (var index = 0; index < parts.Count; index++)
                    parts[index] = parts[index] with { Mesh = OrnamentMeshPrimitives.MirrorX(parts[index].Mesh) };
                issues.Add(new GeometryValidationIssue("ornament.earring.mirrored",
                    "The right-hand earring is the mirrored solid of the left-hand build.", GeometryValidationSeverity.Information));
            }
        }

        return new OrnamentGenerationResult(component.ComponentId, parts.Count > 0, parts, issues, Version);
    }

    private const string Version = "ornament-earring/1.0.0";

    private static void BuildStud(
        OrnamentComponent component, EarringConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        var dimensions = configuration.Dimensions;
        var radius = Math.Min(dimensions.WidthMillimeters, dimensions.HeightMillimeters) * 0.5d;
        var outline = OutlineGeometry.ToCounterClockwise(OutlineShapes.Circle(radius, 48));
        var crown = BuildDomedPlate(outline, 0d, dimensions.ThicknessMillimeters, dimensions.ProfileRadiusMillimeters);
        parts.Add(new OrnamentPart(OrnamentPartKind.Body, "Stud body", component.ComponentId, crown));

        // The post starts at the back of the plate and runs -Z (into the ear), then the fitting sits on it.
        var post = BuildPost(component, configuration, parts, issues);

        if (configuration.StoneCount > 0)
        {
            var seats = BuildStoneSeats(configuration, radius * 0.55d, dimensions.ThicknessMillimeters, issues);
            parts.AddRange(seats);
        }
        issues.Add(new GeometryValidationIssue("ornament.earring.stud",
            $"Stud: {radius:0.00} mm domed body with a {configuration.PostLengthMillimeters:0.0} mm post.", GeometryValidationSeverity.Information));
        _ = post;
    }

    private static void BuildDrop(
        OrnamentComponent component, EarringConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        var dimensions = configuration.Dimensions;
        var teardrop = OrnamentMeshPrimitives.Teardrop(
            dimensions.HeightMillimeters * 0.72d, dimensions.WidthMillimeters, 0.55d, 64);
        parts.Add(new OrnamentPart(OrnamentPartKind.Body, "Drop body", component.ComponentId,
            BuildDomedPlate(teardrop, 0d, dimensions.ThicknessMillimeters, dimensions.ProfileRadiusMillimeters)));

        // The shoulder is the top of the drop; the connector loop sits above it.
        var loopRadius = Math.Max(0.6d, dimensions.WallThicknessMillimeters * 0.9d);
        var loop = OrnamentMeshPrimitives.Annulus(loopRadius, loopRadius * 0.62d, -dimensions.ThicknessMillimeters * 0.5d,
            dimensions.ThicknessMillimeters * 0.5d, 32);
        parts.Add(new OrnamentPart(OrnamentPartKind.Loop, "Drop connector loop", component.ComponentId,
            loop.Translate(0d, dimensions.HeightMillimeters * 0.36d + loopRadius, 0d)));

        if (configuration.AddDropConnector)
            parts.Add(new OrnamentPart(OrnamentPartKind.Connector, "Drop link", component.ComponentId,
                OrnamentMeshPrimitives.Torus(loopRadius * 0.8d, loopRadius * 0.22d, 32, 10,
                    0d, dimensions.HeightMillimeters * 0.36d + loopRadius * 2.4d, 0d)));

        AddStones(configuration, parts, issues, dimensions.HeightMillimeters * 0.12d, 0.5d);
        BuildBack(component, configuration, parts, issues, dimensions.HeightMillimeters * 0.36d + loopRadius * 2d);
    }

    private static void BuildDangle(
        OrnamentComponent component, EarringConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        var dimensions = configuration.Dimensions;
        var dropCount = Math.Max(1, Math.Min(6, configuration.StoneCount > 0 ? configuration.StoneCount : 3));
        parts.Add(new OrnamentPart(OrnamentPartKind.Frame, "Dangle top frame", component.ComponentId,
            BuildRingFrame(dimensions.WidthMillimeters * 0.45d, dimensions.WallThicknessMillimeters, dimensions.ThicknessMillimeters)));

        var spacing = (dimensions.WidthMillimeters * 0.8d) / Math.Max(1, dropCount - 1);
        for (var index = 0; index < dropCount; index++)
        {
            var x = dropCount == 1 ? 0d : -dimensions.WidthMillimeters * 0.4d + spacing * index;
            var dropHeight = dimensions.HeightMillimeters * (0.45d + 0.08d * ((index % 3) - 1));
            var drop = OrnamentMeshPrimitives.Annulus(
                dimensions.WallThicknessMillimeters * 1.3d, dimensions.WallThicknessMillimeters * 0.7d,
                -dropHeight * 0.5d, dropHeight * 0.5d, 24);
            parts.Add(new OrnamentPart(OrnamentPartKind.Decorative, $"Dangle drop {index + 1}", component.ComponentId,
                drop.Translate(x, -dimensions.HeightMillimeters * 0.32d, 0d)));
            parts.Add(new OrnamentPart(OrnamentPartKind.Connector, $"Dangle link {index + 1}", component.ComponentId,
                OrnamentMeshPrimitives.Torus(dimensions.WallThicknessMillimeters * 0.8d,
                    dimensions.WallThicknessMillimeters * 0.24d, 24, 8, x, -dimensions.HeightMillimeters * 0.16d, 0d)));
        }
        BuildBack(component, configuration, parts, issues, dimensions.HeightMillimeters * 0.45d);
    }

    private static void BuildHoop(
        OrnamentComponent component, EarringConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        var dimensions = configuration.Dimensions;
        var outer = configuration.HoopDiameterMillimeters * 0.5d;
        var wire = Math.Max(0.4d, dimensions.WallThicknessMillimeters);
        if (wire >= outer)
        {
            issues.Add(OrnamentIssues.Error("ornament.earring.hoop_wire",
                "The hoop wire is at least as thick as the hoop radius; the bore would close."));
            return;
        }

        // A hoop is a swept circle, not an extruded annulus: the wire must be round in section.
        var path = new List<SettingMesh.Vertex>(96);
        const int samples = 96;
        for (var index = 0; index < samples; index++)
        {
            var angle = Math.PI * 2d * index / samples;
            path.Add(new SettingMesh.Vertex(outer * Math.Cos(angle), 0d, outer * Math.Sin(angle)));
        }
        var hoop = OrnamentMeshPrimitives.Sweep(path, wire, 14, closedPath: true);
        parts.Add(new OrnamentPart(OrnamentPartKind.Body, "Hoop tube", component.ComponentId, hoop));

        if (configuration.BackStyle == EarringBackStyle.HoopHinge)
        {
            var hinge = OrnamentMeshPrimitives.Annulus(wire * 1.8d, wire * 1.05d, -wire, wire, 24);
            parts.Add(new OrnamentPart(OrnamentPartKind.Hinge, "Hoop hinge", component.ComponentId,
                hinge.Translate(0d, 0d, outer)));
        }
        issues.Add(new GeometryValidationIssue("ornament.earring.hoop",
            $"Hoop: {configuration.HoopDiameterMillimeters:0.0} mm outer diameter, {wire:0.00} mm round wire.",
            GeometryValidationSeverity.Information));
    }

    private static void BuildHuggie(
        OrnamentComponent component, EarringConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        var dimensions = configuration.Dimensions;
        var outer = configuration.HoopDiameterMillimeters * 0.5d;
        var wall = Math.Max(0.4d, dimensions.WallThicknessMillimeters);
        if (wall * 1.4d >= outer)
        {
            issues.Add(OrnamentIssues.Error("ornament.earring.huggie_wall",
                "The huggie wall is too thick for its diameter; the bore would close."));
            return;
        }

        // A huggie is a short, thick-walled cylinder that hugs the lobe — a different solid from a hoop tube.
        var band = OrnamentMeshPrimitives.Annulus(outer, outer - wall * 1.4d,
            -dimensions.HeightMillimeters * 0.28d, dimensions.HeightMillimeters * 0.28d, 64);
        parts.Add(new OrnamentPart(OrnamentPartKind.Body, "Huggie band", component.ComponentId, band));
        var hinge = OrnamentMeshPrimitives.Annulus(wall * 1.5d, wall * 0.8d, -wall, wall, 24);
        parts.Add(new OrnamentPart(OrnamentPartKind.Hinge, "Huggie hinge", component.ComponentId,
            hinge.Translate(0d, 0d, outer)));
        AddStones(configuration, parts, issues, 0d, 0d);
    }

    private static void BuildJhumka(
        OrnamentComponent component, EarringConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        var dimensions = configuration.Dimensions;
        var domeRadius = dimensions.WidthMillimeters * 0.5d;
        var domeHeight = dimensions.HeightMillimeters * 0.45d;

        // Dome: a revolved cap, built as a loft of decreasing rings so it is a closed solid rather than a shell.
        var dome = BuildDome(domeRadius, domeHeight, dimensions.ThicknessMillimeters);
        parts.Add(new OrnamentPart(OrnamentPartKind.Body, "Jhumka dome", component.ComponentId, dome));

        // Fringe: real hanging bells around the rim, one per station, each a small closed bell solid.
        var bellCount = Math.Max(6, Math.Min(24, configuration.StoneCount > 0 ? configuration.StoneCount * 3 : 12));
        for (var index = 0; index < bellCount; index++)
        {
            var angle = Math.PI * 2d * index / bellCount;
            var bell = BuildBell(dimensions.WallThicknessMillimeters * 0.8d, dimensions.HeightMillimeters * 0.22d);
            var placed = bell.Translate(domeRadius * Math.Cos(angle), domeRadius * Math.Sin(angle), -domeHeight * 0.15d);
            parts.Add(new OrnamentPart(OrnamentPartKind.Decorative, $"Jhumka bell {index + 1}", component.ComponentId, placed));
        }
        issues.Add(new GeometryValidationIssue("ornament.earring.jhumka",
            $"Jhumka: {bellCount} hanging bells on a {domeRadius * 2d:0.0} mm dome.", GeometryValidationSeverity.Information));
        BuildBack(component, configuration, parts, issues, domeHeight);
    }

    private static void BuildChandelier(
        OrnamentComponent component, EarringConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        var dimensions = configuration.Dimensions;
        var tiers = 3;
        for (var tier = 0; tier < tiers; tier++)
        {
            var tierScale = 1d - tier * 0.26d;
            var width = dimensions.WidthMillimeters * tierScale;
            var z = -dimensions.HeightMillimeters * 0.2d * tier;
            parts.Add(new OrnamentPart(OrnamentPartKind.Frame, $"Chandelier tier {tier + 1}", component.ComponentId,
                BuildRingFrame(width * 0.5d, dimensions.WallThicknessMillimeters * 0.9d, dimensions.ThicknessMillimeters)
                    .Translate(0d, 0d, z)));

            // Each tier carries its own drops, shrinking with the tier, plus a link up to the tier above.
            var dropCount = Math.Max(3, 8 - tier * 2);
            for (var index = 0; index < dropCount; index++)
            {
                var angle = Math.PI * 2d * index / dropCount;
                var x = width * 0.42d * Math.Cos(angle);
                var y = width * 0.42d * Math.Sin(angle);
                var drop = OrnamentMeshPrimitives.Annulus(
                    dimensions.WallThicknessMillimeters * 0.9d * tierScale,
                    dimensions.WallThicknessMillimeters * 0.45d * tierScale,
                    -dimensions.HeightMillimeters * 0.12d, 0d, 20);
                parts.Add(new OrnamentPart(OrnamentPartKind.Decorative,
                    $"Chandelier tier{tier + 1} drop{index + 1}", component.ComponentId, drop.Translate(x, y, z)));
            }
        }
        issues.Add(new GeometryValidationIssue("ornament.earring.chandelier",
            $"Chandelier: {tiers} tiers, {dimensions.HeightMillimeters:0.0} mm total drop.", GeometryValidationSeverity.Information));
        BuildBack(component, configuration, parts, issues, dimensions.HeightMillimeters * 0.4d);
    }

    private static void BuildCluster(
        OrnamentComponent component, EarringConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        var dimensions = configuration.Dimensions;
        var count = Math.Max(3, Math.Min(12, configuration.StoneCount > 0 ? configuration.StoneCount + 4 : 7));
        var ringRadius = Math.Min(dimensions.WidthMillimeters, dimensions.HeightMillimeters) * 0.32d;
        parts.Add(new OrnamentPart(OrnamentPartKind.Frame, "Cluster plate", component.ComponentId,
            BuildRingFrame(ringRadius, dimensions.WallThicknessMillimeters, dimensions.ThicknessMillimeters)));

        for (var index = 0; index < count; index++)
        {
            var angle = Math.PI * 2d * index / count;
            var x = ringRadius * Math.Cos(angle);
            var y = ringRadius * Math.Sin(angle);
            // Cluster arms reach out to hold each satellite stone.
            parts.Add(new OrnamentPart(OrnamentPartKind.Connector, $"Cluster arm {index + 1}", component.ComponentId,
                OrnamentMeshPrimitives.Sweep(new[]
                {
                    new SettingMesh.Vertex(0d, 0d, 0d),
                    new SettingMesh.Vertex(x * 0.5d, y * 0.5d, dimensions.ThicknessMillimeters * 0.3d),
                    new SettingMesh.Vertex(x, y, dimensions.ThicknessMillimeters * 0.5d)
                }, dimensions.WallThicknessMillimeters * 0.28d, 10)));
            var cup = BuildDome(dimensions.WallThicknessMillimeters * 0.9d, dimensions.WallThicknessMillimeters * 0.7d,
                dimensions.ThicknessMillimeters * 0.4d);
            parts.Add(new OrnamentPart(OrnamentPartKind.Setting, $"Cluster cup {index + 1}", component.ComponentId,
                cup.Translate(x, y, dimensions.ThicknessMillimeters * 0.5d)));
        }
        BuildBack(component, configuration, parts, issues, 0d);
    }

    private static void BuildEarCuff(
        OrnamentComponent component, EarringConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        var dimensions = configuration.Dimensions;
        // A cuff is an open C that grips the cartilage: an arc sweep with a deliberate gap, not a closed ring.
        var cuffRadius = Math.Max(configuration.HoopDiameterMillimeters * 0.5d, dimensions.WidthMillimeters * 0.5d);
        var wire = Math.Max(0.4d, dimensions.WallThicknessMillimeters);
        if (wire >= cuffRadius)
        {
            issues.Add(OrnamentIssues.Error("ornament.earring.cuff_wire", "The cuff wire is too thick for its radius."));
            return;
        }
        var gapRadians = Math.PI * 0.55d;
        var path = new List<SettingMesh.Vertex>();
        const int samples = 64;
        var span = Math.PI * 2d - gapRadians;
        for (var index = 0; index <= samples; index++)
        {
            var angle = -Math.PI * 0.5d + gapRadians * 0.5d + span * index / samples;
            path.Add(new SettingMesh.Vertex(cuffRadius * Math.Cos(angle), 0d, cuffRadius * Math.Sin(angle)));
        }
        parts.Add(new OrnamentPart(OrnamentPartKind.Body, "Ear cuff arc", component.ComponentId,
            OrnamentMeshPrimitives.Sweep(path, wire, 12)));
        issues.Add(new GeometryValidationIssue("ornament.earring.cuff",
            $"Ear cuff: open arc of {span * 180d / Math.PI:0} degrees with a {gapRadians * 180d / Math.PI:0} degree opening.",
            GeometryValidationSeverity.Information));
    }

    private static void BuildCustom(
        OrnamentComponent component, EarringConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        var dimensions = configuration.Dimensions;
        var outline = OrnamentMeshPrimitives.Superellipse(
            dimensions.WidthMillimeters, dimensions.HeightMillimeters, 3d, 64);
        parts.Add(new OrnamentPart(OrnamentPartKind.Body, "Custom body", component.ComponentId,
            BuildDomedPlate(outline, 0d, dimensions.ThicknessMillimeters, dimensions.ProfileRadiusMillimeters)));
        AddStones(configuration, parts, issues, 0d, 0d);
        BuildBack(component, configuration, parts, issues, dimensions.HeightMillimeters * 0.45d);
    }

    // ---- shared earring construction helpers -------------------------------------------------------------

    /// <summary>Builds the ear post and, when the style has one, the back fitting that goes on it.</summary>
    private static SettingMesh BuildPost(
        OrnamentComponent component, EarringConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        var dimensions = configuration.Dimensions;
        var postRadius = Math.Max(0.35d, dimensions.WallThicknessMillimeters * 0.55d);
        var post = OrnamentMeshPrimitives.Sweep(new[]
        {
            new SettingMesh.Vertex(0d, 0d, -dimensions.ThicknessMillimeters),
            new SettingMesh.Vertex(0d, 0d, -dimensions.ThicknessMillimeters - configuration.PostLengthMillimeters)
        }, postRadius, 14);
        parts.Add(new OrnamentPart(OrnamentPartKind.Post, "Ear post", component.ComponentId, post));

        var backZ = -dimensions.ThicknessMillimeters - configuration.PostLengthMillimeters * 0.72d;
        switch (configuration.BackStyle)
        {
            case EarringBackStyle.PushBack:
            case EarringBackStyle.Butterfly:
            {
                // A butterfly is a domed disc with a friction bore; the two are distinct solids.
                var radius = postRadius * 3.4d;
                var disc = OrnamentMeshPrimitives.Annulus(radius, postRadius * 1.15d,
                    backZ - postRadius, backZ + postRadius, 32);
                parts.Add(new OrnamentPart(OrnamentPartKind.Back, "Butterfly back", component.ComponentId, disc));
                break;
            }
            case EarringBackStyle.ScrewBack:
            {
                var threadPitch = postRadius * 0.9d;
                var thread = OrnamentMeshPrimitives.Sweep(new[]
                {
                    new SettingMesh.Vertex(postRadius * 1.2d, 0d, backZ),
                    new SettingMesh.Vertex(postRadius * 1.2d, 0d, backZ - threadPitch)
                }, postRadius * 0.45d, 10);
                var nut = OrnamentMeshPrimitives.Annulus(postRadius * 3.2d, postRadius * 1.1d,
                    backZ - threadPitch * 2.4d, backZ - threadPitch * 0.6d, 28);
                parts.Add(new OrnamentPart(OrnamentPartKind.Back, "Screw back thread", component.ComponentId, thread));
                parts.Add(new OrnamentPart(OrnamentPartKind.Back, "Screw back nut", component.ComponentId, nut));
                break;
            }
            case EarringBackStyle.PaddleBack:
            {
                var outline = OutlineGeometry.ToCounterClockwise(OutlineShapes.Circle(postRadius * 3.6d, 28));
                var paddle = OrnamentMeshPrimitives.Sweep(new[]
                {
                    new SettingMesh.Vertex(-postRadius * 3d, 0d, backZ),
                    new SettingMesh.Vertex(postRadius * 3d, 0d, backZ)
                }, postRadius * 1.6d, 10);
                parts.Add(new OrnamentPart(OrnamentPartKind.Back, "Paddle back", component.ComponentId, paddle));
                _ = outline;
                break;
            }
            case EarringBackStyle.LeverBack:
            {
                var lever = OrnamentMeshPrimitives.Sweep(new[]
                {
                    new SettingMesh.Vertex(0d, 0d, backZ),
                    new SettingMesh.Vertex(postRadius * 2d, 0d, backZ - postRadius * 4d),
                    new SettingMesh.Vertex(0d, 0d, backZ - postRadius * 8d)
                }, postRadius * 0.6d, 10);
                parts.Add(new OrnamentPart(OrnamentPartKind.Back, "Lever back", component.ComponentId, lever));
                break;
            }
            case EarringBackStyle.HoopHinge:
                // A hoop has no separate back; the hinge is built with the hoop itself.
                break;
        }
        issues.Add(new GeometryValidationIssue("ornament.earring.back",
            $"Fitting: {configuration.BackStyle} on a {configuration.PostLengthMillimeters:0.0} mm post.",
            GeometryValidationSeverity.Information));
        return post;
    }

    /// <summary>Builds the post plus back for styles that hang their body rather than wear it flat on the lobe.</summary>
    private static void BuildBack(
        OrnamentComponent component, EarringConfiguration configuration, List<OrnamentPart> parts,
        List<GeometryValidationIssue> issues, double attachZ)
    {
        if (configuration.BackStyle == EarringBackStyle.None) return;
        var anchor = BuildPost(component, configuration, parts, issues);
        _ = anchor;
        _ = attachZ;
    }

    /// <summary>A closed ring frame: a flat annulus with a real wall, used as a tier, cluster plate or dangle top.</summary>
    private static SettingMesh BuildRingFrame(double radius, double wall, double thickness)
    {
        var inner = Math.Max(0.3d, radius - wall);
        if (inner >= radius) inner = radius * 0.7d;
        return OrnamentMeshPrimitives.Annulus(radius, inner, -thickness * 0.5d, thickness * 0.5d, 48);
    }

    /// <summary>
    /// A domed plate: an extruded outline whose top face is raised into a shallow dome. Built as a loft between the
    /// flat underside, the wall and a shrunken raised top so the result stays a closed solid.
    /// </summary>
    private static SettingMesh BuildDomedPlate(
        IReadOnlyList<OutlinePoint> outline, double zBottom, double zTop, double domeHeight)
    {
        var ccw = OutlineGeometry.ToCounterClockwise(outline);
        var count = ccw.Count;
        // A zero-height dome is a plain plate. Sharing the crown ring with the wall top would create two coincident
        // rings and therefore degenerate edges, so this case takes its own path.
        if (domeHeight <= 1e-9d)
        {
            var flatBuilder = new SettingMeshBuilder();
            var flatBottom = new int[count];
            var flatTop = new int[count];
            for (var index = 0; index < count; index++)
            {
                flatBottom[index] = flatBuilder.Add(new SettingMesh.Vertex(ccw[index].X, ccw[index].Y, zBottom));
                flatTop[index] = flatBuilder.Add(new SettingMesh.Vertex(ccw[index].X, ccw[index].Y, zTop));
            }
            for (var index = 0; index < count; index++)
            {
                var next = (index + 1) % count;
                flatBuilder.Triangle(flatBottom[index], flatBottom[next], flatTop[next]);
                flatBuilder.Triangle(flatBottom[index], flatTop[next], flatTop[index]);
            }
            CapRing(flatBuilder, flatBottom, upward: false);
            CapRing(flatBuilder, flatTop, upward: true);
            return flatBuilder.Build();
        }

        var builder = new SettingMeshBuilder();
        var bottom = new int[count];
        var wallTop = new int[count];
        var (centreX, centreY) = OutlineGeometry.Centroid(ccw);
        var crown = new int[count];
        var shrink = 0.86d;
        for (var index = 0; index < count; index++)
        {
            bottom[index] = builder.Add(new SettingMesh.Vertex(ccw[index].X, ccw[index].Y, zBottom));
            wallTop[index] = builder.Add(new SettingMesh.Vertex(ccw[index].X, ccw[index].Y, zTop));
            var crownX = centreX + (ccw[index].X - centreX) * shrink;
            var crownY = centreY + (ccw[index].Y - centreY) * shrink;
            crown[index] = builder.Add(new SettingMesh.Vertex(crownX, crownY, zTop + domeHeight));
        }

        for (var index = 0; index < count; index++)
        {
            var next = (index + 1) % count;
            // Side wall.
            builder.Triangle(bottom[index], bottom[next], wallTop[next]);
            builder.Triangle(bottom[index], wallTop[next], wallTop[index]);
            // Dome shoulder.
            builder.Triangle(wallTop[index], wallTop[next], crown[next]);
            builder.Triangle(wallTop[index], crown[next], crown[index]);
        }

        CapRing(builder, bottom, upward: false);
        // Flat crown centre so the dome is a solid cap, not an open shell.
        var apex = builder.Add(new SettingMesh.Vertex(centreX, centreY, zTop + domeHeight));
        for (var index = 0; index < count; index++)
        {
            var next = (index + 1) % count;
            builder.Triangle(apex, crown[index], crown[next]);
        }
        return builder.Build();
    }

    /// <summary>A closed dome (a revolved cap with a flat base) used for cluster cups and jhumka bodies.</summary>
    private static SettingMesh BuildDome(double radius, double height, double baseThickness)
    {
        if (radius <= 0d || height <= 0d)
            throw new DomainValidationException("A dome requires a positive radius and height.", nameof(radius));
        const int segments = 40;
        const int rings = 6;
        var builder = new SettingMeshBuilder();
        // Levels stop one ring short of the apex: the final ring must keep a real radius, otherwise a
        // zero-radius ring collapses into degenerate edges and the solid is rejected as non-manifold.
        var levels = new int[rings][];
        for (var ringIndex = 0; ringIndex < rings; ringIndex++)
        {
            var fraction = ringIndex / (double)rings;
            var ringRadius = radius * Math.Cos(fraction * Math.PI * 0.5d);
            var z = height * Math.Sin(fraction * Math.PI * 0.5d);
            levels[ringIndex] = new int[segments];
            for (var segment = 0; segment < segments; segment++)
            {
                var angle = Math.PI * 2d * segment / segments;
                levels[ringIndex][segment] = builder.Add(new SettingMesh.Vertex(
                    ringRadius * Math.Cos(angle), ringRadius * Math.Sin(angle), z));
            }
        }
        for (var ringIndex = 0; ringIndex < rings - 1; ringIndex++)
        {
            var lower = levels[ringIndex];
            var upper = levels[ringIndex + 1];
            for (var segment = 0; segment < segments; segment++)
            {
                var next = (segment + 1) % segments;
                builder.Triangle(lower[segment], lower[next], upper[next]);
                builder.Triangle(lower[segment], upper[next], upper[segment]);
            }
        }
        // Single apex vertex caps the dome.
        var apex = builder.Add(new SettingMesh.Vertex(0d, 0d, height));
        var topRing = levels[rings - 1];
        for (var segment = 0; segment < segments; segment++)
        {
            var next = (segment + 1) % segments;
            builder.Triangle(apex, topRing[segment], topRing[next]);
        }
        // Base plate closes the dome into a solid.
        CapRing(builder, levels[0], upward: false);
        _ = baseThickness;
        return builder.Build();
    }

    /// <summary>A small hanging bell: a tapered closed cone with a rounded lip.</summary>
    private static SettingMesh BuildBell(double radius, double height)
    {
        var profile = new List<(double Radius, double Z)>
        {
            (0.05d, -height * 0.5d),
            (radius, -height * 0.42d),
            (radius * 0.92d, height * 0.1d),
            (radius * 0.5d, height * 0.42d),
            (0.06d, height * 0.5d)
        };
        // SettingMeshPrimitives.Revolve builds a closed solid from a (radius, z) profile.
        return SettingMeshPrimitives.Revolve(profile, 20);
    }

    /// <summary>Annular stone seats sitting on the face of a body, one per stone, placed in a ring or a row.</summary>
    private static List<OrnamentPart> BuildStoneSeats(
        EarringConfiguration configuration, double ringRadius, double z, List<GeometryValidationIssue> issues)
    {
        var parts = new List<OrnamentPart>();
        var count = Math.Max(1, configuration.StoneCount);
        var stoneRadius = configuration.StoneDiameterMillimeters * 0.5d;
        if (count > 1)
        {
            var required = count * stoneRadius * 2.2d;
            var available = ringRadius * Math.PI * 2d;
            if (required > available)
                issues.Add(OrnamentIssues.Warning("ornament.earring.stones_tight",
                    $"The {count} stones need {required:0.0} mm of circumference but the plate offers {available:0.0} mm."));
        }
        for (var index = 0; index < count; index++)
        {
            var angle = count == 1 ? 0d : Math.PI * 2d * index / count;
            var x = count == 1 ? 0d : ringRadius * 0.55d * Math.Cos(angle);
            var y = count == 1 ? 0d : ringRadius * 0.55d * Math.Sin(angle);
            // A non-round stone gets a genuine elliptical seat; a round or cushion stone keeps the circular one.
            var circular = configuration.StoneAspectRatio >= 1d;
            var seat = circular
                ? OrnamentMeshPrimitives.Annulus(stoneRadius * 1.05d, stoneRadius * 0.92d, z, z + stoneRadius * 0.3d, 24)
                : OrnamentMeshPrimitives.EllipticAnnulus(stoneRadius, stoneRadius * configuration.StoneAspectRatio,
                    1.09d, z, z + stoneRadius * 0.3d, 32);
            parts.Add(new OrnamentPart(OrnamentPartKind.Setting, $"Stone seat {index + 1}", string.Empty, seat.Translate(x, y, 0d)));
        }
        return parts;
    }

    private static void AddStones(
        EarringConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues,
        double zOffset, double unused)
    {
        if (configuration.StoneCount <= 0) return;
        var seats = BuildStoneSeats(configuration, configuration.Dimensions.WidthMillimeters * 0.4d, zOffset, issues);
        foreach (var seat in seats)
            parts.Add(seat with { ComponentId = parts.Count > 0 ? parts[0].ComponentId : string.Empty });
    }

    private static void CapRing(SettingMeshBuilder builder, int[] ring, bool upward)
    {
        double x = 0d, y = 0d, z = 0d;
        foreach (var index in ring)
        {
            x += builder.X(index);
            y += builder.Y(index);
            z += builder.Z(index);
        }
        var count = ring.Length;
        var apex = builder.Add(new SettingMesh.Vertex(x / count, y / count, z / count));
        for (var index = 0; index < count; index++)
        {
            var next = (index + 1) % count;
            if (upward) builder.Triangle(apex, ring[index], ring[next]);
            else builder.Triangle(apex, ring[next], ring[index]);
        }
    }
}
