namespace JJ.JewelCad.Domain.Search;

public enum SearchGeometryKind { Any,Brep,Curve,Mesh,SubD,Extrusion,Point,Other }
public enum SearchMetadataState { Absent,ValidatedSmartConfiguration,InvalidSmartConfiguration }
public enum ObjectSearchFilter { All,Geometry,NameContains,LayerEquals,RegisteredCategory,MissingSmartMetadata,InvalidSmartMetadata }
public sealed record ObjectSearchRequest(ObjectSearchFilter Filter,string Value);
public sealed record IndexedCadObject(Guid ObjectId,string Name,string Layer,SearchGeometryKind Geometry,SearchMetadataState Metadata,ComponentCategory? Category);
public sealed record CadObjectMatch(Guid ObjectId,string MatchType,string Evidence);

/// <summary>Local data-only exact/literal search. No shape inference, script expressions or physical compatibility claims.</summary>
public sealed class DocumentObjectSearchIndex
{
    private readonly IndexedCadObject[] _objects;
    public string DocumentId{get;}public string Revision{get;}
    public DocumentObjectSearchIndex(string documentId,string revision,IEnumerable<IndexedCadObject> objects)
    {
        if((documentId is null || string.IsNullOrWhiteSpace(documentId))||documentId.Length>100||(revision is null || string.IsNullOrWhiteSpace(revision))||revision.Length>256)throw new DomainValidationException("Bounded document/revision required.");
        _objects=objects?.Take(2001).ToArray()??throw new ArgumentNullException(nameof(objects));
        if(_objects.Length>2000||_objects.Any(o=>o is null||o.ObjectId==Guid.Empty||o.Name is null||o.Name.Length>200||o.Layer is null||o.Layer.Length>200||!Enum.IsDefined(typeof(SearchGeometryKind),o.Geometry)||!Enum.IsDefined(typeof(SearchMetadataState),o.Metadata)||o.Geometry==SearchGeometryKind.Any||
            (o.Metadata==SearchMetadataState.ValidatedSmartConfiguration)!=o.Category.HasValue||o.Category.HasValue&&!Enum.IsDefined(typeof(ComponentCategory),o.Category.Value))||_objects.Select(o=>o.ObjectId).Distinct().Count()!=_objects.Length)
            throw new DomainValidationException("Index requires at most2000unique bounded objects and evidence-backed category fields.");
        DocumentId=documentId;Revision=revision;
    }
    public IReadOnlyList<CadObjectMatch> Find(ObjectSearchRequest request,string documentId,string revision,CancellationToken cancellationToken=default)
    {
        if(documentId!=DocumentId||revision!=Revision)throw new DomainValidationException("Wrong/stale document index; rebuild before search or navigation.");
        if(request is null||!Enum.IsDefined(typeof(ObjectSearchFilter),request.Filter)||request.Value is null||request.Value.Length>200||request.Value.Any(char.IsControl))throw new DomainValidationException("Invalid typed search request.");
        var value=request.Value.Trim();SearchGeometryKind kind=SearchGeometryKind.Any;ComponentCategory category=default;
        if(request.Filter==ObjectSearchFilter.Geometry&&(!Enum.TryParse(value,true,out kind)||!Enum.IsDefined(typeof(SearchGeometryKind),kind)||kind==SearchGeometryKind.Any))throw new DomainValidationException("Explicit registered geometry kind required.");
        if(request.Filter==ObjectSearchFilter.RegisteredCategory&&(!Enum.TryParse(value,true,out category)||!Enum.IsDefined(typeof(ComponentCategory),category)))throw new DomainValidationException("Exact registered category required.");
        if((request.Filter is ObjectSearchFilter.NameContains or ObjectSearchFilter.LayerEquals)&&value.Length==0)throw new DomainValidationException("Nonempty literal filter required.");
        if((request.Filter is ObjectSearchFilter.All or ObjectSearchFilter.MissingSmartMetadata or ObjectSearchFilter.InvalidSmartMetadata)&&value.Length!=0)throw new DomainValidationException("This filter takes no value; no ignored query text allowed.");
        var matches=new List<CadObjectMatch>();
        foreach(var o in _objects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var match=request.Filter switch
            {
                ObjectSearchFilter.All=>true,ObjectSearchFilter.Geometry=>o.Geometry==kind,
                ObjectSearchFilter.NameContains=>o.Name.IndexOf(value,StringComparison.OrdinalIgnoreCase)>=0,
                ObjectSearchFilter.LayerEquals=>string.Equals(o.Layer,value,StringComparison.OrdinalIgnoreCase),
                ObjectSearchFilter.RegisteredCategory=>o.Metadata==SearchMetadataState.ValidatedSmartConfiguration&&o.Category==category,
                ObjectSearchFilter.MissingSmartMetadata=>o.Metadata==SearchMetadataState.Absent,
                ObjectSearchFilter.InvalidSmartMetadata=>o.Metadata==SearchMetadataState.InvalidSmartConfiguration,_=>false
            };
            if(match)matches.Add(new(o.ObjectId,request.Filter==ObjectSearchFilter.Geometry?"Geometry classification":"Metadata/literal match",request.Filter+" = "+value+"; object "+o.ObjectId+". No jewellery shape/material/physical-fit inference."));
        }
        cancellationToken.ThrowIfCancellationRequested();return Array.AsReadOnly(matches.ToArray());
    }
}

/// <summary>Deliberately closed local language subset. Unsupported intent requests clarification, never broadens silently.</summary>
public static class LocalObjectSearchLanguage
{
    public static ObjectSearchRequest Interpret(string text)
    {
        if((text is null || string.IsNullOrWhiteSpace(text))||text.Length>250||text.Any(char.IsControl))throw new DomainValidationException("Enter one bounded supported search query.");
        var q=text.Trim();
        if(q.Equals("find all objects",StringComparison.OrdinalIgnoreCase))return new(ObjectSearchFilter.All,"");
        if(q.Equals("find objects missing smart metadata",StringComparison.OrdinalIgnoreCase))return new(ObjectSearchFilter.MissingSmartMetadata,"");
        if(q.Equals("find objects with invalid smart metadata",StringComparison.OrdinalIgnoreCase))return new(ObjectSearchFilter.InvalidSmartMetadata,"");
        var geometry=new[]{("find all breps","Brep"),("find all curves","Curve"),("find all meshes","Mesh"),("find all subd objects","SubD"),("find all extrusions","Extrusion"),("find all points","Point")};
        foreach(var p in geometry)if(q.Equals(p.Item1,StringComparison.OrdinalIgnoreCase))return new(ObjectSearchFilter.Geometry,p.Item2);
        foreach(var prefix in new[]{("find objects named ",ObjectSearchFilter.NameContains),("find objects on layer ",ObjectSearchFilter.LayerEquals),("find registered category ",ObjectSearchFilter.RegisteredCategory)})
            if(q.StartsWith(prefix.Item1,StringComparison.OrdinalIgnoreCase)&&q.Length>prefix.Item1.Length)return new(prefix.Item2,q.Substring(prefix.Item1.Length));
        throw new DomainValidationException("Unsupported or ambiguous search. Use explicit geometry, literal name/layer, registered category or Smart metadata presence query. Shape/material/dimensions/assembly/similarity are not interpreted by this local subset.");
    }
}
