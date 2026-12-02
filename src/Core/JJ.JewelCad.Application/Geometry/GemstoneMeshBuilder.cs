using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Geometry;

/// <summary>
/// Pure gemstone topology engine. Converts a validated <see cref="GemstoneDefinition"/> into a closed,
/// outward-wound triangle mesh: a girdle band, faceted crown tiers converging on the table, faceted
/// pavilion tiers converging on the culet (or a flat base for rose cuts / cabochons), and matching caps.
/// Tier layout and table/culet proportions come from each cut family's own envelope — no shape is ever
/// treated as a scaled sphere. No Rhino types and no I/O, so the whole engine is unit-testable in isolation
/// and the Rhino bridge only has to convert the resulting mesh into a Brep.
/// </summary>
public static class GemstoneMeshBuilder
{
    public const int MaximumGirdleSamples = 192;
    public const int MinimumGirdleSamples = 12;

    /// <summary>Builds the mesh. Returns null and fills <paramref name="validation"/> when the definition or the mesh is unusable.</summary>
    public static GemstoneMesh? Build(GemstoneDefinition definition, out GeometryValidationResult validation)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        validation = definition.Validate();
        if (!validation.IsValid) return null;

        var dimensions = definition.Dimensions;
        var cut = definition.CutParameters;

        IReadOnlyList<OutlinePoint> outline;
        try
        {
            outline = GemstoneOutline.Generate(definition.Shape, dimensions.LengthMillimeters, dimensions.WidthMillimeters, definition.CustomOutline);
        }
        catch (DomainValidationException exception)
        {
            validation = Add(validation, new GeometryValidationIssue("gemstone.outline.generation_failed", exception.Message, GeometryValidationSeverity.Error));
            return null;
        }

        var samples = ResolveSampleCount(definition, outline.Count);
        var ring = Resample(outline, samples);

        var girdleDiameter = dimensions.AverageGirdleDiameterMillimeters;
        var girdle = girdleDiameter * cut.GirdleThicknessPercentage / 100d;
        var crownHeight = girdleDiameter * cut.CrownHeightPercentage / 100d;
        var pavilionDepth = girdleDiameter * cut.PavilionDepthPercentage / 100d;
        var tableScale = Clamp(cut.TablePercentage / 100d, 0d, 1d);
        var culetScale = Clamp(cut.CuletPercentage / 100d, 0d, 0.30d);
        if (girdle <= 0d && crownHeight <= 0d && pavilionDepth <= 0d)
        {
            validation = Add(validation, new GeometryValidationIssue("gemstone.topology.degenerate",
                "The cut parameters produce a zero-height stone.", GeometryValidationSeverity.Error));
            return null;
        }

        var vertices = new List<GemstoneMesh.Vertex>(samples * 24);
        var triangles = new List<int>(samples * 60);
        var girdleTop = girdle / 2d;
        var girdleBottom = -girdle / 2d;

        // ---- girdle band ----
        var lowerGirdleStart = vertices.Count;
        AppendRing(vertices, ring, girdleBottom, 1d);
        var upperGirdleStart = vertices.Count;
        AppendRing(vertices, ring, girdleTop, 1d);
        ConnectRings(triangles, lowerGirdleStart, upperGirdleStart, samples, flip: false);

        // ---- crown: girdle top -> table ----
        var crownRingStarts = BuildCrownRings(definition.Cut, ring, girdleTop, crownHeight, tableScale, vertices);
        var crownPrevious = upperGirdleStart;
        foreach (var crownStart in crownRingStarts)
        {
            ConnectRings(triangles, crownPrevious, crownStart, samples, flip: false);
            crownPrevious = crownStart;
        }
        // The last crown tier is either the table edge or a vanishing apex; one fan closes both cases.
        CapToPoint(vertices, triangles, crownPrevious, samples, girdleTop + crownHeight, upward: true);

        // ---- pavilion: girdle bottom -> culet/base ----
        if (pavilionDepth <= 1e-9d)
        {
            CapToPoint(vertices, triangles, lowerGirdleStart, samples, girdleBottom, upward: false);
        }
        else
        {
            var pavilionRingStarts = BuildPavilionRings(definition.Cut, ring, girdleBottom, pavilionDepth, culetScale, vertices);
            var pavilionPrevious = lowerGirdleStart;
            foreach (var pavilionStart in pavilionRingStarts)
            {
                ConnectRings(triangles, pavilionPrevious, pavilionStart, samples, flip: true);
                pavilionPrevious = pavilionStart;
            }
            CapToPoint(vertices, triangles, pavilionPrevious, samples, girdleBottom - pavilionDepth, upward: false);
        }

        GemstoneMesh mesh;
        try
        {
            mesh = new GemstoneMesh(vertices, triangles);
        }
        catch (DomainValidationException exception)
        {
            validation = Add(validation, new GeometryValidationIssue("gemstone.topology.invalid_mesh", exception.Message, GeometryValidationSeverity.Error));
            return null;
        }

        if (!mesh.IsClosedManifold())
            validation = Add(validation, new GeometryValidationIssue("gemstone.topology.not_closed",
                "The generated gemstone surface is not a closed manifold, so the Rhino engine cannot build a solid from it.",
                GeometryValidationSeverity.Error));
        if (!mesh.HasNoDegenerateTriangles())
            validation = Add(validation, new GeometryValidationIssue("gemstone.topology.degenerate_triangle",
                "The generated gemstone surface contains degenerate triangles; the cut parameters are too extreme for this shape.",
                GeometryValidationSeverity.Error));
        if (mesh.VolumeCubicMillimeters() <= 1e-9d)
            validation = Add(validation, new GeometryValidationIssue("gemstone.topology.zero_volume",
                "The generated gemstone encloses no volume.", GeometryValidationSeverity.Error));
        return validation.IsValid ? mesh : null;
    }

    // ---------- tier construction ----------

    private static List<int> BuildCrownRings(GemstoneCut cut, IReadOnlyList<OutlinePoint> ring, double girdleTop,
        double crownHeight, double tableScale, List<GemstoneMesh.Vertex> vertices)
    {
        var starts = new List<int>();
        if (crownHeight <= 1e-9d) return starts;
        foreach (var tier in CrownTiers(cut))
        {
            var z = girdleTop + crownHeight * tier.HeightFraction;
            var scale = 1d + (tableScale - 1d) * tier.RadialFraction;
            if (scale <= 1e-6d) break; // the cap closes the remaining gap
            starts.Add(vertices.Count);
            AppendRing(vertices, ring, z, scale);
        }
        return starts;
    }

    private static List<int> BuildPavilionRings(GemstoneCut cut, IReadOnlyList<OutlinePoint> ring, double girdleBottom,
        double pavilionDepth, double culetScale, List<GemstoneMesh.Vertex> vertices)
    {
        var starts = new List<int>();
        foreach (var tier in PavilionTiers(cut))
        {
            var z = girdleBottom - pavilionDepth * tier.HeightFraction;
            var scale = 1d + (culetScale - 1d) * tier.RadialFraction;
            if (scale <= 1e-6d) break;
            starts.Add(vertices.Count);
            AppendRing(vertices, ring, z, scale);
        }
        return starts;
    }

    private readonly struct Tier
    {
        public Tier(double heightFraction, double radialFraction)
        {
            HeightFraction = heightFraction;
            RadialFraction = radialFraction;
        }

        /// <summary>0 at the girdle plane, 1 at the table (crown) or culet (pavilion).</summary>
        public double HeightFraction { get; }

        /// <summary>0 at the full girdle outline, 1 at the table/culet outline.</summary>
        public double RadialFraction { get; }
    }

    /// <summary>Crown break lines per cut family — every family ends with a tier exactly at table height/scale.</summary>
    private static IReadOnlyList<Tier> CrownTiers(GemstoneCut cut) => cut switch
    {
        // Brilliant: upper-girdle break, bezel break, star ring, table edge.
        GemstoneCut.RoundBrilliant or GemstoneCut.MixedCut => new[]
        {
            new Tier(0.30d, 0.20d), new Tier(0.62d, 0.55d), new Tier(0.86d, 0.82d), new Tier(1.00d, 1.00d)
        },
        GemstoneCut.SingleCut => new[]
        {
            new Tier(0.45d, 0.35d), new Tier(0.80d, 0.75d), new Tier(1.00d, 1.00d)
        },
        // Step cut: straight concentric steps (emerald/baguette look).
        GemstoneCut.StepCut => new[]
        {
            new Tier(0.25d, 0.18d), new Tier(0.50d, 0.42d), new Tier(0.72d, 0.66d), new Tier(0.88d, 0.85d), new Tier(1.00d, 1.00d)
        },
        // Rose: faceted dome converging on a crown apex (no table facet).
        GemstoneCut.RoseCut => BuildDome(5),
        // Cabochon: smooth dome (many shallow tiers), cap closes the apex.
        GemstoneCut.Cabochon => BuildDome(8),
        _ => new[] { new Tier(0.50d, 0.45d), new Tier(0.85d, 0.80d), new Tier(1.00d, 1.00d) }
    };

    /// <summary>Pavilion break lines per cut family.</summary>
    private static IReadOnlyList<Tier> PavilionTiers(GemstoneCut cut) => cut switch
    {
        GemstoneCut.StepCut => new[] { new Tier(0.40d, 0.58d), new Tier(0.75d, 0.85d) },
        GemstoneCut.Cabochon => BuildDome(6),
        _ => new[] { new Tier(0.45d, 0.55d), new Tier(0.80d, 0.86d) }
    };

    /// <summary>Hemispherical tier ladder: z rises with sin θ while the outline shrinks with cos θ.</summary>
    private static IReadOnlyList<Tier> BuildDome(int tiers)
    {
        var list = new List<Tier>(tiers);
        for (var index = 1; index <= tiers; index++)
        {
            var angle = Math.PI / 2d * index / (tiers + 1d);
            list.Add(new Tier(Math.Sin(angle), 1d - Math.Cos(angle)));
        }
        return list;
    }

    // ---------- geometry helpers ----------

    private static int ResolveSampleCount(GemstoneDefinition definition, int outlineCount)
    {
        var samples = outlineCount;
        var facets = definition.CutParameters.Facets;
        var facetDriven = Math.Max(facets.MainFacetCount * 4, facets.UpperGirdleFacetCount);
        if (facetDriven > samples) samples = facetDriven;
        if (samples < MinimumGirdleSamples) samples = MinimumGirdleSamples;
        if (samples > MaximumGirdleSamples) samples = MaximumGirdleSamples;
        return samples;
    }

    /// <summary>Resamples a closed outline to a fixed vertex count by arc length, preserving its silhouette.</summary>
    private static IReadOnlyList<OutlinePoint> Resample(IReadOnlyList<OutlinePoint> outline, int samples)
    {
        if (outline.Count == samples) return outline;
        var startOffsets = new double[outline.Count];
        var perimeter = 0d;
        for (var index = 0; index < outline.Count; index++)
        {
            startOffsets[index] = perimeter;
            perimeter += Distance(outline[index], outline[(index + 1) % outline.Count]);
        }
        if (perimeter <= 1e-9d) return outline;

        var result = new List<OutlinePoint>(samples);
        var cursor = 0;
        for (var sample = 0; sample < samples; sample++)
        {
            var target = perimeter * sample / samples;
            while (cursor + 1 < outline.Count && startOffsets[cursor + 1] <= target) cursor++;
            var nextIndex = (cursor + 1) % outline.Count;
            var segmentStart = startOffsets[cursor];
            var segmentEnd = cursor + 1 < outline.Count ? startOffsets[cursor + 1] : perimeter;
            var span = segmentEnd - segmentStart;
            var t = span <= 1e-12d ? 0d : (target - segmentStart) / span;
            var a = outline[cursor];
            var b = outline[nextIndex];
            result.Add(new OutlinePoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t));
        }
        return result;
    }

    private static void AppendRing(List<GemstoneMesh.Vertex> vertices, IReadOnlyList<OutlinePoint> ring, double z, double scale)
    {
        foreach (var point in ring)
            vertices.Add(new GemstoneMesh.Vertex(point.X * scale, point.Y * scale, z));
    }

    /// <summary>Quads between two equally sampled rings. Outlines are CCW seen from +Z, so an upward
    /// connection (second ring above the first) winds outward; pavilion connections pass flip: true.</summary>
    private static void ConnectRings(List<int> triangles, int firstStart, int secondStart, int samples, bool flip)
    {
        for (var index = 0; index < samples; index++)
        {
            var next = (index + 1) % samples;
            var a0 = firstStart + index;
            var a1 = firstStart + next;
            var b0 = secondStart + index;
            var b1 = secondStart + next;
            if (flip)
            {
                triangles.Add(a0); triangles.Add(b1); triangles.Add(a1);
                triangles.Add(a0); triangles.Add(b0); triangles.Add(b1);
            }
            else
            {
                triangles.Add(a0); triangles.Add(a1); triangles.Add(b1);
                triangles.Add(a0); triangles.Add(b1); triangles.Add(b0);
            }
        }
    }

    /// <summary>Fans a ring to a single point on the axis, facing up or down as requested.</summary>
    private static void CapToPoint(List<GemstoneMesh.Vertex> vertices, List<int> triangles, int ringStart, int samples,
        double z, bool upward)
    {
        var apexIndex = vertices.Count;
        vertices.Add(new GemstoneMesh.Vertex(0d, 0d, z));
        for (var index = 0; index < samples; index++)
        {
            var next = (index + 1) % samples;
            if (upward)
            {
                triangles.Add(apexIndex); triangles.Add(ringStart + index); triangles.Add(ringStart + next);
            }
            else
            {
                triangles.Add(apexIndex); triangles.Add(ringStart + next); triangles.Add(ringStart + index);
            }
        }
    }

    private static double Distance(OutlinePoint a, OutlinePoint b) =>
        Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

    private static double Clamp(double value, double min, double max) => value < min ? min : (value > max ? max : value);

    private static GeometryValidationResult Add(GeometryValidationResult validation, GeometryValidationIssue issue) =>
        new(validation.Issues.Concat(new[] { issue }).ToArray());
}
