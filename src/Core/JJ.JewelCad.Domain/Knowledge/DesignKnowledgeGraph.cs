namespace JJ.JewelCad.Domain.Knowledge;
public enum DesignKnowledgeNodeType { RhinoObject,Layer }
public enum DesignKnowledgeRelation { BelongsTo,DependsOn }
public enum KnowledgeEvidence { RhinoLayerReference,DeclaredSmartInstanceDependency }
public sealed record KnowledgeObjectObservation(Guid ObjectId,Guid LayerId,string Name,Guid? SmartInstanceId,Guid[] Dependencies);
public sealed record DesignKnowledgeNode(string Id,DesignKnowledgeNodeType Type,Guid ReferenceId,string Label);
public sealed record DesignKnowledgeEdge(string Source,string Target,DesignKnowledgeRelation Relation,KnowledgeEvidence Evidence);
public sealed record UnresolvedKnowledgeReference(Guid ObjectId,Guid InstanceId,string Reason);

/// <summary>Read-only evidence graph; no attachment/structural inference or geometry execution.</summary>
public sealed class DesignKnowledgeGraph
{
    public const int SchemaVersion=1;
    private readonly DesignKnowledgeNode[] _nodes;private readonly DesignKnowledgeEdge[] _edges;private readonly UnresolvedKnowledgeReference[] _unresolved;
    public string DocumentId{get;}public string Revision{get;}
    public IReadOnlyList<DesignKnowledgeNode> Nodes=>Array.AsReadOnly(_nodes);
    public IReadOnlyList<DesignKnowledgeEdge> Edges=>Array.AsReadOnly(_edges);
    public IReadOnlyList<UnresolvedKnowledgeReference> Unresolved=>Array.AsReadOnly(_unresolved);
    public static string ObjectKey(Guid id)=>"object:"+id.ToString("N");
    private static string LayerKey(Guid id)=>"layer:"+id.ToString("N");
    public DesignKnowledgeGraph(string documentId,string revision,IEnumerable<KnowledgeObjectObservation> observations)
    {
        if((documentId is null || string.IsNullOrWhiteSpace(documentId))||documentId.Length>100||(revision is null || string.IsNullOrWhiteSpace(revision))||revision.Length>256)throw new DomainValidationException("Bounded graph context required.");
        var rows=observations?.Take(1001).ToArray()??throw new ArgumentNullException(nameof(observations));
        if(rows.Length>1000||rows.Any(r=>r is null||r.ObjectId==Guid.Empty||r.LayerId==Guid.Empty||r.Name is null||r.Name.Length>200||r.Dependencies is null||r.Dependencies.Length>32||r.Dependencies.Any(d=>d==Guid.Empty)||r.Dependencies.Distinct().Count()!=r.Dependencies.Length||r.SmartInstanceId==Guid.Empty||!r.SmartInstanceId.HasValue&&r.Dependencies.Length>0)||rows.Select(r=>r.ObjectId).Distinct().Count()!=rows.Length)
            throw new DomainValidationException("Knowledge graph requires at most1000unique bounded object/layer references and explicit dependency evidence.");
        rows=rows.Select(r=>r with{Dependencies=(Guid[])r.Dependencies.Clone()}).ToArray();
        var nodes=new List<DesignKnowledgeNode>();var edges=new HashSet<DesignKnowledgeEdge>();var unresolved=new List<UnresolvedKnowledgeReference>();
        var instanceMap=rows.Where(r=>r.SmartInstanceId.HasValue).GroupBy(r=>r.SmartInstanceId!.Value).ToDictionary(g=>g.Key,g=>g.ToArray());
        foreach(var layer in rows.Select(r=>r.LayerId).Distinct())nodes.Add(new(LayerKey(layer),DesignKnowledgeNodeType.Layer,layer,"Layer "+layer));
        foreach(var row in rows)
        {
            var key=ObjectKey(row.ObjectId);nodes.Add(new(key,DesignKnowledgeNodeType.RhinoObject,row.ObjectId,row.Name));
            edges.Add(new(key,LayerKey(row.LayerId),DesignKnowledgeRelation.BelongsTo,KnowledgeEvidence.RhinoLayerReference));
            if(row.SmartInstanceId.HasValue&&instanceMap[row.SmartInstanceId.Value].Length!=1){unresolved.Add(new(row.ObjectId,row.SmartInstanceId.Value,"Duplicate instance identity; dependent relationships cannot resolve uniquely."));continue;}
            foreach(var dependency in row.Dependencies)
            {
                if(!instanceMap.TryGetValue(dependency,out var targets)||targets.Length!=1){unresolved.Add(new(row.ObjectId,dependency,"Missing or ambiguous declared instance dependency."));continue;}
                if(targets[0].ObjectId==row.ObjectId){unresolved.Add(new(row.ObjectId,dependency,"Self dependency is invalid."));continue;}
                // Direction: dependent object -> prerequisite object, NOT parent/child or physical mating.
                edges.Add(new(key,ObjectKey(targets[0].ObjectId),DesignKnowledgeRelation.DependsOn,KnowledgeEvidence.DeclaredSmartInstanceDependency));
            }
        }
        _nodes=nodes.OrderBy(n=>n.Id,StringComparer.Ordinal).ToArray();_edges=edges.OrderBy(e=>e.Source,StringComparer.Ordinal).ThenBy(e=>e.Target,StringComparer.Ordinal).ToArray();_unresolved=unresolved.ToArray();DocumentId=documentId;Revision=revision;
    }
    public IReadOnlyList<DesignKnowledgeNode> Traverse(string nodeId,DesignKnowledgeRelation relation,bool incoming,int depth,string documentId,string revision,CancellationToken token=default)
    {
        if(documentId!=DocumentId||revision!=Revision)throw new DomainValidationException("Wrong/stale graph; recapture document.");
        if(!Enum.IsDefined(typeof(DesignKnowledgeRelation),relation)||depth<1||depth>32||!_nodes.Any(n=>n.Id==nodeId))throw new DomainValidationException("Existing node, registered relation and depth1–32required.");
        var adjacency=_edges.Where(e=>e.Relation==relation).GroupBy(e=>incoming?e.Target:e.Source).ToDictionary(g=>g.Key,g=>g.Select(e=>incoming?e.Source:e.Target).ToArray(),StringComparer.Ordinal);
        var seen=new HashSet<string>(StringComparer.Ordinal){nodeId};var queue=new Queue<(string Id,int Depth)>();queue.Enqueue((nodeId,0));
        while(queue.Count>0)
        {
            token.ThrowIfCancellationRequested();var current=queue.Dequeue();if(current.Depth>=depth||!adjacency.TryGetValue(current.Id,out var next))continue;
            foreach(var id in next)if(seen.Add(id))queue.Enqueue((id,current.Depth+1));
        }
        seen.Remove(nodeId);token.ThrowIfCancellationRequested();return Array.AsReadOnly(_nodes.Where(n=>seen.Contains(n.Id)).ToArray());
    }
}
