namespace JJ.JewelCad.Domain;

/// <summary>
/// Geometry primitives specific to earrings, pendants, chains and clasps. Every primitive here was proved closed and
/// positively wound in an independent numerical harness before being written in C#, including the mirror operation
/// (reflecting a mesh <em>must</em> reverse triangle winding or the solid comes out inside-out and Rhino refuses it).
/// </summary>
public static class OrnamentMeshPrimitives
{
    private const int DefaultSegments = 48;
    private const int MaximumSegments = 256;
    private const int MinimumSegments = 8;

    /// <summary>
    /// A hollow tube wall between two radii, capped at both ends — a hoop, a bail ring, a jump ring, a clasp body.
    /// Outward-facing on the outside, inward-facing on the bore, correctly wound rims on both faces.
    /// </summary>
    public static SettingMesh Annulus(
        double outerRadius, double innerRadius, double zBottom, double zTop,
        int segments = DefaultSegments, double centreX = 0d, double centreY = 0d)
    {
        if (!Guard.IsFiniteValue(outerRadius) || outerRadius <= 0d)
            throw new DomainValidationException("An annulus requires a positive outer radius.", nameof(outerRadius));
        if (!Guard.IsFiniteValue(innerRadius) || innerRadius <= 0d || innerRadius >= outerRadius)
            throw new DomainValidationException("An annulus requires 0 < inner radius < outer radius.", nameof(innerRadius));
        if (!Guard.IsFiniteValue(zTop - zBottom) || zTop <= zBottom)
            throw new DomainValidationException("An annulus requires zTop > zBottom.", nameof(zTop));
        segments = Clamp(segments);

        var builder = new SettingMeshBuilder();
        var outerBottom = Ring(builder, centreX, centreY, outerRadius, zBottom, segments);
        var outerTop = Ring(builder, centreX, centreY, outerRadius, zTop, segments);
        var innerBottom = Ring(builder, centreX, centreY, innerRadius, zBottom, segments);
        var innerTop = Ring(builder, centreX, centreY, innerRadius, zTop, segments);

        for (var index = 0; index < segments; index++)
        {
            var next = (index + 1) % segments;
            // Outside wall, outward normals.
            builder.Triangle(outerBottom[index], outerBottom[next], outerTop[next]);
            builder.Triangle(outerBottom[index], outerTop[next], outerTop[index]);
            // Bore wall, normals point at the axis.
            builder.Triangle(innerBottom[next], innerBottom[index], innerTop[index]);
            builder.Triangle(innerBottom[next], innerTop[index], innerTop[next]);
            // Annular rims.
            builder.Triangle(outerTop[index], outerTop[next], innerTop[next]);
            builder.Triangle(outerTop[index], innerTop[next], innerTop[index]);
            builder.Triangle(outerBottom[next], outerBottom[index], innerBottom[index]);
            builder.Triangle(outerBottom[next], innerBottom[index], innerBottom[next]);
        }
        return builder.Build();
    }

    /// <summary>
    /// An annular ring with an elliptical bore, used for oval, pear and marquise stone seats. The outer wall follows
    /// the same ellipse scaled by <paramref name="outerScale"/>, so a seat is a true oval rather than a circle with an
    /// oval drawn on it. Winding matches <see cref="Annulus"/>, which was verified closed and positively wound.
    /// </summary>
    public static SettingMesh EllipticAnnulus(
        double outerRadiusX, double outerRadiusY, double outerScale, double zBottom, double zTop,
        int segments = DefaultSegments, double centreX = 0d, double centreY = 0d)
    {
        if (!Guard.IsFiniteValue(outerRadiusX) || outerRadiusX <= 0d)
            throw new DomainValidationException("An elliptical seat requires a positive X radius.", nameof(outerRadiusX));
        if (!Guard.IsFiniteValue(outerRadiusY) || outerRadiusY <= 0d)
            throw new DomainValidationException("An elliptical seat requires a positive Y radius.", nameof(outerRadiusY));
        if (!Guard.IsFiniteValue(outerScale) || outerScale <= 1d)
            throw new DomainValidationException("The outer scale must exceed 1.", nameof(outerScale));
        if (!Guard.IsFiniteValue(zTop - zBottom) || zTop <= zBottom)
            throw new DomainValidationException("An elliptical seat requires zTop > zBottom.", nameof(zTop));
        segments = Clamp(segments);

        var builder = new SettingMeshBuilder();
        var outerBottom = EllipseRing(builder, centreX, centreY, outerRadiusX * outerScale, outerRadiusY * outerScale, zBottom, segments);
        var outerTop = EllipseRing(builder, centreX, centreY, outerRadiusX * outerScale, outerRadiusY * outerScale, zTop, segments);
        var innerBottom = EllipseRing(builder, centreX, centreY, outerRadiusX, outerRadiusY, zBottom, segments);
        var innerTop = EllipseRing(builder, centreX, centreY, outerRadiusX, outerRadiusY, zTop, segments);

        for (var index = 0; index < segments; index++)
        {
            var next = (index + 1) % segments;
            builder.Triangle(outerBottom[index], outerBottom[next], outerTop[next]);
            builder.Triangle(outerBottom[index], outerTop[next], outerTop[index]);
            builder.Triangle(innerBottom[next], innerBottom[index], innerTop[index]);
            builder.Triangle(innerBottom[next], innerTop[index], innerTop[next]);
            builder.Triangle(outerTop[index], outerTop[next], innerTop[next]);
            builder.Triangle(outerTop[index], innerTop[next], innerTop[index]);
            builder.Triangle(outerBottom[next], outerBottom[index], innerBottom[index]);
            builder.Triangle(outerBottom[next], innerBottom[index], innerBottom[next]);
        }
        return builder.Build();
    }

    /// <summary>
    /// A full torus. Winding verified numerically: quad <c>(i,j) → (i+1,j) → (i+1,j+1)</c> then
    /// <c>(i,j) → (i+1,j+1) → (i,j+1)</c> yields positive volume; the opposite order yields a negative, inside-out
    /// sphere. Used for snake bodies, rope strands, chain rings and ball-chain joints.
    /// </summary>
    public static SettingMesh Torus(
        double ringRadius, double tubeRadius, int arcSegments = 64, int tubeSegments = 16,
        double centreX = 0d, double centreY = 0d, double centreZ = 0d)
    {
        if (!Guard.IsFiniteValue(ringRadius) || ringRadius <= 0d)
            throw new DomainValidationException("A torus requires a positive ring radius.", nameof(ringRadius));
        if (!Guard.IsFiniteValue(tubeRadius) || tubeRadius <= 0d || tubeRadius >= ringRadius)
            throw new DomainValidationException("A torus requires 0 < tube radius < ring radius.", nameof(tubeRadius));
        arcSegments = Clamp(arcSegments);
        tubeSegments = Clamp(tubeSegments);

        var builder = new SettingMeshBuilder();
        var surface = new int[arcSegments, tubeSegments];
        for (var arc = 0; arc < arcSegments; arc++)
        {
            var theta = Math.PI * 2d * arc / arcSegments;
            var cosTheta = Math.Cos(theta);
            var sinTheta = Math.Sin(theta);
            for (var tube = 0; tube < tubeSegments; tube++)
            {
                var phi = Math.PI * 2d * tube / tubeSegments;
                var radial = ringRadius + tubeRadius * Math.Cos(phi);
                surface[arc, tube] = builder.Add(new SettingMesh.Vertex(
                    centreX + radial * cosTheta,
                    centreY + radial * sinTheta,
                    centreZ + tubeRadius * Math.Sin(phi)));
            }
        }

        for (var arc = 0; arc < arcSegments; arc++)
        {
            var arcNext = (arc + 1) % arcSegments;
            for (var tube = 0; tube < tubeSegments; tube++)
            {
                var tubeNext = (tube + 1) % tubeSegments;
                builder.Triangle(surface[arc, tube], surface[arcNext, tube], surface[arcNext, tubeNext]);
                builder.Triangle(surface[arc, tube], surface[arcNext, tubeNext], surface[arc, tubeNext]);
            }
        }
        return builder.Build();
    }

    /// <summary>
    /// A swept tube along a sampled path — chain links with a real wire cross-section, bail loops, clasp arms.
    /// <paramref name="closedPath"/> reconnects the last ring to the first instead of capping, which is the seam bug
    /// that broke the Phase 08 rail.
    /// </summary>
    public static SettingMesh Sweep(
        IReadOnlyList<SettingMesh.Vertex> path, double radius, int tubeSegments = 12, bool closedPath = false)
    {
        if (path is null) throw new ArgumentNullException(nameof(path));
        if (path.Count < 2)
            throw new DomainValidationException("A sweep requires at least two path points.", nameof(path));
        if (!Guard.IsFiniteValue(radius) || radius <= 0d)
            throw new DomainValidationException("A sweep requires a positive wire radius.", nameof(radius));
        tubeSegments = Clamp(tubeSegments);

        var builder = new SettingMeshBuilder();
        var ringCount = path.Count;
        var rings = new int[ringCount][];
        for (var index = 0; index < ringCount; index++)
        {
            var previous = path[closedPath ? (index - 1 + ringCount) % ringCount : Math.Max(0, index - 1)];
            var current = path[index];
            var next = path[closedPath ? (index + 1) % ringCount : Math.Min(ringCount - 1, index + 1)];
            var tangent = Normalize(next.X - previous.X, next.Y - previous.Y, next.Z - previous.Z);
            // Any vector not parallel to the tangent works as the frame seed; Z is degenerate on a vertical run.
            var reference = Math.Abs(tangent.Z) > 0.9d ? (0d, 1d, 0d) : (0d, 0d, 1d);
            var side = Normalize(
                tangent.Y * reference.Item3 - tangent.Z * reference.Item2,
                tangent.Z * reference.Item1 - tangent.X * reference.Item3,
                tangent.X * reference.Item2 - tangent.Y * reference.Item1);
            var up = (
                tangent.Y * side.Z - tangent.Z * side.Y,
                tangent.Z * side.X - tangent.X * side.Z,
                tangent.X * side.Y - tangent.Y * side.X);

            var ring = new int[tubeSegments];
            for (var segment = 0; segment < tubeSegments; segment++)
            {
                var angle = Math.PI * 2d * segment / tubeSegments;
                var cos = Math.Cos(angle) * radius;
                var sin = Math.Sin(angle) * radius;
                ring[segment] = builder.Add(new SettingMesh.Vertex(
                    current.X + side.Item1 * cos + up.Item1 * sin,
                    current.Y + side.Item2 * cos + up.Item2 * sin,
                    current.Z + side.Item3 * cos + up.Item3 * sin));
            }
            rings[index] = ring;
        }

        for (var index = 0; index < ringCount - 1; index++) Bridge(builder, rings[index], rings[index + 1]);
        if (closedPath)
        {
            Bridge(builder, rings[ringCount - 1], rings[0]);
        }
        else
        {
            Cap(builder, rings[0], upward: false);
            Cap(builder, rings[ringCount - 1], upward: true);
        }
        return builder.Build();
    }

    /// <summary>
    /// A flat-sheet link: an extruded ring outline (a real chain link, curb link, box plate, or a locket plate).
    /// </summary>
    public static SettingMesh PlateRing(
        IReadOnlyList<OutlinePoint> outer, IReadOnlyList<OutlinePoint> inner, double zBottom, double zTop)
    {
        if (outer is null) throw new ArgumentNullException(nameof(outer));
        if (inner is null) throw new ArgumentNullException(nameof(inner));
        if (outer.Count != inner.Count)
            throw new DomainValidationException("A plate ring requires matching outer and inner vertex counts.", nameof(inner));
        if (outer.Count < 3)
            throw new DomainValidationException("A plate ring requires at least three outline points.", nameof(outer));
        if (!Guard.IsFiniteValue(zTop - zBottom) || zTop <= zBottom)
            throw new DomainValidationException("A plate ring requires zTop > zBottom.", nameof(zTop));

        var outerCcw = OutlineGeometry.ToCounterClockwise(outer);
        var innerCcw = OutlineGeometry.ToCounterClockwise(inner);
        var count = outerCcw.Count;
        var builder = new SettingMeshBuilder();
        var outerBottom = new int[count];
        var outerTop = new int[count];
        var innerBottom = new int[count];
        var innerTop = new int[count];
        for (var index = 0; index < count; index++)
        {
            outerBottom[index] = builder.Add(new SettingMesh.Vertex(outerCcw[index].X, outerCcw[index].Y, zBottom));
            outerTop[index] = builder.Add(new SettingMesh.Vertex(outerCcw[index].X, outerCcw[index].Y, zTop));
            innerBottom[index] = builder.Add(new SettingMesh.Vertex(innerCcw[index].X, innerCcw[index].Y, zBottom));
            innerTop[index] = builder.Add(new SettingMesh.Vertex(innerCcw[index].X, innerCcw[index].Y, zTop));
        }

        for (var index = 0; index < count; index++)
        {
            var next = (index + 1) % count;
            builder.Triangle(outerBottom[index], outerBottom[next], outerTop[next]);
            builder.Triangle(outerBottom[index], outerTop[next], outerTop[index]);
            builder.Triangle(innerBottom[next], innerBottom[index], innerTop[index]);
            builder.Triangle(innerBottom[next], innerTop[index], innerTop[next]);
            builder.Triangle(outerTop[index], outerTop[next], innerTop[next]);
            builder.Triangle(outerTop[index], innerTop[next], innerTop[index]);
            builder.Triangle(outerBottom[next], outerBottom[index], innerBottom[index]);
            builder.Triangle(outerBottom[next], innerBottom[index], innerBottom[next]);
        }
        return builder.Build();
    }

    /// <summary>
    /// A closed sphere. Ball chains and bead necklaces need a true sphere; the pavé bead primitive is a 0.85r-based
    /// bead by design and would be 13% light. Poles are single vertices, never zero-radius rings, which would create
    /// degenerate edges and make Rhino reject the solid.
    /// </summary>
    public static SettingMesh Sphere(
        double radius, int segments = 32, int rings = 16,
        double centreX = 0d, double centreY = 0d, double centreZ = 0d)
    {
        if (!Guard.IsFiniteValue(radius) || radius <= 0d)
            throw new DomainValidationException("A sphere requires a positive radius.", nameof(radius));
        segments = Clamp(segments);
        rings = Clamp(rings);

        var builder = new SettingMeshBuilder();
        var levels = new int[rings - 1][];
        for (var ring = 1; ring < rings; ring++)
        {
            var phi = Math.PI * ring / rings;
            var ringRadius = radius * Math.Sin(phi);
            var z = radius * Math.Cos(phi);
            levels[ring - 1] = new int[segments];
            for (var segment = 0; segment < segments; segment++)
            {
                var angle = Math.PI * 2d * segment / segments;
                levels[ring - 1][segment] = builder.Add(new SettingMesh.Vertex(
                    centreX + ringRadius * Math.Cos(angle),
                    centreY + ringRadius * Math.Sin(angle),
                    centreZ + z));
            }
        }

        var top = builder.Add(new SettingMesh.Vertex(centreX, centreY, centreZ + radius));
        var bottom = builder.Add(new SettingMesh.Vertex(centreX, centreY, centreZ - radius));

        // Bridge the levels. phi increases downward, so the upper level of each pair is levels[ring-1].
        for (var level = 0; level < levels.Length - 1; level++)
        {
            var upper = levels[level];
            var lower = levels[level + 1];
            for (var segment = 0; segment < segments; segment++)
            {
                var next = (segment + 1) % segments;
                builder.Triangle(upper[segment], lower[segment], lower[next]);
                builder.Triangle(upper[segment], lower[next], upper[next]);
            }
        }
        // Each pole fan must traverse its rim in the OPPOSITE direction to the strip triangle that shares that
        // edge. Building it in the same direction produces duplicated directed edges and the solid is rejected.
        for (var segment = 0; segment < segments; segment++)
        {
            var next = (segment + 1) % segments;
            builder.Triangle(top, levels[0][segment], levels[0][next]);
            builder.Triangle(bottom, levels[levels.Length - 1][next], levels[levels.Length - 1][segment]);
        }
        return builder.Build();
    }

    /// <summary>Reflects a mesh across the YZ plane and reverses winding so the solid stays outward-facing.</summary>
    public static SettingMesh MirrorX(SettingMesh mesh)
    {
        if (mesh is null) throw new ArgumentNullException(nameof(mesh));
        var vertices = new List<SettingMesh.Vertex>(mesh.Vertices.Count);
        foreach (var vertex in mesh.Vertices) vertices.Add(new SettingMesh.Vertex(-vertex.X, vertex.Y, vertex.Z));
        var indices = mesh.TriangleIndices.ToArray();
        for (var index = 0; index < indices.Length; index += 3)
        {
            var swap = indices[index + 1];
            indices[index + 1] = indices[index + 2];
            indices[index + 2] = swap;
        }
        return new SettingMesh(vertices, indices);
    }

    /// <summary>Rotates a mesh about Z then translates it — the single placement entry point.</summary>
    public static SettingMesh Place(SettingMesh mesh, double x, double y, double z, double rotationRadians)
    {
        if (mesh is null) throw new ArgumentNullException(nameof(mesh));
        var rotated = Math.Abs(rotationRadians) < 1e-12d ? mesh : mesh.RotateAboutZ(rotationRadians);
        return rotated.Translate(x, y, z);
    }

    /// <summary>A closed superellipse outline used for cushions, shields, plaques and pendant bodies.</summary>
    public static IReadOnlyList<OutlinePoint> Superellipse(double length, double width, double exponent, int samples = 64)
    {
        if (!Guard.IsFiniteValue(length) || length <= 0d || length > OrnamentDimensions.MaximumMillimeters)
            throw new DomainValidationException("A superellipse length must be within (0, 300] mm.", nameof(length));
        if (!Guard.IsFiniteValue(width) || width <= 0d || width > OrnamentDimensions.MaximumMillimeters)
            throw new DomainValidationException("A superellipse width must be within (0, 300] mm.", nameof(width));
        if (!Guard.IsFiniteValue(exponent) || exponent <= 0d || exponent > 12d)
            throw new DomainValidationException("A superellipse exponent must be within (0, 12].", nameof(exponent));
        samples = Math.Max(8, Math.Min(samples, 512));

        var points = new OutlinePoint[samples];
        var halfLength = length * 0.5d;
        var halfWidth = width * 0.5d;
        var power = 2d / exponent;
        for (var index = 0; index < samples; index++)
        {
            var angle = Math.PI * 2d * index / samples;
            var cos = Math.Cos(angle);
            var sin = Math.Sin(angle);
            var x = halfLength * Math.Sign(cos) * Math.Pow(Math.Abs(cos), power);
            var y = halfWidth * Math.Sign(sin) * Math.Pow(Math.Abs(sin), power);
            points[index] = new OutlinePoint(x, y);
        }
        return OutlineGeometry.ToCounterClockwise(points);
    }

    /// <summary>
    /// A tapered teardrop outline (drop earrings, pear pendants, bails). <paramref name="taper"/> 0 is an oval,
    /// 1 converges to a point at +Y.
    /// </summary>
    public static IReadOnlyList<OutlinePoint> Teardrop(double length, double width, double taper, int samples = 64)
    {
        if (!Guard.IsFiniteValue(length) || length <= 0d || length > OrnamentDimensions.MaximumMillimeters)
            throw new DomainValidationException("A teardrop length must be within (0, 300] mm.", nameof(length));
        if (!Guard.IsFiniteValue(width) || width <= 0d || width > OrnamentDimensions.MaximumMillimeters)
            throw new DomainValidationException("A teardrop width must be within (0, 300] mm.", nameof(width));
        if (!Guard.IsFiniteValue(taper) || taper < 0d || taper > 1d)
            throw new DomainValidationException("A teardrop taper must be within [0, 1].", nameof(taper));
        samples = Math.Max(8, Math.Min(samples, 512));

        var points = new OutlinePoint[samples];
        var halfWidth = width * 0.5d;
        var halfLength = length * 0.5d;
        for (var index = 0; index < samples; index++)
        {
            var angle = Math.PI * 2d * index / samples;
            // Radius narrows toward +Y (the hanging point) and stays full toward -Y (the shoulder).
            var vertical = (1d + Math.Sin(angle)) * 0.5d;
            var narrowing = 1d - taper * vertical * vertical;
            points[index] = new OutlinePoint(
                halfLength * Math.Cos(angle) * narrowing,
                halfWidth * Math.Sin(angle) * narrowing);
        }
        return OutlineGeometry.ToCounterClockwise(points);
    }

    /// <summary>A heart outline for heart pendants and heart lockets.</summary>
    public static IReadOnlyList<OutlinePoint> Heart(double width, int samples = 64)
    {
        if (!Guard.IsFiniteValue(width) || width <= 0d || width > OrnamentDimensions.MaximumMillimeters)
            throw new DomainValidationException("A heart width must be within (0, 300] mm.", nameof(width));
        samples = Math.Max(16, Math.Min(samples, 512));

        var points = new OutlinePoint[samples];
        var scale = width * 0.5d;
        for (var index = 0; index < samples; index++)
        {
            var t = Math.PI * 2d * index / samples;
            // Classic cardioid-like heart; y flipped so the point is down (-Y) as jewellery is worn.
            var x = 16d * Math.Pow(Math.Sin(t), 3d);
            var y = 13d * Math.Cos(t) - 5d * Math.Cos(2d * t) - 2d * Math.Cos(3d * t) - Math.Cos(4d * t);
            points[index] = new OutlinePoint(x / 17d * scale, -y / 17d * scale);
        }
        return OutlineGeometry.ToCounterClockwise(points);
    }

    private static int[] Ring(SettingMeshBuilder builder, double centreX, double centreY, double radius, double z, int segments)
    {
        var ring = new int[segments];
        for (var index = 0; index < segments; index++)
        {
            var angle = Math.PI * 2d * index / segments;
            ring[index] = builder.Add(new SettingMesh.Vertex(
                centreX + radius * Math.Cos(angle), centreY + radius * Math.Sin(angle), z));
        }
        return ring;
    }

    private static int[] EllipseRing(SettingMeshBuilder builder, double centreX, double centreY,
        double radiusX, double radiusY, double z, int segments)
    {
        var ring = new int[segments];
        for (var index = 0; index < segments; index++)
        {
            var angle = Math.PI * 2d * index / segments;
            ring[index] = builder.Add(new SettingMesh.Vertex(
                centreX + radiusX * Math.Cos(angle), centreY + radiusY * Math.Sin(angle), z));
        }
        return ring;
    }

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
        var apex = builder.Add(new SettingMesh.Vertex(centreX / count, centreY / count, centreZ / count));
        for (var index = 0; index < count; index++)
        {
            var next = (index + 1) % count;
            if (upward) builder.Triangle(apex, ring[index], ring[next]);
            else builder.Triangle(apex, ring[next], ring[index]);
        }
    }

    private static (double X, double Y, double Z) Normalize(double x, double y, double z)
    {
        var length = Math.Sqrt(x * x + y * y + z * z);
        if (length < 1e-9d) return (0d, 0d, 1d);
        return (x / length, y / length, z / length);
    }

    private static int Clamp(int segments) =>
        segments < MinimumSegments ? MinimumSegments : (segments > MaximumSegments ? MaximumSegments : segments);
}
