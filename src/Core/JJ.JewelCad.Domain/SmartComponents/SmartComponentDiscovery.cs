namespace JJ.JewelCad.Domain;

public sealed record SmartComponentQuery(string Text, ComponentCategory? Category, ComponentKind? Kind,
    Dictionary<string,double> RequiredValues, string[] RequiredDependencyIds);
public sealed record SmartComponentCandidate(string ComponentId,int Version,int Score,string[] Warnings);
/// <summary>Real canonical IDs only. Scores express text relevance, never physical fit certification.</summary>
public static class SmartComponentDiscovery
{
    public static IReadOnlyList<SmartComponentCandidate> Find(SmartComponentCatalogue catalogue,SmartComponentQuery query)
    {
        if(query is null || query.Text is null || query.Text.Length>500 || query.RequiredValues is null || query.RequiredValues.Count>32 ||
            query.RequiredDependencyIds is null || query.RequiredDependencyIds.Length>32 || query.RequiredDependencyIds.Any(string.IsNullOrWhiteSpace))
            throw new DomainValidationException("Invalid discovery query.");
        if(query.RequiredValues.Any(v=>(v.Key is null || string.IsNullOrWhiteSpace(v.Key))||double.IsNaN(v.Value)||double.IsInfinity(v.Value)))throw new DomainValidationException("Invalid discovery parameter.");
        var results=new List<SmartComponentCandidate>();
        var terms=query.Text.Split(new[]{' ','\t','\r','\n'},StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach(var c in catalogue.Components)
        {
            if(query.Category.HasValue&&c.Category!=query.Category || query.Kind.HasValue&&c.ComponentType!=query.Kind || !c.SupportsNumericEditing ||
                query.RequiredDependencyIds.Any(d=>!c.Dependencies.Contains(d)))continue;
            var values=c.DefaultValues.ToDictionary(v=>v.Key,v=>v.Value,StringComparer.Ordinal);bool valid=true;
            foreach(var value in query.RequiredValues){if(!values.ContainsKey(value.Key)){valid=false;break;}values[value.Key]=value.Value;}
            if(!valid)continue;
            try{c.Generate(values);}catch(ArgumentException){continue;}catch(InvalidOperationException){continue;}
            var text=c.ComponentId+" "+c.Name+" "+c.Description;
            var score=terms.Sum(t=>text.IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0?1:0);
            if(terms.Length>0&&score==0)continue;
            results.Add(new(c.ComponentId,c.Version,score,new[]{"Unspecified values are example defaults requiring explicit review; mesh validation is not Rhino or physical fit verification."}));
        }
        return results.OrderByDescending(r=>r.Score).ThenBy(r=>r.ComponentId,StringComparer.Ordinal).Take(20).ToArray();
    }
}
