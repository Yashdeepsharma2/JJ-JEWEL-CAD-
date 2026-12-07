using System.Collections.ObjectModel;
namespace JJ.JewelCad.Domain;

/// <summary>One object observation; component category is metadata evidence, not proof of a distinct physical component.</summary>
public sealed record DesignObjectObservation(Guid ObjectId,string GeometryType,bool IsValid,string? RegisteredCategory);
public sealed class DesignAnalyticsSummary
{
    public DesignAnalyticsSummary(IEnumerable<DesignObjectObservation> observations,bool truncated)
    {
        var rows=observations?.Take(1001).ToArray()??throw new ArgumentNullException(nameof(observations));
        if(rows.Length>1000||rows.Any(o=>o is null||o.ObjectId==Guid.Empty||(o.GeometryType is null || string.IsNullOrWhiteSpace(o.GeometryType))||o.GeometryType.Length>100||o.RegisteredCategory is {Length:>100})||rows.Select(o=>o.ObjectId).Distinct().Count()!=rows.Length)
            throw new DomainValidationException("Analytics requires at most1000unique bounded object observations.");
        ObjectCount=rows.Length;Truncated=truncated;InvalidObjectCount=rows.Count(o=>!o.IsValid);
        GeometryTypes=new ReadOnlyDictionary<string,int>(rows.GroupBy(o=>o.GeometryType).ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.Ordinal));
        RegisteredObjectCategories=new ReadOnlyDictionary<string,int>(rows.Where(o=>!(o.RegisteredCategory is null || string.IsNullOrWhiteSpace(o.RegisteredCategory))).GroupBy(o=>o.RegisteredCategory!).ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.Ordinal));
        UnknownComponentObjects=rows.Count(o=>(o.RegisteredCategory is null || string.IsNullOrWhiteSpace(o.RegisteredCategory)));
    }
    public int ObjectCount{get;}public bool Truncated{get;}public int InvalidObjectCount{get;}public int UnknownComponentObjects{get;}
    public IReadOnlyDictionary<string,int> GeometryTypes{get;}public IReadOnlyDictionary<string,int> RegisteredObjectCategories{get;}
}
