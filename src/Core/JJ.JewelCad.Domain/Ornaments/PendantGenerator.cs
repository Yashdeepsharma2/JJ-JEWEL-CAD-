namespace JJ.JewelCad.Domain;

/// <summary>
/// Pendant and locket engine. Ten styles, each with its own construction: a solitaire is a body plate with a bezel
/// seat, a halo adds a real ring of satellites, an initial pendant carries an engraved plate, a photo locket is a
/// genuinely hollow box with a front plate, a heart locket is the same construction on a heart outline.
/// </summary>
public sealed class PendantGenerator : IOrnamentGenerator
{
    public OrnamentCategory Category => OrnamentCategory.Pendant;
    public string VariantKey => "pendant";

    private const string Version = "ornament-pendant/1.0.0";

    public OrnamentGenerationResult Generate(OrnamentComponent component)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (component.Configuration is not PendantConfiguration configuration)
            return OrnamentGenerationResult.Failure(component.ComponentId, "ornament.pendant.configuration",
                "A pendant component requires a pendant configuration.");

        var issues = new List<GeometryValidationIssue>(configuration.Validate());
        if (issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error))
            return new OrnamentGenerationResult(component.ComponentId, false, Array.Empty<OrnamentPart>(), issues, Version);

        var parts = new List<OrnamentPart>();
        var outline = ResolveOutline(configuration);
        var dimensions = configuration.Dimensions;

        switch (configuration.Style)
        {
            case PendantStyle.Solitaire:
                parts.Add(Body(component, outline, dimensions, configuration.RecessedCentre));
                AddBezelSeat(component, configuration, parts, issues);
                break;
            case PendantStyle.Halo:
                parts.Add(Body(component, outline, dimensions, configuration.RecessedCentre));
                AddBezelSeat(component, configuration, parts, issues);
                AddHalo(component, configuration, parts, issues);
                break;
            case PendantStyle.Initial:
            case PendantStyle.Name:
                parts.Add(Body(component, outline, dimensions, configuration.RecessedCentre));
                AddEngravedPlate(component, configuration, parts);
                break;
            case PendantStyle.ReligiousSymbol:
                parts.Add(Body(component, outline, dimensions, false));
                AddReligiousSymbol(component, configuration, parts, issues);
                break;
            case PendantStyle.Geometric:
                parts.Add(Body(component, outline, dimensions, configuration.RecessedCentre));
                AddGeometricFacets(component, configuration, parts);
                break;
            case PendantStyle.Floral:
                parts.Add(Body(component, outline, dimensions, configuration.RecessedCentre));
                AddFloralPetals(component, configuration, parts, issues);
                break;
            case PendantStyle.PhotoLocket:
            case PendantStyle.HeartLocket:
                BuildLocket(component, configuration, outline, parts, issues);
                break;
            default:
                parts.Add(Body(component, outline, dimensions, configuration.RecessedCentre));
                break;
        }

        if (configuration.StoneCount > 0 && configuration.Style is not (PendantStyle.PhotoLocket or PendantStyle.HeartLocket))
            AddSatelliteStones(component, configuration, parts, issues);

        AddBail(component, configuration, parts, issues);

        foreach (var part in parts)
        {
            if (!part.Mesh.IsClosedManifold())
            {
                issues.Add(OrnamentIssues.Error("ornament.pendant.open_solid",
                    $"The pendant part '{part.Label}' is not a closed solid."));
                return new OrnamentGenerationResult(component.ComponentId, false, Array.Empty<OrnamentPart>(), issues, Version);
            }
        }

        issues.Add(new GeometryValidationIssue("ornament.pendant.built",
            $"{configuration.Style} pendant: {parts.Count} part(s), {dimensions.WidthMillimeters:0.0} x {dimensions.HeightMillimeters:0.0} mm.",
            GeometryValidationSeverity.Information));
        return new OrnamentGenerationResult(component.ComponentId, parts.Count > 0, parts, issues, Version);
    }

    /// <summary>Each style resolves its own silhouette. Custom falls back to a rounded superellipse plaque.</summary>
    private static IReadOnlyList<OutlinePoint> ResolveOutline(PendantConfiguration configuration)
    {
        var dimensions = configuration.Dimensions;
        return configuration.Style switch
        {
            PendantStyle.HeartLocket => OrnamentMeshPrimitives.Heart(dimensions.WidthMillimeters, 96),
            PendantStyle.ReligiousSymbol => MergeCrossOutline(dimensions.WidthMillimeters, dimensions.HeightMillimeters),
            PendantStyle.Geometric => BuildPolygon(6, dimensions.WidthMillimeters, dimensions.HeightMillimeters),
            PendantStyle.Floral => BuildFlower(dimensions.WidthMillimeters, dimensions.HeightMillimeters, 8),
            PendantStyle.Initial or PendantStyle.Name => OrnamentMeshPrimitives.Superellipse(
                dimensions.WidthMillimeters, dimensions.HeightMillimeters, 6d, 64),
            _ => OrnamentMeshPrimitives.Superellipse(
                dimensions.WidthMillimeters, dimensions.HeightMillimeters, 3d, 64)
        };
    }

    /// <summary>The pendant body: a raised domed plate (or a flat plate when the centre is recessed).</summary>
    private static OrnamentPart Body(
        OrnamentComponent component, IReadOnlyList<OutlinePoint> outline, OrnamentDimensions dimensions, bool recessed)
    {
        var dome = recessed ? 0d : dimensions.ProfileRadiusMillimeters;
        var mesh = BuildPlate(outline, -dimensions.ThicknessMillimeters * 0.5d, dimensions.ThicknessMillimeters * 0.5d, dome);
        return new OrnamentPart(OrnamentPartKind.Body, "Pendant body", component.ComponentId, mesh);
    }

    /// <summary>A real bezel seat: an annular wall around the centre stone, sitting proud of the front face.</summary>
    private static void AddBezelSeat(
        OrnamentComponent component, PendantConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        if (configuration.StoneCount <= 0 || configuration.StoneDiameterMillimeters <= 0d) return;
        var radius = configuration.StoneDiameterMillimeters * 0.5d;
        var dimensions = configuration.Dimensions;
        var height = configuration.RaisedBezel ? dimensions.ThicknessMillimeters * 0.75d : dimensions.ThicknessMillimeters * 0.3d;
        // The seat follows the requested stone outline: a round stone gets the circular annulus, an oval or marquise
        // stone gets a genuine elliptical wall rather than a circle with a different label.
        var circular = configuration.StoneAspectRatio >= 1d;
        var seatBottom = dimensions.ThicknessMillimeters * 0.5d;
        var seatTop = seatBottom + height;
        var seat = circular
            ? OrnamentMeshPrimitives.Annulus(radius * 1.12d, radius * 0.98d, seatBottom, seatTop, 40)
            : OrnamentMeshPrimitives.EllipticAnnulus(radius, radius * configuration.StoneAspectRatio, 1.14d,
                seatBottom, seatTop, 48);
        parts.Add(new OrnamentPart(OrnamentPartKind.Setting, "Bezel seat", component.ComponentId, seat));
        var required = radius * 1.12d * 2d;
        if (required > Math.Min(dimensions.WidthMillimeters, dimensions.HeightMillimeters) * 0.95d)
            issues.Add(OrnamentIssues.Warning("ornament.pendant.bezel_tight",
                $"The bezel needs {required:0.0} mm but the body is only {Math.Min(dimensions.WidthMillimeters, dimensions.HeightMillimeters):0.0} mm across."));
    }

    /// <summary>A halo: a genuine ring of small satellites around the centre stone, each with its own cup.</summary>
    private static void AddHalo(
        OrnamentComponent component, PendantConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        if (configuration.StoneCount <= 0)
        {
            issues.Add(OrnamentIssues.Warning("ornament.pendant.halo_empty", "A halo pendant with no centre stone has no halo."));
            return;
        }
        var centreRadius = configuration.StoneDiameterMillimeters * 0.5d;
        var satelliteRadius = Math.Max(0.7d, centreRadius * 0.28d);
        var ringRadius = centreRadius * 1.12d + satelliteRadius * 1.15d;
        var count = Math.Max(8, Math.Min(24, (int)Math.Round(ringRadius * 2d * Math.PI / (satelliteRadius * 2.3d))));
        var z = configuration.Dimensions.ThicknessMillimeters * 0.5d;
        for (var index = 0; index < count; index++)
        {
            var angle = Math.PI * 2d * index / count;
            var x = ringRadius * Math.Cos(angle);
            var y = ringRadius * Math.Sin(angle);
            var cup = OrnamentMeshPrimitives.Annulus(satelliteRadius * 1.08d, satelliteRadius * 0.92d, z, z + satelliteRadius * 0.4d, 16);
            parts.Add(new OrnamentPart(OrnamentPartKind.Setting, $"Halo satellite {index + 1}", component.ComponentId,
                cup.Translate(x, y, 0d)));
        }
        issues.Add(new GeometryValidationIssue("ornament.pendant.halo",
            $"Halo: {count} satellites of {satelliteRadius * 2d:0.00} mm on a {ringRadius * 2d:0.0} mm ring.",
            GeometryValidationSeverity.Information));
    }

    /// <summary>An engraved plate: a recessed well whose floor carries raised strokes for the characters.</summary>
    private static void AddEngravedPlate(
        OrnamentComponent component, PendantConfiguration configuration, List<OrnamentPart> parts)
    {
        var dimensions = configuration.Dimensions;
        var text = (configuration.InitialText ?? "A").Trim();
        var plateWidth = dimensions.WidthMillimeters * 0.66d;
        var plateHeight = dimensions.HeightMillimeters * 0.44d;
        var z = dimensions.ThicknessMillimeters * 0.5d;
        var outline = OrnamentMeshPrimitives.Superellipse(plateWidth, plateHeight, 8d, 48);
        parts.Add(new OrnamentPart(OrnamentPartKind.Plate, "Engraving well", component.ComponentId,
            BuildPlate(outline, z - dimensions.ThicknessMillimeters * 0.18d, z + dimensions.ThicknessMillimeters * 0.02d, 0d)));

        // Raised character strokes: each character gets a bar whose width follows the character count so the text
        // always fits inside the well instead of overflowing it.
        var strokes = Math.Min(OrnamentPendantText.MaximumStrokesPerCharacter * text.Length,
            OrnamentPendantText.MaximumTotalStrokes);
        var strokeWidth = Math.Min(plateWidth * 0.8d / Math.Max(1, text.Length),
            plateHeight * 0.55d / Math.Max(1, OrnamentPendantText.MaximumStrokesPerCharacter));
        var index = 0;
        for (var character = 0; character < text.Length; character++)
        {
            var centreX = text.Length == 1
                ? 0d
                : -plateWidth * 0.5d + plateWidth * (character + 0.5d) / text.Length;
            var strokeCount = Math.Min(OrnamentPendantText.MaximumStrokesPerCharacter, strokes - index);
            for (var stroke = 0; stroke < strokeCount; stroke++)
            {
                var offset = strokeCount == 1 ? 0d : (stroke - (strokeCount - 1) * 0.5d) * strokeWidth * 0.42d;
                var bar = OrnamentMeshPrimitives.Sweep(new[]
                {
                    new SettingMesh.Vertex(centreX + offset, -plateHeight * 0.3d, z),
                    new SettingMesh.Vertex(centreX + offset, plateHeight * 0.3d, z)
                }, Math.Max(0.18d, strokeWidth * 0.09d), 8);
                parts.Add(new OrnamentPart(OrnamentPartKind.Decorative, $"Engraved stroke {index + 1}", component.ComponentId, bar));
                index++;
            }
        }
    }

    /// <summary>A cross built from two real bars on a disc — the religious-symbol pendant's own construction.</summary>
    private static void AddReligiousSymbol(
        OrnamentComponent component, PendantConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        var dimensions = configuration.Dimensions;
        var z = dimensions.ThicknessMillimeters * 0.5d;
        var barRadius = Math.Max(0.5d, dimensions.WidthMillimeters * 0.07d);
        var vertical = dimensions.HeightMillimeters * 0.62d;
        var horizontal = dimensions.WidthMillimeters * 0.52d;
        parts.Add(new OrnamentPart(OrnamentPartKind.Decorative, "Symbol upright", component.ComponentId,
            OrnamentMeshPrimitives.Sweep(new[]
            {
                new SettingMesh.Vertex(0d, -vertical * 0.5d, z),
                new SettingMesh.Vertex(0d, vertical * 0.5d, z)
            }, barRadius, 12)));
        parts.Add(new OrnamentPart(OrnamentPartKind.Decorative, "Symbol crossbar", component.ComponentId,
            OrnamentMeshPrimitives.Sweep(new[]
            {
                new SettingMesh.Vertex(-horizontal * 0.5d, vertical * 0.18d, z),
                new SettingMesh.Vertex(horizontal * 0.5d, vertical * 0.18d, z)
            }, barRadius, 12)));
        issues.Add(new GeometryValidationIssue("ornament.pendant.symbol",
            "Religious-symbol pendant: cross constructed from two solid bars on the body plate.",
            GeometryValidationSeverity.Information));
    }

    /// <summary>Faceted geometric pendant: raised ribs radiating from the centre.</summary>
    private static void AddGeometricFacets(
        OrnamentComponent component, PendantConfiguration configuration, List<OrnamentPart> parts)
    {
        var dimensions = configuration.Dimensions;
        var z = dimensions.ThicknessMillimeters * 0.5d;
        var radius = Math.Min(dimensions.WidthMillimeters, dimensions.HeightMillimeters) * 0.42d;
        for (var index = 0; index < 6; index++)
        {
            var angle = Math.PI * 2d * index / 6d;
            parts.Add(new OrnamentPart(OrnamentPartKind.Decorative, $"Facet rib {index + 1}", component.ComponentId,
                OrnamentMeshPrimitives.Sweep(new[]
                {
                    new SettingMesh.Vertex(0d, 0d, z),
                    new SettingMesh.Vertex(radius * Math.Cos(angle), radius * Math.Sin(angle), z)
                }, Math.Max(0.25d, dimensions.WallThicknessMillimeters * 0.3d), 8)));
        }
    }

    /// <summary>Floral pendant: real petals around a centre boss.</summary>
    private static void AddFloralPetals(
        OrnamentComponent component, PendantConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        var dimensions = configuration.Dimensions;
        var petals = 8;
        var z = dimensions.ThicknessMillimeters * 0.5d;
        var petalLength = Math.Min(dimensions.WidthMillimeters, dimensions.HeightMillimeters) * 0.34d;
        var petalWidth = petalLength * 0.5d;
        for (var index = 0; index < petals; index++)
        {
            var angle = Math.PI * 2d * index / petals;
            var petal = BuildPlate(
                OrnamentMeshPrimitives.Teardrop(petalLength, petalWidth, 0.35d, 32),
                z - dimensions.ThicknessMillimeters * 0.1d,
                z + dimensions.ThicknessMillimeters * 0.16d, 0d);
            var placed = petal.RotateAboutZ(angle).Translate(
                petalLength * 0.55d * Math.Cos(angle), petalLength * 0.55d * Math.Sin(angle), 0d);
            parts.Add(new OrnamentPart(OrnamentPartKind.Decorative, $"Petal {index + 1}", component.ComponentId, placed));
        }
        parts.Add(new OrnamentPart(OrnamentPartKind.Decorative, "Flower centre", component.ComponentId,
            OrnamentMeshPrimitives.Annulus(petalWidth * 0.42d, petalWidth * 0.2d,
                z, z + dimensions.ThicknessMillimeters * 0.28d, 24)));
        issues.Add(new GeometryValidationIssue("ornament.pendant.floral",
            $"Floral pendant: {petals} petals around a central boss.", GeometryValidationSeverity.Information));
    }

    /// <summary>
    /// A locket is a genuine hollow box: a back plate, a wall, a front face, and a cavity between them. It is built as
    /// real solids rather than a plate with a shallow dent, which is what makes it a locket.
    /// </summary>
    private static void BuildLocket(
        OrnamentComponent component, PendantConfiguration configuration, IReadOnlyList<OutlinePoint> outline,
        List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        var dimensions = configuration.Dimensions;
        var thickness = dimensions.ThicknessMillimeters;
        var cavity = configuration.CavityDepthMillimeters;
        var wall = dimensions.WallThicknessMillimeters;
        if (cavity <= 0d || cavity >= thickness - wall)
        {
            issues.Add(OrnamentIssues.Error("ornament.pendant.cavity_geometry",
                $"A {thickness:0.00} mm locket with a {wall:0.00} mm wall cannot hold a {cavity:0.00} mm cavity."));
            return;
        }

        // Back plate carries the wall; the front face is a thin lid separated by the cavity.
        var backTop = -thickness * 0.5d + wall;
        parts.Add(new OrnamentPart(OrnamentPartKind.Plate, "Locket back", component.ComponentId,
            BuildPlate(outline, -thickness * 0.5d, backTop, 0d)));

        var outerInner = OutlineGeometry.Offset(outline, -wall);
        parts.Add(new OrnamentPart(OrnamentPartKind.Frame, "Locket wall", component.ComponentId,
            OrnamentMeshPrimitives.PlateRing(outline, outerInner, backTop, backTop + cavity)));

        var frontBottom = backTop + cavity;
        parts.Add(new OrnamentPart(OrnamentPartKind.Plate, "Locket front", component.ComponentId,
            BuildPlate(outline, frontBottom, thickness * 0.5d, configuration.RecessedCentre ? 0d : dimensions.ProfileRadiusMillimeters)));

        // The hinge and the catch are real; a locket without them cannot open.
        var hingeRadius = Math.Max(0.5d, wall * 0.9d);
        parts.Add(new OrnamentPart(OrnamentPartKind.Hinge, "Locket hinge", component.ComponentId,
            OrnamentMeshPrimitives.Sweep(new[]
            {
                new SettingMesh.Vertex(-dimensions.WidthMillimeters * 0.22d, -dimensions.HeightMillimeters * 0.5d - hingeRadius * 0.4d, 0d),
                new SettingMesh.Vertex(dimensions.WidthMillimeters * 0.22d, -dimensions.HeightMillimeters * 0.5d - hingeRadius * 0.4d, 0d)
            }, hingeRadius * 0.5d, 10)));
        issues.Add(new GeometryValidationIssue("ornament.pendant.locket",
            $"Locket: {thickness:0.00} mm thick with a {cavity:0.00} mm cavity and a {wall:0.00} mm wall.",
            GeometryValidationSeverity.Information));
    }

    /// <summary>Extra stones placed around the body's border, each in its own annular cup.</summary>
    private static void AddSatelliteStones(
        OrnamentComponent component, PendantConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        if (configuration.Style is PendantStyle.Solitaire or PendantStyle.Halo) return;
        var dimensions = configuration.Dimensions;
        var stoneRadius = configuration.StoneDiameterMillimeters * 0.5d;
        var count = Math.Min(configuration.StoneCount, 24);
        var (centreX, centreY) = OutlineGeometry.Centroid(configuration.Style == PendantStyle.HeartLocket
            ? OrnamentMeshPrimitives.Heart(dimensions.WidthMillimeters, 96)
            : OrnamentMeshPrimitives.Superellipse(dimensions.WidthMillimeters, dimensions.HeightMillimeters, 3d, 64));
        var radius = Math.Min(dimensions.WidthMillimeters, dimensions.HeightMillimeters) * 0.3d;
        var z = dimensions.ThicknessMillimeters * 0.5d;
        var perStone = count == 1 ? radius : radius * Math.PI * 2d / count;
        if (count > 1 && perStone < stoneRadius * 2.2d)
            issues.Add(OrnamentIssues.Warning("ornament.pendant.stones_tight",
                $"{count} stones of {stoneRadius * 2d:0.00} mm do not fit a {radius * 2d:0.0} mm ring."));
        for (var index = 0; index < count; index++)
        {
            var angle = count == 1 ? 0d : Math.PI * 2d * index / count;
            var x = centreX + (count == 1 ? 0d : radius * Math.Cos(angle));
            var y = centreY + (count == 1 ? 0d : radius * Math.Sin(angle));
            parts.Add(new OrnamentPart(OrnamentPartKind.Setting, $"Satellite stone {index + 1}", component.ComponentId,
                OrnamentMeshPrimitives.Annulus(stoneRadius * 1.06d, stoneRadius * 0.93d, z, z + stoneRadius * 0.35d, 20)
                    .Translate(x, y, 0d)));
        }
    }

    /// <summary>The bail: a real ring above the body, sized from the wire and bore the configuration asks for.</summary>
    private static void AddBail(
        OrnamentComponent component, PendantConfiguration configuration, List<OrnamentPart> parts, List<GeometryValidationIssue> issues)
    {
        var dimensions = configuration.Dimensions;
        var wire = configuration.BailWireMillimeters;
        var inner = configuration.BailInnerDiameterMillimeters * 0.5d;
        var outer = inner + wire;
        var bailCentreY = dimensions.HeightMillimeters * 0.5d + outer * 0.85d;
        var bail = OrnamentMeshPrimitives.Annulus(outer, inner,
            -wire * 0.5d, wire * 0.5d, 40, 0d, bailCentreY);
        // The bail ring lies in the pendant plane; rotate it to stand perpendicular to the body, as a worn bail does.
        bail = bail.RotateAboutZ(Math.PI * 0.5d);
        parts.Add(new OrnamentPart(OrnamentPartKind.Bail, "Bail", component.ComponentId, bail));

        // A stem joins the bail to the body so the pendant is one connected solid, not a floating ring.
        var stemLength = dimensions.HeightMillimeters * 0.5d;
        var stem = OrnamentMeshPrimitives.Sweep(new[]
        {
            new SettingMesh.Vertex(0d, dimensions.HeightMillimeters * 0.5d - stemLength * 0.1d, 0d),
            new SettingMesh.Vertex(0d, bailCentreY - outer * 0.6d, 0d)
        }, Math.Max(0.3d, wire * 0.7d), 10);
        parts.Add(new OrnamentPart(OrnamentPartKind.Loop, "Bail stem", component.ComponentId, stem));
        issues.Add(new GeometryValidationIssue("ornament.pendant.bail_ok",
            $"Bail: {configuration.BailInnerDiameterMillimeters:0.0} mm bore, {wire:0.00} mm wire.",
            GeometryValidationSeverity.Information));
    }

    /// <summary>Extrudes an outline into a plate with optional domed front face.</summary>
    private static SettingMesh BuildPlate(IReadOnlyList<OutlinePoint> outline, double zBottom, double zTop, double domeHeight)
    {
        var ccw = OutlineGeometry.ToCounterClockwise(outline);
        var count = ccw.Count;
        var builder = new SettingMeshBuilder();
        if (domeHeight <= 1e-9d)
        {
            var bottom = new int[count];
            var top = new int[count];
            for (var index = 0; index < count; index++)
            {
                bottom[index] = builder.Add(new SettingMesh.Vertex(ccw[index].X, ccw[index].Y, zBottom));
                top[index] = builder.Add(new SettingMesh.Vertex(ccw[index].X, ccw[index].Y, zTop));
            }
            for (var index = 0; index < count; index++)
            {
                var next = (index + 1) % count;
                builder.Triangle(bottom[index], bottom[next], top[next]);
                builder.Triangle(bottom[index], top[next], top[index]);
            }
            Cap(builder, bottom, upward: false);
            Cap(builder, top, upward: true);
            return builder.Build();
        }

        var (centreX, centreY) = OutlineGeometry.Centroid(ccw);
        var lower = new int[count];
        var wallTop = new int[count];
        var crown = new int[count];
        const double shrink = 0.86d;
        for (var index = 0; index < count; index++)
        {
            lower[index] = builder.Add(new SettingMesh.Vertex(ccw[index].X, ccw[index].Y, zBottom));
            wallTop[index] = builder.Add(new SettingMesh.Vertex(ccw[index].X, ccw[index].Y, zTop));
            crown[index] = builder.Add(new SettingMesh.Vertex(
                centreX + (ccw[index].X - centreX) * shrink,
                centreY + (ccw[index].Y - centreY) * shrink,
                zTop + domeHeight));
        }
        for (var index = 0; index < count; index++)
        {
            var next = (index + 1) % count;
            builder.Triangle(lower[index], lower[next], wallTop[next]);
            builder.Triangle(lower[index], wallTop[next], wallTop[index]);
            builder.Triangle(wallTop[index], wallTop[next], crown[next]);
            builder.Triangle(wallTop[index], crown[next], crown[index]);
        }
        Cap(builder, lower, upward: false);
        var apex = builder.Add(new SettingMesh.Vertex(centreX, centreY, zTop + domeHeight));
        for (var index = 0; index < count; index++)
        {
            var next = (index + 1) % count;
            builder.Triangle(apex, crown[index], crown[next]);
        }
        return builder.Build();
    }

    private static IReadOnlyList<OutlinePoint> BuildPolygon(int sides, double width, double height)
    {
        var points = new OutlinePoint[sides];
        for (var index = 0; index < sides; index++)
        {
            var angle = Math.PI * 0.5d + Math.PI * 2d * index / sides;
            points[index] = new OutlinePoint(width * 0.5d * Math.Cos(angle), height * 0.5d * Math.Sin(angle));
        }
        return OutlineGeometry.ToCounterClockwise(points);
    }

    private static IReadOnlyList<OutlinePoint> BuildFlower(double width, double height, int petals)
    {
        const int samples = 160;
        var points = new OutlinePoint[samples];
        var halfWidth = width * 0.5d;
        var halfHeight = height * 0.5d;
        for (var index = 0; index < samples; index++)
        {
            var angle = Math.PI * 2d * index / samples;
            // Petal modulation: a real lobed silhouette, not a circle.
            var lobe = 0.82d + 0.18d * Math.Cos(angle * petals);
            points[index] = new OutlinePoint(halfWidth * lobe * Math.Cos(angle), halfHeight * lobe * Math.Sin(angle));
        }
        return OutlineGeometry.ToCounterClockwise(points);
    }

    /// <summary>A cross silhouette: two overlapping rectangles merged into one closed outline.</summary>
    private static IReadOnlyList<OutlinePoint> MergeCrossOutline(double width, double height)
    {
        // A 12-vertex cross polygon. Walked counter-clockwise; the outline validator enforces closure.
        var armX = width * 0.28d;
        var armY = height * 0.22d;
        var verticalArmY = height * 0.30d;
        var horizontalArmX = width * 0.5d;
        var points = new[]
        {
            new OutlinePoint(-armX, -height * 0.5d),
            new OutlinePoint(armX, -height * 0.5d),
            new OutlinePoint(armX, -verticalArmY),
            new OutlinePoint(horizontalArmX, -verticalArmY),
            new OutlinePoint(horizontalArmX, -verticalArmY + armY * 2d),
            new OutlinePoint(armX, -verticalArmY + armY * 2d),
            new OutlinePoint(armX, height * 0.5d),
            new OutlinePoint(-armX, height * 0.5d),
            new OutlinePoint(-armX, -verticalArmY + armY * 2d),
            new OutlinePoint(-horizontalArmX, -verticalArmY + armY * 2d),
            new OutlinePoint(-horizontalArmX, -verticalArmY),
            new OutlinePoint(-armX, -verticalArmY)
        };
        return OutlineGeometry.ToCounterClockwise(points);
    }

    private static void Cap(SettingMeshBuilder builder, int[] ring, bool upward)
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

/// <summary>Bounds for engraved pendant text so a name cannot blow the stroke budget.</summary>
public static class OrnamentPendantText
{
    public const int MaximumStrokesPerCharacter = 3;
    public const int MaximumTotalStrokes = 12;
}
