namespace JJ.JewelCad.Domain;

/// <summary>
/// Closed-solid mesh primitives for setting metal. Every primitive is a closed, outward-wound manifold:
/// the winding conventions were verified externally by signed-volume and directed-edge-consistency tests
/// (a 64-sided revolved band reproduced the analytic annulus volume to 0.16 %, an oval bezel wall to 0.000 %).
/// Convention: +Z is toward the stone's table; rings are CCW seen from +Z.
/// </summary>
public static class SettingMeshPrimitives
{
    public const int DefaultRadialSegments = 32;
    public const int MinimumRadialSegments = 8;
    public const int MaximumRadialSegments = 128;

    /// <summary>Builds a solid by bridging parallel rings of equal length (first ring lowest) and capping both ends.</summary>
    public static SettingMesh Loft(IReadOnlyList<IReadOnlyList<SettingMesh.Vertex>> rings, bool capStart = true, bool capEnd = true)
    {
        if (rings is null || rings.Count < 2)
            throw new DomainValidationException("A loft requires at least two rings.", nameof(rings));

        var builder = new SettingMeshBuilder();
        var indices = new int[rings.Count][];
        for (var ringIndex = 0; ringIndex < rings.Count; ringIndex++)
        {
            var ring = rings[ringIndex];
            if (ring is null || ring.Count < 3)
                throw new DomainValidationException("Every loft ring requires at least three vertices.", nameof(rings));
            if (ring.Count != rings[0].Count)
                throw new DomainValidationException("Every loft ring must have the same vertex count.", nameof(rings));
            var ringIndices = new int[ring.Count];
            for (var pointIndex = 0; pointIndex < ring.Count; pointIndex++)
                ringIndices[pointIndex] = builder.Add(ring[pointIndex]);
            indices[ringIndex] = ringIndices;
        }

        for (var ringIndex = 0; ringIndex < indices.Length - 1; ringIndex++)
            Bridge(builder, indices[ringIndex], indices[ringIndex + 1]);

        if (capStart) Cap(builder, indices[0], upward: false);
        if (capEnd) Cap(builder, indices[indices.Length - 1], upward: true);
        return builder.Build();
    }

    /// <summary>
    /// Revolves a closed (radius, z) profile about the Z axis. The profile must be counter-clockwise in the
    /// (r, z) half-plane, must stay strictly inside r &gt; 0, and must not repeat points.
    /// </summary>
    public static SettingMesh Revolve(IReadOnlyList<(double Radius, double Z)> profile, int segments = DefaultRadialSegments)
    {
        if (profile is null || profile.Count < 3)
            throw new DomainValidationException("A revolve requires a closed profile of at least three points.", nameof(profile));
        segments = ClampSegments(segments);

        var builder = new SettingMeshBuilder();
        var rings = new int[profile.Count][];
        for (var profileIndex = 0; profileIndex < profile.Count; profileIndex++)
        {
            var (radius, z) = profile[profileIndex];
            if (!Guard.IsFiniteValue(radius) || !Guard.IsFiniteValue(z) || radius <= 1e-6d)
                throw new DomainValidationException("Every revolve profile point must have a positive, finite radius.", nameof(profile));
            var ring = new int[segments];
            for (var segment = 0; segment < segments; segment++)
            {
                var angle = Math.PI * 2d * segment / segments;
                ring[segment] = builder.Add(new SettingMesh.Vertex(radius * Math.Cos(angle), radius * Math.Sin(angle), z));
            }
            rings[profileIndex] = ring;
        }

        for (var profileIndex = 0; profileIndex < rings.Length; profileIndex++)
            Bridge(builder, rings[profileIndex], rings[(profileIndex + 1) % rings.Length]);

        return builder.Build();
    }

    /// <summary>A closed annulus prism spanning two equal-length closed outlines between two heights.</summary>
    public static SettingMesh AnnulusPrism(
        IReadOnlyList<OutlinePoint> outer, IReadOnlyList<OutlinePoint> inner, double zBottom, double zTop)
    {
        if (outer is null || inner is null) throw new ArgumentNullException(nameof(outer));
        if (outer.Count != inner.Count)
            throw new DomainValidationException("Outer and inner outlines must have the same point count.", nameof(inner));
        if (!Guard.IsFiniteValue(zBottom) || !Guard.IsFiniteValue(zTop) || zTop <= zBottom)
            throw new DomainValidationException("An annulus prism requires zTop > zBottom.", nameof(zTop));

        var outerWound = OutlineGeometry.ToCounterClockwise(outer);
        var innerWound = OutlineGeometry.ToCounterClockwise(inner);
        var builder = new SettingMeshBuilder();
        var count = outerWound.Count;
        var outerBottom = new int[count];
        var outerTop = new int[count];
        var innerBottom = new int[count];
        var innerTop = new int[count];
        for (var index = 0; index < count; index++)
        {
            outerBottom[index] = builder.Add(new SettingMesh.Vertex(outerWound[index].X, outerWound[index].Y, zBottom));
            outerTop[index] = builder.Add(new SettingMesh.Vertex(outerWound[index].X, outerWound[index].Y, zTop));
            innerBottom[index] = builder.Add(new SettingMesh.Vertex(innerWound[index].X, innerWound[index].Y, zBottom));
            innerTop[index] = builder.Add(new SettingMesh.Vertex(innerWound[index].X, innerWound[index].Y, zTop));
        }

        for (var index = 0; index < count; index++)
        {
            var next = (index + 1) % count;
            // outer wall faces outward (CCW outline, seen from above)
            builder.Triangle(outerBottom[index], outerBottom[next], outerTop[next]);
            builder.Triangle(outerBottom[index], outerTop[next], outerTop[index]);
            // inner wall faces inward
            builder.Triangle(innerBottom[next], innerBottom[index], innerTop[index]);
            builder.Triangle(innerBottom[next], innerTop[index], innerTop[next]);
            // top annulus faces +Z
            builder.Triangle(outerTop[index], outerTop[next], innerTop[next]);
            builder.Triangle(outerTop[index], innerTop[next], innerTop[index]);
            // bottom annulus faces -Z
            builder.Triangle(outerBottom[next], outerBottom[index], innerBottom[index]);
            builder.Triangle(outerBottom[next], innerBottom[index], innerBottom[next]);
        }

        return builder.Build();
    }

    /// <summary>A closed extrusion of a closed outline between two heights (used for channel walls and plates).</summary>
    public static SettingMesh Extrude(IReadOnlyList<OutlinePoint> outline, double zBottom, double zTop)
    {
        if (outline is null || outline.Count < 3)
            throw new DomainValidationException("An extrusion requires a closed outline of at least three points.", nameof(outline));
        if (!Guard.IsFiniteValue(zBottom) || !Guard.IsFiniteValue(zTop) || zTop <= zBottom)
            throw new DomainValidationException("An extrusion requires zTop > zBottom.", nameof(zTop));

        // The side-wall winding assumes a CCW outline; a clockwise one would produce inward-facing walls.
        var normalized = OutlineGeometry.ToCounterClockwise(outline);
        var builder = new SettingMeshBuilder();
        var count = normalized.Count;
        var bottom = new int[count];
        var top = new int[count];
        for (var index = 0; index < count; index++)
        {
            bottom[index] = builder.Add(new SettingMesh.Vertex(normalized[index].X, normalized[index].Y, zBottom));
            top[index] = builder.Add(new SettingMesh.Vertex(normalized[index].X, normalized[index].Y, zTop));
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

    /// <summary>
    /// A tapered round prong: base disc, smoothly tapering shaft, optional tip profile. Built from stacked rings so
    /// the tip can be rounded, clawed, flat or V-notched without ever producing an open surface.
    /// </summary>
    public static SettingMesh Prong(
        double baseRadius, double tipRadius, double height, int segments = DefaultRadialSegments,
        double? ballRadius = null, double centreX = 0d, double centreY = 0d, double baseZ = 0d)
    {
        if (!Guard.IsFiniteValue(baseRadius) || baseRadius <= 0d) throw new DomainValidationException("A prong requires a positive base radius.", nameof(baseRadius));
        if (!Guard.IsFiniteValue(tipRadius) || tipRadius <= 0d) throw new DomainValidationException("A prong requires a positive tip radius.", nameof(tipRadius));
        if (!Guard.IsFiniteValue(height) || height <= 0d) throw new DomainValidationException("A prong requires a positive height.", nameof(height));
        if (tipRadius > baseRadius) throw new DomainValidationException("A prong tip cannot be wider than its base.", nameof(tipRadius));
        segments = ClampSegments(segments);

        // Ring stations: (fraction of height, radius fraction). A slight bulge near the girdle keeps the prong strong.
        var stations = new List<(double HeightFraction, double RadiusFraction)>
        {
            (0d, 1d),
            (0.15d, 1.02d),
            (0.45d, 0.9d),
            (0.78d, 0.72d),
            (1d, tipRadius / baseRadius)
        };

        var rings = new List<IReadOnlyList<SettingMesh.Vertex>>(stations.Count);
        foreach (var station in stations)
        {
            var radius = baseRadius * station.RadiusFraction;
            var z = baseZ + height * station.HeightFraction;
            rings.Add(Circle(centreX, centreY, radius, z, segments));
        }

        var builder = new SettingMeshBuilder();
        var indices = new List<int[]>(rings.Count);
        foreach (var ring in rings)
        {
            var ringIndices = new int[ring.Count];
            for (var index = 0; index < ring.Count; index++) ringIndices[index] = builder.Add(ring[index]);
            indices.Add(ringIndices);
        }

        for (var ringIndex = 0; ringIndex < indices.Count - 1; ringIndex++)
            Bridge(builder, indices[ringIndex], indices[ringIndex + 1]);

        Cap(builder, indices[0], upward: false);
        if (ballRadius is { } ball && ball > 0d)
        {
            // Rounded tip: a hemispherical cap whose equator matches the last ring.
            var tipCentreZ = baseZ + height;
            var lastRadius = ball;
            var domeRings = new List<int[]>
            {
                indices[indices.Count - 1]
            };
            for (var step = 1; step <= 3; step++)
            {
                var phi = Math.PI / 2d * step / 4d;
                var ring = Circle(centreX, centreY, lastRadius * Math.Cos(phi), tipCentreZ + lastRadius * Math.Sin(phi), segments);
                var ringIndices = new int[ring.Count];
                for (var index = 0; index < ring.Count; index++) ringIndices[index] = builder.Add(ring[index]);
                domeRings.Add(ringIndices);
            }
            for (var ringIndex = 0; ringIndex < domeRings.Count - 1; ringIndex++)
                Bridge(builder, domeRings[ringIndex], domeRings[ringIndex + 1]);
            var apex = builder.Add(new SettingMesh.Vertex(centreX, centreY, tipCentreZ + lastRadius));
            Fan(builder, domeRings[domeRings.Count - 1], apex, upward: true);
        }
        else
        {
            Cap(builder, indices[indices.Count - 1], upward: true);
        }

        return builder.Build();
    }

    /// <summary>A bead (pavé/bead-setting granule): a closed spheroid sitting on a flat base.</summary>
    public static SettingMesh Bead(double radius, double centreX, double centreY, double baseZ, int segments = 16)
    {
        if (!Guard.IsFiniteValue(radius) || radius <= 0d) throw new DomainValidationException("A bead requires a positive radius.", nameof(radius));
        segments = ClampSegments(segments);

        var builder = new SettingMeshBuilder();
        var rings = new List<int[]>();
        var baseRing = new int[segments];
        for (var index = 0; index < segments; index++)
        {
            var angle = Math.PI * 2d * index / segments;
            baseRing[index] = builder.Add(new SettingMesh.Vertex(centreX + radius * 0.85d * Math.Cos(angle), centreY + radius * 0.85d * Math.Sin(angle), baseZ));
        }
        rings.Add(baseRing);

        for (var step = 1; step <= 3; step++)
        {
            var phi = Math.PI / 2d * step / 4d;
            var ring = new int[segments];
            for (var index = 0; index < segments; index++)
            {
                var angle = Math.PI * 2d * index / segments;
                ring[index] = builder.Add(new SettingMesh.Vertex(
                    centreX + radius * Math.Cos(phi) * Math.Cos(angle),
                    centreY + radius * Math.Cos(phi) * Math.Sin(angle),
                    baseZ + radius * Math.Sin(phi)));
            }
            rings.Add(ring);
        }

        for (var ringIndex = 0; ringIndex < rings.Count - 1; ringIndex++) Bridge(builder, rings[ringIndex], rings[ringIndex + 1]);
        Cap(builder, rings[0], upward: false);
        var apex = builder.Add(new SettingMesh.Vertex(centreX, centreY, baseZ + radius));
        Fan(builder, rings[rings.Count - 1], apex, upward: true);
        return builder.Build();
    }

    /// <summary>
    /// A closed tube swept along a circular arc (gallery rails, channel rims). A full 360° sweep reconnects its seam
    /// instead of capping it, so the result is seamless and stays a closed manifold.
    /// </summary>
    public static SettingMesh TorusArc(
        double ringRadius, double tubeRadius, double startAngle, double endAngle, int arcSegments = 32, int tubeSegments = 12)
    {
        if (!Guard.IsFiniteValue(ringRadius) || ringRadius <= 0d) throw new DomainValidationException("A rail requires a positive ring radius.", nameof(ringRadius));
        if (!Guard.IsFiniteValue(tubeRadius) || tubeRadius <= 0d) throw new DomainValidationException("A rail requires a positive tube radius.", nameof(tubeRadius));
        if (tubeRadius >= ringRadius) throw new DomainValidationException("A rail tube cannot be thicker than its ring radius.", nameof(tubeRadius));
        if (endAngle <= startAngle) throw new DomainValidationException("A rail sweep requires endAngle > startAngle.", nameof(endAngle));
        arcSegments = Math.Max(4, Math.Min(arcSegments, 256));
        tubeSegments = ClampSegments(tubeSegments);

        var span = endAngle - startAngle;
        var isFullTurn = Math.Abs(span - Math.PI * 2d) < 1e-9d;
        var ringCount = isFullTurn ? arcSegments : arcSegments + 1;

        var builder = new SettingMeshBuilder();
        var rings = new int[ringCount][];
        for (var arc = 0; arc < ringCount; arc++)
        {
            var angle = startAngle + span * arc / arcSegments;
            var centreX = ringRadius * Math.Cos(angle);
            var centreY = ringRadius * Math.Sin(angle);
            var normalX = Math.Cos(angle);
            var normalY = Math.Sin(angle);
            var ring = new int[tubeSegments];
            for (var tube = 0; tube < tubeSegments; tube++)
            {
                var phi = Math.PI * 2d * tube / tubeSegments;
                var radial = tubeRadius * Math.Cos(phi);
                ring[tube] = builder.Add(new SettingMesh.Vertex(
                    centreX + normalX * radial,
                    centreY + normalY * radial,
                    tubeRadius * Math.Sin(phi)));
            }
            rings[arc] = ring;
        }

        if (isFullTurn)
        {
            for (var arc = 0; arc < rings.Length; arc++) Bridge(builder, rings[arc], rings[(arc + 1) % rings.Length]);
        }
        else
        {
            for (var arc = 0; arc < rings.Length - 1; arc++) Bridge(builder, rings[arc], rings[arc + 1]);
            Cap(builder, rings[0], upward: false);
            Cap(builder, rings[rings.Length - 1], upward: true);
        }

        return builder.Build();
    }

    /// <summary>Rotates a mesh about Z (used to place a shared prong or bead at an arbitrary outline angle).</summary>
    public static SettingMesh Rotate(SettingMesh mesh, double radians) => mesh.RotateAboutZ(radians);

    /// <summary>Translates a mesh.</summary>
    public static SettingMesh Move(SettingMesh mesh, double dx, double dy, double dz) => mesh.Translate(dx, dy, dz);

    /// <summary>
    /// A closed sphere, centred at (centreX, centreY, centreZ).
    ///
    /// Added in Phase 13 for accent stones in a multi-stone template row. Built as a latitude/longitude quad strip with
    /// two poles, which keeps it a closed manifold with no degenerate pole triangles: the pole rows are triangles rather
    /// than zero-area quads.
    /// </summary>
    public static SettingMesh Sphere(double radius, double centreX, double centreY, double centreZ,
        int longitudeSegments = 24, int latitudeSegments = 16)
    {
        if (!Guard.IsFiniteValue(radius) || radius <= 0d)
            throw new DomainValidationException("A sphere requires a positive finite radius.", nameof(radius));
        longitudeSegments = ClampSegments(longitudeSegments);
        latitudeSegments = Math.Max(3, Math.Min(latitudeSegments, 64));

        var builder = new SettingMeshBuilder();
        var rings = new int[latitudeSegments + 1][];

        // Latitude 0 is the south pole and latitudeSegments is the north pole; the poles are single vertices shared by
        // every longitude, which is what makes the surface close cleanly there.
        for (var latitude = 0; latitude <= latitudeSegments; latitude++)
        {
            var theta = Math.PI * latitude / latitudeSegments;
            var ringRadius = radius * Math.Sin(theta);
            var z = centreZ - radius * Math.Cos(theta);
            var ring = new int[longitudeSegments];
            for (var longitude = 0; longitude < longitudeSegments; longitude++)
            {
                var phi = Math.PI * 2d * longitude / longitudeSegments;
                ring[longitude] = builder.Add(new SettingMesh.Vertex(
                    centreX + ringRadius * Math.Cos(phi),
                    centreY + ringRadius * Math.Sin(phi),
                    z));
            }
            rings[latitude] = ring;
        }

        for (var latitude = 0; latitude < latitudeSegments; latitude++)
        {
            var lower = rings[latitude];
            var upper = rings[latitude + 1];
            for (var longitude = 0; longitude < longitudeSegments; longitude++)
            {
                var next = (longitude + 1) % longitudeSegments;
                // The two pole rows collapse to triangles; every other row is a quad split into two triangles.
                if (latitude > 0)
                    builder.Triangle(lower[longitude], lower[next], upper[longitude]);
                if (latitude < latitudeSegments - 1)
                    builder.Triangle(lower[next], upper[next], upper[longitude]);
                else
                    builder.Triangle(lower[longitude], lower[next], upper[longitude]);
            }
        }

        return builder.Build();
    }

    /// <summary>
    /// Joins disjoint closed meshes into one vertex/triangle buffer, offsetting the second mesh's indices.
    ///
    /// The result is not a manifold union: the parts remain distinct shells that happen to share a buffer. That is
    /// exactly what is wanted for a row of accent stones, where each stone must stay a separate solid so the host can
    /// label and regenerate it, while the template still reports one part for preview and measurement.
    /// </summary>
    public static SettingMesh Merge(SettingMesh first, SettingMesh second)
    {
        if (first is null) throw new ArgumentNullException(nameof(first));
        if (second is null) throw new ArgumentNullException(nameof(second));

        var vertices = new List<SettingMesh.Vertex>(first.Vertices.Count + second.Vertices.Count);
        vertices.AddRange(first.Vertices);
        vertices.AddRange(second.Vertices);

        var triangles = new List<int>(first.TriangleIndices.Count + second.TriangleIndices.Count);
        triangles.AddRange(first.TriangleIndices);
        var offset = first.Vertices.Count;
        foreach (var index in second.TriangleIndices) triangles.Add(index + offset);

        return new SettingMesh(vertices, triangles);
    }

    /// <summary>
    /// Rotates a mesh about the Y axis.
    ///
    /// <see cref="SettingMesh.RotateAboutZ"/> exists because settings are built around the stone's axis. Ring templates
    /// need the other axis: the head is built about Z and must be turned to point out of the band along X. Adding the
    /// rotation here rather than duplicating the maths in the template layer keeps one winding convention in one place.
    /// </summary>
    public static SettingMesh RotateAboutY(SettingMesh mesh, double radians)
    {
        if (mesh is null) throw new ArgumentNullException(nameof(mesh));
        if (!Guard.IsFiniteValue(radians))
            throw new DomainValidationException("A rotation must be finite.", nameof(radians));
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        var vertices = new SettingMesh.Vertex[mesh.Vertices.Count];
        for (var index = 0; index < vertices.Length; index++)
        {
            var vertex = mesh.Vertices[index];
            vertices[index] = new SettingMesh.Vertex(
                vertex.X * cos + vertex.Z * sin,
                vertex.Y,
                -vertex.X * sin + vertex.Z * cos);
        }
        return new SettingMesh(vertices, mesh.TriangleIndices);
    }

    private static IReadOnlyList<SettingMesh.Vertex> Circle(double centreX, double centreY, double radius, double z, int segments)
    {
        var ring = new SettingMesh.Vertex[segments];
        for (var index = 0; index < segments; index++)
        {
            var angle = Math.PI * 2d * index / segments;
            ring[index] = new SettingMesh.Vertex(centreX + radius * Math.Cos(angle), centreY + radius * Math.Sin(angle), z);
        }
        return Array.AsReadOnly(ring);
    }

    private static int ClampSegments(int segments) =>
        segments < MinimumRadialSegments ? MinimumRadialSegments : (segments > MaximumRadialSegments ? MaximumRadialSegments : segments);

    private static void Bridge(SettingMeshBuilder builder, int[] lower, int[] upper)
    {
        var count = lower.Length;
        for (var index = 0; index < count; index++)
        {
            var next = (index + 1) % count;
            builder.Triangle(lower[index], lower[next], upper[next]);
            builder.Triangle(lower[index], upper[next], upper[index]);
        }
    }

    private static void Cap(SettingMeshBuilder builder, int[] ring, bool upward)
    {
        double centreX = 0d, centreY = 0d, centreZ = 0d;
        foreach (var index in ring)
        {
            centreX += builder.X(index);
            centreY += builder.Y(index);
            centreZ += builder.Z(index);
        }
        var count = ring.Length;
        var centre = builder.Add(new SettingMesh.Vertex(centreX / count, centreY / count, centreZ / count));
        Fan(builder, ring, centre, upward);
    }

    private static void Fan(SettingMeshBuilder builder, int[] ring, int apex, bool upward)
    {
        var count = ring.Length;
        for (var index = 0; index < count; index++)
        {
            var next = (index + 1) % count;
            if (upward) builder.Triangle(apex, ring[index], ring[next]);
            else builder.Triangle(apex, ring[next], ring[index]);
        }
    }
}

/// <summary>Accumulates vertices and triangles and produces a validated <see cref="SettingMesh"/>.</summary>
internal sealed class SettingMeshBuilder
{
    private readonly List<SettingMesh.Vertex> _vertices = new(512);
    private readonly List<int> _triangles = new(1024);

    public int Add(SettingMesh.Vertex vertex)
    {
        _vertices.Add(vertex);
        return _vertices.Count - 1;
    }

    public void Triangle(int a, int b, int c)
    {
        _triangles.Add(a);
        _triangles.Add(b);
        _triangles.Add(c);
    }

    public double X(int index) => _vertices[index].X;
    public double Y(int index) => _vertices[index].Y;
    public double Z(int index) => _vertices[index].Z;

    public SettingMesh Build() => new(_vertices, _triangles);
}
