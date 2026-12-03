namespace JJ.JewelCad.Domain;

/// <summary>
/// Builds the standard SubD primitives as control cages at a requested size, so the host and the offline tests
/// start from the same topology.
///
/// Every primitive except <see cref="SubdPrimitive.Plane"/> comes out as a closed quad cage: each undirected edge is
/// shared by exactly two faces, and the two faces traverse it in opposite directions. That is <em>measured</em> by
/// <see cref="Orient"/> rather than asserted here, because a cage that looks closed but is wound inconsistently
/// subdivides into a surface with flipped patches, and Rhino then refuses to convert it.
///
/// Two constructions are worth naming. A tube is capped by a quad <em>grid</em> whose boundary has exactly as many
/// edges as the tube has segments; a centre fan would need triangles, and a triangle cannot be a SubD face here. The
/// grid is then projected onto the end circle, so the cap is smooth rather than a flat lid. A torus needs no cap at
/// all, which is why it is the cheapest closed cage to reason about.
/// </summary>
public static class SubdPrimitives
{
    /// <summary>
    /// The exact face count each primitive's base cage has. It is a property of the construction below, and it is
    /// asserted against the built cage so the two cannot drift apart.
    /// </summary>
    public static int BaseFaceCount(SubdPrimitive primitive) => primitive switch
    {
        SubdPrimitive.Box => 6,
        SubdPrimitive.Sphere => 24,
        SubdPrimitive.Cylinder => 16,
        SubdPrimitive.Cone => 16,
        SubdPrimitive.Torus => 32,
        SubdPrimitive.Plane => 1,
        SubdPrimitive.Extrusion => 6,
        SubdPrimitive.Revolve => 32,
        _ => throw new DomainValidationException($"'{primitive}' is not a supported SubD primitive.",
            nameof(primitive))
    };

    /// <summary>
    /// Builds the cage for a primitive, subdivided as the configuration asks.
    ///
    /// The face-count envelope is checked against the cage that was actually built, not against a constant: a cage
    /// with more base faces than the caller expected must not be allowed to subdivide into an allocation the process
    /// cannot survive.
    /// </summary>
    public static SubdCage Build(SubdConfiguration configuration)
    {
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        var size = configuration.SizeMillimeters;
        var cage = configuration.Primitive switch
        {
            SubdPrimitive.Box => CreateBox(size),
            SubdPrimitive.Sphere => CreateSphere(size),
            SubdPrimitive.Cylinder => CreateCylinder(size),
            SubdPrimitive.Cone => CreateCone(size),
            SubdPrimitive.Torus => CreateTorus(size),
            SubdPrimitive.Plane => CreatePlane(size),
            SubdPrimitive.Extrusion => CreateExtrusion(size),
            SubdPrimitive.Revolve => CreateRevolved(size),
            _ => throw new DomainValidationException(
                $"'{configuration.Primitive}' is not a supported SubD primitive.", nameof(configuration))
        };

        if (cage.FaceCount != BaseFaceCount(configuration.Primitive))
            throw new InvalidOperationException(
                $"The built {configuration.Primitive} cage has {cage.FaceCount} faces, but its declared base " +
                $"face count is {BaseFaceCount(configuration.Primitive)}.");

        if (configuration.Subdivisions == 0) return cage;

        long projected = cage.FaceCount;
        for (var step = 0; step < configuration.Subdivisions; step++) projected *= 4;
        if (projected > AdvancedGeometryBounds.MaximumSubdFaces)
            throw new DomainValidationException(
                $"Subdividing a {cage.FaceCount}-face cage {configuration.Subdivisions} times would produce " +
                $"{projected} faces, above the {AdvancedGeometryBounds.MaximumSubdFaces}-face envelope.",
                nameof(configuration));

        return cage.Subdivide(configuration.Subdivisions);
    }

    // ------------------------------------------------------------------ primitives

    /// <summary>Six quads, twelve edges, eight corners. The only cage where every vertex has valence three.</summary>
    public static SubdCage CreateBox(double sizeMillimeters)
    {
        var half = ValidateSize(sizeMillimeters) / 2d;
        var vertices = new List<SubdVertex>(8)
        {
            new(new SurfacePoint3(-half, -half, -half)),
            new(new SurfacePoint3(half, -half, -half)),
            new(new SurfacePoint3(half, half, -half)),
            new(new SurfacePoint3(-half, half, -half)),
            new(new SurfacePoint3(-half, -half, half)),
            new(new SurfacePoint3(half, -half, half)),
            new(new SurfacePoint3(half, half, half)),
            new(new SurfacePoint3(-half, half, half))
        };
        var faces = new List<SubdFace>(6)
        {
            new(0, 3, 2, 1),
            new(4, 5, 6, 7),
            new(0, 1, 5, 4),
            new(1, 2, 6, 5),
            new(2, 3, 7, 6),
            new(3, 0, 4, 7)
        };
        return Finish(new SubdCage(vertices, faces), SubdPrimitive.Box);
    }

    /// <summary>
    /// A rounded form. A cube's limit surface under Catmull-Clark is already the closest quad-cage sphere, so the
    /// sphere is a box subdivided once (six faces become twenty-four) rather than a cage with special poles.
    /// </summary>
    public static SubdCage CreateSphere(double sizeMillimeters) =>
        Finish(CreateBox(sizeMillimeters).Subdivide(1), SubdPrimitive.Sphere);

    /// <summary>A capped tube: eight segments, capped at both ends by a two-by-two quad grid projected onto the end.</summary>
    public static SubdCage CreateCylinder(double sizeMillimeters)
    {
        var radius = ValidateSize(sizeMillimeters) / 2d;
        return Tube(radius, radius, radius * 2d, segments: 8, SubdPrimitive.Cylinder);
    }

    /// <summary>
    /// A cone: a tube whose top radius is small but non-zero. It is deliberately not zero, because collapsing the
    /// top ring to a point would force a triangle fan, and a cage of triangles is not a SubD quad cage.
    /// </summary>
    public static SubdCage CreateCone(double sizeMillimeters)
    {
        var radius = ValidateSize(sizeMillimeters) / 2d;
        return Tube(radius, radius * 0.12d, radius * 2d, segments: 8, SubdPrimitive.Cone);
    }

    /// <summary>A real torus cage: a ring of rings, every edge used twice, no caps and no poles.</summary>
    public static SubdCage CreateTorus(double sizeMillimeters)
    {
        var major = ValidateSize(sizeMillimeters) / 2d;
        return Finish(RingTorus(major, major / 3d, majorSegments: 8, minorSegments: 4), SubdPrimitive.Torus);
    }

    /// <summary>
    /// A single quad. This is the one cage with a boundary, and that is the point: a SubD plane starts open, and the
    /// caller's later extrusion or thickening is what closes it. It is not run through <see cref="Orient"/> because
    /// there is no interior to orient around.
    /// </summary>
    public static SubdCage CreatePlane(double sizeMillimeters)
    {
        var half = ValidateSize(sizeMillimeters) / 2d;
        var vertices = new List<SubdVertex>(4)
        {
            new(new SurfacePoint3(-half, -half, 0d)),
            new(new SurfacePoint3(half, -half, 0d)),
            new(new SurfacePoint3(half, half, 0d)),
            new(new SurfacePoint3(-half, half, 0d))
        };
        var faces = new List<SubdFace>(1) { new(0, 1, 2, 3) };
        return new SubdCage(vertices, faces);
    }

    /// <summary>A box stretched along one axis: a real extrusion profile, not a uniformly scaled cube.</summary>
    public static SubdCage CreateExtrusion(double sizeMillimeters)
    {
        var widened = CreateBox(sizeMillimeters);
        var vertices = widened.Vertices
            .Select(vertex => new SubdVertex(new SurfacePoint3(
                vertex.Position.X, vertex.Position.Y, vertex.Position.Z * 2d)))
            .ToArray();
        return Finish(new SubdCage(vertices, widened.Faces), SubdPrimitive.Extrusion);
    }

    /// <summary>
    /// A revolved square profile: the rounded band most jewellery surrounds start from. It is a torus whose tube is
    /// thicker relative to its ring, which is exactly what a revolved profile looks like.
    /// </summary>
    public static SubdCage CreateRevolved(double sizeMillimeters)
    {
        var major = ValidateSize(sizeMillimeters) / 2d;
        return Finish(RingTorus(major, major / 4d, majorSegments: 8, minorSegments: 4),
            SubdPrimitive.Revolve);
    }

    // ------------------------------------------------------------------ construction

    private static double ValidateSize(double sizeMillimeters)
    {
        if (!Guard.IsFiniteValue(sizeMillimeters) ||
            sizeMillimeters < AdvancedGeometryBounds.MinimumFeatureMillimetres ||
            sizeMillimeters > AdvancedGeometryBounds.MaximumMillimetres)
            throw new DomainValidationException(
                $"A SubD size must be within [{AdvancedGeometryBounds.MinimumFeatureMillimetres}, " +
                $"{AdvancedGeometryBounds.MaximumMillimetres}] mm.", nameof(sizeMillimeters));
        return sizeMillimeters;
    }

    /// <summary>
    /// Two rings of <paramref name="segments"/> vertices joined by quads, with each end closed by a quad grid.
    /// Segment counts must be multiples of four so the cap grid's boundary matches the tube's opening exactly.
    /// </summary>
    private static SubdCage Tube(double bottomRadius, double topRadius, double height, int segments,
        SubdPrimitive primitive)
    {
        if (segments % 4 != 0)
            throw new ArgumentOutOfRangeException(nameof(segments), "A tube needs a multiple of four segments.");

        var vertices = new List<SubdVertex>(segments * 2 + 8);
        for (var ring = 0; ring < 2; ring++)
        {
            var radius = ring == 0 ? bottomRadius : topRadius;
            var z = ring == 0 ? -height / 2d : height / 2d;
            for (var index = 0; index < segments; index++)
            {
                var angle = 2d * Math.PI * index / segments;
                vertices.Add(new SubdVertex(new SurfacePoint3(
                    radius * Math.Cos(angle), radius * Math.Sin(angle), z)));
            }
        }

        var faces = new List<SubdFace>(segments + 16);
        for (var index = 0; index < segments; index++)
        {
            var next = (index + 1) % segments;
            faces.Add(new SubdFace(index, next, segments + next, segments + index));
        }

        var bottomRing = Enumerable.Range(0, segments).ToArray();
        var topRing = Enumerable.Range(segments, segments).ToArray();
        UnitCap(vertices, faces, bottomRing, -height / 2d, bottomRadius);
        UnitCap(vertices, faces, topRing, height / 2d, topRadius);

        return Finish(new SubdCage(vertices, faces), primitive);
    }

    /// <summary>
    /// Closes a ring of 4k vertices with a k-by-k grid of quads whose outer boundary is exactly that ring.
    ///
    /// Each grid point is projected from the unit square onto the unit disc by keeping its direction from the centre
    /// and its Chebyshev radius, which maps the square's boundary onto the circle's boundary and the inside onto the
    /// inside. The result is a smooth cap made only of quads.
    /// </summary>
    private static void UnitCap(List<SubdVertex> vertices, List<SubdFace> faces, IReadOnlyList<int> ring,
        double z, double radius)
    {
        var count = ring.Count;
        if (count % 4 != 0)
            throw new ArgumentOutOfRangeException(nameof(ring), "A cap needs a multiple of four boundary vertices.");
        var k = count / 4;

        // Grid index -> vertex index, and the boundary order that must match the ring. The grid is seeded with -1
        // because vertex 0 is a real vertex: using 0 as "unset" would treat the first vertex as an empty cell.
        var grid = new int[k + 1, k + 1];
        for (var i = 0; i <= k; i++)
        for (var j = 0; j <= k; j++)
            grid[i, j] = -1;
        var boundaryOrder = new List<(int I, int J)>(count);
        for (var i = 0; i <= k; i++) boundaryOrder.Add((i, 0));
        for (var j = 1; j <= k; j++) boundaryOrder.Add((k, j));
        for (var i = k - 1; i >= 0; i--) boundaryOrder.Add((i, k));
        for (var j = k - 1; j >= 1; j--) boundaryOrder.Add((0, j));

        if (boundaryOrder.Count != count)
            throw new InvalidOperationException("The cap grid boundary does not match the ring it closes.");

        for (var index = 0; index < count; index++)
        {
            var (i, j) = boundaryOrder[index];
            grid[i, j] = ring[index];
        }

        for (var i = 0; i <= k; i++)
        for (var j = 0; j <= k; j++)
        {
            if (grid[i, j] != -1) continue;
            if (i == 0 || j == 0 || i == k || j == k)
                throw new InvalidOperationException(
                    $"The cap grid cell ({i},{j}) lies on the boundary but was not assigned a ring vertex.");
            var u = 2d * i / k - 1d;
            var v = 2d * j / k - 1d;
            var chebyshev = Math.Max(Math.Abs(u), Math.Abs(v));
            double px, py;
            if (chebyshev <= 1e-12)
            {
                px = 0d;
                py = 0d;
            }
            else
            {
                var euclid = Math.Sqrt(u * u + v * v);
                px = u / euclid * chebyshev;
                py = v / euclid * chebyshev;
            }
            grid[i, j] = vertices.Count;
            vertices.Add(new SubdVertex(new SurfacePoint3(px * radius, py * radius, z)));
        }

        for (var i = 0; i < k; i++)
        for (var j = 0; j < k; j++)
        {
            faces.Add(new SubdFace(grid[i, j], grid[i + 1, j], grid[i + 1, j + 1], grid[i, j + 1]));
        }
    }

    /// <summary>A ring of rings: <paramref name="majorSegments"/> around, <paramref name="minorSegments"/> through.</summary>
    private static SubdCage RingTorus(double majorRadius, double minorRadius, int majorSegments,
        int minorSegments)
    {
        var vertices = new List<SubdVertex>(majorSegments * minorSegments);
        for (var major = 0; major < majorSegments; major++)
        {
            var theta = 2d * Math.PI * major / majorSegments;
            var cosTheta = Math.Cos(theta);
            var sinTheta = Math.Sin(theta);
            for (var minor = 0; minor < minorSegments; minor++)
            {
                var phi = 2d * Math.PI * minor / minorSegments;
                var radial = majorRadius + minorRadius * Math.Cos(phi);
                vertices.Add(new SubdVertex(new SurfacePoint3(
                    radial * cosTheta, radial * sinTheta, minorRadius * Math.Sin(phi))));
            }
        }

        var faces = new List<SubdFace>(majorSegments * minorSegments);
        for (var major = 0; major < majorSegments; major++)
        {
            var majorNext = (major + 1) % majorSegments;
            for (var minor = 0; minor < minorSegments; minor++)
            {
                var minorNext = (minor + 1) % minorSegments;
                faces.Add(new SubdFace(
                    major * minorSegments + minor,
                    majorNext * minorSegments + minor,
                    majorNext * minorSegments + minorNext,
                    major * minorSegments + minorNext));
            }
        }
        return new SubdCage(vertices, faces);
    }

    // ------------------------------------------------------------------ orientation

    /// <summary>
    /// Makes a closed cage consistently wound and outward facing, by measurement.
    ///
    /// The winding of a generated cage cannot be predicted from the loop order that produced it: the box and the
    /// torus are built from identical-looking index loops and come out with opposite handedness. So the cage is
    /// measured instead. Faces are walked through shared edges and flipped until every directed edge appears exactly
    /// once, then the signed volume is taken; a negative volume means the whole surface faces inward and every face
    /// is reversed.
    ///
    /// This is the same rule <see cref="SweepBuilders"/> applies to solids, and it is applied here for the same
    /// reason: a predicate about handedness was wrong twice in this codebase, and a measurement was right both times.
    /// </summary>
    private static SubdCage Orient(SubdCage cage, SubdPrimitive primitive)
    {
        var faces = cage.Faces.Select(face => new SubdFace(face.A, face.B, face.C, face.D)).ToArray();

        // Adjacency through undirected edges, with the direction each face uses that edge.
        var owners = new Dictionary<(int Low, int High), List<(int Face, bool Forward)>>();
        for (var index = 0; index < faces.Length; index++)
        for (var corner = 0; corner < 4; corner++)
        {
            var a = faces[index][corner];
            var b = faces[index][(corner + 1) % 4];
            var key = a < b ? (a, b) : (b, a);
            if (!owners.TryGetValue(key, out var list))
            {
                list = new List<(int, bool)>(2);
                owners[key] = list;
            }
            list.Add((index, a < b));
        }

        var visited = new bool[faces.Length];
        for (var seed = 0; seed < faces.Length; seed++)
        {
            if (visited[seed]) continue;
            visited[seed] = true;
            var queue = new Queue<int>();
            queue.Enqueue(seed);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                for (var corner = 0; corner < 4; corner++)
                {
                    var a = faces[current][corner];
                    var b = faces[current][(corner + 1) % 4];
                    var key = a < b ? (a, b) : (b, a);
                    foreach (var (neighbour, neighbourForward) in owners[key])
                    {
                        if (neighbour == current) continue;
                        // The two faces must traverse a shared edge in opposite directions.
                        var currentForward = a < b;
                        var consistent = currentForward != neighbourForward;
                        if (visited[neighbour]) continue;
                        visited[neighbour] = true;
                        if (!consistent)
                        {
                            var face = faces[neighbour];
                            faces[neighbour] = new SubdFace(face.D, face.C, face.B, face.A);
                        }
                        queue.Enqueue(neighbour);
                    }
                }
            }
        }

        var volume = SignedVolume(cage.Vertices, faces);
        if (volume < 0d)
        {
            for (var index = 0; index < faces.Length; index++)
                faces[index] = new SubdFace(faces[index].D, faces[index].C, faces[index].B, faces[index].A);
            volume = -volume;
        }

        if (volume <= 1e-9d)
            throw new DomainValidationException(
                $"The generated SubD {primitive} cage encloses no volume; it is a sheet, not a form.",
                nameof(primitive));

        // Final proof: every directed edge must now appear exactly once.
        var directed = new HashSet<(int, int)>();
        foreach (var face in faces)
        for (var corner = 0; corner < 4; corner++)
        {
            var a = face[corner];
            var b = face[(corner + 1) % 4];
            if (!directed.Add((a, b)))
                throw new InvalidOperationException(
                    $"The {primitive} cage could not be wound consistently: edge {a}->{b} is used twice.");
            if (!directed.Contains((b, a)))
                throw new InvalidOperationException(
                    $"The {primitive} cage is open at edge {b}->{a}.");
        }

        return new SubdCage(cage.Vertices, faces);
    }

    private static double SignedVolume(IReadOnlyList<SubdVertex> vertices, IReadOnlyList<SubdFace> faces)
    {
        var total = 0d;
        foreach (var face in faces)
        {
            var a = vertices[face.A].Position;
            var b = vertices[face.B].Position;
            var c = vertices[face.C].Position;
            var d = vertices[face.D].Position;
            total += a.Dot(b.Cross(c)) + a.Dot(c.Cross(d));
        }
        return total / 6d;
    }

    /// <summary>Verifies the cage is closed and consistently wound, then returns it.</summary>
    private static SubdCage Finish(SubdCage cage, SubdPrimitive primitive)
    {
        var (open, nonManifold) = cage.EdgeTopology();
        if (open != 0 || nonManifold != 0)
            throw new InvalidOperationException(
                $"The generated SubD {primitive} cage is not closed: {open} open and {nonManifold} " +
                "non-manifold edges.");
        return Orient(cage, primitive);
    }
}
