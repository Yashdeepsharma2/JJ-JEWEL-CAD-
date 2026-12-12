using System.Globalization;
using System.Text;

namespace JJ.JewelCad.Infrastructure.Files;

/// <summary>Strict untextured triangular OBJ subset, never a solid/manufacturing/units certification.</summary>
public static class GeneratedObjMesh
{
    public const int MaximumBytes = 16 * 1024 * 1024;
    public static byte[] Normalize(byte[] source, bool discardAppearanceConsented = false)
    {
        if (source is null || source.Length is < 1 or > MaximumBytes) throw new InvalidDataException("Generated OBJ size outside supported bounds.");
        string text;
        try { text = new UTF8Encoding(false, true).GetString(source); }
        catch (DecoderFallbackException) { throw new InvalidDataException("Generated OBJ is not strict UTF-8."); }
        var vertices = new List<(double X, double Y, double Z)>(); var faces = new List<(int A, int B, int C)>();
        var textureCount = 0; var normalCount = 0;
        using var reader = new StringReader(text); string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length > 4096) throw new InvalidDataException("OBJ line exceeds limit.");
            var comment = line.IndexOf('#'); if (comment >= 0) line = line[..comment];
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;
            if (parts[0] == "v" && (parts.Length == 4 || discardAppearanceConsented && parts.Length == 7))
            {
                if (vertices.Count >= 250000) throw new InvalidDataException("OBJ vertex budget exceeded.");
                var values = parts.Skip(1).Select(p => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) &&
                    double.IsFinite(n) && Math.Abs(n) <= 1_000_000 ? n : throw new InvalidDataException("OBJ has unsupported coordinates.")).ToArray();
                if (values.Length == 6 && values.Skip(3).Any(c => c < 0 || c > 1)) throw new InvalidDataException("OBJ vertex colour outside [0,1].");
                vertices.Add((values[0], values[1], values[2]));
            }
            else if (parts[0] == "f" && parts.Length == 4)
            {
                if (faces.Count >= 500000) throw new InvalidDataException("OBJ triangle budget exceeded.");
                int Index(string token)
                {
                    var fields = token.Split('/');
                    if (fields.Length > 3 || fields.Length > 1 && !discardAppearanceConsented) throw new InvalidDataException("OBJ attribute discard requires explicit consent.");
                    int Positive(string field, int maximum) => int.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 && n <= maximum ? n : throw new InvalidDataException("OBJ attribute index is not an existing positive index.");
                    var vertex = Positive(fields[0], vertices.Count);
                    if (fields.Length >= 2 && fields[1].Length > 0) _ = Positive(fields[1], textureCount);
                    if (fields.Length == 2 && fields[1].Length == 0) throw new InvalidDataException("Malformed OBJ attribute index.");
                    if (fields.Length == 3) _ = Positive(fields[2], normalCount);
                    return vertex;
                }
                var indices = parts.Skip(1).Select(Index).ToArray();
                if (indices.Distinct().Count() != 3) throw new InvalidDataException("OBJ has degenerate triangle indices.");
                var a = vertices[indices[0]-1]; var b = vertices[indices[1]-1]; var c = vertices[indices[2]-1];
                var ux=b.X-a.X; var uy=b.Y-a.Y; var uz=b.Z-a.Z; var vx=c.X-a.X; var vy=c.Y-a.Y; var vz=c.Z-a.Z;
                var nx=uy*vz-uz*vy; var ny=uz*vx-ux*vz; var nz=ux*vy-uy*vx;
                if (nx*nx+ny*ny+nz*nz <= 1e-24) throw new InvalidDataException("OBJ contains zero-area triangles.");
                faces.Add((indices[0], indices[1], indices[2]));
            }
            else if (discardAppearanceConsented && (parts[0] == "vn" && parts.Length == 4 || parts[0] == "vt" && parts.Length is >= 2 and <= 4))
            {
                if (parts.Skip(1).Any(p => !double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) || !double.IsFinite(n) || Math.Abs(n) > 1_000_000)) throw new InvalidDataException("Invalid OBJ appearance coordinate.");
                if (parts[0] == "vt") { if (++textureCount > 1_000_000) throw new InvalidDataException("OBJ texture attribute budget exceeded."); }
                else if (++normalCount > 1_000_000) throw new InvalidDataException("OBJ normal attribute budget exceeded.");
            }
            else if (discardAppearanceConsented && parts.Length >= 2 && parts[0] is "mtllib" or "usemtl" or "o" or "g" or "s")
            {
                // Deliberately drop appearance/group labels. Never open/follow referenced materials or remote paths.
            }
            else throw new InvalidDataException("Unsupported OBJ directive/shape. Only explicit vertices and untextured triangles are accepted; links/materials/scripts are never followed.");
        }
        if (vertices.Count < 3 || faces.Count == 0) throw new InvalidDataException("OBJ has no supported mesh.");
        var output = new StringBuilder("# JJ generated candidate: units unknown; not a solid or manufacturing certification\n");
        foreach (var v in vertices) output.Append(FormattableString.Invariant($"v {v.X:R} {v.Y:R} {v.Z:R}\n"));
        foreach (var f in faces) output.Append(FormattableString.Invariant($"f {f.A} {f.B} {f.C}\n"));
        var bytes = Encoding.UTF8.GetBytes(output.ToString());
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("Normalized OBJ exceeds output budget.");
        return bytes;
    }
}
