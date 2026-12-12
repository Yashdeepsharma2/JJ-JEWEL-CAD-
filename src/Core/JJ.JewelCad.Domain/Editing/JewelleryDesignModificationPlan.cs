using System.Collections.ObjectModel;
namespace JJ.JewelCad.Domain;

public enum JewelleryModificationOperation { RegenerateSelectedManagedComponent }
public enum JewelleryParameterEditMode { Set, Increase, Decrease }
public sealed record JewelleryParameterEdit(string ParameterName,JewelleryParameterEditMode Mode,double Value);
/// <summary>Locally captured immutable authorization boundary. Never accepted from provider JSON.</summary>
public sealed class JewelleryEditingContext
{
    public JewelleryEditingContext(string document,string revision,Guid objectId,string componentId,string category,
        IReadOnlyDictionary<string,double> values,IEnumerable<Guid> unaffected,IEnumerable<Guid> dependencies)
    {
        Document=Guard.Required(document,nameof(document),80);Revision=Guard.Required(revision,nameof(revision),256);
        if(objectId==Guid.Empty)throw new DomainValidationException("Target object identity required.");
        ObjectId=objectId;ComponentId=Guard.Required(componentId,nameof(componentId),100);Category=Guard.Required(category,nameof(category),80);
        if(values is null||values.Count is <1 or >32||values.Any(p=>(p.Key is null || string.IsNullOrWhiteSpace(p.Key))||p.Key.Length>80||!Guard.IsFiniteValue(p.Value)))throw new DomainValidationException("Bounded explicit editable parameters required.");
        Values=new ReadOnlyDictionary<string,double>(values.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal));
        var other=unaffected?.Take(4097).ToArray()??throw new DomainValidationException("Unaffected boundary required.");
        var deps=dependencies?.Take(33).ToArray()??throw new DomainValidationException("Dependency boundary required.");
        if(other.Length>4096||deps.Length>32||other.Contains(objectId)||other.Any(g=>g==Guid.Empty)||deps.Any(g=>g==Guid.Empty)||deps.Contains(objectId)||other.Distinct().Count()!=other.Length||deps.Distinct().Count()!=deps.Length)throw new DomainValidationException("Invalid object/dependency boundary.");
        Unaffected=Array.AsReadOnly(other);Dependencies=Array.AsReadOnly(deps);
    }
    public string Document{get;}public string Revision{get;}public Guid ObjectId{get;}public string ComponentId{get;}public string Category{get;}
    public IReadOnlyDictionary<string,double> Values{get;}public IReadOnlyList<Guid> Unaffected{get;}public IReadOnlyList<Guid> Dependencies{get;}
}

/// <summary>One typed scalar regeneration proposal. No script, arbitrary operation, approval or target from provider.</summary>
public sealed class JewelleryDesignModificationPlan
{
    public const int SchemaVersion=1;
    public JewelleryDesignModificationPlan(JewelleryEditingContext context,JewelleryParameterEdit edit,IEnumerable<string> assumptions,IEnumerable<string> unknowns)
    {
        Context=context??throw new ArgumentNullException(nameof(context));Edit=edit??throw new ArgumentNullException(nameof(edit));PlanId=Guid.NewGuid();
        if(!Enum.IsDefined(typeof(JewelleryParameterEditMode),edit.Mode)||!Guard.IsFiniteValue(edit.Value)||Math.Abs(edit.Value)>1000||!context.Values.TryGetValue(edit.ParameterName??string.Empty,out var baseline))throw new DomainValidationException("Unknown parameter/mode or invalid explicit scalar change.");
        if(edit.Mode!=JewelleryParameterEditMode.Set&&edit.Value<=0)throw new DomainValidationException("Relative edit amount must be explicitly positive; never infer 'slightly'.");
        var value=edit.Mode switch{JewelleryParameterEditMode.Set=>edit.Value,JewelleryParameterEditMode.Increase=>baseline+edit.Value,_=>baseline-edit.Value};
        if(!Guard.IsFiniteValue(value)||value==baseline)throw new DomainValidationException("Invalid or no-op parameter change.");
        var proposed=context.Values.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);proposed[edit.ParameterName!]=value;
        ProposedValues=new ReadOnlyDictionary<string,double>(proposed);
        IReadOnlyList<string> Notes(IEnumerable<string> notes)
        {var a=notes?.Take(41).Select(n=>Guard.Required(n,nameof(notes),500)).ToArray()??throw new DomainValidationException("Notes required.");if(a.Length>40)throw new DomainValidationException("Too many notes.");return Array.AsReadOnly(a);}
        Assumptions=Notes(assumptions);Unknowns=Notes(unknowns);
    }
    public Guid PlanId{get;}public JewelleryEditingContext Context{get;}public JewelleryParameterEdit Edit{get;}
    public IReadOnlyDictionary<string,double> ProposedValues{get;}public IReadOnlyList<string> Assumptions{get;}public IReadOnlyList<string> Unknowns{get;}
    public JewelleryModificationOperation Operation=>JewelleryModificationOperation.RegenerateSelectedManagedComponent;
    public IReadOnlyList<Guid> ExpectedAffected=>Array.AsReadOnly(new[]{Context.ObjectId});
    public IReadOnlyList<Guid> ExpectedUnaffected=>Context.Unaffected;
    public IReadOnlyList<string> Warnings=>Array.AsReadOnly(new[]{"Only one managed scalar is regenerated; no automatic mating, assembly repair, material certification or exact reference matching.","Prepared Rhino solid validation and local explicit approval are still required."});
    public string RecoveryWarning=>"Host uses checked replacement/undo and baseline preservation. Actual undo/recovery is not runtime verified; uncertain failures require manual inspection.";
    /// <summary>Read-only conflict review; does not adopt/rebind targets, replay steps or overwrite manual changes.</summary>
    public bool RequiresFreshReview(JewelleryEditingContext actual)
    {
        if(actual is null) return true;
        return actual.Document!=Context.Document || actual.Revision!=Context.Revision || actual.ObjectId!=Context.ObjectId ||
            actual.ComponentId!=Context.ComponentId || actual.Category!=Context.Category || actual.Values.Count!=Context.Values.Count ||
            Context.Values.Any(p=>!actual.Values.TryGetValue(p.Key,out var value)||value!=p.Value) ||
            !actual.Unaffected.OrderBy(id=>id).SequenceEqual(Context.Unaffected.OrderBy(id=>id)) ||
            !actual.Dependencies.OrderBy(id=>id).SequenceEqual(Context.Dependencies.OrderBy(id=>id));
    }
    public void ValidateContext(JewelleryEditingContext actual,bool assumptionsReviewed)
    {
        if(RequiresFreshReview(actual))
            throw new DomainValidationException("Document, manual edits, identity or dependency boundary changed. Existing edits are preserved; discard this proposal and capture/review again. No automatic adoption or rebind.");
        if(actual.Values.Count!=Context.Values.Count||Context.Values.Any(p=>!actual.Values.TryGetValue(p.Key,out var v)||v!=p.Value)||
            !actual.Unaffected.OrderBy(g=>g).SequenceEqual(Context.Unaffected.OrderBy(g=>g))||!actual.Dependencies.OrderBy(g=>g).SequenceEqual(Context.Dependencies.OrderBy(g=>g)))
            throw new DomainValidationException("Baseline, unaffected boundary or dependencies changed.");
        if(Context.Dependencies.Count>0)throw new DomainValidationException("Dependent component edits require an assembly planner; scalar editor cannot repair relationships.");
        if(Unknowns.Count>0||Assumptions.Count>0&&!assumptionsReviewed)throw new DomainValidationException("Resolve unknowns and explicitly review assumptions before execution.");
    }
}
