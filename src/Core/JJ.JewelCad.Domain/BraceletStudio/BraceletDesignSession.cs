namespace JJ.JewelCad.Domain.BraceletStudio;

/// <summary>Detached component recipe editing using existing wristwear graph/persistence. Not Rhino undo.</summary>
public sealed class BraceletDesignSession
{
    private readonly List<string> _undo=new(),_redo=new();
    public BraceletDesignSession(WristwearDesign design)
    {
        if(design is null)throw new ArgumentNullException(nameof(design));
        Baseline=WristwearPersistence.Serialize(design);
        Current=design;
    }
    public const int SchemaVersion=1;
    public WristwearDesign Current{get;private set;}
    public int Revision{get;private set;}=1;
    public string Baseline{get;}
    public bool CanUndo=>_undo.Count>0;public bool CanRedo=>_redo.Count>0;
    public void ReplaceConfiguration(string componentId,IWristwearConfiguration configuration,int expectedRevision)
    {
        Check(expectedRevision);
        var component=Current.Find(componentId)??throw new DomainValidationException("Component not found.");
        if(configuration is null||configuration.Category!=component.Configuration.Category)
            throw new DomainValidationException("Component family cannot change through scalar configuration editing.");
        var errors=configuration.Validate().Where(i=>i.Severity==GeometryValidationSeverity.Error).ToArray();
        if(errors.Length>0)throw new DomainValidationException(string.Join("; ",errors.Select(i=>i.Message)));
        var next=Current.Replace(component.WithConfiguration(configuration));
        var snapshot=WristwearPersistence.Serialize(Current);
        var revision=checked(Revision+1);
        _undo.Add(snapshot);if(_undo.Count>32)_undo.RemoveAt(0);_redo.Clear();Current=next;Revision=revision;
    }
    public void Undo(int expectedRevision)=>Move(_undo,_redo,expectedRevision);
    public void Redo(int expectedRevision)=>Move(_redo,_undo,expectedRevision);
    private void Move(List<string> from,List<string> to,int expected)
    {
        Check(expected);if(from.Count==0)throw new DomainValidationException("No detached recipe history available.");
        var prior=WristwearPersistence.Deserialize(from[from.Count-1])??throw new DomainValidationException("Recipe recovery failed; state unchanged.");
        var snapshot=WristwearPersistence.Serialize(Current);var revision=checked(Revision+1);
        from.RemoveAt(from.Count-1);to.Add(snapshot);if(to.Count>32)to.RemoveAt(0);Current=prior;Revision=revision;
    }
    public void CheckBaseline(WristwearDesign active)
    {
        if(active is null||WristwearPersistence.Serialize(active)!=Baseline)
            throw new DomainValidationException("Source recipe changed; discard detached session and recapture.");
    }
    private void Check(int expected){if(expected!=Revision)throw new DomainValidationException("Stale bracelet editing revision.");}
}
