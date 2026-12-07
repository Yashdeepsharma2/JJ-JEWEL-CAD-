namespace JJ.JewelCad.Domain.RingStudio;

public enum RingComponentRole { Shank, Shoulders, Head, StoneArrangement }

/// <summary>Versioned planning envelope over the existing ring engine. Not a second geometry model.</summary>
public sealed class RingSpecification
{
    public const int CurrentSchemaVersion=1;
    public RingSpecification(int schemaVersion,Guid designId,int revision,RingDesignParameters parameters,
        IReadOnlyDictionary<RingComponentRole,Guid> componentIds,string measurementStandard)
    {
        if(schemaVersion!=CurrentSchemaVersion||designId==Guid.Empty||revision<1)
            throw new DomainValidationException("Unsupported ring schema, empty identity or invalid revision.");
        Parameters=parameters??throw new ArgumentNullException(nameof(parameters));
        if(componentIds is null||componentIds.Count!=4||Enum.GetValues(typeof(RingComponentRole)).Cast<RingComponentRole>().Any(r=>!componentIds.ContainsKey(r))||
            componentIds.Values.Any(v=>v==Guid.Empty)||componentIds.Values.Distinct().Count()!=4)
            throw new DomainValidationException("Ring requires four unique, nonempty logical component identities.");
        if((measurementStandard is null || string.IsNullOrWhiteSpace(measurementStandard))||measurementStandard.Length>120||measurementStandard.Any(char.IsControl))
            throw new DomainValidationException("Explicit bounded measurement standard required.");
        ComponentIds=new System.Collections.ObjectModel.ReadOnlyDictionary<RingComponentRole,Guid>(componentIds.ToDictionary(p=>p.Key,p=>p.Value));
        SchemaVersion=schemaVersion;DesignId=designId;Revision=revision;MeasurementStandard=measurementStandard;
    }
    public int SchemaVersion{get;} public Guid DesignId{get;} public int Revision{get;}
    public RingDesignParameters Parameters{get;}
    public string MeasurementStandard{get;}
    public IReadOnlyDictionary<RingComponentRole,Guid> ComponentIds{get;}
    public static RingSpecification Create(RingDesignParameters parameters,string measurementStandard)=>new(CurrentSchemaVersion,Guid.NewGuid(),1,parameters,
        Enum.GetValues(typeof(RingComponentRole)).Cast<RingComponentRole>().ToDictionary(r=>r,_=>Guid.NewGuid()),measurementStandard);
    public RingSpecification Resize(Length diameter,int expectedRevision)
    {
        if(expectedRevision!=Revision)throw new DomainValidationException("Stale ring specification revision; recapture before editing.");
        var p=Parameters;
        return new RingSpecification(SchemaVersion,DesignId,checked(Revision+1),new RingDesignParameters(p.Style,diameter,p.Shank,p.Shoulders,p.Head,p.Stones,p.Material,p.DisplayName,p.ParameterVersion),ComponentIds,MeasurementStandard);
    }
    /// <summary>Conservative logical rebuild closure. IDs are logical, NOT Rhino object IDs.</summary>
    public IReadOnlyList<Guid> AffectedComponents(RingComponentRole changed)
    {
        if(!Enum.IsDefined(typeof(RingComponentRole),changed))throw new DomainValidationException("Unknown ring component.");
        var roles=changed switch{
            RingComponentRole.Shank=>new[]{RingComponentRole.Shank,RingComponentRole.Shoulders,RingComponentRole.Head,RingComponentRole.StoneArrangement},
            RingComponentRole.Shoulders=>new[]{RingComponentRole.Shoulders,RingComponentRole.Head,RingComponentRole.StoneArrangement},
            RingComponentRole.Head=>new[]{RingComponentRole.Head,RingComponentRole.StoneArrangement},
            _=>new[]{RingComponentRole.StoneArrangement}};
        return Array.AsReadOnly(roles.Select(r=>ComponentIds[r]).ToArray());
    }
    public GeometryValidationResult Validate(ModellingPrecision precision)=>Parameters.Validate(precision);
}
