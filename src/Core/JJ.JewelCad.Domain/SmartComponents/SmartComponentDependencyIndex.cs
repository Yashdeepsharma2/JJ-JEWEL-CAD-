namespace JJ.JewelCad.Domain;

/// <summary>Bounded index of persisted INSTANCE dependencies only, not a mating/fit evaluator or geometry updater.</summary>
public sealed class SmartComponentDependencyIndex
{
    private readonly Dictionary<Guid,HashSet<Guid>> _children;
    private readonly Guid[] _order;
    public SmartComponentDependencyIndex(IEnumerable<SmartComponentConfiguration> configurations,SmartComponentCatalogue catalogue)
    {
        var list=configurations?.Take(2001).ToArray()??throw new ArgumentNullException(nameof(configurations));
        if(catalogue is null)throw new ArgumentNullException(nameof(catalogue));
        if(list.Length>2000||list.Any(c=>c is null)||list.Select(c=>c.InstanceId).Distinct().Count()!=list.Length)
            throw new DomainValidationException("At most2000unique smart instances required; duplicate identities need deliberate recovery.");
        foreach(var c in list)c.Validate(catalogue);
        _children=list.ToDictionary(c=>c.InstanceId,_=>new HashSet<Guid>());
        var remaining=list.ToDictionary(c=>c.InstanceId,c=>new HashSet<Guid>(c.Dependencies));
        foreach(var c in list)
            foreach(var dependency in c.Dependencies)
            {
                if(!_children.ContainsKey(dependency))throw new DomainValidationException("Missing instance dependency "+dependency+" on "+c.InstanceId);
                _children[dependency].Add(c.InstanceId);
            }
        var order=new List<Guid>();var ready=new SortedSet<Guid>(remaining.Where(p=>p.Value.Count==0).Select(p=>p.Key));
        while(ready.Count>0)
        {
            var id=ready.Min;ready.Remove(id);order.Add(id);
            foreach(var child in _children[id])if(remaining[child].Remove(id)&&remaining[child].Count==0)ready.Add(child);
        }
        if(order.Count!=list.Length)throw new DomainValidationException("Cyclic smart-instance dependency graph; no regeneration allowed.");
        _order=order.ToArray();
    }
    public IReadOnlyList<Guid> DependencyOrder=>Array.AsReadOnly(_order);
    public IReadOnlyList<Guid> Affected(Guid changed)
    {
        if(!_children.ContainsKey(changed))throw new DomainValidationException("Changed instance not in captured index.");
        var seen=new HashSet<Guid>();var queue=new Queue<Guid>();queue.Enqueue(changed);
        while(queue.Count>0){var id=queue.Dequeue();if(!seen.Add(id))continue;foreach(var child in _children[id])queue.Enqueue(child);}
        return Array.AsReadOnly(_order.Where(seen.Contains).ToArray());
    }
}
