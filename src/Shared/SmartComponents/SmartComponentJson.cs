using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Domain;
namespace JJ.JewelCad.Serialization;
public static class SmartComponentJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { MaxDepth = 8,
        PropertyNameCaseInsensitive = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    public static SmartComponentConfiguration Parse(string json, SmartComponentCatalogue catalogue)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 32000) throw new JsonException("Bounded configuration JSON required.");
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
        CheckDuplicates(doc.RootElement);
        var required = new[] { "schemaVersion","instanceId","definitionId","definitionVersion","values","xmm","ymm","zmm","rotationDegrees","dependencies" };
        if (doc.RootElement.ValueKind != JsonValueKind.Object || required.Any(n => !doc.RootElement.TryGetProperty(n, out _))) throw new JsonException("Missing configuration field; no hidden defaults.");
        var config = JsonSerializer.Deserialize<SmartComponentConfiguration>(json, Options) ?? throw new JsonException("Empty configuration.");
        config.Validate(catalogue); return config;
    }
    public static string Serialize(SmartComponentConfiguration config, SmartComponentCatalogue catalogue) { config.Validate(catalogue); return JsonSerializer.Serialize(config, Options); }
    // Explicit v0 import-contract migration accepts ONLY the defined field rename (not claimed previously deployed), then runs the full v1 validator.
    public static string MigrateV0(string json, SmartComponentCatalogue catalogue)
    {
        if (json.Length > 32000) throw new JsonException("Migration budget exceeded.");
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 }); CheckDuplicates(doc.RootElement);
        if (doc.RootElement.GetProperty("schemaVersion").GetInt32() != 0 || doc.RootElement.TryGetProperty("definitionId", out _)) throw new JsonException("Not a supported v0 configuration.");
        using var stream = new MemoryStream(); using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                if (p.Name == "schemaVersion") writer.WriteNumber("schemaVersion", 1);
                else { writer.WritePropertyName(p.Name == "componentId" ? "definitionId" : p.Name); p.Value.WriteTo(writer); }
            }
            writer.WriteEndObject();
        }
        return Serialize(Parse(System.Text.Encoding.UTF8.GetString(stream.ToArray()), catalogue), catalogue);
    }
    public sealed record DefinitionReference(string ComponentId, int Version);
    public sealed record LibraryManifest(int SchemaVersion, DefinitionReference[] Definitions);
    public static string SerializeManifest(IEnumerable<SmartJewelleryComponent> definitions, SmartComponentCatalogue catalogue)
    {
        var manifest = new LibraryManifest(1, definitions.Select(c => new DefinitionReference(c.ComponentId,c.Version)).ToArray());
        var json = JsonSerializer.Serialize(manifest,Options); ParseManifest(json,catalogue); return json;
    }
    public static IReadOnlyList<SmartJewelleryComponent> ParseManifest(string json, SmartComponentCatalogue catalogue)
    {
        if(string.IsNullOrWhiteSpace(json)||json.Length>256000)throw new JsonException("Bounded library manifest required.");
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions {MaxDepth=8}); CheckDuplicates(doc.RootElement);
        if(doc.RootElement.ValueKind!=JsonValueKind.Object||!doc.RootElement.TryGetProperty("schemaVersion",out _)||!doc.RootElement.TryGetProperty("definitions",out _))throw new JsonException("Incomplete library manifest.");
        var manifest=JsonSerializer.Deserialize<LibraryManifest>(json,Options)??throw new JsonException("Empty manifest.");
        if(manifest.SchemaVersion!=1||manifest.Definitions is null||manifest.Definitions.Length>2000||manifest.Definitions.Any(d=>d is null||string.IsNullOrWhiteSpace(d.ComponentId))||manifest.Definitions.Select(d=>d.ComponentId).Distinct(StringComparer.Ordinal).Count()!=manifest.Definitions.Length)
            throw new JsonException("Invalid manifest schema, duplicate IDs or definition budget.");
        var resolved=manifest.Definitions.Select(d=>catalogue.Resolve(d.ComponentId,d.Version)).ToArray();
        var ids=resolved.Select(c=>c.ComponentId).ToHashSet(StringComparer.Ordinal);
        if(resolved.Any(c=>c.Dependencies.Any(d=>!ids.Contains(d))))throw new JsonException("Manifest omits a required definition dependency.");
        return resolved;
    }
    private static void CheckDuplicates(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Object)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in e.EnumerateObject()) { if (!seen.Add(p.Name)) throw new JsonException("Duplicate configuration field."); CheckDuplicates(p.Value); }
        }
        else if (e.ValueKind == JsonValueKind.Array) foreach (var item in e.EnumerateArray()) CheckDuplicates(item);
    }
}
