using System.Text.Json;
using JJ.JewelCad.Domain.RingStudio;

namespace JJ.JewelCad.Infrastructure.Files;

/// <summary>Explicit user-supplied discrete diameter table. Does not invent/extrapolate international size equivalence.</summary>
public static class RingSizeStandardFile
{
    public const int MaximumBytes = 128 * 1024;
    public static RingSizeStandard Read(byte[] bytes)
    {
        if (bytes is null || bytes.Length is < 2 or > MaximumBytes) throw new InvalidDataException("Ring size table exceeds bounds.");
        using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 4 });
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Ring size table object required.");
        var expected = new[] { "schemaVersion", "id", "source", "diametersMm" }; var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in root.EnumerateObject()) if (!seen.Add(property.Name) || !expected.Contains(property.Name, StringComparer.Ordinal)) throw new InvalidDataException("Unknown/duplicate table field.");
        if (seen.Count != 4 || root.GetProperty("schemaVersion").GetInt32() != 1) throw new InvalidDataException("Ring table schema1 with all fields required.");
        var rows = root.GetProperty("diametersMm");
        if (rows.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Discrete labelled diameters required.");
        var values = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var row in rows.EnumerateObject())
            if (values.Count >= 500 || !values.TryAdd(row.Name, row.Value.GetDouble())) throw new InvalidDataException("Duplicate/oversized ring size table.");
        return new RingSizeStandard(root.GetProperty("id").GetString() ?? "", root.GetProperty("source").GetString() ?? "", values);
    }
}
