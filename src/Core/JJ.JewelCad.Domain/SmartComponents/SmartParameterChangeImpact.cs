namespace JJ.JewelCad.Domain;
public sealed record SmartChangeAffected(Guid InstanceId,string Reason,bool RequiresManualIntervention);
public sealed record SmartParameterImpact(string Parameter,double PreviousValue,double ProposedValue,SmartComponentConfiguration Candidate,SmartChangeAffected[] Affected,bool CanReviewIndependentUpdate);

/// <summary>Conservative instance-metadata impact preview. No inferred parameter mappings or geometry mutation.</summary>
public static class SmartParameterChangeImpact
{
    public static SmartParameterImpact Preview(IEnumerable<SmartComponentConfiguration> configurations,SmartComponentCatalogue catalogue,Guid sourceId,string parameter,double proposed,CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        var states=configurations?.Take(2001).ToArray()??throw new ArgumentNullException(nameof(configurations));
        var index=new SmartComponentDependencyIndex(states,catalogue);
        var source=states.SingleOrDefault(s=>s.InstanceId==sourceId)??throw new DomainValidationException("Source instance missing.");
        var definition=source.Validate(catalogue);
        if((parameter is null || string.IsNullOrWhiteSpace(parameter))||parameter.Length>100||!definition.SupportsNumericEditing||!source.Values.TryGetValue(parameter,out var previous)||double.IsNaN(proposed)||double.IsInfinity(proposed))
            throw new DomainValidationException("One existing editable finite numeric parameter is required.");
        if(previous==proposed)throw new DomainValidationException("Proposed value is unchanged; no regeneration needed.");
        // Clone pose, dependency arrays and parameter map; source DTO never modified by preview.
        var candidate=source with{Values=new Dictionary<string,double>(source.Values,StringComparer.Ordinal),Dependencies=(Guid[])source.Dependencies.Clone()};
        candidate.Values[parameter]=proposed;candidate.Validate(catalogue);
        var affected=index.Affected(sourceId).Select(id=>new SmartChangeAffected(id,id==sourceId?
            "Source instance: explicit numeric parameter changes from saved recipe. Existing native baseline/preview/approval required.":
            "Reachable through declared instance Dependencies; parameter-level rule is UNKNOWN. Conservatively affected, not an automatic recalculation instruction.",id!=sourceId)).ToArray();
        token.ThrowIfCancellationRequested();
        return new(parameter,previous,proposed,candidate,affected,affected.Length==1&&source.Dependencies.Length==0);
    }
}
