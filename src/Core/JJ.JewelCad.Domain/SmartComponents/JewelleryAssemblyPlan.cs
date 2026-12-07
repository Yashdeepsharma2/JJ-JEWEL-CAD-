namespace JJ.JewelCad.Domain;

/// <summary>Data-only proposal. Neither validation nor a provider response grants host execution authority.</summary>
public sealed record JewelleryAssemblyPlan(int SchemaVersion, Guid PlanId, string ExpectedRevision,
    SmartComponentConfiguration[] Components, AssemblyPlanRelationship[] Relationships,
    string[] Unknowns, string[] Assumptions, string[] RequiredDecisions);
public sealed record AssemblyPlanRelationship(Guid Parent, Guid Child, string ParentAnchor, string ChildAnchor);
public sealed record AssemblyPlanValidation(string[] Errors, string[] Warnings, Guid[] DependencyOrder)
{
    public bool IsValid => Errors.Length == 0;
}

/// <summary>Conservative recipe checks. Anchor declarations are NOT proof of physical attachment.</summary>
public static class JewelleryAssemblyPlanValidator
{
    public static AssemblyPlanValidation Validate(JewelleryAssemblyPlan plan, SmartComponentCatalogue catalogue)
    {
        var errors = new List<string>();
        var warnings = new[] { "Anchor metadata does not prove alignment, clearances, material compatibility or physical connection. Rhino geometric validation is still required.",
            "General smart-library assembly execution is unavailable; validated plans are proposals only." };
        AssemblyPlanValidation Invalid(string message) => new(new[]{message}, warnings, Array.Empty<Guid>());
        if (plan is null || plan.SchemaVersion != 1 || plan.PlanId == Guid.Empty ||
            (plan.ExpectedRevision is null || string.IsNullOrWhiteSpace(plan.ExpectedRevision)) || plan.ExpectedRevision.Length > 256 || plan.ExpectedRevision.Any(char.IsControl))
            return Invalid("Invalid plan schema, identity or host revision.");
        if (plan.Components is null || plan.Components.Length is < 1 or > 64 || plan.Relationships is null || plan.Relationships.Length > 128 ||
            plan.Unknowns is null || plan.Assumptions is null || plan.RequiredDecisions is null)
            return Invalid("Missing or oversized plan collections.");
        foreach (var notes in new[] { plan.Unknowns, plan.Assumptions, plan.RequiredDecisions })
            if (notes.Length > 32 || notes.Any(n => (n is null || string.IsNullOrWhiteSpace(n)) || n.Length > 1000)) return Invalid("Invalid plan notes.");
        if (plan.Unknowns.Length > 0) errors.Add("Unresolved dimensions/information block execution.");
        if (plan.RequiredDecisions.Length > 0) errors.Add("Required user decisions remain unresolved.");
        var index = new Dictionary<Guid, SmartComponentConfiguration>();
        var definitions = new Dictionary<Guid, SmartJewelleryComponent>();
        foreach (var c in plan.Components)
        {
            if (c is null || index.ContainsKey(c.InstanceId)) return Invalid("Null/duplicate instance identity.");
            index.Add(c.InstanceId,c);
            try { definitions.Add(c.InstanceId,c.Validate(catalogue)); }
            catch (ArgumentException ex) { errors.Add(ex.Message); }
            catch (InvalidOperationException ex) { errors.Add(ex.Message); }
        }
        if (definitions.Count != index.Count) return new(errors.ToArray(),warnings,Array.Empty<Guid>());
        var parents = index.Keys.ToDictionary(k=>k,k=>new HashSet<Guid>());
        var children = index.Keys.ToDictionary(k=>k,k=>new HashSet<Guid>());
        foreach(var c in index.Values)
            foreach(var dep in c.Dependencies)
                if(!index.ContainsKey(dep)) errors.Add("Missing instance dependency.");
                else { parents[c.InstanceId].Add(dep); children[dep].Add(c.InstanceId); }
        var edges = new HashSet<string>(StringComparer.Ordinal);
        var linked = index.Keys.ToDictionary(k=>k,k=>new HashSet<Guid>());
        foreach(var r in plan.Relationships)
        {
            if(r is null || !index.ContainsKey(r.Parent) || !index.ContainsKey(r.Child) || r.Parent==r.Child ||
                (r.ParentAnchor is null || string.IsNullOrWhiteSpace(r.ParentAnchor)) || string.IsNullOrWhiteSpace(r.ChildAnchor))
            {errors.Add("Invalid relationship endpoints/anchors.");continue;}
            var key = r.Parent+"/"+r.ParentAnchor+"/"+r.Child+"/"+r.ChildAnchor;
            var reverse = r.Child+"/"+r.ChildAnchor+"/"+r.Parent+"/"+r.ParentAnchor;
            if(edges.Contains(reverse) || !edges.Add(key)) errors.Add("Duplicate mating relationship.");
            var a=definitions[r.Parent].Compatibility.FirstOrDefault(x=>x.Name==r.ParentAnchor);
            var b=definitions[r.Child].Compatibility.FirstOrDefault(x=>x.Name==r.ChildAnchor);
            if(a is null || b is null) errors.Add("Unknown canonical attachment anchor.");
            // Use the existing definition's compatibility rule, never a second pin/socket rule table.
            else if(!definitions[r.Parent].CanMateAt(r.ParentAnchor,definitions[r.Child],r.ChildAnchor))
                errors.Add("Incompatible attachment anchor kinds.");
            if(a is not null && b is not null)
            {
                foreach(var id in new[]{r.Parent,r.Child})
                    if(index[id].Values.Any(v=>!definitions[id].DefaultValues.TryGetValue(v.Key,out var baseline)||baseline!=v.Value))
                        errors.Add("Edited shape parameters require regenerated anchor coordinates; this canonical-anchor validator cannot certify that mating.");
                var pa=WorldAnchor(index[r.Parent],a);var pb=WorldAnchor(index[r.Child],b);
                var dx=pa[0]-pb[0];var dy=pa[1]-pb[1];var dz=pa[2]-pb[2];
                if(Math.Sqrt(dx*dx+dy*dy+dz*dz)>0.05)errors.Add("Attachment points do not coincide within 0.05 mm; no automatic alignment is inferred.");
                var axisDot=(pa[3]*pb[3]+pa[4]*pb[4]+pa[5]*pb[5])/(a.AxisLength*b.AxisLength);
                if(!a.HasAxis||!b.HasAxis||double.IsNaN(axisDot)||Math.Abs(axisDot)<0.999)errors.Add("Attachment axes are not collinear within supported tolerance.");
            }
            parents[r.Child].Add(r.Parent);children[r.Parent].Add(r.Child);
            linked[r.Parent].Add(r.Child);linked[r.Child].Add(r.Parent);
        }
        var order=new List<Guid>();var ready=new SortedSet<Guid>(parents.Where(p=>p.Value.Count==0).Select(p=>p.Key));
        while(ready.Count>0) {var id=ready.Min;ready.Remove(id);order.Add(id);foreach(var child in children[id]) if(parents[child].Remove(id)&&parents[child].Count==0)ready.Add(child);}
        if(order.Count!=index.Count)errors.Add("Cyclic assembly dependency or directed mating graph.");
        var seen=new HashSet<Guid>();var queue=new Queue<Guid>();queue.Enqueue(index.Keys.First());
        while(queue.Count>0){var id=queue.Dequeue();if(!seen.Add(id))continue;foreach(var next in linked[id])queue.Enqueue(next);}
        if(seen.Count!=index.Count)errors.Add("Disconnected declared assembly graph; dependencies alone are not attachment relationships.");
        return new(errors.Distinct().ToArray(),warnings,order.ToArray());
    }

    private static double[] WorldAnchor(SmartComponentConfiguration c,ComponentAnchor a)
    {
        var radians=c.RotationDegrees*Math.PI/180;var cos=Math.Cos(radians);var sin=Math.Sin(radians);
        return new[]{a.XMillimeters*cos-a.YMillimeters*sin+c.Xmm,a.XMillimeters*sin+a.YMillimeters*cos+c.Ymm,a.ZMillimeters+c.Zmm,
            a.AxisX*cos-a.AxisY*sin,a.AxisX*sin+a.AxisY*cos,a.AxisZ};
    }

    /// <summary>Conservative dependency closure; does not mutate or grant approval.</summary>
    public static Guid[] AffectedNodes(JewelleryAssemblyPlan plan, SmartComponentCatalogue catalogue, Guid changed)
    {
        var result=Validate(plan,catalogue);
        if(!result.IsValid || !plan.Components.Any(c=>c.InstanceId==changed))throw new DomainValidationException("Invalid plan or missing scoped target.");
        var affected=new HashSet<Guid>{changed};bool added;
        do {added=false;foreach(var c in plan.Components)if(c.Dependencies.Any(affected.Contains))added|=affected.Add(c.InstanceId);
            foreach(var r in plan.Relationships)if(affected.Contains(r.Parent))added|=affected.Add(r.Child);}while(added);
        return result.DependencyOrder.Where(affected.Contains).ToArray();
    }
}
