using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace JJ.JewelCad.Infrastructure.Files;

public sealed record MeshInspection(int Vertices, int Triangles, int ConnectedFaceComponents, int BoundaryEdges,
    int NonManifoldEdges, int InconsistentWindingEdges, double[] Minimum, double[] Maximum, string Units, string Notice);
public sealed record InspectedMeshAsset(byte[] Original, byte[] WorkingObj, string OriginalSha256, string WorkingSha256, MeshInspection Inspection);

/// <summary>Data-only bounded triangular OBJ/binary STL import. No active document modification, unit/orientation guesses or external material loads.</summary>
public static class ImportedMeshInspector
{
    public static InspectedMeshAsset Inspect(byte[] source, string extension, bool discardAppearanceConsented = false)
    {
        if (source is null || source.Length is < 1 or > GeneratedObjMesh.MaximumBytes) throw new InvalidDataException("Mesh byte budget exceeded.");
        var original = (byte[])source.Clone(); source = original; byte[] working;
        if (extension.Equals(".obj", StringComparison.OrdinalIgnoreCase)) working = GeneratedObjMesh.Normalize(original, discardAppearanceConsented);
        else if (extension.Equals(".stl", StringComparison.OrdinalIgnoreCase))
        {
            if (source.Length < 84) throw new InvalidDataException("Binary STL header missing; ASCII STL not supported.");
            var count = BinaryPrimitives.ReadUInt32LittleEndian(source.AsSpan(80, 4));
            if (count is < 1 or > 80000 || 84L + count * 50L != source.Length) throw new InvalidDataException("Binary STL length/triangle budget mismatch; ASCII STL not supported.");
            var output = new StringBuilder(); var map = new Dictionary<(float, float, float), int>(); var faces = new List<(int, int, int)>();
            for (var i = 0; i < (int)count; i++)
            {
                var offset = 84 + i * 50;
                if (BinaryPrimitives.ReadUInt16LittleEndian(source.AsSpan(offset + 48, 2)) != 0) throw new InvalidDataException("STL attribute/colour extension unsupported; not silently discarded.");
                float Number(int at)
                {
                    var v = BinaryPrimitives.ReadSingleLittleEndian(source.AsSpan(at, 4));
                    return float.IsFinite(v) && Math.Abs(v) <= 1_000_000 ? v : throw new InvalidDataException("Invalid STL numeric coordinate/normal.");
                }
                _ = Number(offset); _ = Number(offset + 4); _ = Number(offset + 8); // Validate, never trust stored normals for orientation certification.
                var ids = new int[3];
                for (var j = 0; j < 3; j++)
                {
                    var at = offset + 12 + j * 12; var point = (Number(at), Number(at + 4), Number(at + 8));
                    if (!map.TryGetValue(point, out var id))
                    {
                        id = map.Count + 1; map.Add(point, id);
                        output.Append(FormattableString.Invariant($"v {point.Item1:R} {point.Item2:R} {point.Item3:R}\n"));
                    }
                    ids[j] = id;
                }
                faces.Add((ids[0], ids[1], ids[2]));
            }
            foreach (var f in faces) output.Append(FormattableString.Invariant($"f {f.Item1} {f.Item2} {f.Item3}\n"));
            working = GeneratedObjMesh.Normalize(Encoding.UTF8.GetBytes(output.ToString()));
        }
        else throw new InvalidDataException("Only supported triangular OBJ or binary STL; GLB, ASCII STL and other CAD formats require separate qualified readers.");
        var points = new List<double[]>(); var triangles = new List<int[]>();
        foreach (var line in Encoding.UTF8.GetString(working).Split('\n'))
        {
            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 4) continue;
            if (fields[0] == "v") points.Add(fields.Skip(1).Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray());
            if (fields[0] == "f") triangles.Add(fields.Skip(1).Select(s => int.Parse(s, CultureInfo.InvariantCulture) - 1).ToArray());
        }
        var parents = Enumerable.Range(0, triangles.Count).ToArray();
        int Root(int i) { while (parents[i] != i) { parents[i] = parents[parents[i]]; i = parents[i]; } return i; }
        var edges = new Dictionary<(int, int), (int Count, int Direction, int Face)>();
        for (var i = 0; i < triangles.Count; i++) for (var j = 0; j < 3; j++)
        {
            var a = triangles[i][j]; var b = triangles[i][(j + 1) % 3]; var key = (Math.Min(a, b), Math.Max(a, b)); var direction = a < b ? 1 : -1;
            if (edges.TryGetValue(key, out var e)) { parents[Root(i)] = Root(e.Face); edges[key] = (e.Count + 1, e.Direction + direction, e.Face); }
            else edges.Add(key, (1, direction, i));
        }
        var report = new MeshInspection(points.Count, triangles.Count, Enumerable.Range(0, triangles.Count).Select(Root).Distinct().Count(),
            edges.Values.Count(e => e.Count == 1), edges.Values.Count(e => e.Count > 2), edges.Values.Count(e => e.Count == 2 && e.Direction != 0),
            Enumerable.Range(0, 3).Select(i => points.Min(p => p[i])).ToArray(), Enumerable.Range(0, 3).Select(i => points.Max(p => p[i])).ToArray(), "unknown",
            "Coordinate-space bounds only. Components share indexed edges (binary STL exact-position welding only); no tolerance welding. Boundary edges are not a count of holes. Winding conflicts are not an outward/inverted-normal certification. Self-intersection, enclosed volume, texture presence, global orientation, units, manufacturing suitability and CAD import not evaluated. OBJ appearance references rejected by default or explicitly discarded without file access.");
        return new(original, working, Convert.ToHexString(SHA256.HashData(original)), Convert.ToHexString(SHA256.HashData(working)), report);
    }
}
