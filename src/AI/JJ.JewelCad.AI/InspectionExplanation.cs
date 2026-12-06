using System.Text.Json;
namespace JJ.JewelCad.AI;
public sealed record JewelleryInspectionExplanation(string Explanation,string Suggestion);
/// <summary>AI commentary cannot provide replacement measurements, severity, targets or executable corrections.</summary>
public static class JewelleryInspectionExplanationJson
{
    public static JewelleryInspectionExplanation Parse(string text)
    {
        if(string.IsNullOrWhiteSpace(text)||text.Length>5000)throw new JsonException("Bounded explanation required.");
        using var doc=JsonDocument.Parse(text,new JsonDocumentOptions{MaxDepth=2});
        if(doc.RootElement.ValueKind!=JsonValueKind.Object)throw new JsonException("Explanation object required.");
        var fields=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var p in doc.RootElement.EnumerateObject())
        {
            if(p.Name is not ("explanation" or "suggestion")||p.Value.ValueKind!=JsonValueKind.String||!fields.TryAdd(p.Name,p.Value.GetString()??string.Empty))throw new JsonException("Duplicate/unknown explanation field.");
        }
        if(fields.Count!=2||fields.Values.Any(v=>string.IsNullOrWhiteSpace(v)||v.Length>1800||v.Any(char.IsDigit)))throw new JsonException("Commentary must be bounded and cannot assert or repeat numeric measurements; refer to the deterministic finding instead.");
        return new(fields["explanation"],fields["suggestion"]);
    }
}
