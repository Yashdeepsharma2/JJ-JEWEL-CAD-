using System.Text.Json;
using Rhino.DocObjects;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Bounded committed metadata. This is not an interrupted-transaction recovery log.</summary>
internal static class ScopedEditReceipts
{
    internal const string Key="JJ.JewelCad.Smart.EditHistory.v1";
    internal static void Append(NativePreparedGeometry draft,RhinoObject target,string? receipt)
    {
        if(receipt is null)return;
        if(receipt.Length>6000)throw new ArgumentException("Scoped receipt exceeds budget.");
        var history=new List<string>();var existing=target.Attributes.GetUserString(Key);
        if(existing is not null)
        {
            if(existing.Length>50000)throw new ArgumentException("Edit history too large; deliberate recovery required.");
            using var doc=JsonDocument.Parse(existing,new JsonDocumentOptions{MaxDepth=3});
            if(doc.RootElement.ValueKind!=JsonValueKind.Array||doc.RootElement.GetArrayLength()>8)throw new ArgumentException("Invalid existing scoped history.");
            foreach(var row in doc.RootElement.EnumerateArray())
            {if(row.ValueKind!=JsonValueKind.String||row.GetString() is not { } value||value.Length>6000)throw new ArgumentException("Invalid scoped receipt row.");history.Add(value);}
        }
        history.Add(receipt);while(history.Count>8)history.RemoveAt(0);
        var json=JsonSerializer.Serialize(history);if(json.Length>50000)throw new ArgumentException("Scoped history exceeds its metadata budget.");
        draft.SmartMetadata[Key]=json;
    }
}
