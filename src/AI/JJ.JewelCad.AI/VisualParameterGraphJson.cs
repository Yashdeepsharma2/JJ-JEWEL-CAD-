using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.VisualProgramming;
namespace JJ.JewelCad.AI;

/// <summary>Definition-only format. No runtime geometry, scripts, cached results or approval state.</summary>
public sealed record SavedParameterGraph(int SchemaVersion,Guid GraphId,int Version,string Name,ParameterGraphNode[] Nodes);
public static class VisualParameterGraphJson
{
    private static readonly JsonSerializerOptions Options=new(JsonSerializerDefaults.Web)
    {
        MaxDepth=8,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        Converters={new JsonStringEnumConverter(allowIntegerValues:false)}
    };
    private static void Fields(JsonElement element,params string[] expected)
    {
        if(element.ValueKind!=JsonValueKind.Object)throw new ArgumentException("Expected graph object.");
        var fields=element.EnumerateObject().Select(p=>p.Name).ToArray();
        if(fields.Length!=expected.Length||fields.Distinct(StringComparer.Ordinal).Count()!=fields.Length||expected.Any(n=>!fields.Contains(n,StringComparer.Ordinal)))
            throw new ArgumentException("Every exact graph schema field is required; extra/duplicate fields refused.");
    }
    public static SavedParameterGraph Parse(string text)
    {
        if(string.IsNullOrWhiteSpace(text)||text.Length>160000)throw new ArgumentException("Graph JSON exceeds character budget or is empty.");
        using var json=JsonDocument.Parse(text,new JsonDocumentOptions{MaxDepth=8});
        var root=json.RootElement;Fields(root,"schemaVersion","graphId","version","name","nodes");
        var nodes=root.GetProperty("nodes");
        if(nodes.ValueKind!=JsonValueKind.Array||nodes.GetArrayLength()<1||nodes.GetArrayLength()>128)throw new ArgumentException("Graph requires1–128nodes.");
        foreach(var n in nodes.EnumerateArray())Fields(n,"id","name","operation","inputValue","unit","inputs");
        var graph=JsonSerializer.Deserialize<SavedParameterGraph>(text,Options)??throw new ArgumentException("Missing graph.");
        Validate(graph);return graph;
    }
    private static void Validate(SavedParameterGraph graph)
    {
        if(graph is null||graph.SchemaVersion!=1||graph.Version<1||string.IsNullOrWhiteSpace(graph.Name)||graph.Name.Length>160||graph.Name.Any(char.IsControl))throw new ArgumentException("Invalid graph schema/version/name.");
        _=new VisualParameterGraph(graph.GraphId,graph.Nodes); // Existing compiler checks ports/cycles/finite values and evaluates, never geometry.
    }
    public static string Serialize(SavedParameterGraph graph)
    {
        Validate(graph);var text=JsonSerializer.Serialize(graph,Options);
        if(text.Length>160000)throw new ArgumentException("Graph exceeds character budget.");return text;
    }
}
