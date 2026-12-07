using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Application.Cad;
namespace JJ.JewelCad.AI;

public sealed record CadWorkflowNode(Guid NodeId,string Name,string ProposalJson,Guid[] Dependencies,bool Enabled);
public sealed record CadWorkflowDefinition(int SchemaVersion,Guid WorkflowId,int Version,string Name,string Description,CadWorkflowNode[] Nodes);
public sealed record CadWorkflowReview(string DefinitionDigest,Guid[] OrderedNodes,string[] Errors,string[] Warnings)
{
    public bool CanReview=>Errors.Length==0;
}
/// <summary>Data-only bounded workflow definitions. Ordering dependencies are NOT geometry bindings.</summary>
public static class CadWorkflowDefinitions
{
    private static readonly JsonSerializerOptions Options=new(JsonSerializerDefaults.Web){MaxDepth=16,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
    public static CadWorkflowDefinition Parse(string json)
    {
        if(string.IsNullOrWhiteSpace(json)||json.Length>240000)throw new ArgumentException("Workflow must be bounded JSON, max240000characters.");
        using var tree=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=16});CheckDuplicates(tree.RootElement);
        RequireProperties(tree.RootElement,"schemaVersion","workflowId","version","name","description","nodes");
        if(tree.RootElement.GetProperty("nodes").ValueKind!=JsonValueKind.Array)throw new ArgumentException("Workflow nodes array required.");
        foreach(var node in tree.RootElement.GetProperty("nodes").EnumerateArray())RequireProperties(node,"nodeId","name","proposalJson","dependencies","enabled");
        var result=JsonSerializer.Deserialize<CadWorkflowDefinition>(json,Options)??throw new ArgumentException("Workflow missing.");
        Validate(result);return result;
    }
    private static void RequireProperties(JsonElement element,params string[] names)
    {
        if(element.ValueKind!=JsonValueKind.Object||element.EnumerateObject().Count()!=names.Length||names.Any(n=>!element.TryGetProperty(n,out _)))
            throw new ArgumentException("Every exact workflow schema field is required; no hidden defaults or extra fields.");
    }
    private static void CheckDuplicates(JsonElement element)
    {
        if(element.ValueKind==JsonValueKind.Object)
        {
            var names=new HashSet<string>(StringComparer.Ordinal);
            foreach(var p in element.EnumerateObject()){if(!names.Add(p.Name))throw new ArgumentException("Duplicate workflow property.");CheckDuplicates(p.Value);}
        }
        else if(element.ValueKind==JsonValueKind.Array)foreach(var e in element.EnumerateArray())CheckDuplicates(e);
    }
    private static void Validate(CadWorkflowDefinition d)
    {
        if(d is null||d.SchemaVersion!=1||d.WorkflowId==Guid.Empty||d.Version<1||string.IsNullOrWhiteSpace(d.Name)||d.Name.Length>160||d.Name.Any(char.IsControl)||d.Description is null||d.Description.Length>2000||d.Nodes is null||d.Nodes.Length<1||d.Nodes.Length>8||
            d.Nodes.Any(n=>n is null||n.NodeId==Guid.Empty||string.IsNullOrWhiteSpace(n.Name)||n.Name.Length>160||n.Name.Any(char.IsControl)||n.ProposalJson is null||n.ProposalJson.Length>32000||n.Dependencies is null||n.Dependencies.Length>8)||d.Nodes.Select(n=>n.NodeId).Distinct().Count()!=d.Nodes.Length)
            throw new ArgumentException("Invalid workflow identity/version/name or1–8bounded unique nodes.");
    }
    public static string Serialize(CadWorkflowDefinition definition)
    {
        Validate(definition);var json=JsonSerializer.Serialize(definition,Options);
        if(json.Length>240000)throw new ArgumentException("Workflow exceeds serialization budget.");return json;
    }
    public static string Digest(CadWorkflowDefinition definition)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Serialize(definition))));
    public static CadWorkflowReview Review(CadWorkflowDefinition definition,bool assumptionsReviewed,CancellationToken token=default)
    {
        // Snapshot mutable DTO arrays before validation/routing. No live Rhino objects enter this schema.
        var d=Parse(Serialize(definition));var errors=new List<string>();var operations=new List<JewelleryPlannedOperation>();
        var enabled=d.Nodes.Where(n=>n.Enabled).Select(n=>n.NodeId).ToHashSet();
        if(enabled.Count==0)errors.Add("At least one enabled node required.");
        foreach(var n in d.Nodes)
        {
            token.ThrowIfCancellationRequested();
            if(n.Dependencies.Distinct().Count()!=n.Dependencies.Length)errors.Add("Duplicate node dependency.");
            if(n.Dependencies.Any(id=>id==n.NodeId||!d.Nodes.Any(other=>other.NodeId==id)))errors.Add("Self or missing dependency.");
            try
            {
                var p=NativeToolProposal.Parse(n.ProposalJson);
                if(p.Tool is not NativeProposalTool.OriginalMotif and not NativeProposalTool.Connector)errors.Add("Node operation not registered for this workflow adapter: "+p.Tool);
                if(n.Enabled)
                {
                    if(n.Dependencies.Any(id=>!enabled.Contains(id)))errors.Add("Enabled node requires disabled dependency.");
                    operations.Add(new(n.NodeId,p.Tool,n.ProposalJson,n.Dependencies));
                }
            }
            catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or JsonException){errors.Add("Node schema/parameters invalid: "+n.NodeId);}
        }
        var planner=new JewelleryOperationPlanner(new[]{NativeProposalTool.OriginalMotif,NativeProposalTool.Connector}.Select(t=>new JewelleryEngineCapability(t,true,"Independent create-only typed parameters","Detached solid then whole-batch approval")));
        var result=planner.Review(operations,assumptionsReviewed,token);errors.AddRange(result.Errors);
        return new(Digest(d),errors.Count==0?result.OrderedOperations:Array.Empty<Guid>(),errors.Distinct().ToArray(),
            new[]{"Dependencies express preparation ordering ONLY, never geometry output binding.","Execution adapter supports independent create-only motif/connector nodes. No ring/halo/setting template, conditional branch or per-node resume is implied.","A valid definition is not approval or geometry verification. Final native whole-batch preview/approval remains mandatory."});
    }
    public static bool MatchesApproval(CadWorkflowDefinition definition,string digest,string approvedDocument,string approvedRevision,string currentDocument,string currentRevision)=>
        approvedDocument==currentDocument&&approvedRevision==currentRevision&&Digest(definition)==digest;
}
