namespace JJ.JewelCad.Domain.Constraints;
public enum DimensionRuleKind { Fixed, Minimum, Maximum, Equal, Proportional }
public enum DimensionRuleStatus { Satisfied, Violated, Unresolved, Conflicting }
/// <summary>Length-only scalar rule; no angular/solid/contact semantics implied.</summary>
public sealed record DimensionRule(string Id,DimensionRuleKind Kind,string Parameter,Length Value,string? OtherParameter=null,double Ratio=1);
public sealed record DimensionRuleFinding(string RuleId,string Parameter,DimensionRuleStatus Status,string Explanation);
public sealed record DimensionReview(IReadOnlyList<DimensionRuleFinding> Findings,IReadOnlyList<string> UnconstrainedParameters)
{
    public bool ScalarRulesSatisfied=>Findings.All(f=>f.Status==DimensionRuleStatus.Satisfied);
}
public static class DimensionalConstraintReview
{
    public static DimensionReview Evaluate(IReadOnlyDictionary<string,ParametricParameterValue> parameters,IReadOnlyList<DimensionRule> rules,ModellingPrecision precision,CancellationToken cancellationToken=default)
    {
        if(parameters is null||parameters.Count>256||parameters.Any(p=>(p.Key is null || string.IsNullOrWhiteSpace(p.Key))||p.Value is null)||rules is null||rules.Count>256||precision is null)
            throw new DomainValidationException("Bounded parameters/rules and explicit model precision required.");
        if(rules.Any(r=>r is null||(r.Id is null || string.IsNullOrWhiteSpace(r.Id))||r.Id.Length>100||(r.Parameter is null || string.IsNullOrWhiteSpace(r.Parameter))||r.Parameter.Length>100||!Enum.IsDefined(typeof(DimensionRuleKind),r.Kind)||!r.Value.IsFinite||!Guard.IsFiniteValue(r.Ratio)||r.Ratio<=0)||rules.Select(r=>r.Id).Distinct().Count()!=rules.Count)
            throw new DomainValidationException("Unique bounded rule IDs, valid dimensional rules and finite positive ratios required.");
        var findings=new List<DimensionRuleFinding>();var constrained=new HashSet<string>(StringComparer.Ordinal);
        foreach(var r in rules)
        {
            cancellationToken.ThrowIfCancellationRequested();constrained.Add(r.Parameter);
            if(!parameters.TryGetValue(r.Parameter,out var a)||a.Kind!=ParametricParameterKind.Length)
            {findings.Add(new(r.Id,r.Parameter,DimensionRuleStatus.Unresolved,"Missing or non-length input; supply explicit length. No value invented."));continue;}
            var expected=r.Value.Millimeters;
            if(r.Kind is DimensionRuleKind.Equal or DimensionRuleKind.Proportional)
            {
                if(r.OtherParameter is null||!parameters.TryGetValue(r.OtherParameter,out var b)||b.Kind!=ParametricParameterKind.Length)
                {findings.Add(new(r.Id,r.Parameter,DimensionRuleStatus.Unresolved,"Missing compatible relationship input."));continue;}
                constrained.Add(r.OtherParameter);expected=b.Number*(r.Kind==DimensionRuleKind.Equal?1:r.Ratio);
            }
            if(!Guard.IsFiniteValue(expected)){findings.Add(new(r.Id,r.Parameter,DimensionRuleStatus.Unresolved,"Derived dimension overflow; no solution claimed."));continue;}
            var tolerance=precision.Tolerance.Millimeters;var actual=a.Number;
            var satisfied=r.Kind switch{DimensionRuleKind.Minimum=>actual>=expected-tolerance,DimensionRuleKind.Maximum=>actual<=expected+tolerance,_=>Math.Abs(actual-expected)<=tolerance};
            findings.Add(new(r.Id,r.Parameter,satisfied?DimensionRuleStatus.Satisfied:DimensionRuleStatus.Violated,
                "Scalar recipe length check in mm with explicit model tolerance. Not a Rhino geometry, clearance or manufacturing result. No fixed value changed."));
        }
        // Intersect explicit scalar bounds; no general geometric/rank solver is implied.
        foreach(var group in rules.Where(r=>r.Kind is DimensionRuleKind.Fixed or DimensionRuleKind.Minimum or DimensionRuleKind.Maximum).GroupBy(r=>r.Parameter))
        {
            var tolerance=precision.Tolerance.Millimeters;
            var lower=group.Where(r=>r.Kind!=DimensionRuleKind.Maximum).Select(r=>r.Value.Millimeters-tolerance).DefaultIfEmpty(double.NegativeInfinity).Max();
            var upper=group.Where(r=>r.Kind!=DimensionRuleKind.Minimum).Select(r=>r.Value.Millimeters+tolerance).DefaultIfEmpty(double.PositiveInfinity).Min();
            if(lower>upper)
                for(var i=0;i<findings.Count;i++)if(group.Any(r=>r.Id==findings[i].RuleId))
                    findings[i]=findings[i] with{Status=DimensionRuleStatus.Conflicting,Explanation="Explicit fixed/min/max intervals have no common value within tolerance. User must revise a constraint; nothing was relaxed."};
        }
        return new(Array.AsReadOnly(findings.ToArray()),Array.AsReadOnly(parameters.Where(p=>p.Value.Kind==ParametricParameterKind.Length&&!constrained.Contains(p.Key)).Select(p=>p.Key).OrderBy(k=>k,StringComparer.Ordinal).ToArray()));
    }
    /// <summary>Reuse existing dependency solver on a clone; failed candidate never mutates the source model.</summary>
    public static (ParametricDesignModel Candidate,DimensionReview Review) PreviewUpdate(ParametricDesignModel source,int expectedRevision,string parameter,ParametricParameterValue proposed,IReadOnlyList<DimensionRule> rules,ModellingPrecision precision)
    {
        if(source is null||source.Revision!=expectedRevision)throw new DomainValidationException("Stale or missing parametric source.");
        var candidate=ParametricDesignModel.Restore(source.Definitions.Values,source.CreateSnapshot());
        var update=candidate.TrySetValue(parameter,proposed);if(!update.Succeeded)throw new DomainValidationException(update.Error??"Parameter update failed.");
        return(candidate,Evaluate(candidate.Values,rules,precision));
    }
}
