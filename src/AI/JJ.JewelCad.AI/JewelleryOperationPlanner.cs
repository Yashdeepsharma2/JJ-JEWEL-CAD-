using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Domain;
namespace JJ.JewelCad.AI;

public sealed record JewelleryEngineCapability(NativeProposalTool Tool,bool HostAvailable,string InputRequirement,string OutputDescription);
public sealed record JewelleryPlannedOperation(Guid OperationId,NativeProposalTool Tool,string ProposalJson,Guid[] Dependencies);
public sealed record JewelleryPlanReview(Guid[] OrderedOperations,string[] Errors,string[] Warnings)
{
    public bool CanEnterLocalReview=>Errors.Length==0;
}

/// <summary>Pure bounded routing/ordering. Never approval, execution, geometry verification or provider connectivity.</summary>
public sealed class JewelleryOperationPlanner
{
    private readonly IReadOnlyDictionary<NativeProposalTool,JewelleryEngineCapability> _capabilities;
    public JewelleryOperationPlanner(IEnumerable<JewelleryEngineCapability> capabilities)
    {
        var items=capabilities?.ToArray()??throw new ArgumentNullException(nameof(capabilities));
        if(items.Length>32||items.Any(c=>c is null||!Enum.IsDefined(c.Tool)||string.IsNullOrWhiteSpace(c.InputRequirement)||c.InputRequirement.Length>1000||string.IsNullOrWhiteSpace(c.OutputDescription)||c.OutputDescription.Length>1000)||items.Select(c=>c.Tool).Distinct().Count()!=items.Length)
            throw new DomainValidationException("Invalid or duplicate engine capabilities.");
        _capabilities=items.ToDictionary(c=>c.Tool);
    }
    public IReadOnlyList<JewelleryEngineCapability> Capabilities=>Array.AsReadOnly(_capabilities.Values.OrderBy(c=>c.Tool).ToArray());
    public JewelleryPlanReview Review(IReadOnlyList<JewelleryPlannedOperation> operations,bool assumptionsReviewed,CancellationToken cancellationToken)
    {
        var errors=new List<string>();
        var warnings=new[]{"Proposal routing is not parameter compilation, geometry preview, user approval or Rhino execution.","Multi-step execution/rollback is not implemented here. Dependencies do not automatically bind geometry outputs."};
        JewelleryPlanReview Invalid(string e)=>new(Array.Empty<Guid>(),new[]{e},warnings);
        if(operations is null||operations.Count<1||operations.Count>32||operations.Any(o=>o is null||o.OperationId==Guid.Empty)||operations.Select(o=>o.OperationId).Distinct().Count()!=operations.Count)
            return Invalid("Plan requires 1–32 unique operation identities.");
        var parents=new Dictionary<Guid,HashSet<Guid>>();var children=operations.ToDictionary(o=>o.OperationId,_=>new HashSet<Guid>());
        foreach(var operation in operations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if(!_capabilities.TryGetValue(operation.Tool,out var capability)||!capability.HostAvailable)
                errors.Add($"Unavailable engine for {operation.OperationId}: {operation.Tool}.");
            if(operation.Dependencies is null||operation.Dependencies.Length>32||operation.Dependencies.Distinct().Count()!=operation.Dependencies.Length)
                return Invalid("Missing or duplicate/oversized dependency list.");
            parents[operation.OperationId]=new HashSet<Guid>(operation.Dependencies);
            foreach(var dependency in operation.Dependencies)
                if(dependency==operation.OperationId||!children.ContainsKey(dependency))errors.Add("Self or missing operation dependency.");
                else children[dependency].Add(operation.OperationId);
            try
            {
                var proposal=NativeToolProposal.Parse(operation.ProposalJson);
                if(proposal.Tool!=operation.Tool)errors.Add("Tool/payload routing mismatch.");
                if(proposal.Unknowns.Length>0)errors.Add("Missing design information: "+string.Join("; ",proposal.Unknowns));
                if(proposal.Assumptions.Length>0&&!assumptionsReviewed)errors.Add("Unreviewed design assumptions.");
            }
            catch(Exception ex)when(ex is System.Text.Json.JsonException or ArgumentException or InvalidOperationException)
            {errors.Add("Typed proposal schema invalid; no execution allowed.");}
        }
        var ordered=new List<Guid>();var ready=new SortedSet<Guid>(parents.Where(p=>p.Value.Count==0).Select(p=>p.Key));
        while(ready.Count>0)
        {
            cancellationToken.ThrowIfCancellationRequested();var id=ready.Min;ready.Remove(id);ordered.Add(id);
            foreach(var child in children[id])if(parents[child].Remove(id)&&parents[child].Count==0)ready.Add(child);
        }
        if(ordered.Count!=operations.Count)errors.Add("Cyclic or unresolved operation dependencies.");
        return new(errors.Count==0?ordered.ToArray():Array.Empty<Guid>(),errors.Distinct().ToArray(),warnings);
    }
}
