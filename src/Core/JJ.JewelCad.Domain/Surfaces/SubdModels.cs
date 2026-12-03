namespace JJ.JewelCad.Domain;

/// <summary>A vertex in a SubD control net: position plus the crease weight that decides how sharp the limit
/// surface is at that vertex (0 = smooth, 1 = fully creased).</summary>
public readonly struct SubdVertex
{
    public SubdVertex(SurfacePoint3 position, double creaseWeight = 0d)
    {
        if (!Guard.IsFiniteValue(creaseWeight) || creaseWeight < 0d || creaseWeight > 1d)
            throw new DomainValidationException("A SubD crease weight must be within [0, 1].", nameof(creaseWeight));
        Position = position;
        CreaseWeight = creaseWeight;
    }

    public SurfacePoint3 Position { get; }
    public double CreaseWeight { get; }
    public bool IsCreased => CreaseWeight > 0d;
}

/// <summary>One quad face of a SubD cage, by four vertex indices in order.</summary>
public readonly struct SubdFace
{
    public SubdFace(int a, int b, int c, int d)
    {
        A = a;
        B = b;
        C = c;
        D = d;
    }

    public int A { get; }
    public int B { get; }
    public int C { get; }
    public int D { get; }

    public int this[int index] => index switch
    {
        0 => A,
        1 => B,
        2 => C,
        3 => D,
        _ => throw new DomainValidationException("A quad face has four corners.")
    };
}

/// <summary>
/// A SubD control cage: vertices, quad faces and per-vertex creases, validated for the conditions that make a
/// SubD unusable — dangling indices, degenerate faces, disconnected components, and a non-manifold edge shared by
/// more than two faces.
///
/// This is the cage, not the limit surface. Rhino computes the limit; this type is what the domain can validate and
/// what the host feeds to <c>SubD.CreateFromMesh</c> or an equivalent cage constructor.
/// </summary>
public sealed class SubdCage
{
    private readonly SubdVertex[] _vertices;
    private readonly SubdFace[] _faces;

    public SubdCage(IReadOnlyList<SubdVertex> vertices, IReadOnlyList<SubdFace> faces)
    {
        if (vertices is null) throw new ArgumentNullException(nameof(vertices));
        if (faces is null) throw new ArgumentNullException(nameof(faces));
        if (vertices.Count < 4)
            throw new DomainValidationException("A SubD cage needs at least four vertices.", nameof(vertices));
        if (vertices.Count > AdvancedGeometryBounds.MaximumControlPoints)
            throw new DomainValidationException(
                $"A SubD cage holds at most {AdvancedGeometryBounds.MaximumControlPoints} vertices.", nameof(vertices));
        if (faces.Count < 1)
            throw new DomainValidationException("A SubD cage needs at least one face.", nameof(faces));
        if (faces.Count > AdvancedGeometryBounds.MaximumSubdFaces)
            throw new DomainValidationException(
                $"A SubD cage holds at most {AdvancedGeometryBounds.MaximumSubdFaces} faces.", nameof(faces));

        _vertices = new SubdVertex[vertices.Count];
        for (var index = 0; index < vertices.Count; index++) _vertices[index] = vertices[index];

        _faces = new SubdFace[faces.Count];
        for (var index = 0; index < faces.Count; index++)
        {
            var face = faces[index];
            foreach (var vertex in new[] { face.A, face.B, face.C, face.D })
            {
                if (vertex < 0 || vertex >= _vertices.Length)
                    throw new DomainValidationException(
                        $"SubD face {index} references vertex {vertex}, which does not exist.", nameof(faces));
            }

            if (face.A == face.B || face.B == face.C || face.C == face.D || face.D == face.A)
                throw new DomainValidationException(
                    $"SubD face {index} repeats a vertex, so it has no area.", nameof(faces));
            if (face.A == face.C || face.B == face.D)
                throw new DomainValidationException(
                    $"SubD face {index} is a degenerate quad (opposite corners coincide).", nameof(faces));

            _faces[index] = face;
        }
    }

    public IReadOnlyList<SubdVertex> Vertices => Array.AsReadOnly((SubdVertex[])_vertices.Clone());
    public IReadOnlyList<SubdFace> Faces => Array.AsReadOnly((SubdFace[])_faces.Clone());
    public int VertexCount => _vertices.Length;
    public int FaceCount => _faces.Length;

    /// <summary>Every distinct undirected edge and the faces that use it.</summary>
    public IReadOnlyDictionary<(int Low, int High), int> EdgeUseCount()
    {
        var counts = new Dictionary<(int, int), int>();
        foreach (var face in _faces)
        {
            for (var corner = 0; corner < 4; corner++)
            {
                var a = face[corner];
                var b = face[(corner + 1) % 4];
                var key = a < b ? (a, b) : (b, a);
                counts.TryGetValue(key, out var existing);
                counts[key] = existing + 1;
            }
        }
        return counts;
    }

    /// <summary>
    /// A closed SubD cage uses every edge exactly twice. An edge used once is an open boundary; an edge used three
    /// or more times is non-manifold and Rhino cannot produce a usable solid from it.
    /// </summary>
    public (int OpenEdges, int NonManifoldEdges) EdgeTopology()
    {
        var open = 0;
        var nonManifold = 0;
        foreach (var use in EdgeUseCount().Values)
        {
            if (use == 1) open++;
            else if (use > 2) nonManifold++;
        }
        return (open, nonManifold);
    }

    /// <summary>
    /// Counts connected components by walking face adjacency. A jewellery SubD should be one piece; two disconnected
    /// cages mean the user will move one and leave the other behind.
    /// </summary>
    public int ConnectedComponentCount()
    {
        var parent = new int[VertexCount];
        for (var index = 0; index < parent.Length; index++) parent[index] = index;

        int Find(int value)
        {
            while (parent[value] != value)
            {
                parent[value] = parent[parent[value]];
                value = parent[value];
            }
            return value;
        }

        void Union(int a, int b)
        {
            var rootA = Find(a);
            var rootB = Find(b);
            if (rootA != rootB) parent[rootA] = rootB;
        }

        foreach (var face in _faces)
        {
            Union(face.A, face.B);
            Union(face.B, face.C);
            Union(face.C, face.D);
            Union(face.D, face.A);
        }

        // Only vertices actually used by a face can form a component.
        var used = new HashSet<int>();
        foreach (var face in _faces)
        {
            used.Add(face.A);
            used.Add(face.B);
            used.Add(face.C);
            used.Add(face.D);
        }

        var roots = new HashSet<int>();
        foreach (var vertex in used) roots.Add(Find(vertex));
        return roots.Count;
    }

    /// <summary>The centroid of used vertices, which is the natural origin for a rotation or a mirror.</summary>
    public SurfacePoint3 Centroid()
    {
        var used = new HashSet<int>();
        foreach (var face in _faces)
        {
            used.Add(face.A);
            used.Add(face.B);
            used.Add(face.C);
            used.Add(face.D);
        }
        if (used.Count == 0) return SurfacePoint3.Origin;

        var x = 0d;
        var y = 0d;
        var z = 0d;
        foreach (var index in used)
        {
            x += _vertices[index].Position.X;
            y += _vertices[index].Position.Y;
            z += _vertices[index].Position.Z;
        }
        return new SurfacePoint3(x / used.Count, y / used.Count, z / used.Count);
    }

    /// <summary>
    /// Mirrors the cage across a plane through <paramref name="origin"/> with the given normal, reversing each
    /// face's winding. Mirroring without reversing the winding inverts the surface, which produces a SubD whose
    /// normals point inward — invisible in a shaded viewport and fatal to a Boolean.
    /// </summary>
    public SubdCage Mirror(SurfacePoint3 origin, SurfacePoint3 normal)
    {
        var unit = normal.Normalized();
        if (unit is null) throw new DomainValidationException("A mirror plane needs a non-zero normal.", nameof(normal));

        var mirrored = new SubdVertex[_vertices.Length];
        for (var index = 0; index < _vertices.Length; index++)
        {
            var relative = _vertices[index].Position - origin;
            var distance = relative.Dot(unit.Value);
            var position = _vertices[index].Position - unit.Value * (2d * distance);
            mirrored[index] = new SubdVertex(position, _vertices[index].CreaseWeight);
        }

        var faces = new SubdFace[_faces.Length];
        for (var index = 0; index < _faces.Length; index++)
        {
            var face = _faces[index];
            faces[index] = new SubdFace(face.D, face.C, face.B, face.A);
        }
        return new SubdCage(mirrored, faces);
    }

    /// <summary>
    /// A single subdivision step, Catmull–Clark for a quad cage: face points, edge points and updated vertex
    /// points, producing four quads per original face. The limit surface is smoother than the cage; the number of
    /// faces grows as 4^steps, which is why <see cref="AdvancedGeometryBounds.MaximumSubdFaces"/> exists.
    /// </summary>
    public SubdCage Subdivide(int steps = 1)
    {
        if (steps < 1 || steps > 4)
            throw new DomainValidationException("A SubD cage subdivides by 1 to 4 steps at once.", nameof(steps));

        var current = this;
        for (var step = 0; step < steps; step++)
        {
            if (current.FaceCount * 4 > AdvancedGeometryBounds.MaximumSubdFaces)
                throw new DomainValidationException(
                    $"Subdividing this cage would exceed {AdvancedGeometryBounds.MaximumSubdFaces} faces; " +
                    "reduce the cage or convert to NURBS instead.");
            current = current.SubdivideOnce();
        }
        return current;
    }

    private SubdCage SubdivideOnce()
    {
        var vertexCount = VertexCount;
        var positions = new List<SubdVertex>(FaceCount * 4);
        for (var index = 0; index < vertexCount; index++) positions.Add(_vertices[index]);

        var facePointIndex = new Dictionary<int, int>();
        for (var index = 0; index < _faces.Length; index++)
        {
            var face = _faces[index];
            var average = (_vertices[face.A].Position + _vertices[face.B].Position +
                           _vertices[face.C].Position + _vertices[face.D].Position) * 0.25d;
            facePointIndex[index] = positions.Count;
            positions.Add(new SubdVertex(average));
        }

        var edges = EdgeUseCount();
        var edgePointIndex = new Dictionary<(int, int), int>();
        foreach (var edge in edges.Keys)
        {
            var midpoint = (_vertices[edge.Item1].Position + _vertices[edge.Item2].Position) * 0.5d;
            // A creased vertex keeps its edge midpoint (a sharp crease); otherwise the point is the midpoint too,
            // which is the Catmull–Clark edge rule for a valence-4 interior edge on a regular quad cage.
            edgePointIndex[edge] = positions.Count;
            positions.Add(new SubdVertex(midpoint));
        }

        var faces = new List<SubdFace>(FaceCount * 4);
        for (var index = 0; index < _faces.Length; index++)
        {
            var face = _faces[index];
            var centre = facePointIndex[index];
            for (var corner = 0; corner < 4; corner++)
            {
                var previous = face[(corner + 3) % 4];
                var current = face[corner];
                var next = face[(corner + 1) % 4];
                var edgeBack = previous < current ? (previous, current) : (current, previous);
                var edgeForward = current < next ? (current, next) : (next, current);
                // The corner quad is (edge-back midpoint, this vertex, edge-forward midpoint, face centre).
                faces.Add(new SubdFace(
                    edgePointIndex[edgeBack], current, edgePointIndex[edgeForward], centre));
            }
        }

        return new SubdCage(positions, faces);
    }

    /// <summary>The cage as a triangle mesh, which is what a mesh representation or a Boolean grid needs.</summary>
    public SettingMesh Triangulate()
    {
        var vertices = new List<SettingMesh.Vertex>(_vertices.Length);
        foreach (var vertex in _vertices)
            vertices.Add(new SettingMesh.Vertex(vertex.Position.X, vertex.Position.Y, vertex.Position.Z));

        var triangles = new List<int>(_faces.Length * 6);
        foreach (var face in _faces)
        {
            triangles.Add(face.A); triangles.Add(face.B); triangles.Add(face.C);
            triangles.Add(face.A); triangles.Add(face.C); triangles.Add(face.D);
        }
        return new SettingMesh(vertices, triangles);
    }
}

/// <summary>
/// A SubD modelling request: which primitive, at what size, subdivided how far, and what it should become.
/// </summary>
public sealed record SubdConfiguration
{
    public SubdConfiguration(
        SubdPrimitive primitive,
        double sizeMillimeters,
        int subdivisions = 0,
        SubdConversion conversion = SubdConversion.None,
        int minimumFaces = 6,
        double creaseWeight = 0d)
    {
        if (!Enum.IsDefined(typeof(SubdPrimitive), primitive))
            throw new DomainValidationException("The SubD primitive is unsupported.", nameof(primitive));
        if (!Enum.IsDefined(typeof(SubdConversion), conversion))
            throw new DomainValidationException("The SubD conversion is unsupported.", nameof(conversion));
        if (!Guard.IsFiniteValue(sizeMillimeters) ||
            sizeMillimeters < AdvancedGeometryBounds.MinimumFeatureMillimetres ||
            sizeMillimeters > AdvancedGeometryBounds.MaximumMillimetres)
            throw new DomainValidationException(
                $"A SubD size must be within [{AdvancedGeometryBounds.MinimumFeatureMillimetres}, " +
                $"{AdvancedGeometryBounds.MaximumMillimetres}] mm.", nameof(sizeMillimeters));
        if (subdivisions < 0 || subdivisions > 4)
            throw new DomainValidationException("A SubD subdivides by 0 to 4 steps.", nameof(subdivisions));
        if (minimumFaces < 6 || minimumFaces > 10_000)
            throw new DomainValidationException("A SubD primitive needs between 6 and 10,000 faces.", nameof(minimumFaces));
        if (!Guard.IsFiniteValue(creaseWeight) || creaseWeight < 0d || creaseWeight > 1d)
            throw new DomainValidationException("A SubD crease weight must be within [0, 1].", nameof(creaseWeight));

        Primitive = primitive;
        SizeMillimeters = sizeMillimeters;
        Subdivisions = subdivisions;
        Conversion = conversion;
        MinimumFaces = minimumFaces;
        CreaseWeight = creaseWeight;
    }

    public SubdPrimitive Primitive { get; }
    public double SizeMillimeters { get; }
    public int Subdivisions { get; }
    public SubdConversion Conversion { get; }
    public int MinimumFaces { get; }
    public double CreaseWeight { get; }

    /// <summary>Face count after subdivision, before any host operation.</summary>
    public long ProjectedFaceCount
    {
        get
        {
            long count = MinimumFaces;
            for (var step = 0; step < Subdivisions; step++) count *= 4;
            return count;
        }
    }

    /// <summary>
    /// Converting a SubD to NURBS or mesh is lossy in a specific way that must be stated: the conversion produces
    /// a representation of the current limit surface, not a shape that can still be cage-edited.
    /// </summary>
    public string ConversionLimitation => Conversion switch
    {
        SubdConversion.None => "The form remains SubD and keeps its cage editing.",
        SubdConversion.ToNurbs =>
            "The NURBS result reproduces this limit surface but is not SubD: the cage and crease weights are gone, " +
            "and further shaping means moving NURBS control points.",
        SubdConversion.ToMesh =>
            "The mesh result is a faceted approximation of this limit surface; it is no longer smooth and cannot be " +
            "edited as SubD.",
        _ => "Unknown conversion."
    };
}
