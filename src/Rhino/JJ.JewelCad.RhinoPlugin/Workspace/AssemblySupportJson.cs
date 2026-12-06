using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Application.Cad;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

internal static class AssemblySupportJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) {
        PropertyNameCaseInsensitive = false, MaxDepth = 4, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    internal static IReadOnlyList<NativeAssemblySupport> Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 8000) throw new JsonException("Explicit support array required (use [] for none).");
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 4 });
        if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() > 8) throw new JsonException("At most eight supports.");
        var required = new[] { "baseXmm", "baseYmm", "baseZmm", "topXmm", "topYmm", "topZmm", "radiusMm" };
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) throw new JsonException("Support must be a typed object.");
            var names = item.EnumerateObject().Select(p => p.Name).ToArray();
            if (names.Length != required.Length || names.Distinct(StringComparer.Ordinal).Count() != required.Length || required.Except(names).Any())
                throw new JsonException("All seven support coordinates/radius required exactly once; no unknown fields.");
        }
        var supports = JsonSerializer.Deserialize<NativeAssemblySupport[]>(json, Options) ?? throw new JsonException("Invalid support array.");
        foreach (var support in supports) support.Validate();
        return Array.AsReadOnly(supports);
    }
    internal static string Serialize(IReadOnlyList<NativeAssemblySupport> supports) => JsonSerializer.Serialize(supports, Options);
}
