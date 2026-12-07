namespace JJ.JewelCad.Domain.DesignWorkspace;

/// <summary>References existing document objects; does not replace source engines, identities or Smart storage.</summary>
public sealed record JewellerySetMember(Guid ObjectId,Guid? ParentObjectId,string Label);
public sealed class JewellerySetSpecification
{
    public JewellerySetSpecification(int schemaVersion,Guid setId,string documentId,string expectedRevision,
        string name,IReadOnlyList<JewellerySetMember> members)
    {
        if(schemaVersion!=1||setId==Guid.Empty)throw new DomainValidationException("Invalid set schema/identity.");
        if(!Bounded(documentId,100)||!Bounded(expectedRevision,256)||!Bounded(name,120))throw new DomainValidationException("Bounded document, revision and name required.");
        if(members is null||members.Count<1||members.Count>256||members.Any(m=>m is null||m.ObjectId==Guid.Empty||!Bounded(m.Label,120))||members.Select(m=>m.ObjectId).Distinct().Count()!=members.Count)
            throw new DomainValidationException("Set requires 1–256 unique existing object references and bounded labels.");
        var index=members.ToDictionary(m=>m.ObjectId);
        foreach(var member in members)
        {
            var seen=new HashSet<Guid>{member.ObjectId};var current=member;
            while(current.ParentObjectId.HasValue)
            {
                if(!index.TryGetValue(current.ParentObjectId.Value,out var parent))throw new DomainValidationException("Missing hierarchy parent.");
                if(!seen.Add(parent.ObjectId))throw new DomainValidationException("Cyclic set hierarchy.");
                current=parent;
            }
        }
        SchemaVersion=schemaVersion;SetId=setId;DocumentId=documentId;ExpectedRevision=expectedRevision;Name=name;
        Members=Array.AsReadOnly(members.ToArray());
    }
    public int SchemaVersion{get;}public Guid SetId{get;}public string DocumentId{get;}public string ExpectedRevision{get;}public string Name{get;}
    public IReadOnlyList<JewellerySetMember> Members{get;}
    public IReadOnlyList<Guid> MissingObjects(IEnumerable<Guid> actualIds)
    {
        var present=new HashSet<Guid>(actualIds??throw new ArgumentNullException(nameof(actualIds)));
        return Array.AsReadOnly(Members.Where(m=>!present.Contains(m.ObjectId)).Select(m=>m.ObjectId).ToArray());
    }
    public void CheckContext(string documentId,string revision)
    {
        if(DocumentId!=documentId||ExpectedRevision!=revision)throw new DomainValidationException("Wrong document or stale assembly proposal; recapture selection.");
    }
    public IReadOnlyList<Guid> Descendants(Guid objectId)
    {
        if(!Members.Any(m=>m.ObjectId==objectId))throw new DomainValidationException("Set target absent.");
        var result=new HashSet<Guid>{objectId};bool changed;
        do{changed=false;foreach(var m in Members)if(m.ParentObjectId.HasValue&&result.Contains(m.ParentObjectId.Value))changed|=result.Add(m.ObjectId);}while(changed);
        return Array.AsReadOnly(Members.Where(m=>result.Contains(m.ObjectId)).Select(m=>m.ObjectId).ToArray());
    }
    private static bool Bounded(string? value,int max)=>!(value is null || string.IsNullOrWhiteSpace(value))&&value.Length<=max&&!value.Any(char.IsControl);
}
