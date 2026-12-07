namespace JJ.JewelCad.Domain.Revisions;
public enum VersionObjectChange { Added,Removed,ExactGeometryAndComparedMetadataEqual,GeometryRepresentationChanged,ComparedMetadataChanged,GeometryAndComparedMetadataChanged }
public sealed record VersionObjectEvidence(Guid ObjectId,bool ExactGeometryEqual,bool ComparedMetadataEqual);
public sealed record VersionObjectDifference(Guid ObjectId,VersionObjectChange Change);
/// <summary>Stable-GUID correspondence only. Exact representation differences are NOT tolerance-significant shape verdicts.</summary>
public static class VersionObjectComparison
{
    public static IReadOnlyList<VersionObjectDifference> Compare(IEnumerable<Guid> previous,IEnumerable<Guid> current,IReadOnlyList<VersionObjectEvidence> evidence,CancellationToken token=default)
    {
        var a=previous?.Take(1001).ToArray()??throw new ArgumentNullException(nameof(previous));var b=current?.Take(1001).ToArray()??throw new ArgumentNullException(nameof(current));
        if(a.Length>1000||b.Length>1000||a.Concat(b).Any(id=>id==Guid.Empty)||a.Distinct().Count()!=a.Length||b.Distinct().Count()!=b.Length||evidence is null||evidence.Count>1000||evidence.Any(e=>e is null)||evidence.Select(e=>e.ObjectId).Distinct().Count()!=evidence.Count)
            throw new DomainValidationException("At most1000unique GUIDs per version and bounded unique comparison evidence required.");
        var common=new HashSet<Guid>(a.Intersect(b));if(!common.SetEquals(evidence.Select(e=>e.ObjectId)))throw new DomainValidationException("Exact evidence coverage of matched GUIDs required; no guessed correspondence.");
        var prior=new HashSet<Guid>(a);var now=new HashSet<Guid>(b);var index=evidence.ToDictionary(e=>e.ObjectId);var result=new List<VersionObjectDifference>();
        foreach(var id in a.Union(b).OrderBy(id=>id))
        {
            token.ThrowIfCancellationRequested();VersionObjectChange change;
            if(!prior.Contains(id))change=VersionObjectChange.Added;
            else if(!now.Contains(id))change=VersionObjectChange.Removed;
            else {var e=index[id];change=e.ExactGeometryEqual?(e.ComparedMetadataEqual?VersionObjectChange.ExactGeometryAndComparedMetadataEqual:VersionObjectChange.ComparedMetadataChanged):(e.ComparedMetadataEqual?VersionObjectChange.GeometryRepresentationChanged:VersionObjectChange.GeometryAndComparedMetadataChanged);}
            result.Add(new(id,change));
        }
        token.ThrowIfCancellationRequested();return Array.AsReadOnly(result.ToArray());
    }
}
