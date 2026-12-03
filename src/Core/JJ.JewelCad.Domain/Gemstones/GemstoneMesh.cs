namespace JJ.JewelCad.Domain;

/// <summary>
/// Pure, host-independent tessellated gemstone: shared vertices plus triangular faces, wound
/// counter-clockwise when viewed from outside. The Rhino plugin converts this to a real Mesh/Brep;
/// the domain never references Rhino. Volumes are exact for the triangulated surface (divergence theorem).
/// </summary>
public sealed class GemstoneMesh
{
    private readonly Vertex[] _vertices;
    private readonly int[] _triangles;

    public GemstoneMesh(IReadOnlyList<Vertex> vertices, IReadOnlyList<int> triangles)
    {
        if (vertices is null) throw new ArgumentNullException(nameof(vertices));
        if (triangles is null) throw new ArgumentNullException(nameof(triangles));
        if (vertices.Count is < 4 or > 20_000)
            throw new DomainValidationException("A gemstone mesh requires 4 to 20,000 vertices.", nameof(vertices));
        if (triangles.Count < 4 || triangles.Count % 3 != 0 || triangles.Count > 60_000)
            throw new DomainValidationException("A gemstone mesh requires a triangle index list of 12 to 60,000 entries.", nameof(triangles));

        _vertices = vertices.ToArray();
        _triangles = triangles.ToArray();
        foreach (var vertex in _vertices)
            if (!Guard.IsFiniteValue(vertex.X) || !Guard.IsFiniteValue(vertex.Y) || !Guard.IsFiniteValue(vertex.Z) ||
                Math.Abs(vertex.X) > 500d || Math.Abs(vertex.Y) > 500d || Math.Abs(vertex.Z) > 500d)
                throw new DomainValidationException("A gemstone mesh vertex is outside the supported bounds.", nameof(vertices));
        foreach (var index in _triangles)
            if (index < 0 || index >= _vertices.Length)
                throw new DomainValidationException("A gemstone triangle index references a missing vertex.", nameof(triangles));
    }

    public IReadOnlyList<Vertex> Vertices => Array.AsReadOnly((Vertex[])_vertices.Clone());
    public IReadOnlyList<int> TriangleIndices => Array.AsReadOnly((int[])_triangles.Clone());
    public int TriangleCount => _triangles.Length / 3;

    /// <summary>Absolute signed volume in cubic millimetres (divergence theorem over the closed triangle surface).</summary>
    public double VolumeCubicMillimeters()
    {
        var total = 0d;
        for (var i = 0; i < _triangles.Length; i += 3)
        {
            var a = _vertices[_triangles[i]];
            var b = _vertices[_triangles[i + 1]];
            var c = _vertices[_triangles[i + 2]];
            total += Dot(a, Cross(b, c));
        }
        return Math.Abs(total) / 6d;
    }

    /// <summary>True when every triangle edge is shared by exactly two triangles (a closed manifold).</summary>
    public bool IsClosedManifold()
    {
        var edges = new Dictionary<(int Low, int High), int>();
        for (var i = 0; i < _triangles.Length; i += 3)
        {
            AddEdge(edges, _triangles[i], _triangles[i + 1]);
            AddEdge(edges, _triangles[i + 1], _triangles[i + 2]);
            AddEdge(edges, _triangles[i + 2], _triangles[i]);
        }
        return edges.Count > 0 && edges.Values.All(count => count == 2);
    }

    /// <summary>True when every triangle has non-zero area (no degenerate slivers that break Brep conversion).</summary>
    public bool HasNoDegenerateTriangles()
    {
        for (var i = 0; i < _triangles.Length; i += 3)
        {
            var a = _vertices[_triangles[i]];
            var b = _vertices[_triangles[i + 1]];
            var c = _vertices[_triangles[i + 2]];
            if (Length(Cross(Subtract(b, a), Subtract(c, a))) < 1e-12d) return false;
        }
        return true;
    }

    /// <summary>Axis-aligned bounds in millimetres: (minX, minY, minZ, maxX, maxY, maxZ).</summary>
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

    private static void AddEdge(Dictionary<(int Low, int High), int> edges, int first, int second)
    {
        var key = first < second ? (first, second) : (second, first);
        edges[key] = edges.TryGetValue(key, out var count) ? count + 1 : 1;
    }

    private static Vertex Subtract(Vertex a, Vertex b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    private static Vertex Cross(Vertex a, Vertex b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    private static double Dot(Vertex a, Vertex b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    private static double Length(Vertex a) => Math.Sqrt(Dot(a, a));

    /// <summary>A mesh vertex in millimetres (girdle plane = XY, +Z toward the table).</summary>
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
