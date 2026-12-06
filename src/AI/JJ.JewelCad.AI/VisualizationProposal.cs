using System.Text.Json;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Rendering;
namespace JJ.JewelCad.AI;

/// <summary>Strict data-only rendering suggestion parser. No execution, paths, IDs of document objects or engine flags.</summary>
public static class VisualizationProposalJson
{
    public static VisualizationConfiguration Parse(string text)
    {
        if(string.IsNullOrWhiteSpace(text)||text.Length>8000)throw new JsonException("Bounded visualization JSON required.");
        using var doc=JsonDocument.Parse(text,new JsonDocumentOptions{MaxDepth=3});
        if(doc.RootElement.ValueKind!=JsonValueKind.Object)throw new JsonException("Visualization object required.");
        var fields=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
        foreach(var property in doc.RootElement.EnumerateObject())
            if(property.Name is not ("appearanceId" or "appearanceVersion" or "rigId" or "cameraId" or "unsupported")||!fields.TryAdd(property.Name,property.Value))throw new JsonException("Unknown/duplicate visualization field.");
        if(fields.Count!=5)throw new JsonException("All five visualization fields required, null when unused.");
        string? Text(string key)=>fields[key].ValueKind==JsonValueKind.Null?null:fields[key].ValueKind==JsonValueKind.String?fields[key].GetString():throw new JsonException("String or null required.");
        var unsupported=fields["unsupported"];
        if(unsupported.ValueKind!=JsonValueKind.Array||unsupported.GetArrayLength()>16||unsupported.EnumerateArray().Any(v=>v.ValueKind!=JsonValueKind.String))throw new JsonException("Bounded unsupported list required.");
        if(unsupported.GetArrayLength()!=0)throw new DomainValidationException("Requested visualization features are unsupported; clarify the brief rather than silently substituting viewport effects.");
        int? version=null;if(fields["appearanceVersion"].ValueKind!=JsonValueKind.Null){if(fields["appearanceVersion"].ValueKind!=JsonValueKind.Number||!fields["appearanceVersion"].TryGetInt32(out var v))throw new JsonException("Integer material version required.");version=v;}
        return new VisualizationConfiguration(Text("appearanceId"),version,Text("rigId"),Text("cameraId"));
    }
}
