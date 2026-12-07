namespace JJ.JewelCad.Domain;

/// <summary>
/// A closed, outward-wound triangle mesh in millimetres representing one metal part of a setting.
/// Produced only by <see cref="SettingMeshPrimitives"/>, whose winding conventions have been proven by
/// volume/edge-consistency checks. The Rhino bridge converts each part to its own Brep.
/// </summary>
public sealed class SettingMesh
{
    public const int MaximumVertices = 200_000;
    public const int MaximumTriangles = 400_000;

    private readonly Vertex[] _vertices;
    private readonly int[] _triangles;

    public SettingMesh(IReadOnlyList<Vertex> vertices, IReadOnlyList<int> triangles)
    {
        if (vertices is null) throw new ArgumentNullException(nameof(vertices));
        if (triangles is null) throw new ArgumentNullException(nameof(triangles));
        if (vertices.Count is < 4 or > MaximumVertices)
            throw new DomainValidationException($"A setting mesh requires 4 to {MaximumVertices} vertices.", nameof(vertices));
        if (triangles.Count < 12 || triangles.Count % 3 != 0 || triangles.Count > MaximumTriangles)
            throw new DomainValidationException("A setting mesh requires a triangle index list of 12 to 400,000 entries.", nameof(triangles));

        _vertices = new Vertex[vertices.Count];
        for (var index = 0; index < vertices.Count; index++)
        {
            var vertex = vertices[index];
            if (!Guard.IsFiniteValue(vertex.X) || !Guard.IsFiniteValue(vertex.Y) || !Guard.IsFiniteValue(vertex.Z) ||
                Math.Abs(vertex.X) > 500d || Math.Abs(vertex.Y) > 500d || Math.Abs(vertex.Z) > 500d)
                throw new DomainValidationException("A setting mesh vertex is outside the supported ±500 mm bounds.", nameof(vertices));
            _vertices[index] = vertex;
        }

        _triangles = new int[triangles.Count];
        for (var index = 0; index < triangles.Count; index++)
        {
            var value = triangles[index];
            if (value < 0 || value >= _vertices.Length)
                throw new DomainValidationException("A setting triangle index references a missing vertex.", nameof(triangles));
            _triangles[index] = value;
        }
    }

    public IReadOnlyList<Vertex> Vertices => Array.AsReadOnly((Vertex[])_vertices.Clone());
    public IReadOnlyList<int> TriangleIndices => Array.AsReadOnly((int[])_triangles.Clone());
    public int TriangleCount => _triangles.Length / 3;

    /// <summary>
    /// The signed volume in cubic millimetres (divergence theorem). <see cref="VolumeCubicMillimeters"/> takes
    /// the absolute value, which cannot tell a correct solid from an inside-out one; body builders use this to
    /// reject a part whose winding produces negative volume before it ever reaches Rhino.
    /// </summary>
    public double SignedVolumeCubicMillimeters()
    {
        var total = 0d;
        for (var index = 0; index < _triangles.Length; index += 3)
        {
            var a = _vertices[_triangles[index]];
            var b = _vertices[_triangles[index + 1]];
            var c = _vertices[_triangles[index + 2]];
            total += a.X * (b.Y * c.Z - b.Z * c.Y)
                   - a.Y * (b.X * c.Z - b.Z * c.X)
                   + a.Z * (b.X * c.Y - b.Y * c.X);
        }
        return total / 6d;
    }

    /// <summary>True when the solid is wound outward, so Rhino is handed a positive-volume Brep.</summary>
    public bool IsOutwardWound() => SignedVolumeCubicMillimeters() > 0d;

    /// <summary>Absolute signed volume in cubic millimetres (divergence theorem).</summary>
    public double VolumeCubicMillimeters()
    {
        var total = 0d;
        for (var index = 0; index < _triangles.Length; index += 3)
        {
            var a = _vertices[_triangles[index]];
            var b = _vertices[_triangles[index + 1]];
            var c = _vertices[_triangles[index + 2]];
            total += a.X * (b.Y * c.Z - b.Z * c.Y)
                   - a.Y * (b.X * c.Z - b.Z * c.X)
                   + a.Z * (b.X * c.Y - b.Y * c.X);
        }
        return Math.Abs(total / 6d);
    }

    /// <summary>True when every undirected edge is used by exactly two triangles.</summary>
    public bool IsClosedManifold()
    {
        var edges = new Dictionary<(long Low, long High), int>();
        for (var index = 0; index < _triangles.Length; index += 3)
        {
            AddEdge(edges, _triangles[index], _triangles[index + 1]);
            AddEdge(edges, _triangles[index + 1], _triangles[index + 2]);
            AddEdge(edges, _triangles[index + 2], _triangles[index]);
        }
        if (edges.Count == 0) return false;
        foreach (var pair in edges) if (pair.Value != 2) return false;
        return true;
    }

    /// <summary>True when no triangle is a zero-area sliver (slivers break Brep conversion).</summary>
    public bool HasNoDegenerateTriangles()
    {
        for (var index = 0; index < _triangles.Length; index += 3)
        {
            var a = _vertices[_triangles[index]];
            var b = _vertices[_triangles[index + 1]];
            var c = _vertices[_triangles[index + 2]];
            var abx = b.X - a.X; var aby = b.Y - a.Y; var abz = b.Z - a.Z;
            var acx = c.X - a.X; var acy = c.Y - a.Y; var acz = c.Z - a.Z;
            var nx = aby * acz - abz * acy;
            var ny = abz * acx - abx * acz;
            var nz = abx * acy - aby * acx;
            if (Math.Sqrt(nx * nx + ny * ny + nz * nz) < 1e-12d) return false;
        }
        return true;
    }

    public (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ) Bounds()
    {
        var minX = double.MaxValue; var minY = double.MaxValue; var minZ = double.MaxValue;
        var maxX = double.MinValue; var maxY = double.MinValue; var maxZ = double.MinValue;
        foreach (var vertex in _vertices)
        {
            if (vertex.X < minX) minX = vertex.X;
            if (vertex.Y < minY) minY = vertex.Y;
            if (vertex.Z < minZ) minZ = vertex.Z;
            if (vertex.X > maxX) maxX = vertex.X;
            if (vertex.Y > maxY) maxY = vertex.Y;
            if (vertex.Z > maxZ) maxZ = vertex.Z;
        }
        return (minX, minY, minZ, maxX, maxY, maxZ);
    }

    /// <summary>Returns a translated copy (millimetre offsets).</summary>
    public SettingMesh Translate(double dx, double dy, double dz)
    {
        var vertices = new List<Vertex>(_vertices.Length);
        foreach (var vertex in _vertices) vertices.Add(new Vertex(vertex.X + dx, vertex.Y + dy, vertex.Z + dz));
        return new SettingMesh(vertices, _triangles);
    }

    /// <summary>Rotates a copy about +Z by the given angle.</summary>
    public SettingMesh RotateAboutZ(double radians)
    {
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        var vertices = new List<Vertex>(_vertices.Length);
        foreach (var vertex in _vertices)
            vertices.Add(new Vertex(vertex.X * cos - vertex.Y * sin, vertex.X * sin + vertex.Y * cos, vertex.Z));
        return new SettingMesh(vertices, _triangles);
    }

    /// <summary>Rotates a copy about +Y using the right-hand convention.</summary>
    public SettingMesh RotateAboutY(double radians)
    {
        if (!Guard.IsFiniteValue(radians)) { throw new DomainValidationException("Rotation angle must be finite.", nameof(radians)); }
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        var vertices = new List<Vertex>(_vertices.Length);
        foreach (var vertex in _vertices)
        {
            vertices.Add(new Vertex(vertex.X * cos + vertex.Z * sin, vertex.Y, -vertex.X * sin + vertex.Z * cos));
        }
        return new SettingMesh(vertices, _triangles);
    }

    /// <summary>
    /// Scales a copy about the origin by independent factors.
    ///
    /// Added in Phase 13 for stone seats with an elongated outline: an oval or marquise seat is the round seat stretched
    /// along one axis, so it is expressed as a scale rather than as a separately generated outline. A non-uniform scale
    /// preserves closure and manifoldness, because it is a bijection on the vertex set and leaves triangle indices and
    /// winding untouched.
    ///
    /// A factor of zero is refused rather than accepted: it would collapse the mesh into a plane, which is closed but has
    /// no volume and cannot become a solid.
    /// </summary>
    public SettingMesh ScaleAboutOrigin(double scaleX, double scaleY, double scaleZ)
    {
        if (!IsFiniteScale(scaleX) || !IsFiniteScale(scaleY) || !IsFiniteScale(scaleZ))
            throw new DomainValidationException(
                "A scale factor must be finite and non-zero.", nameof(scaleX));
        var vertices = new List<Vertex>(_vertices.Length);
        foreach (var vertex in _vertices)
            vertices.Add(new Vertex(vertex.X * scaleX, vertex.Y * scaleY, vertex.Z * scaleZ));
        return new SettingMesh(vertices, _triangles);
    }

    private static bool IsFiniteScale(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value) && Math.Abs(value) > 1e-9d;

    private static void AddEdge(Dictionary<(long Low, long High), int> edges, int first, int second)
    {
        var low = first < second ? first : second;
        var high = first < second ? second : first;
        var key = ((long)low, (long)high);
        edges[key] = edges.TryGetValue(key, out var count) ? count + 1 : 1;
    }

    /// <summary>A mesh vertex in millimetres (+Z toward the table).</summary>
    public readonly struct Vertex : IEquatable<Vertex>
    {
        public Vertex(double x, double y, double z) { X = x; Y = y; Z = z; }
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public bool Equals(Vertex other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);
        public override bool Equals(object? obj) => obj is Vertex other && Equals(other);
        public override int GetHashCode()
        {
            unchecked
            {
                var hash = 17;
                hash = hash * 31 + X.GetHashCode();
                hash = hash * 31 + Y.GetHashCode();
                hash = hash * 31 + Z.GetHashCode();
                return hash;
            }
        }
    }
}

/// <summary>One generated metal solid of a setting. Parts stay separate so each becomes its own Rhino Brep.</summary>
public sealed record SettingPart(SettingPartKind Kind, string Label, SettingMesh Mesh)
{
    public double VolumeCubicMillimeters => Mesh.VolumeCubicMillimeters();
}
