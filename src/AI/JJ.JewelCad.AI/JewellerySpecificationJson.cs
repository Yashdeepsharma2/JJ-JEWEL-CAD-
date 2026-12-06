using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Domain.AiDesign;

namespace JJ.JewelCad.AI;

/// <summary>Closed provider boundary. All fields required, duplicate/unknown fields rejected; no code fences or script fallback.</summary>
public static class JewellerySpecificationJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false, MaxDepth = 8,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };
    public static JewelleryDesignSpecification Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 64_000) throw new JsonException("Missing or excessive jewellery specification.");
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("Expected one specification object.");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.EnumerateObject())
            if (!names.Add(property.Name)) throw new JsonException("Duplicate specification field.");
        foreach (var field in typeof(JewelleryDesignSpecification).GetProperties())
            if (!names.Contains(JsonNamingPolicy.CamelCase.ConvertName(field.Name))) throw new JsonException($"Missing critical field: {field.Name}.");
        return JsonSerializer.Deserialize<JewelleryDesignSpecification>(json, Options) ?? throw new JsonException("Empty specification.");
    }
    public static string Serialize(JewelleryDesignSpecification specification) => JsonSerializer.Serialize(specification, Options);
}
