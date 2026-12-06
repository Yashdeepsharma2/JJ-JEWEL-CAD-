namespace JJ.JewelCad.Domain.NecklaceStudio;

/// <summary>Versioned recipe envelope; existing ornament component remains the editable source.</summary>
public sealed class NecklaceSpecification
{
    public NecklaceSpecification(int schemaVersion,Guid designId,int revision,OrnamentComponent chain)
    {
        if(schemaVersion!=1||designId==Guid.Empty||revision<1)throw new DomainValidationException("Invalid necklace schema, identity or revision.");
        if(chain is null||chain.Configuration is not NecklaceConfiguration c)throw new DomainValidationException("Existing necklace component required.");
        var errors=c.Validate().Where(i=>i.Severity==GeometryValidationSeverity.Error).ToArray();
        if(errors.Length>0)throw new DomainValidationException(string.Join("; ",errors.Select(i=>i.Message)));
        SchemaVersion=schemaVersion;DesignId=designId;Revision=revision;Chain=chain;
    }
    public int SchemaVersion{get;}public Guid DesignId{get;}public int Revision{get;}public OrnamentComponent Chain{get;}
    public NecklaceSpecification ChangeLength(double lengthMillimeters,int expectedRevision)
    {
        if(expectedRevision!=Revision)throw new DomainValidationException("Stale necklace revision.");
        var c=(NecklaceConfiguration)Chain.Configuration;
        return new NecklaceSpecification(SchemaVersion,DesignId,checked(Revision+1),Chain.WithConfiguration(c with{LengthMillimeters=lengthMillimeters}));
    }
    public InstancedOrnamentGenerationResult Generate()=>new NecklaceGenerator().GenerateInstanced(Chain);
}
