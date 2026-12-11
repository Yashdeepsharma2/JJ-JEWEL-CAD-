using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Domain.Briefs;

namespace JJ.JewelCad.Infrastructure.Files;

/// <summary>User-selected local brief only. No credentials, automatic upload, arbitrary code or approval restoration.</summary>
public static class DesignBriefFile
{
    private static readonly JsonSerializerOptions Options = new() { MaxDepth = 8, WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    public static StructuredDesignBrief Load(string path)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length is < 1 or > 64000) throw new InvalidDataException("Brief file exceeds supported byte budget.");
        var bytes = new byte[(int)input.Length]; input.ReadExactly(bytes);
        using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
        if (json.RootElement.ValueKind != JsonValueKind.Object || json.RootElement.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != json.RootElement.EnumerateObject().Count()) throw new InvalidDataException("Brief needs an unambiguous object.");
        var required = new[] { "SchemaVersion", "Product", "Metal", "Size", "Stones", "Setting", "FreeText" };
        if (json.RootElement.EnumerateObject().Count() != required.Length || required.Any(name => !json.RootElement.TryGetProperty(name, out _))) throw new InvalidDataException("Every brief field must be explicit; omitted product/fields never become defaults.");
        var brief = JsonSerializer.Deserialize<StructuredDesignBrief>(bytes, Options) ?? throw new InvalidDataException("Missing brief.");
        brief.Validate(); return brief;
    }
    public static void SaveNew(string path, StructuredDesignBrief brief)
    {
        brief.Validate(); var bytes = JsonSerializer.SerializeToUtf8Bytes(brief, Options);
        if (bytes.Length > 64000) throw new InvalidDataException("Brief serialization exceeds byte budget.");
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        output.Write(bytes); output.Flush(true);
    }
}
